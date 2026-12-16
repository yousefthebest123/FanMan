'use strict';
const $ = id => document.getElementById(id);
const all = q => [...document.querySelectorAll(q)];
const presets = {Balanced:[40,45,55,68,82,100], Quiet:[35,35,45,60,80,100], Performance:[50,60,70,82,94,100]};
const temps = [30,40,50,60,70,80];
const colors = ['#ffad71','#59e6be','#9fb6ff','#f4a2de','#f3e878'];
const key = location.hash.slice(1) || sessionStorage.keyFan;
if (key) sessionStorage.keyFan = key;
history.replaceState(null,'','/');
let state, draft, count, dragging, closed=false, busy=false, fault=false;
const message = text => { $('error').textContent=text; $('error').hidden=!text; };
async function api(path, body={}) {
  const response=await fetch('/'+path,{method:'POST',headers:{'X-FanMan':key},body:JSON.stringify(body),signal:AbortSignal.timeout(5000)});
  if (response.status===403) throw Error('Open the private link in the FanMan console.');
  if (path==='csv' && response.ok) return response.blob();
  const data=await response.json();
  if (!response.ok) throw Error(data.error);
  return data;
}
async function action(path, body) {
  if (closed || (busy && path==='state')) return;
  if (path!=='state') busy=true;
  try {
    const result=await api(path,body);
    if (path==='state' && (busy || closed)) return;
    if (path==='quit' && !result.pending) {
      closed=true; document.querySelector('main').textContent='Session ended. You can close this window.';
      $('status').textContent='Offline'; $('quit').disabled=true; return;
    }
    if (path!=='state' || $('status').textContent==='Disconnected') message('');
    state=result;
    if (path==='fault') fault=!fault;
    render();
    if(path==='apply') tab('overview');
  } catch(e) {
    if(path==='state'){
      $('status').textContent='Disconnected'; $('status').className='';
      $('apply').disabled=true;
    }
    message(e.message+' '+(path==='state'?'Readings are stale. Check the console and driver policy.':''));
  } finally { if(path!=='state') busy=false; }
}
function tab(id){
  all('section').forEach(s=>s.hidden=s.id!==id);
  all('nav button').forEach(b=>{
    b.classList.toggle('active',b.dataset.tab===id);
    if(b.dataset.tab===id) $('title').textContent=b.textContent;
  });
  draw();
}
all('nav button').forEach(b=>b.onclick=()=>tab(b.dataset.tab));
$('edit').onclick=()=>tab('studio');
for(const name of ['auto','quit','fault']) $(name).onclick=()=>action(name);
$('metric').onchange=$('range').onchange=()=>{if(state)render();};
window.onresize=()=>draw();
function download(blob,name){
  const a=document.createElement('a');
  a.href=URL.createObjectURL(blob); a.download=name; a.click();
  setTimeout(()=>URL.revokeObjectURL(a.href),1000);
}
all('.download').forEach(b=>b.onclick=async()=>{
  try{download(await api('csv'),state.demo?'fanman-demo.csv':'fanman.csv');}catch(e){message(e.message);}
});
function init(n){
  count=n;
  draft=state.profile || {curve:[...presets.Balanced],delay:4,offsets:Array(n).fill(0)};
  $('cards').innerHTML=['GPU temperature','Board power',...draft.offsets.map((_,i)=>'GPU fan '+(i+1))].map((label,i)=>
    '<article class="card"><small>'+label.toUpperCase()+'</small><b></b><div></div>'+
    (i<2?'<canvas></canvas>':'<svg viewBox="0 0 100 100"><use href="#rotor"/></svg>')+'</article>').join('');
  $('points').innerHTML=temps.map((t,i)=>'<label>'+t+'°C<input type="number" min="35" max="100" '+(i===5?'disabled':'')+' aria-label="Speed percent at '+t+' degrees"></label>').join('');
  $('settings').innerHTML=['Cooldown (s)',...draft.offsets.map((_,i)=>'Fan '+(i+1)+' boost (%)')].map((label,i)=>
    '<label>'+label+'<input type="number" min="0" max="'+(i?20:30)+'"></label>').join('');
  all('#points input').forEach((input,i)=>input.onchange=()=>point(i,Number(input.value)));
  all('#settings input').forEach((input,i)=>input.onchange=()=>{
    const value=Math.min(i?20:30,Math.max(0,Math.round(+input.value)));
    if(i) draft.offsets[i-1]=value; else draft.delay=value;
    sync();
  });
  sync();
}
function sync(){
  $('preset').value=Object.keys(presets).find(k=>String(presets[k])===String(draft.curve))||'Custom';
  all('#points input').forEach((input,i)=>input.value=draft.curve[i]);
  all('#settings input').forEach((input,i)=>input.value=i?draft.offsets[i-1]:draft.delay);
  draw();
}
function point(i,v){
  if(i>=5)return;
  draft.curve[i]=Math.max(draft.curve[i-1]||35,Math.min(draft.curve[i+1],Math.round(v)));
  sync();
}
$('preset').onchange=e=>{if(presets[e.target.value]) draft.curve=[...presets[e.target.value]];sync();};
$('save').onclick=()=>download(new Blob([JSON.stringify(draft,null,2)],{type:'application/json'}),'fanman-profile.json');
$('load').onclick=()=>$('file').click();
$('file').onchange=async e=>{
  try{
    const file=e.target.files[0];
    if(file.size>8192) throw Error();
    const p=JSON.parse(await file.text());
    const valid=(a,n,min,max)=>Array.isArray(a)&&a.length===n&&a.every(v=>Number.isInteger(v)&&v>=min&&v<=max);
    if(!valid(p.curve,6,35,100)||p.curve[5]!==100||p.curve.some((v,i)=>v<p.curve[i-1])||
      !valid(p.offsets,count,0,20)||!valid([p.delay],1,0,30)) throw Error();
    draft={curve:p.curve,offsets:p.offsets,delay:p.delay};sync();message('');
  }catch{message('Invalid profile. Check the curve, cooldown and fan count.');}
  e.target.value='';
};
const modal=document.querySelector('dialog');
$('apply').onclick=()=>{
  if(state.demo)return action('apply',draft);
  $('summary').textContent=state.name+' • '+draft.curve.join(' / ')+'% • Boosts '+draft.offsets.join(' / ')+'%';
  modal.returnValue=''; modal.showModal();
};
modal.onclose=()=>{if(modal.returnValue==='yes') action('apply',draft);};
function render(){
  const s=state, c=s.current;
  $('status').textContent=s.demo?'● Simulation':'● Live GPU';
  $('status').className=s.demo?'':'live';
  $('device').textContent=s.name.toUpperCase()+(s.demo?'   /   DEMO':'');
  $('note').textContent=s.demo?'Simulated readings • No hardware changes':'Driver-reported values • 1 s polling';
  $('fault').hidden=!s.demo;
  $('fault').textContent=fault?'Clear RPM gap':'Simulate RPM gap';
  $('warning').textContent=[s.problem,s.alert?s.alert+'. Check fan boosts and verify each fan visually.':'',!s.limits?'Monitoring only. Driver fan controls or speed limits unavailable.':''].filter(Boolean).join(' ');
  $('warning').hidden=!$('warning').textContent;
  if(!c)return;
  if(count!==c.fans.length)init(c.fans.length);
  const mode=s.pending?'Reset failed':s.profile?'Curve active':'Monitoring';
  all('.mode').forEach(x=>x.textContent=mode);
  $('policy').textContent=s.profile?'Active targets • '+s.outputs.join(' / ')+'%':s.pending?'Retrying automatic reset':'No curve applied';
  $('apply').disabled=!s.limits||s.pending;
  $('apply').textContent=s.demo?'Test curve':'Apply curve';
  $('auto').disabled=!s.profile&&!s.pending;
  $('constraints').textContent='Minimum '+(s.limits?.[0]||35)+'%. Speed rises immediately, reaches 100% at 80°C and returns to driver control at 85°C. Boost adds up to 20 points.';
  const rows=s.history.slice(-Number($('range').value));
  const values=rows.map(r=>r.temp).filter(v=>v!==null);
  const peak=values.length?Math.max(...values)+'°C':'N/A';
  const rpmMode=$('metric').value==='rpm';
  const legend=rpmMode?[]:['GPU °C'];
  c.fans.forEach((_,i)=>legend.push('Fan '+(i+1)+(rpmMode?' RPM':' %')));
  $('legend').innerHTML=legend.map((v,i)=>
    '<span><i style="background:'+colors[(i+Number(rpmMode))%colors.length]+'"></i>'+v+'</span>').join('');
  const rpms=rows.flatMap(r=>r.fans.map(f=>f[1])).filter(v=>v!=null);
  const high=rpmMode?(rpms.length?Math.max(...rpms)+' RPM':'N/A'):peak;
  $('peak').textContent='Peak '+high+'   ·   '+rows.length+' samples';
  const cards=[[c.temp,'°C','Peak '+peak],[c.power,'W','GPU power draw'],...c.fans.map(([duty,rpm],i)=>[rpm,'RPM',(duty==null?'N/A':duty+'%')+' reported'+(s.outputs.length?' · '+s.outputs[i]+'% target':'')])];
  all('.card').forEach((el,i)=>{
    const [v,unit,detail]=cards[i];
    el.querySelector('b').innerHTML=(v===null?'N/A':v.toLocaleString('en-US'))+' <span>'+unit+'</span>';
    el.querySelector('div').textContent=detail;
    if(i>1){
      const icon=el.querySelector('svg');
      icon.classList.toggle('spin',!!v);icon.style.animationDuration=(7000/(v||1))+'s';
    }
  });
  $('events').replaceChildren(...s.events.map(([at,text])=>{
    const row=document.createElement('div'),t=document.createElement('time');
    t.textContent=at;row.append(t,text);return row;
  }));
  draw();
}
function canvas(el){
  const w=el.clientWidth,h=el.clientHeight,ratio=devicePixelRatio;
  el.width=w*ratio;el.height=h*ratio;
  const ctx=el.getContext('2d');ctx.scale(ratio,ratio);ctx.lineJoin='round';ctx.font='12px Segoe UI, Arial';
  return {ctx,w,h};
}
function line(ctx,points,color,width=2){
  ctx.beginPath();let start=true;
  for(const [x,y] of points){
    if(y===null){start=true;continue;}
    if(start)ctx.moveTo(x,y);else ctx.lineTo(x,y);start=false;
  }
  ctx.strokeStyle=color;ctx.lineWidth=width;ctx.stroke();
}
function graph(id,curve){
  const {ctx,w,h}=canvas($(id)),dark=id==='history', edit=id==='curve';
  const rpmMode=dark&&$('metric').value==='rpm';
  const n=+$('range').value,rows=state.history.slice(-n);
  const max=rpmMode?Math.ceil(Math.max(1000,...rows.flatMap(r=>r.fans.map(f=>f[1]||0)))/500)*500:100;
  const x=v=>40+(w-62)*v,y=v=>h-28-(h-44)*v/max;
  ctx.fillStyle=dark?'#adbfbb':'#60736f';
  for(let v=0;v<=max;v+=max/5){
    ctx.fillText(v,6,y(v)+4);
    line(ctx,[[x(0),y(v)],[x(1),y(v)]],dark?'#324a47':'#e0e7e3',1);
  }
  ctx.textAlign='center';
  if(dark){

    for(let i=0;i<=4;i++)ctx.fillText(i===4?'Now':'−'+n*(4-i)/4+'s',x(i/4),h-4);
    for(let j=Number(rpmMode);j<=count;j++){
      line(ctx,rows.map((r,i)=>{
        const v=j?r.fans[j-1]?.[Number(rpmMode)]:r.temp;
        return [x((n-rows.length+i)/(n-1)),v==null?null:y(Math.min(v,max))];
      }),colors[j%colors.length],j?2:3);
    }
    return;
  }
  temps.forEach((t,i)=>ctx.fillText(t+'°',x(i/5),h-5));
  const floor=temps.map(t=>Math.max(state.limits?.[0]||35,t*2-60));
  const pts=a=>a.map((v,i)=>[x(i/5),y(v)]);
  if(edit){
    ctx.setLineDash([4,4]);line(ctx,pts(floor),'#b47735',1.5);ctx.setLineDash([]);
  }
  const path=pts(curve);
  line(ctx,path,'#00836b',3);
  ctx.lineTo(x(1),y(0));ctx.lineTo(x(0),y(0));ctx.fillStyle='#00947514';ctx.fill();
  for(const [a,b] of path){
    ctx.beginPath();ctx.arc(a,b,edit?7:4,0,Math.PI*2);
    ctx.fillStyle='white';ctx.fill();ctx.strokeStyle='#00836b';ctx.stroke();
  }
}
function draw(){
  if(!draft)return;
  if(!$('overview').hidden){
    graph('history');graph('preview',state.profile?.curve||draft.curve);
    all('.card canvas').forEach((el,i)=>{
      const {ctx,w,h}=canvas(el);
      const a=state.history.slice(-55).map(r=>i?r.power:r.temp).filter(v=>v!=null);
      if(!a.length)return;
      const min=Math.min(...a),span=Math.max(1,Math.max(...a)-min);
      line(ctx,a.map((v,k)=>[k*w/Math.max(1,a.length-1),h-6-(v-min)*(h-12)/span]),i?'#00836b':'#e77a37');
    });
  }
  if(!$('studio').hidden)graph('curve',draft.curve);
}
const editor=$('curve');
editor.onpointerdown=e=>{
  const rect=editor.getBoundingClientRect();
  dragging=Math.max(0,Math.min(5,Math.round((e.clientX-rect.left-40)*5/(rect.width-62))));
  editor.setPointerCapture(e.pointerId); editor.onpointermove(e);
};
editor.onpointermove=e=>{
  if(dragging==null)return;
  const r=editor.getBoundingClientRect();
  point(dragging,100*(r.bottom-28-e.clientY)/(r.height-44));
};
editor.onlostpointercapture=()=>dragging=null;
async function poll(){await action('state');if(!closed)setTimeout(poll,1000);}
poll();
