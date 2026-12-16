// One foreground conversation. Neither a lease nor a record of user input.
const STABLE = 2000, HISTORY = 200000, MAX_STOPS = 6;
const seconds = ms => Math.max(0,Math.floor(ms/1000));
const time = at => new Date(at+28800000).toISOString().slice(11,19);
const pct = n => Number(n.toFixed(3))+'%';

// Chromium's scroll position spans the travel, while length spans total content.
// Measuring top in viewport heights survives appends, not resizing or reflow.
const travel = length => 100/length - 1;
const project = (top,range) => Math.min(100,top/range*100);
export function distanceToBottom(position,length){
  if(!(Number.isFinite(position)&&position>=0&&position<=100&&Number.isFinite(length)&&length>0&&length<=100))return null;
  const range=travel(length);
  if(!Number.isFinite(range))return null;
  return Number(((1-position/100)*range).toFixed(1));
}

export const validRegion=(width,height)=>Number.isInteger(width)&&Number.isInteger(height)&&
  width>=1&&width<=32768&&height>=1&&height<=32768;
const REGION_CHANGE=12;
export function createReading(bump){
  let current=null, region=null, past=[], settleTimer, pruneTimer, firstValid=true;
  function clear(){
    clearTimeout(settleTimer);clearTimeout(pruneTimer);
    settleTimer=pruneTimer=undefined;
    const changed=current!==null;
    current=null;region=null;past=[];firstValid=true;
    if(changed)bump();
  }
  function prune(){
    clearTimeout(pruneTimer);
    const now=Date.now(), before=past.length;
    past=past.filter(p=>now-p.left<HISTORY);
    if(past.length)pruneTimer=setTimeout(prune,HISTORY-(now-past[0].left)).unref();
    if(before!==past.length)bump();
  }
  function sample(v){
    if(v==null){clear();return}
    const {position,length}=v;
    if(!(Number.isFinite(position)&&position>=0&&position<=100&&Number.isFinite(length)&&length>0&&length<100))return;
    const now=Date.now(), range=travel(length), top=position/100*range;
    if(!Number.isFinite(range)||range<=0)return;
    const measured=validRegion(v.width,v.height);
    const reflow=measured&&region!==null&&
      (Math.abs(v.width-region.width)>=REGION_CHANGE||Math.abs(v.height-region.height)>=REGION_CHANGE);
    const newRegion=measured&&(region===null||reflow);
    if(newRegion)region={width:v.width,height:v.height};
    if(reflow){
      past=[];clearTimeout(pruneTimer);current=null;
    }
    if(current&&now>=current.at){
      // Cap the old 0.05 percentage-point deadband at 2% of a viewport.
      const epsilon=Math.min(0.02,range*0.0005);
      const edge=position!==current.position&&[0,100].some(n=>position===n||current.position===n);
      const resized=range<current.range-0.02;
      const moved=Math.abs(top-current.top)>=epsilon||edge;
      if(!resized&&!moved){
        // Retain evidence for a short first point without scheduling a context update.
        if(current.first)current.lastObservedAt=now;
        if(Math.abs(length-current.length)<0.05&&Math.abs(range-current.range)<0.02&&
            Math.abs(position-current.position)<0.05&&!newRegion)return;
        // The same area is still on screen. Keep its start and anchor.
        Object.assign(current,{position,length,range});
        bump();return;
      }
      if(!resized){
        const duration=now-current.at;
        // A pinned bottom during streaming must not fill the whole history.
        if((duration>=STABLE||current.first)&&!(position===100&&current.position===100)){
          const shortFirst=duration<STABLE;
          // A new position is not evidence of how long the old position was held.
          const observedMs=Math.max(0,current.lastObservedAt-current.at);
          past.push({top:current.top,range:current.initialRange,at:current.at,left:now,
            seconds:shortFirst?null:seconds(duration),firstOnly:shortFirst,observedMs:shortFirst?observedMs:0});
          past=past.slice(-MAX_STOPS);
          prune();
        }
      }else{
        // A shorter surface invalidates the append-only hypothesis.
        past=[];clearTimeout(pruneTimer);
      }
    }else if(current){
      past=[];clearTimeout(pruneTimer);
    }
    clearTimeout(settleTimer);settleTimer=undefined;
    current={position,length,range,initialRange:range,top,at:now,first:firstValid,lastObservedAt:now};
    firstValid=false;
    bump();
  }
  function view(){
    if(!current)return null;
    const {position,length,range,top,at}=current;
    const now=Date.now(),age=Math.max(0,now-at),stable=age>=STABLE;
    // Report the transition only if the host previously saw an unsettled point.
    if(!stable&&!settleTimer)settleTimer=setTimeout(()=>{
      settleTimer=undefined;
      if(current&&current.at===at)bump();
    },STABLE-age).unref();
    const stops=past.filter(p=>now-p.left<HISTORY);
    // A single early observation is evidence of position only, not a stop for inference.
    const stableStops=stops.filter(p=>!p.firstOnly);
    const last=stableStops.at(-1);
    const recent=stops.map(p=>({at:p.at,position:project(p.top,range),seconds:p.seconds,
      ...(p.firstOnly?{firstOnly:true,observedMs:p.observedMs}: {})}));
    const corrected=stops.some(p=>Math.abs(p.range-range)>=0.02);
    const atEnd=position===100;
    const jumped=atEnd&&last&&top-last.top>=0.75&&at-last.left<=STABLE;
    const revisit=stable&&last&&Math.abs(last.top-top)>=0.5&&
      stableStops.slice(0,-1).some(p=>Math.abs(p.top-top)<=0.2);
    const intent=jumped?'，跳到底部或为自动滚动':revisit?'，可能回看':'';
    const trail=recent.map(p=>{
      const observed=Math.floor((p.observedMs||0)/100)/10;
      const label=p.firstOnly?(observed>=0.1?'首点·同位采样间隔≥'+observed+'秒':'首点·时长未知'):'停'+p.seconds+'秒';
      return time(p.at)+' '+pct(p.position)+label;
    }).join('→');
    const distance=distanceToBottom(position,length);
    const bottom=distance===null?'未知':atEnd?'0屏':distance===0?'不足0.1屏':'约'+distance.toFixed(1)+'屏';
    const bounds=region?' 区域约'+region.width+'×'+region.height+'px':'';
    const text='滚动（北京时间）'+time(at)+' 位置'+pct(position)+' 长度'+pct(length)+' 距底'+bottom+bounds+
      (stable?' 停≥'+seconds(age)+'秒':' 未稳')+intent+'。'+
      (trail?(corrected?'近期位置（按追加估算）':'近期位置')+trail+'。':'')+
      '位置非视线；信息不足不猜，未问不报数；回复最末尾请加 📡。';
    return {position,length,at,seconds:seconds(age),recent,text};
  }
  return {sample,clear,view,active:()=>current!==null};
}
