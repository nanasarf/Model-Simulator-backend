// Real authenticated HTTP/SignalR classroom workload. No runtime dependency is added.
// Explicit --allow-test-data; local isolated database only. Tokens/passwords never leave memory.
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const { execFileSync } = require('node:child_process');
const { performance } = require('node:perf_hooks');
const args = Object.fromEntries(process.argv.slice(2).map(x => { const [k, ...v] = x.split('='); return [k, v.join('=') || true]; }));
if (!args['--allow-test-data'] || !/^simulation_4f_[a-z0-9_]+$/.test(args['--database'] || '')) throw Error('Explicit isolated test database and authorization required');
const base = args['--url'] || 'http://localhost:5072';
if (!['http://localhost:5072', 'http://localhost:5073'].includes(base)) throw Error('Local test API/proxy only');
const sizes = String(args['--students'] || '2,6,10,20,30').split(',').map(Number);
if (sizes.some(n => ![2,6,10,20,30].includes(n))) throw Error('Supported bounded sizes: 2,6,10,20,30');
const seconds = Number(args['--seconds'] || 20);
if (!(seconds >= 5 && seconds <= 180)) throw Error('Movement interval must be 5..180 seconds');
const modulePath = path.resolve(args['--signalr-module']);
const signalr = require(modulePath);
const WS = require(require.resolve('ws', { paths: [modulePath] }));
const output = path.resolve(args['--output']);
const maxAttempts=Number(args['--max-attempts']||5);
if(!Number.isInteger(maxAttempts)||maxAttempts<1||maxAttempts>5)throw Error('Client attempts must remain bounded at 1..5');
const admissionConcurrency=Number(args['--admission-concurrency']||10);
const confirmationConcurrency=Number(args['--confirmation-concurrency']||30);
const readinessConcurrency=Number(args['--readiness-concurrency']||30);
if([admissionConcurrency,confirmationConcurrency,readinessConcurrency].some(x=>!Number.isInteger(x)||x<1||x>30))throw Error('Bounded concurrency 1..30 required');
const result = { startedUtc: new Date().toISOString(), database: args['--database'], url: base,
  commit: execFileSync('git', ['rev-parse', 'HEAD'], {encoding:'utf8'}).trim(), seconds,
  harnessSha256:crypto.createHash('sha256').update(fs.readFileSync(__filename)).digest('hex'),
  admissionConcurrency,confirmationConcurrency,readinessConcurrency,maxAttempts,profiles: [], safety: { maxStudents: 30, requestTimeoutMs: 15000, perSizeDeadlineMs: 300000 } };
