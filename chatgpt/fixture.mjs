// Per-card authorization survives disconnection. The only live source is ordered by the desktop.
import {createReading,validRegion} from './reading.mjs';
import {createServer} from 'node:http';
import {randomInt, randomUUID, createHash} from 'node:crypto';
import {mkdirSync,readFileSync,writeFileSync,renameSync,existsSync} from 'node:fs';
import {join} from 'node:path';
const port=37650, boot=randomUUID();
const scope=process.env.FOCUS_PROFILE;
const dir=process.env.LOCALAPPDATA&&/^[a-f0-9]{64}$/.test(scope||'')?
  join(process.env.LOCALAPPDATA,'LabMem','SharedFocus055',scope):null;
const file=dir&&join(dir,'cards-v3.json');
const localKey=process.env.FOCUS_LOCAL;
delete process.env.FOCUS_LOCAL;
if(!/^[a-f0-9]{64}$/.test(localKey||''))throw Error('Missing local authentication');
let lastOrder=0,foreground=null,notice='',noticeAt=0;
const digest=x=>createHash('sha256').update(x).digest('hex');
const proof=x=>typeof x==='string'&&/^[a-f0-9]{64}$/.test(x);
const fresh=()=>String(randomInt(10000000,100000000));
let pin=fresh(),blocked=0,failures=0,next=1;
const cards=[],revoked=new Set();
const MAX_CARDS=80, MAX_REVOKED=200;
function trimCards(){
  while(cards.length>=MAX_CARDS){
    let idx=cards.findIndex(c=>!c.ready());
    if(idx<0)break;
    const dropped=cards.splice(idx,1)[0];
    dropped.remove();
  }
  while(revoked.size>MAX_REVOKED){
    const oldest=revoked.values().next().value;
    revoked.delete(oldest);
  }
}
function save(){
  if(!file)return false;
  try{
    trimCards();
    const entries=cards.filter(c=>c.remember).map(c=>({id:c.id,slot:c.slot,device:c.device}));
    mkdirSync(dir,{recursive:true});
    writeFileSync(file+'.tmp',JSON.stringify({next,entries,revoked:[...revoked]}),{mode:0o600});
    renameSync(file+'.tmp',file);
    cards.forEach(c=>{if(c.remember)c.persist()});
    return true;
  }catch{return false}
}
function restore(){
  if(!file)return;
  const source=existsSync(file)?file:join(dir,'cards-v2.json');
  if(!existsSync(source)){
    const old=join(dir,'binding.sha256');
    if(existsSync(old)){
      const id=readFileSync(old,'utf8');
      if(proof(id)){cards.push(createCard(id,next++,null,true,true));save()}
    }
    return;
  }
  const state=JSON.parse(readFileSync(source,'utf8'));
  next=state.next;
  if(!Number.isSafeInteger(next)||next<1)throw Error('Invalid binding index');
  for(const id of state.revoked)if(proof(id))revoked.add(id);
  for(const c of state.entries){
    if(!proof(c.id)||!Number.isSafeInteger(c.slot)||c.slot<1||c.slot>=next||c.device&&!proof(c.device))throw Error('Invalid binding');
    if(cards.some(old=>old.id===c.id||old.slot===c.slot)||revoked.has(c.id))throw Error('Conflicting binding');
    cards.push(createCard(c.id,c.slot,c.device,true,true));
  }
  if(source!==file)save();
}
function reject(reason='invalid'){
  if(['wrong','cooldown','revoked','pair'].includes(reason)){notice=reason;noticeAt=Date.now()}
  return {denied:true,reason,canPair:true,retry:Math.max(0,blocked-Date.now())};
}
export async function pull({session,pair,seen,receipt}){
  if(typeof session!=='string'||session.length>129)return reject();
  const [token,deviceToken]=session.split('.');
  if(session.split('.').length>2||!proof(token)||deviceToken!==undefined&&!proof(deviceToken))return reject();
  const id=digest(token),device=deviceToken?digest(deviceToken):null;
  const existing=cards.find(c=>c.id===id);
  if(existing&&existing.device&&existing.device!==device)return reject('device');
  if(existing)return existing.read(seen,receipt);
  // A remembered browser may register an empty slot. Only the desktop can assign a window.
  const recognized=device&&!revoked.has(id)&&cards.some(c=>c.device===device);
  if(!recognized){
    if(Date.now()<blocked)return reject('cooldown');
    if(!pair)return reject(revoked.has(id)?'revoked':'pair');
    if(pair!==pin){
      if(++failures>=5){blocked=Date.now()+15000;pin=fresh();failures=0}
      return reject(Date.now()<blocked?'cooldown':'wrong');
    }
    failures=blocked=0;pin=fresh();revoked.delete(id);
  }
  notice='';
  const remember=receipt!=='temporary';
  trimCards();
  const c=createCard(id,next++,remember?device:null,remember,false);
  cards.push(c);if(remember)save();
  return c.read(seen,receipt);
}
function createCard(id,slot,device,remember,persistent){
  let lastPull=0,leaseAt=0,removed=false;
  const channel=randomUUID(),identity=digest("local-slot/"+id);
  let seq=0,ack=-1,err=false,changeAt=0,leaseTimer,dirtyAt=0,wakeTimer;
  const waiters=new Set();
  const ready=()=>!removed&&lastPull>0&&Date.now()>=lastPull&&Date.now()-lastPull<45000;
  function wake(){
    clearTimeout(wakeTimer);dirtyAt=0;
    for(const fn of waiters)fn();
  }
  function bump(){
    if(ack===seq||!changeAt)changeAt=Date.now();
    seq++;err=false;
    // One timer per outstanding idle request. Never spin while a card is idle.
    if(!reading.active()||!waiters.size){wake();return}
    if(!dirtyAt)dirtyAt=Date.now();
    clearTimeout(wakeTimer);
    wakeTimer=setTimeout(wake,Math.max(0,Math.min(330,dirtyAt+1200-Date.now())));
  }
  const reading=createReading(bump);
  function clear(){
    clearTimeout(leaseTimer);leaseAt=0;
    if(foreground===channel)foreground=null;
    reading.clear();
  }
  function expire(){
    if(reading.active()&&(Date.now()-leaseAt>=60000||Date.now()<leaseAt||!ready()))clear();
  }
  function sample(v){
    if(!v)return clear();
    expire();
    leaseAt=Date.now();foreground=channel;
    clearTimeout(leaseTimer);leaseTimer=setTimeout(clear,60000).unref();
    reading.sample(v);
  }
  async function read(seen,receipt){
    expire();lastPull=Date.now();
    const token=boot+':';
    const known=receipt===token+'ok'||receipt===token+'error';
    if(!known){seen=-1;ack=-1;if(!changeAt)changeAt=Date.now()}
    if(seen===seq){
      err=receipt===token+'error';
      if(!err){ack=seq;changeAt=0}
    }
    if(known&&seen===seq&&!err&&!removed){
      await new Promise(resolve=>{
        const finish=()=>{clearTimeout(idle);waiters.delete(finish);resolve()};
        const idle=setTimeout(finish,8000);
        waiters.add(finish);
      });
    }
    if(removed)return reject('revoked');
    expire();lastPull=Date.now();
    const data={seq,boot,active:reading.active(),persistent,slot};
    if(seen!==seq||err||!known)data.current=reading.view();
    return data;
  }
  function report(){
    expire();
    const pending=ack!==seq,slow=pending&&!!changeAt&&Date.now()-changeAt>20000;
    const active=reading.active();
    const stage=!ready()?'等待卡片':err?'提交失败':slow?'回执延迟':
      pending?(active?'等待回执':'等待清除'):(active?'已确认':'已就绪');
    return {slot,channel,identity,ready:ready(),stage,persistent,active,
      pending,problem:ready()&&(err||slow),confirmed:ready()&&!pending&&!err};
  }
  return {id,slot,device,channel,remember,report,sample,clear,ready,read,
    persist(){persistent=true},remove(){removed=true;clear();wake()}};
}
if(process.env.FOCUS_CHECK!=='1')restore();
function valid(v){
  if(v===null)return true;
  if(!v||typeof v!=='object'||!Number.isFinite(v.length)||v.length<=0||v.length>=100||
    !Number.isFinite(v.position)||v.position<0||v.position>100)return false;
  const keys=Object.keys(v).sort().join();
  return keys==='length,position'||(keys==='height,length,position,width'&&validRegion(v.width,v.height));
}
const server=createServer(async(req,res)=>{
  res.setHeader('Cache-Control','no-store');
  const finish=n=>{res.writeHead(n);res.end()};
  if(req.headers['x-focus-key']!==localKey||req.headers.host!=='127.0.0.1:'+port||req.headers.origin||req.headers['sec-fetch-site']||req.headers['x-local']!=='1')return finish(403);
  if(req.url==='/status'&&req.method==='GET'){
    res.setHeader('Content-Type','application/json; charset=utf-8');
    return res.end(JSON.stringify({pin,blocked:Date.now()<blocked,lastOrder,notice:Date.now()-noticeAt<30000?notice:'',cards:cards.map(c=>c.report())}));
  }
  const card=cards.find(c=>c.channel===req.headers['x-session']);
  if(!card||req.method!=='POST')return finish(403);
  const order=Number(req.headers['x-order']);
  if(!Number.isSafeInteger(order)||order<=lastOrder)return finish(409);
  if(req.url==='/unbind'){
    lastOrder=order;
    const i=cards.indexOf(card),persistent=card.report().persistent;
    cards.splice(i,1);
    if(card.device)revoked.add(card.id);
    if(persistent&&!save()){
      cards.splice(i,0,card);revoked.delete(card.id);return finish(500);
    }
    card.remove();pin=fresh();return finish(204);
  }
  if(req.url!=='/geometry'||req.headers['content-type']!=='application/json')return finish(400);

  try{
    let raw='';
    for await(const part of req){raw+=part;if(raw.length>192)return finish(413)}
    const v=JSON.parse(raw);
    if(!valid(v))return finish(400);
    if(order<=lastOrder)return finish(409);
    if(!cards.includes(card)||(!card.ready()&&v!==null))return finish(409);
    lastOrder=order;
    if(v&&foreground&&foreground!==card.channel)cards.find(other=>other.channel===foreground)?.clear();
    card.sample(v);finish(204);
  }catch{finish(400)}
});
if(process.env.FOCUS_CHECK!=='1')server.listen(port,'127.0.0.1').unref();
