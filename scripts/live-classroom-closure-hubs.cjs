// Existing frontend SignalR dependency only. Tokens arrive privately through process environment.
const { HubConnectionBuilder, HttpTransportType, LogLevel } = require(require('node:path').resolve(process.argv[2]));
const base = process.env.E1_API_URL || 'http://localhost:5072';
if (!['http://localhost:5072','http://localhost:5073'].includes(base)) throw new Error('Only isolated local test API targets are supported');
const session = process.env.E1_SESSION, classroom = process.env.E1_CLASSROOM;
const owner = process.env.E1_OWNER_TOKEN;
const sockets = [];
const checks = [];
function check(name, value) { checks.push({ case: name, status: value ? 'PASS' : 'FAIL' }); if (!value) throw new Error('Acceptance failed'); }
function connect(path, token) {
  const connection = new HubConnectionBuilder().withUrl(`${base}/hubs/${path}`, { accessTokenFactory: () => token, transport: HttpTransportType.WebSockets }).configureLogging(LogLevel.None).build();
  sockets.push(connection); return connection;
}
function event(connection, method) {
  return new Promise((resolve, reject) => {
    const timeout = setTimeout(() => reject(new Error('Event timeout')), 15000);
    connection.on(method, value => { clearTimeout(timeout); resolve(value); });
  });
}
async function denied(connection, method, argument) {
  try { await connection.invoke(method, argument); return false; } catch { return true; }
}
async function http(method, path, body, key) {
  const response = await fetch(base + path, { method, headers: { Authorization: 'Bearer ' + owner, 'Content-Type': 'application/json', ...(key ? { 'Idempotency-Key': key } : {}) }, body: body ? JSON.stringify(body) : undefined });
  if (!response.ok) throw new Error('HTTP failed'); return response.json();
}
(async () => {
  try {
    const classroomSockets = [connect('sessions', owner), connect('sessions', process.env.E1_BUYER_TOKEN), connect('sessions', process.env.E1_SELLER_TOKEN)];
    const worldSockets = [connect('world', process.env.E1_BUYER_TOKEN), connect('world', process.env.E1_SELLER_TOKEN)];
    await Promise.all(sockets.map(s => s.start()));
    for (const s of classroomSockets) await s.invoke('JoinSession', session);
    for (const s of worldSockets) await s.invoke('EnterWorld', session);
    check('Live WebSocket session and world entry', true);
    const revoked = classroomSockets.map(s => event(s, 'SessionAccessRevoked'));
    const worldRevoked = worldSockets.map(s => event(s, 'WorldAccessRevoked'));
    // Attach handlers first: closure outbox can dispatch immediately after commit.
    const preview = await http('GET', `/api/v1/classrooms/${classroom}/closure-impact`);
    const receipt = await http('POST', `/api/v1/classrooms/${classroom}/closure`, { impactToken: preview.impactToken, confirm: true, reason: 'Isolated live E1 acceptance' }, 'e1-close');
    check('Live closure committed while sockets connected', receipt.completionStatus === 'Committed');
    check('Instructor and both students receive session revocation', (await Promise.all(revoked)).every(v => v.sessionId === session && v.status === 'Closed'));
    check('Both world clients receive access revocation', (await Promise.all(worldRevoked)).every(v => v.sessionId === session && v.status === 'Closed'));
    check('Closed session rejects socket reentry', await denied(classroomSockets[1], 'JoinSession', session));
    check('Closed world rejects snapshot recovery', await denied(worldSockets[0], 'RecoverWorld', { protocolVersion: 1, sessionId: session }));
    check('Closed world rejects entry', await denied(worldSockets[1], 'EnterWorld', session));
    await classroomSockets[1].stop(); await worldSockets[0].stop();
    await classroomSockets[1].start(); await worldSockets[0].start();
    check('Reconnected session transport cannot rejoin cancelled session', await denied(classroomSockets[1], 'JoinSession', session));
    check('Reconnected world transport cannot reenter cancelled session', await denied(worldSockets[0], 'EnterWorld', session));
    process.stdout.write(JSON.stringify({ cases: checks, receipt }));
  } catch (error) { process.stdout.write(JSON.stringify({ cases: checks, errorType: error.constructor.name })); process.exitCode = 1; }
  finally { await Promise.allSettled(sockets.map(s => s.stop())); }
})();