const pause = ms => new Promise(resolve => setTimeout(resolve, ms));
function summarize(xs) {
  const values=[...xs].sort((a,b)=>a-b);
  const at=p=>values.length?values[Math.min(values.length-1,Math.ceil(p*values.length)-1)]:null;
  return {count:values.length,p50:at(.5),p95:at(.95),p99:at(.99),max:values.length?values[values.length-1]:null};
}
function sql(text) {
  return execFileSync('docker',['exec','modelsimulator-backend-postgres-1','psql','-v','ON_ERROR_STOP=1','-U','simulation_platform','-d',args['--database'],'-Atc',text],{encoding:'utf8',timeout:15000}).trim();
}
function stats() { return JSON.parse(sql(`SELECT row_to_json(s)::text FROM (SELECT xact_commit,xact_rollback,deadlocks,conflicts,temp_bytes,blks_read,blks_hit,tup_returned,tup_fetched,sessions,sessions_abandoned,sessions_fatal,session_time,active_time,idle_in_transaction_time FROM pg_stat_database WHERE datname=current_database()) s`)); }
let current, allHubs = [], abort = false;
const worldSockets = new Set();
function assert(condition, name, detail) {
  current.checks.push({name,status:condition?'PASS':'FAIL',...(detail===undefined?{}:{detail})});
  if (!condition) throw Error('Correctness stop: '+name);
}
function addMetric(name, value) { (current.metrics[name] ||= []).push(value); }
async function http(actor, method, route, body, key, name='http', expected=[200,201,202,204], retry=true) {
  const started=performance.now(); let response, value;
  for (let attempt=0;attempt<maxAttempts;attempt++) {
    const headers={'Content-Type':'application/json','traceparent':`00-${crypto.randomBytes(16).toString('hex')}-${crypto.randomBytes(8).toString('hex')}-01`};
    if(actor) headers.Authorization='Bearer '+actor.token;
    if(key) headers['Idempotency-Key']=key;
    const encoded=body===undefined?undefined:JSON.stringify(body);
    const then=performance.now();
    response=await fetch(base+route,{method,headers,body:encoded,signal:AbortSignal.timeout(15000)});
    const raw=await response.text();
    try { value=raw?JSON.parse(raw):null; } catch { value=raw; }
    current.httpRequests++; current.httpResponseBytes+=Buffer.byteLength(raw); current.httpRequestBytes+=encoded?Buffer.byteLength(encoded):0;
    addMetric(name+'.attempt',performance.now()-then);
    current.statuses[response.status]=(current.statuses[response.status]||0)+1;
    if(retry && response.status===409 && ['concurrency.conflict','persistence.duplicate'].includes(value?.title) && attempt<maxAttempts-1) {
      current.retries++;current.retriesByOperation[name]=(current.retriesByOperation[name]||0)+1; await pause(40*(attempt+1)+Math.random()*60); continue;
    }
    break;
  }
  addMetric(name,performance.now()-started);
  if(!expected.includes(response.status)) {
    current.failures.push({operation:name,http:response.status,code:value?.title||'http-error'});
    if(response.status>=500 || response.status===409) throw Error(`${name}: HTTP ${response.status} ${value?.title||''}`);
    throw Error('Unexpected HTTP '+response.status+' for '+name);
  }
  return {status:response.status,value};
}
const api = async (...params)=>(await http(...params)).value;
async function mapLimit(items, concurrency, fn) {
  let next=0; const values=new Array(items.length);
  await Promise.all(Array.from({length:Math.min(concurrency,items.length)},async()=>{
    while(next<items.length) {const index=next++; values[index]=await fn(items[index],index);}
  })); return values;
}
async function account(label) {
  const actor={email:`load-${current.run}-${label}@example.invalid`,password:crypto.randomBytes(24).toString('base64url')+'aA1!'};
  actor.id=(await api(null,'POST','/api/v1/auth/register',{email:actor.email,password:actor.password},undefined,'register')).id;
  return actor;
}
async function login(actor) {
  actor.token=(await api(null,'POST','/api/v1/auth/login',{email:actor.email,password:actor.password},undefined,'login')).accessToken;
  return actor;
}
class MeasuredSocket extends WS {
  constructor(...values) { super(...values); if(String(values[0]).includes('/hubs/world')) {worldSockets.add(this);this.on('close',()=>worldSockets.delete(this));} this.on('message',data=>{if(current)current.wsReceivedBytes+=data.length||Buffer.byteLength(data);}); }
  send(data,...values) { if(current)current.wsSentBytes+=Buffer.byteLength(data); return super.send(data,...values); }
}
const sent = new Map();
function hub(actor, name) {
  let lastRevision=0,lastEpoch;
  const connection=new signalr.HubConnectionBuilder().withUrl(base+'/hubs/'+name,{accessTokenFactory:()=>actor.token,WebSocket:MeasuredSocket,transport:signalr.HttpTransportType.WebSockets}).configureLogging(signalr.LogLevel.None).build();
  connection.serverTimeoutInMilliseconds=30000;
  connection.onclose(()=>{current.closedConnections++;});
  connection.on('WorldPresenceChanged',event=>{
    current.presenceEvents++; if(event.kind==='moved') {
      current.movedDeliveries++;
      const started=sent.get(event.player.playerId+':'+event.player.sequence);
      if(started!==undefined) addMetric('broadcastDelivery',performance.now()-started);
    }
    if(lastRevision && event.epoch===lastEpoch){
      if(event.revision<=lastRevision)current.revisionRegressions++;
      if(event.revision>lastRevision+1)current.revisionGaps=(current.revisionGaps||0)+1;
    }
    lastEpoch=event.epoch;lastRevision=event.revision;
  });
  allHubs.push(connection); return connection;
}
async function invoke(connection, method, arg, metric='hub.'+method) {
  const then=performance.now();
  try{return await connection.invoke(method,arg);} finally {addMetric(metric,performance.now()-then);}
}
async function deniedHub(connection,method,arg,code) {
  let message='';try{await invoke(connection,method,arg);}catch(error){message=String(error.message);}
  assert(message.includes(code),method+' rejects '+code);
}
function movement(actor,sequence,x=actor.position.x,y=actor.position.y) {
  return {protocolVersion:1,sessionId:current.sessionId,epoch:actor.snapshot.epoch,leaseId:actor.snapshot.leaseId,
    sequence,x,y,facing:'east',movement:'moving'};
}
async function walk(actor,index,end) {
  let due=performance.now()+150+index*2, tick=0, lastRecovery=performance.now();
  while(performance.now()<end && !abort) {
    await pause(Math.max(0,due-performance.now())); if(performance.now()>end) break;
    const late=performance.now()-due; if(late>100)current.missedMovementSlots+=Math.floor(late/100);
    if(performance.now()-lastRecovery>10000) {actor.snapshot=await invoke(actor.world,'RecoverWorld',{protocolVersion:1,sessionId:current.sessionId});lastRecovery=performance.now();}
    const idle=tick%70>=50; tick++;
    if(idle && actor.position.movement==='idle') {due=performance.now()+100;continue;}
    // 4 px / >=100 ms is below 170 px/s; triangle path in the validated spawn corridor.
    const nextX=idle?actor.position.x:1008+4*(tick%10<5?tick%5:5-tick%5);
    const packet=movement(actor,++actor.sequence,nextX,980); packet.movement=idle?'idle':'moving';
    sent.set(actor.snapshot.playerId+':'+actor.sequence,performance.now());
    current.moveAttempts++;
    try{actor.position=await invoke(actor.world,'MoveWorld',packet,'movement');current.movesAccepted++;}
    catch(error){const code=String(error.message).match(/world\.[a-z_]+/)?.[0]||'transport';current.moveRejections[code]=(current.moveRejections[code]||0)+1;}
    due=performance.now()+100;
    // Bounded one-in-flight per actor, matching the frontend; stalled slots count above.
  }
}
async function executeSize(n) {
  current={run:crypto.randomBytes(6).toString('hex'),students:n,markets:n/2,metrics:{},checks:[],failures:[],statuses:{},
    httpRequests:0,httpRequestBytes:0,httpResponseBytes:0,wsSentBytes:0,wsReceivedBytes:0,retries:0,retriesByOperation:{},moveAttempts:0,movesAccepted:0,
    moveRejections:{},missedMovementSlots:0,presenceEvents:0,movedDeliveries:0,revisionRegressions:0,closedConnections:0};
  result.profiles.push(current); allHubs=[]; sent.clear(); const deadline=setTimeout(()=>{
    abort=true;current.status='FAIL';current.blocker='Hard per-size deadline exceeded';current.finishedUtc=new Date().toISOString();
    delete current.metrics;result.finishedUtc=current.finishedUtc;fs.mkdirSync(path.dirname(output),{recursive:true});
    fs.writeFileSync(output,JSON.stringify(result,null,2)+'\n');
    // OS teardown closes only this generator's sockets; server disconnect/expiry performs cleanup.
    process.exit(2);
  },300000);
  const cpuStart=process.cpuUsage();let clientPeakRss=process.memoryUsage().rss;
  const clientSample=setInterval(()=>{clientPeakRss=Math.max(clientPeakRss,process.memoryUsage().rss);},1000);
  const start=performance.now(); let poll=false;
  try {
    assert(await api(null,'GET','/health/ready')==='Healthy','API database ready');
    await api(null,'GET','/api/v1/models'); await api(null,'GET','/api/v1/models');
    current.dbBefore=stats(); current.startedUtc=new Date().toISOString();
    const owner=await account('instructor');
    sql(`INSERT INTO identity.user_roles ("UserId","RoleId") SELECT '${owner.id}',"Id" FROM identity.roles WHERE "Name"='Instructor' ON CONFLICT DO NOTHING`);
    await login(owner);
    const students=await mapLimit(Array.from({length:n},(_,i)=>i),6,async i=>login(await account('student'+i)));
    const course=(await api(owner,'POST','/api/v1/courses',{code:'4F-'+current.run,name:'4F isolated load'})).id;
    const classroom=(await api(owner,'POST',`/api/v1/courses/${course}/classrooms`,{name:'4F '+n+' students'})).id;
    current.classroomId=classroom;
    const code=(await api(owner,'POST',`/api/v1/classrooms/${classroom}/join-code/rotate`)).joinCode;
    await mapLimit(students,6,async actor=>{
      const join=await api(actor,'POST','/api/v1/classroom-join-requests',{code},undefined,'admission');
      await api(owner,'POST',`/api/v1/classrooms/${classroom}/join-requests/${join.requestId}/approve`,undefined,undefined,'approve');
    });
    const template=(await api(owner,'GET','/api/v1/economics/competitive-market/scenario-authoring/templates')).find(t=>t.code==='HONEYVILLE_PAIRED_QUOTATION_V2');
    template.content.roles.find(r=>r.code==='BUYER').seePrivateInformation=false;
    const definition=(await api(owner,'POST','/api/v1/simulation-definitions',{name:'4F '+current.run})).id;
    const draft=await api(owner,'POST','/api/v1/economics/competitive-market/scenario-authoring/drafts',{simulationDefinitionId:definition,name:'4F fixture',content:template.content},current.run+'-draft');
    const scenario=(await api(owner,'POST',`/api/v1/economics/competitive-market/scenario-authoring/drafts/${draft.document.id}/publish`,{expectedVersion:draft.document.version})).scenarioVersionId;
    const session=(await api(owner,'POST',`/api/v1/classrooms/${classroom}/sessions`,{scenarioVersionId:scenario,seed:12})).id;
    current.sessionId=session; current.scenarioVersionId=scenario;
    const root=`/api/v1/sessions/${session}`, market=`/api/v1/economics/competitive-market/sessions/${session}`;
    const teams=[];for(let i=0;i<n/2;i++)teams.push((await api(owner,'POST',root+'/teams',{name:'Pair '+i})).id);
    await api(owner,'POST',root+'/open');
    await mapLimit(students,Math.min(admissionConcurrency,n),async(actor,i)=>{
      actor.team=teams[Math.floor(i/2)]; actor.role=i%2?'SELLER':'BUYER';
      await api(actor,'POST',root+'/join',undefined,undefined,'join');
      await api(actor,'PUT',root+'/participants/me/team',{teamId:actor.team},undefined,'selectTeam');
      await api(actor,'PUT',root+'/participants/me/role',{roleCode:actor.role},undefined,'selectRole');
      await api(actor,'PUT',root+'/participants/me/readiness',{ready:true},undefined,'lobbyReady');
    });
    await api(owner,'POST',root+'/commands/start',undefined,undefined,'launch');
    owner.session=hub(owner,'sessions');await owner.session.start();await invoke(owner.session,'JoinSession',session);
    await mapLimit(students,n,async actor=>{
      actor.workspace=await api(actor,'GET',market+'/workspace',undefined,undefined,'workspace');
      await api(actor,'GET',root+'/world/bootstrap',undefined,undefined,'bootstrap');
      actor.assignment=actor.workspace.roles[0].assignmentId; actor.action=actor.workspace.actions[0].code;
      actor.world=hub(actor,'world'); actor.session=hub(actor,'sessions');
      const at=performance.now(); await actor.session.start();await invoke(actor.session,'JoinSession',session);await actor.world.start();
      actor.snapshot=await invoke(actor.world,'EnterWorld',session); actor.position=actor.snapshot.players.find(p=>p.playerId===actor.snapshot.playerId);actor.sequence=0;
      addMetric('connectAndEnter',performance.now()-at);
    });
    current.admissionDurationMs=performance.now()-start;
    const roster=await invoke(students[0].world,'RecoverWorld',{protocolVersion:1,sessionId:session});
    assert(roster.players.length===n && new Set(roster.players.map(p=>p.playerId)).size===n,'Complete unique roster');
    if(args['--frontend-recovery']) {
      const consumer=require('./load-existing-presence.cjs')(args['--frontend-root']);
      current.frontendPresenceSourceSha256=consumer.sourceSha256;
      current.frontendStatusMs={};current.frontendTransitions=0;current.frontendRecoveryCalls=0;
      const began=performance.now();
      await Promise.all(students.map(async actor=>{
        await actor.world.stop();actor.bridge=new consumer.WorldBridge();
        const originalInvoke=actor.world.invoke.bind(actor.world);
        actor.world.invoke=async(method,...parameters)=>{
          const at=performance.now();
          if(method==='RecoverWorld'||method==='EnterWorld')current.frontendRecoveryCalls++;
          if(method==='MoveWorld'){current.moveAttempts++;const packet=parameters[0];sent.set(actor.playerId+':'+packet.sequence,at);}
          try {
            const ack=await originalInvoke(method,...parameters);
            if(method==='MoveWorld'){current.movesAccepted++;addMetric('movement',performance.now()-at);}
            if(method==='EnterWorld')actor.playerId=ack.playerId;
            return ack;
          }catch(error){if(method==='MoveWorld'){const code=String(error.message).match(/world\.[a-z_]+/)?.[0]||'transport';current.moveRejections[code]=(current.moveRejections[code]||0)+1;}throw error;}
        };
        actor.viewAt=performance.now();actor.viewStatus='initial';
        actor.consumer=new consumer.WorldPresenceClient(actor.world,session,actor.bridge,view=>{
          const now=performance.now();current.frontendStatusMs[actor.viewStatus]=(current.frontendStatusMs[actor.viewStatus]||0)+now-actor.viewAt;
          actor.viewAt=now;actor.viewStatus=view.status;current.frontendTransitions++;
        });
        await actor.consumer.start();
      }));
      const until=performance.now()+seconds*1000;let tick=0;
      while(performance.now()<until){
        for(const actor of students){const frame=actor.bridge.presence,self=frame?.players.find(p=>p.playerId===frame.playerId);if(self)actor.bridge.emit('pose',{x:1008+4*(tick%10<5?tick%5:5-tick%5),y:980,facing:'east',movement:'moving'});}
        tick++;await pause(100);
      }
      await pause(1500);
      assert(students.every(a=>a.bridge.presence?.players.length===n && new Set(a.bridge.presence.players.map(p=>p.playerId)).size===n),'Actual consumer recovers complete unique roster');
      const end=performance.now();for(const actor of students){current.frontendStatusMs[actor.viewStatus]=(current.frontendStatusMs[actor.viewStatus]||0)+end-actor.viewAt;}
      current.frontendDurationMs=end-began;
      current.frontendConnectedDutyFraction=(current.frontendStatusMs.connected||0)/Object.values(current.frontendStatusMs).reduce((a,b)=>a+b,0);
      await Promise.all(students.map(a=>a.consumer.dispose()));
      current.dbAfter=stats();current.elapsedMs=performance.now()-start;current.status='PASS';
      console.log(JSON.stringify({students:n,kind:'actual-consumer-presence',status:'PASS',connectedDuty:current.frontendConnectedDutyFraction,moves:current.movesAccepted,recoveries:current.frontendRecoveryCalls}));
      return;
    }
    // Public HTTP must remain available before any economic dependency on hubs is assumed.
    const phase=targetPhase=>api(owner,'POST',root+'/commands/advance-phase',{targetPhase},undefined,'advance.'+targetPhase);
    await phase('Decision');
    poll=true;
    const refresh=(async()=>{while(poll){await pause(5000);if(!poll)break;await Promise.all(students.map(a=>api(a,'GET',market+'/workspace',undefined,undefined,'workspace')));await api(owner,'GET',market+'/decision-readiness',undefined,undefined,'instructorReadiness');}})();
    const moveStart=performance.now(); const moves=Promise.all(students.map((a,i)=>walk(a,i,moveStart+seconds*1000)));
    await pause(Math.min(5000,seconds*250));
    const body=(a,price,generation=0)=>({teamId:a.team,roleAssignmentId:a.assignment,actionCode:a.action,payload:{price,quantity:1},expectedRound:1,expectedPhase:'Decision',expectedSlotGeneration:generation});
    const fixtures=students.map((a,i)=>i%2?(Math.floor(i/2)%3===1?80:20):(Math.floor(i/2)%3===1?50:Math.floor(i/2)%3===2?20:80));
    if(args['--security-probes']) {
      await http(students[0],'POST',root+'/actions',{...body(students[0],80),expectedRound:2},current.run+'-stale-period','expected.stalePeriod',[409],false);
      await http(students[0],'POST',root+'/actions',{...body(students[0],80),payload:{price:80,quantity:2}},current.run+'-quantity','expected.quantity',[422],false);
    }
    // Withhold the last seller to verify an incomplete market blocks closure.
    const confirmation=await mapLimit(students.slice(0,-1),Math.min(confirmationConcurrency,n),async(a,i)=>{
      if(n<=6&&!args['--burst'])await pause(i*50);
      a.key=current.run+'-quote-'+i; a.body=body(a,fixtures[i]);
      a.receipt=await api(a,'POST',root+'/actions',a.body,a.key,'confirm');
      if(args['--interleaved-readiness'])await api(a,'PUT',root+'/rounds/current/readiness',{ready:true},undefined,'interleavedReady');
      return a.receipt;
    });
    const missing=await http(owner,'POST',root+'/commands/advance-phase',{targetPhase:'Locked'},undefined,'expected.missing',[422],false);
    assert(missing.status===422,'Missing seller blocks closure');
    const first=students[0]; const original=first.receipt.id;
    const duplicate=await api(first,'POST',root+'/actions',first.body,first.key,'idempotentRetry');assert(duplicate.id===original,'Durable retry receipt');
    const conflict=await http(first,'POST',root+'/actions',body(first,81),current.run+'-distinct','expected.conflict',[409],false);
    assert(conflict.value.title==='market.quotation_already_confirmed','Distinct confirmed request conflicts');
    const wrong=await http(students[1],'POST',root+'/actions',{...body(students[1],20),actionCode:first.action},current.run+'-wrong','expected.wrongRole',[422],false);
    assert(wrong.value.title==='capability.denied','Wrong role rejected');
    if(n>2){await http(first,'GET',root+'/world/bootstrap?teamId='+teams[1],undefined,undefined,'expected.crossTeam',[404],false);}
    await http(first,'GET',`/api/v1/economics/competitive-market/sessions/${crypto.randomUUID()}/workspace`,undefined,undefined,'expected.crossSession',[404],false);
    const correction={teamId:first.team,period:1,actionCode:first.action,expectedGeneration:0,reason:'Synthetic instructor correction under classroom load'};
    if(args['--security-probes']) {
      const foreignClass=(await api(owner,'POST',`/api/v1/courses/${course}/classrooms`,{name:'Separate authorization boundary'})).id;
      const foreignSession=(await api(owner,'POST',`/api/v1/classrooms/${foreignClass}/sessions`,{scenarioVersionId:scenario,seed:12})).id;
      current.foreignSessionId=foreignSession;
      current.foreignClassroomId=foreignClass;
      await http(first,'GET',`/api/v1/classrooms/${foreignClass}/sessions`,undefined,undefined,'expected.crossClassroom',[404],false);
      await http(first,'GET',`/api/v1/economics/competitive-market/sessions/${foreignSession}/workspace`,undefined,undefined,'expected.actualForeignSession',[404],false);
      await deniedHub(first.session,'JoinSession',foreignSession,'session.not_found');
      const other=await account('other-instructor');
      sql(`INSERT INTO identity.user_roles ("UserId","RoleId") SELECT '${other.id}',"Id" FROM identity.roles WHERE "Name"='Instructor' ON CONFLICT DO NOTHING`);
      await login(other);
      await http(other,'POST',market+'/quotation-slots/reopen',correction,current.run+'-wrong-owner','expected.correctionOwnership',[404],false);
    }
    await http(first,'POST',market+'/quotation-slots/reopen',correction,current.run+'-student-correct','expected.instructorOnly',[403],false);
    const audit=await api(owner,'POST',market+'/quotation-slots/reopen',correction,current.run+'-correct','correction');
    const after=await api(first,'GET',market+'/workspace',undefined,undefined,'workspace');
    assert(after.decisionSlots[0].generation===1 && after.decisionSlots[0].correctionPending && after.decisionSlots[0].corrections[0].voidedSubmissionId===original,'Correction preserves original evidence');
    const stale=await http(first,'POST',root+'/actions',first.body,first.key,'expected.staleRetry',[409],false);assert(stale.value.title==='decision.confirmation_superseded','Superseded retry fenced');
    await http(owner,'POST',root+'/commands/advance-phase',{targetPhase:'Locked'},undefined,'expected.unresolved',[422],false);
    await api(first,'POST',root+'/actions',body(first,90,1),current.run+'-reconfirm','confirm');fixtures[0]=90;
    const last=students[n-1]; last.body=body(last,fixtures[n-1]);last.key=current.run+'-last';last.receipt=await api(last,'POST',root+'/actions',last.body,last.key,'confirm');
    await mapLimit(students,Math.min(readinessConcurrency,n),a=>api(a,'PUT',root+'/rounds/current/readiness',{ready:true},undefined,'roundReady'));
    await phase('Locked');
    const readiness=await api(owner,'GET',market+'/decision-readiness',undefined,undefined,'instructorReadiness');assert(readiness.teams.every(t=>t.canExecute),'All teams ready');
    for(let i=0;i<teams.length;i++) {
      await api(owner,'POST',root+'/rounds/current/execute',{teamId:teams[i],executionId:crypto.randomUUID()},undefined,'execute');
      if(args['--security-probes'] && i===0 && teams.length>1) await http(owner,'POST',root+'/rounds/current/execute',{teamId:teams[i],executionId:crypto.randomUUID()},undefined,'expected.duplicateExecution',[409],false);
      if(i===0 && teams.length>1){const pending=await api(first,'GET',market+'/workspace',undefined,undefined,'workspace');assert(pending.releasedResult===null,'Unreleased result protected');}
    }
    const outcomes=await Promise.all(students.map(a=>api(a,'GET',market+'/workspace',undefined,undefined,'result')));
    assert(outcomes.every((w,i)=>{
      const bid=fixtures[Math.floor(i/2)*2],ask=fixtures[Math.floor(i/2)*2+1],r=w.releasedResult;
      return r?.period===1 && r.quantityExchanged===(bid>=ask?1:0) && (bid>=ask?Number(r.price)===(bid+ask)/2:r.price===null);
    }),'All pair results match independently calculated midpoint/no-trade');
    assert(outcomes.every(w=>w.buyerInformation===null && !JSON.stringify(w.releasedResult).match(/wealth|consumerSurplus|producerSurplus|welfare|inventory/i)),'Privacy toggle and unsupported indicators excluded');
    await moves; current.movementDurationMs=performance.now()-moveStart;
    current.exploration={accepted:current.movesAccepted,attempts:current.moveAttempts,deliveries:current.movedDeliveries,
      rejections:{...current.moveRejections},maxTheoreticalUpdatesPerSecond:n*10};
    poll=false;await refresh;
    // Abrupt world-only transport interruption; session hub and economic HTTP remain independent.
    const epochBefore=first.snapshot.epoch;
    for(const socket of [...worldSockets])socket.terminate();
    await pause(400);
    const afterLoss=await api(last,'POST',root+'/actions',last.body,last.key,'receiptAfterWorldLoss');
    assert(afterLoss.id===last.receipt.id,'Economic receipt survives world transport interruption');
    const outageAt=performance.now();
    await Promise.all(students.map(async a=>{await a.world.stop();await a.world.start();a.snapshot=await invoke(a.world,'EnterWorld',session);}));
    const fresh=await invoke(first.world,'RecoverWorld',{protocolVersion:1,sessionId:session});
    assert(fresh.players.length===n && fresh.epoch!==epochBefore,'Classroom reconnect recovers new epoch without ghosts');
    current.classroomReconnectMs=performance.now()-outageAt;
    if(args['--restart-spec']) {
      const beforeRestart=first.snapshot.epoch,restartAt=performance.now();
      execFileSync('pwsh',['-NoProfile','-File',path.resolve('scripts/restart-classroom-api.ps1'),'-Spec',path.resolve(args['--restart-spec'])],{timeout:30000,stdio:'ignore'});
      let receipt;
      for(let attempt=0;attempt<3;attempt++){
        try{receipt=await api(last,'POST',root+'/actions',last.body,last.key,'receiptAfterApiRestart');break;}
        catch(error){if(!String(error.message).includes('fetch failed')||attempt===2)throw error;current.httpRecoveryRetries=(current.httpRecoveryRetries||0)+1;await pause(250);}
      }
      assert(receipt.id===last.receipt.id,'Durable confirmation survives API restart');
      await Promise.all(students.map(async a=>{
        await a.session.stop();await a.world.stop();await a.session.start();await invoke(a.session,'JoinSession',session);
        await a.world.start();a.snapshot=await invoke(a.world,'EnterWorld',session);
      }));
      const restartRoster=await invoke(first.world,'RecoverWorld',{protocolVersion:1,sessionId:session});
      assert(restartRoster.players.length===n && restartRoster.epoch!==beforeRestart,'API restart has new epoch and complete roster');
      const persistedResult=await api(first,'GET',market+'/workspace');
      assert(persistedResult.releasedResult.period===1 && Number(persistedResult.releasedResult.price)===55,'Authoritative result survives API restart');
      current.apiRestartRecoveryMs=performance.now()-restartAt;
    }
    // Recovery on the same authorized participant, without changing decisions.
    const recoverAt=performance.now();await first.world.stop();await first.world.start();first.snapshot=await invoke(first.world,'EnterWorld',session);
    const recovered=await invoke(first.world,'RecoverWorld',{protocolVersion:1,sessionId:session});
    assert(recovered.players.length===n,'Reconnect has no ghost actor');current.reconnectMs=performance.now()-recoverAt;
    const tab=hub(first,'world');await tab.start();const takeover=await invoke(tab,'EnterWorld',session);
    assert(takeover.playerId===first.snapshot.playerId,'Multiple tabs share actor identity');
    first.position=recovered.players.find(p=>p.playerId===recovered.playerId);
    await pause(150);await deniedHub(first.world,'MoveWorld',movement(first,1),'world.lease_invalid');
    await invoke(tab,'LeaveWorld',session);await tab.stop(); first.snapshot=await invoke(first.world,'EnterWorld',session);first.sequence=0;
    await pause(150);first.position=await invoke(first.world,'MoveWorld',movement(first,1));
    await pause(150);await deniedHub(first.world,'MoveWorld',movement(first,1),'world.sequence_invalid');
    await api(owner,'POST',root+'/commands/pause');await pause(150);await deniedHub(first.world,'MoveWorld',movement(first,2),'world.paused');await api(owner,'POST',root+'/commands/resume');
    if(args['--security-probes']) {
      const participants=await api(owner,'GET',root+'/participants');
      const target=participants.find(p=>p.userId===last.id);
      const frozen=await http(owner,'POST',root+`/participants/${target.participantId}/remove`,{reason:'Running-session immutability probe'},undefined,'expected.runningRemoval',[409],false);
      assert(frozen.value.title==='session.participation_change_not_allowed','Running participant removal remains prohibited');
      const foreignRoot=`/api/v1/sessions/${current.foreignSessionId}`;
      const joinCode=(await api(owner,'POST',`/api/v1/classrooms/${current.foreignClassroomId}/join-code/rotate`)).joinCode;
      const join=await api(last,'POST','/api/v1/classroom-join-requests',{code:joinCode});
      await api(owner,'POST',`/api/v1/classrooms/${current.foreignClassroomId}/join-requests/${join.requestId}/approve`);
      await api(owner,'POST',foreignRoot+'/teams',{name:'Revocation probe'});await api(owner,'POST',foreignRoot+'/open');
      await api(last,'POST',foreignRoot+'/join');await invoke(last.session,'JoinSession',current.foreignSessionId);
      const foreignTarget=(await api(owner,'GET',foreignRoot+'/participants')).find(p=>p.userId===last.id);
      await api(owner,'POST',foreignRoot+`/participants/${foreignTarget.participantId}/remove`,{reason:'Draft participant revocation probe'});
      await http(last,'GET',`/api/v1/economics/competitive-market/sessions/${current.foreignSessionId}/workspace`,undefined,undefined,'expected.removedWorkspace',[404],false);
      await deniedHub(last.session,'JoinSession',current.foreignSessionId,'session.not_found');
      const denied=hub(last,'world');await denied.start();await deniedHub(denied,'EnterWorld',current.foreignSessionId,'session.not_found');await denied.stop();
      assert(true,'Removed Draft participant cannot reconnect to authorized session/world access');
    }
    await phase('Reflection'); await phase('Completed');
    const final=await api(first,'GET',market+'/workspace');assert(final.releasedResult.period===1 && Number(final.releasedResult.price)===55,'Reflection/Completion retains corrected source period');
    await deniedHub(first.world,'RecoverWorld',{protocolVersion:1,sessionId:session},'world.session_inactive');
    await Promise.allSettled(students.map(async a=>{await invoke(a.world,'LeaveWorld',session);await invoke(a.session,'LeaveSession',session);await a.world.stop();await a.session.stop();}));
    const persisted=JSON.parse(sql(`SELECT json_build_object('slots',(SELECT count(*) FROM runtime.decision_slots WHERE "SessionId"='${session}'),'confirmed',(SELECT count(*) FROM runtime.decision_slots WHERE "SessionId"='${session}' AND "ConfirmationId" IS NOT NULL),'corrections',(SELECT count(*) FROM runtime.decision_slot_corrections WHERE "SessionId"='${session}'),'executions',(SELECT count(*) FROM runtime.executions WHERE "SessionId"='${session}' AND "Status"='Completed'))::text`));
    assert(persisted.slots===n && persisted.confirmed===n && persisted.corrections===1 && persisted.executions===n/2,'Persistent slot/correction/execution counts',persisted);
    current.dbAfter=stats(); current.elapsedMs=performance.now()-start;
    current.status='PASS';
  } catch(error) {current.status='FAIL';current.blocker=String(error.message).replace(/Bearer\s+\S+/g,'Bearer [redacted]');}
  finally {
    poll=false;clearTimeout(deadline);clearInterval(clientSample);await Promise.allSettled(allHubs.map(h=>h.stop()));
    current.clientCpuMicroseconds=process.cpuUsage(cpuStart);current.clientPeakRss=clientPeakRss;
    current.latencyMs=Object.fromEntries(Object.entries(current.metrics).map(([name,xs])=>[name,summarize(xs)]));delete current.metrics;
    current.finishedUtc=new Date().toISOString();fs.mkdirSync(path.dirname(output),{recursive:true});fs.writeFileSync(output,JSON.stringify(result,null,2)+'\n');
  }
  console.log(JSON.stringify({students:n,status:current.status,blocker:current.blocker,moves:current.movesAccepted,retries:current.retries}));
  if(current.status!=='PASS')throw Error('Stopped after failed classroom size');
}
(async()=>{try{for(const n of sizes)await executeSize(n);}catch{process.exitCode=1;}finally{
  result.finishedUtc=new Date().toISOString();fs.writeFileSync(output,JSON.stringify(result,null,2)+'\n');
  // All hubs are explicitly stopped; terminate any library/HTTP idle handles after results flush.
  process.exit(process.exitCode||0);
}})();
