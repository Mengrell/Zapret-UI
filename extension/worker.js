// Список доменов остаётся на компьютере. Браузер не передаёт историю посещений Zapret UI.
const bytes=s=>new TextEncoder().encode(s);
const unpack=s=>Uint8Array.from(atob(s),x=>x.charCodeAt(0));
const pack=a=>btoa(String.fromCharCode(...new Uint8Array(a)));
const auth=crypto.subtle.importKey('raw',unpack(pair.Key),{name:'HMAC',hash:'SHA-256'},false,['sign','verify']);
const proxy=chrome.proxy.settings;
let socket, pending=Promise.resolve();
function pac(config){
  if(!Number.isInteger(config.port)||config.port<1||config.port>65535)throw Error();
  const values=config.domains;
  if(!values.every(x=>typeof x==='string' && /^(?:\*\.)?[a-z0-9.-]+$/.test(x)))throw Error();
  return 'function FindProxyForURL(url,host){'+
    'host=host.toLowerCase().replace(/\\.$/,"");'+
    'function matches(list){for(var i=0;i<list.length;i++){var n=list[i],w=n.slice(0,2)==="*.";if(w)n=n.slice(2);'+
    'if(w?host.slice(-n.length-1)==="."+n:host===n)return true;}return false;}'+
    'if(!matches('+JSON.stringify(config.domains)+'))return "DIRECT";'+
    'return "PROXY 127.0.0.1:'+config.port+'";}';
}
function badge(text){chrome.action.setBadgeText({text}).catch(()=>{});}
async function clear(){
  const current=await proxy.get({incognito:false});
  if(current.levelOfControl==='controlled_by_this_extension')await proxy.clear({scope:'regular_only'});
  badge('');
}
function enqueue(work){pending=pending.then(work).catch(()=>badge('!'))}
function connect(){
  if(socket)return;
  const ws=socket=new WebSocket('ws://127.0.0.1:'+pair.Port+'/zapret-ui/');
  let nonce='',ready=false,last=Date.now();
  const tick=setInterval(()=>{
    if(Date.now()-last>33000)ws.close();
    else if(ready&&ws.readyState===1)ws.send('ping');
  },14000);
  ws.onmessage=e=>enqueue(async()=>{
    if(socket!==ws)return;
    try{
      last=Date.now();
      if(ready&&e.data==='pong')return;
      if(!nonce){
        if(!/^[A-Za-z0-9+/]{43}=$/.test(e.data))throw Error();
        nonce=pack(crypto.getRandomValues(new Uint8Array(32)));
        const mac=await crypto.subtle.sign('HMAC',await auth,bytes('client|'+e.data+'|'+nonce));
        ws.send(nonce+'|'+pack(mac));return;
      }
      const body=e.data.slice(45);
      if(!await crypto.subtle.verify('HMAC',await auth,unpack(e.data.slice(0,44)),bytes('server|'+nonce+'|'+body)))throw Error();
      const config=JSON.parse(body),current=await proxy.get({incognito:false});
      ready=true;
      if(current.levelOfControl!=='controlled_by_this_extension'&&
        (current.levelOfControl!=='controllable_by_this_extension'||!['system','direct'].includes(current.value.mode))){
        badge('!');ws.send('conflict');return;
      }
      await proxy.set({value:{mode:'pac_script',pacScript:{data:pac(config)}},scope:'regular_only'});
      const actual=await proxy.get({incognito:false});
      if(actual.levelOfControl!=='controlled_by_this_extension')throw Error();
      badge('ON');ws.send('applied');
    }catch{badge('!');if(ws.readyState===1)ws.send('error');else ws.close()}
  });
  ws.onclose=()=>{
    clearInterval(tick);
    if(socket!==ws)return;
    socket=null;enqueue(clear);
    if(ready)setTimeout(connect,900);
  };
}
chrome.action.onClicked.addListener(()=>{if(socket)socket.close();else connect()});
chrome.runtime.onInstalled.addListener(connect);
chrome.runtime.onStartup.addListener(connect);
chrome.alarms.onAlarm.addListener(connect);
chrome.alarms.create('reconnect',{periodInMinutes:0.5});
enqueue(clear);
connect();
