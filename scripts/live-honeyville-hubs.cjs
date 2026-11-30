// Uses the frontend's already installed SignalR client; no dependencies are added.
const { HubConnectionBuilder, LogLevel, HttpTransportType } = require(require('node:path').resolve(process.argv[2]));
const url = process.env.ACCEPTANCE_URL;
const token = process.env.ACCEPTANCE_TOKEN;
const session = process.env.ACCEPTANCE_SESSION;
const connect = (path, accessToken) => new HubConnectionBuilder().withUrl(`${url}/hubs/${path}`, {
  accessTokenFactory: () => accessToken, transport: HttpTransportType.WebSockets,
}).configureLogging(LogLevel.None).build();
async function denied(connection, method, value, code) {
  let rejected = false;
  try { await connection.invoke(method, value); } catch (error) {
    rejected = !code || String(error.message).includes(code);
  }
  if (!rejected) throw new Error('Expected rejected hub operation: ' + method);
}
(async () => {
  for (const [path, method] of [['sessions', 'JoinSession'], ['world', 'EnterWorld']]) {
    const connection = connect(path, token);
    try {
      await connection.start();
      const entered = await connection.invoke(method, session);
      if (path === 'world') {
        const peer = connect(path, process.env.ACCEPTANCE_PEER_TOKEN);
        try {
          await peer.start();
          await peer.invoke('EnterWorld', session);
          const roster = await connection.invoke('RecoverWorld', { protocolVersion: 1, sessionId: session });
          if (roster.players.length !== 2) throw new Error('Expected two separate players');
          const self = roster.players.find(p => p.playerId === roster.playerId);
          const move = { protocolVersion: 1, sessionId: session, epoch: entered.epoch, leaseId: entered.leaseId,
            sequence: 1, x: self.x, y: self.y, facing: 'south', movement: 'idle' };
          await new Promise(resolve => setTimeout(resolve, 150));
          await connection.invoke('MoveWorld', move);
          await new Promise(resolve => setTimeout(resolve, 150));
          await denied(connection, 'MoveWorld', { ...move, sequence: 2, x: -1000 }, 'world.speed_invalid');
          await new Promise(resolve => setTimeout(resolve, 150));
          await denied(connection, 'MoveWorld', move, 'world.sequence_invalid');
          const command = async name => {
            const response = await fetch(`${url}/api/v1/sessions/${session}/commands/${name}`, {
              method: 'POST', headers: { Authorization: `Bearer ${process.env.ACCEPTANCE_OWNER_TOKEN}` },
            });
            if (!response.ok) throw new Error('Lifecycle command failed: ' + name);
          };
          await command('pause');
          try {
            await new Promise(resolve => setTimeout(resolve, 150));
            await denied(connection, 'MoveWorld', { ...move, sequence: 3 }, 'world.paused');
          } finally { await command('resume'); }
          await peer.invoke('LeaveWorld', session);
        } finally { await peer.stop(); }
        const snapshot = await connection.invoke('RecoverWorld', { protocolVersion: 1, sessionId: session });
        if (snapshot.players.length !== 1) throw new Error('Peer cleanup failed');
        await connection.invoke('LeaveWorld', session);
        await connection.stop();
        await connection.start();
        await connection.invoke('EnterWorld', session);
        await connection.invoke('RecoverWorld', { protocolVersion: 1, sessionId: session });
        await connection.invoke('LeaveWorld', session);
      } else {
        await denied(connection, 'JoinSession', '00000000-0000-0000-0000-000000000001');
        await connection.invoke('LeaveSession', session);
      }
    } finally { await connection.stop(); }
  }
  console.log('Session authorization; two-account world roster; accepted movement; bounds/stale/paused rejection; leave cleanup; transport restart and snapshot recovery passed.');
})().catch((error) => {
  const detail = String(error.message).replaceAll(token, '[redacted]').replace(/access_token=[^&\s]+/g, 'access_token=[redacted]');
  console.log('Live hub failure: ' + detail);
  process.exitCode = 1;
});
