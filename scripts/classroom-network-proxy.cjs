// Bounded local TCP delay/jitter emulator. It is NOT a packet-loss or Wi-Fi model.
const net=require('node:net');
const delay=Number(process.argv[2]||100), duration=Number(process.argv[3]||240);
if(delay<0||delay>500||duration<10||duration>600)throw Error('Bounded delay/duration required');
const sockets=new Set();
const server=net.createServer(client=>{
  const upstream=net.connect({host:'localhost',port:5072});
  for(const socket of [client,upstream]){sockets.add(socket);socket.on('error',()=>{client.destroy();upstream.destroy();});socket.on('close',()=>sockets.delete(socket));socket.setNoDelay(true);}
  const relay=(source,target)=>source.on('data',chunk=>{
    source.pause();
    setTimeout(()=>{if(target.destroyed)return source.destroy();if(target.write(chunk))source.resume();else target.once('drain',()=>source.resume());},delay+Math.random()*25);
  });
  relay(client,upstream);relay(upstream,client);
  client.on('end',()=>upstream.end());upstream.on('end',()=>client.end());
});
function stop(){server.close();for(const socket of sockets)socket.destroy();}
server.listen(5073,'localhost',()=>console.log('Local TCP delay proxy ready on 5073'));
const timer=setTimeout(stop,duration*1000);
process.on('SIGINT',()=>{clearTimeout(timer);stop();});
process.on('SIGTERM',()=>{clearTimeout(timer);stop();});
