// Run ONLY against the isolated API configured with a three-second access-token lifetime.
const crypto=require('node:crypto'),path=require('node:path'),fs=require('node:fs');
const signalr=require(path.resolve(process.argv[2]));
const base='http://localhost:5072',output=process.argv[3];
const evidence={startedUtc:new Date().toISOString(),expectedTokenLifetimeSeconds:3,cases:[]};
const connections=[];
(async()=>{try{
  const credentials={email:'expiry-'+crypto.randomBytes(8).toString('hex')+'@example.invalid',password:crypto.randomBytes(24).toString('base64url')+'aA1!'};
  let response=await fetch(base+'/api/v1/auth/register',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(credentials),signal:AbortSignal.timeout(10000)});
  if(!response.ok)throw Error('Registration failed');
  response=await fetch(base+'/api/v1/auth/login',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(credentials),signal:AbortSignal.timeout(10000)});
  const token=(await response.json()).accessToken;
  const expires=JSON.parse(Buffer.from(token.split('.')[1],'base64url').toString()).exp;
  if(expires*1000-Date.now()>4000)throw Error('API is not using the bounded expiry fixture');
  const authorization={Authorization:'Bearer '+token};
  evidence.cases.push({name:'Fresh HTTP authentication',status:(await fetch(base+'/api/v1/auth/me',{headers:authorization})).status===200?'PASS':'FAIL'});
  for(const hub of ['sessions','world']){
    const connection=new signalr.HubConnectionBuilder().withUrl(base+'/hubs/'+hub,{accessTokenFactory:()=>token}).configureLogging(signalr.LogLevel.None).build();
    connections.push(connection);await connection.start();
  }
  await new Promise(resolve=>setTimeout(resolve,Math.max(0,expires*1000-Date.now()+1500)));
  evidence.worldConnectionClosed=connections[1].state===signalr.HubConnectionState.Disconnected;
  evidence.cases.push({name:'World transport closes on token expiration',status:evidence.worldConnectionClosed?'PASS':'FAIL'});
  // Token validation allows the configured thirty-second clock skew.
  await new Promise(resolve=>setTimeout(resolve,Math.max(0,expires*1000-Date.now()+31000)));
  evidence.expiredHttpStatus=(await fetch(base+'/api/v1/auth/me',{headers:authorization})).status;
  evidence.cases.push({name:'Expired HTTP denied after skew',status:evidence.expiredHttpStatus===401?'PASS':'FAIL'});
  evidence.sessionConnectionStateAfterExpiry=connections[0].state;
}catch(error){evidence.blocker=String(error.message);process.exitCode=1;}finally{
  await Promise.allSettled(connections.map(c=>c.stop()));evidence.finishedUtc=new Date().toISOString();
  fs.writeFileSync(output,JSON.stringify(evidence,null,2)+'\n');
  const passed=!evidence.blocker&&evidence.cases.every(x=>x.status==='PASS');console.log(JSON.stringify({status:passed?'PASS':'FAIL',sessionTransportState:evidence.sessionConnectionStateAfterExpiry}));process.exit(passed?0:1);
}})();
