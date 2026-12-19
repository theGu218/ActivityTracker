"use strict";
const $ = id => document.getElementById(id);
const svgNS = "http://www.w3.org/2000/svg";
const palette = ["#5049d8","#138775","#df8a31","#4988cc","#cc648a","#8d68bd","#607181"];
const clock = d => d.toLocaleTimeString("zh-CN",{hour12:false});
const day = d => [d.getFullYear(),d.getMonth()+1,d.getDate()].map(n=>String(n).padStart(2,"0")).join("-");
const today = new Date();
$("start").value = $("end").value = day(today);
let tab="focus", period="today", desc=true, settings, apps=[], timer, toastTimer, seq=0, stopped=false;
if (location.hash) {
  sessionStorage.setItem("tracker",location.hash.slice(1));
  history.replaceState(null,"","/");
}
function el(tag,text,cls){
  const n=document.createElement(tag);
  if(text!==undefined)n.textContent=text;
  if(cls)n.className=cls;
  return n;
}
function svg(tag,attrs){
  const n=document.createElementNS(svgNS,tag);
  for(const [k,v] of Object.entries(attrs))n.setAttribute(k,v);
  return n;
}
function duration(ms){
  const s=Math.floor(ms/1000), m=Math.floor(s/60), h=Math.floor(m/60);
  return h ? h+"小时"+m%60+"分" : m ? m+"分"+s%60+"秒" : s+"秒";
}
function metric(label,value){
  const n=el("div",undefined,"metric"), big=el("strong");
  for(const part of String(value).split(/(小时|分|秒|次|%)/)){
    big.append(/^\d+$/.test(part)?part:el("em",part));
  }
  n.append(el("small",label),big);
  return n;
}
async function api(route,body,method="PATCH"){
  const options={headers:{"X-Tracker-Token":sessionStorage.getItem("tracker")||""}};
  if(body!==undefined){
    options.method=method;
    options.headers["Content-Type"]="application/json";
    options.body=JSON.stringify(body);
  }
  const res=await fetch("/api/v1/"+route,options);
  const data=await res.json();
  if(!res.ok)throw Error(data.error||"操作失败");
  return data;
}
function error(msg){
  $("error").hidden=!msg;
  $("error").textContent=msg;
}
function toast(msg){
  clearTimeout(toastTimer);
  $("toast").textContent=msg;
  $("toast").hidden=false;
  toastTimer=setTimeout(()=>$("toast").hidden=true,2200);
}
function guarded(fn){
  return async event=>{
    try{error("");await fn(event)}
    catch(e){error(e.message)}
  };
}
function renderChart(entries){
  const total=entries.reduce((n,[,v])=>n+v,0);
  const chart=$("chart");
  chart.replaceChildren();
  const ring=svg("svg",{viewBox:"0 0 180 180","aria-hidden":true});
  const arc={cx:90,cy:90,r:76,fill:"none","stroke-width":18,pathLength:100};
  ring.append(svg("circle",{...arc,stroke:"#eef0f6"}));
  chart.append(ring);
  let offset=0;
  entries.forEach(([key,v],i)=>{
    if(!v)return;
    const pct=v*100/total,color=palette[i%palette.length];
    ring.append(svg("circle",{...arc,stroke:color,"stroke-dasharray":pct+" "+(100-pct),
      "stroke-dashoffset":-offset,transform:"rotate(-90 90 90)"}));
    offset+=pct;
    const row=el("div",undefined,"legend");
    const dot=svg("svg",{width:12,height:12});
    dot.append(svg("circle",{cx:6,cy:6,r:5,fill:color}));
    row.append(dot,el("span",key),el("b",duration(v)),el("small",pct.toFixed(1)+"%"));
    chart.append(row);
  });
  const text=svg("text",{x:90,y:96,"text-anchor":"middle",fill:"#1b2236","font-size":17,"font-weight":600});
  text.textContent=total?duration(total):"暂无记录";
  ring.append(text);
}
function render(data){
  const focus=tab==="focus";
  const total=focus?data.focus:data.audio+data.standby;
  const value=r=>focus?r.focus:r.audio+r.standby;
  const rows=data.apps.filter(r=>value(r)>0).sort((a,b)=>(value(b)-value(a))*(desc?1:-1));
  const ratio=data.awake?Math.round(data.focus/data.awake*100):0;
  $("summary").replaceChildren(...(focus?
    [metric("专注时长",duration(total)),metric("电脑运行",duration(data.awake)),
     metric("闲置时长",duration(data.idle)),metric("使用次数",data.uses+"次")]:
    [metric("应用累计",duration(total)),metric("后台音频",duration(data.audio)),
     metric("白名单挂机",duration(data.standby)),metric("伴随应用",rows.length)]));
  $("chartTitle").textContent=focus?"分类占比":"记录来源";
  const categories=new Map();
  const list=$("ranking");
  list.replaceChildren();
  if(!rows.length)list.append(el("div",focus?"正在等待首次采样，请稍后刷新。":"所选时段没有伴随记录。","empty"));
  const max=rows.reduce((n,r)=>Math.max(n,value(r)),1);
  for(const r of rows){
    categories.set(r.category,(categories.get(r.category)||0)+r.focus);
    const row=el("div",undefined,"row"), label=el("div"), stat=el("div");
    const bar=svg("svg",{viewBox:"0 0 100 5",preserveAspectRatio:"none","aria-hidden":true});
    bar.append(svg("rect",{width:100,height:5,rx:2,fill:"#eff1f7"}),
      svg("rect",{width:value(r)*100/max,height:5,rx:2,fill:focus?palette[0]:palette[1]}));
    label.append(el("b",r.name),bar);
    stat.append(el("b",duration(value(r))),el("br"),el("small",focus?r.uses+" 次":
      [r.audio?"音频 "+duration(r.audio):"",r.standby?"挂机 "+duration(r.standby):""].filter(Boolean).join(" / ")));
    row.append(label,el("small",r.category),stat);
    list.append(row);
  }
  renderChart(focus?[...categories].sort((a,b)=>b[1]-a[1]):[["音频播放",data.audio],["白名单挂机",data.standby]]);
  $("history").hidden=!focus;
  $("historyLabel").textContent=data.truncated?"最近 200 段":"最近使用在前";
  const names=new Map(data.apps.map(r=>[r.app,r.name]));
  const timeline=$("timeline");
  timeline.replaceChildren();
  for(const item of data.timeline){
    const row=el("div",undefined,"row"), start=new Date(item.start);
    row.append(el("small",day(start)+"  "+clock(start)),el("b",names.get(item.app)),el("div",duration(item.duration)));
    timeline.append(row);
  }
  if(!data.timeline.length)timeline.append(el("div","所选时段暂无专注记录。","empty"));
  $("note").textContent=focus?
    "专注占比 "+ratio+"%。电脑运行只包含采集器在线时的清醒时间，闲置含锁屏和无法识别焦点的时间。":
    "多个应用可以同时累计。持续发声约 5 秒后开始计时，音频与挂机重合时优先计入音频。";
}
async function load(){
  clearTimeout(timer);
  if(stopped)return;
  const ticket=++seq;
  const querying=["focus","background"].includes(tab);
  const dates=new URLSearchParams({range:querying?period:"today"});
  if(querying&&period==="custom"){
    if(!$("start").value||!$("end").value||$("start").value>$("end").value){
      error("请填写完整日期，开始日期不能晚于结束日期。");
      return;
    }
    dates.set("start",$("start").value);
    dates.set("end",$("end").value);
  }
  try{
    const [cfg,data]=await Promise.all([api("settings"),api("stats?"+dates)]);
    if(ticket!==seq)return;
    settings=cfg;
    $("status").textContent="正在记录";
    $("status").className="on";
    $("last").textContent="更新于 "+clock(new Date());
    $("version").textContent="ActivityTracker "+data.version;
    error(data.error);
    if(querying){
      $("dates").textContent=({today:day(new Date()),week:"本周一至今天",custom:dates.get("start")+" 至 "+dates.get("end"),all:"自首次记录起"})[period];
      render(data);
    }else if(tab==="settings"){
      $("afk").value=cfg.afk;$("interval").value=cfg.interval;$("rate").value=cfg.refresh;
      $("auto").checked=cfg.autostart;
      $("audioState").textContent="音频检测 · "+data.audio_state;
      $("changes").textContent=await api("changelog");
    }else{
      apps=await api("apps");
      renderApps();
    }
  }catch(e){
    if(ticket!==seq)return;
    $("status").className="";
    $("status").textContent="请检查连接";
    error(e.message);
  }finally{
    if(ticket===seq&&querying&&!document.hidden&&settings?.refresh)
      timer=setTimeout(load,settings.refresh*1000);
  }
}
function renderApps(){
  const match=$("search").value.toLowerCase();
  const list=$("editList");
  list.replaceChildren();
  $("group").replaceChildren(new Option("作为独立应用",""));
  for(const r of apps){
    $("group").add(new Option(r.name,r.app));
    if(!(r.name+" "+r.app).toLowerCase().includes(match))continue;
    const row=el("form",undefined,"editor"),name=el("input"),category=el("input"),box=el("input"),label=el("label","挂机");
    name.value=r.name;name.maxLength=60;name.required=true;
    category.value=r.category;category.maxLength=60;category.required=true;
    name.setAttribute("aria-label","应用名称");category.setAttribute("aria-label","分类");
    box.type="checkbox";box.checked=settings.allowlist.includes(r.app);
    label.append(box);
    row.append(el("span",r.app),name,category,label,el("button","保存"));
    row.onsubmit=guarded(async e=>{
      e.preventDefault();
      const allowed=new Set(settings.allowlist);
      if(box.checked)allowed.add(r.app);else allowed.delete(r.app);
      settings=await api("settings",{apps:{...settings.apps,[r.app]:{name:name.value.trim(),category:category.value.trim()}},
        allowlist:[...allowed]});
      toast("应用设置已保存");
      await load();
    });
    list.append(row);
  }
  $("aliases").replaceChildren();
  for(const [exe,target] of Object.entries(settings.aliases)){
    const row=el("div",undefined,"line"),remove=el("button","取消归组");
    row.append(el("span",exe+" → "+target),remove);
    remove.onclick=guarded(async ()=>{
      const aliases={...settings.aliases};delete aliases[exe];
      await api("settings",{aliases});await load();
    });
    $("aliases").append(row);
  }
}
$("search").oninput=renderApps;
$("add").onsubmit=guarded(async e=>{
  e.preventDefault();
  const exe=$("exe").value.trim().toLowerCase(),group=$("group").value;
  if(!/^[^\\/:*?"<>|]+\.exe$/.test(exe))throw Error("请输入 .exe 结尾的进程名，不含目录。");
  const aliases={...settings.aliases,[exe]:group||exe};
  await api("settings",{aliases,apps:group?settings.apps:{...settings.apps,[exe]:settings.apps[exe]||{}}});
  $("exe").value="";$("search").value="";await load();toast("已添加进程");
});
$("options").onsubmit=guarded(async e=>{
  e.preventDefault();
  const auto=$("auto").checked;
  const saved=await api("settings",{afk:+$("afk").value,interval:+$("interval").value,refresh:+$("rate").value});
  if(auto!==saved.autostart)await api("autostart",{enabled:auto},"POST");
  await load();toast("设置已保存");
});
$("quit").onclick=guarded(async ()=>{
  if(!confirm("保存数据并退出后台？下次打开程序后将恢复采集。"))return;
  await api("shutdown",{},"POST");
  stopped=true;clearTimeout(timer);++seq;
  $("status").className="";$("status").textContent="正在退出";
  $("settings").replaceChildren(el("h2","已保存记录，可以关闭标签页。","heading"));
  document.querySelector("nav").hidden=true;
});
document.querySelectorAll("[data-tab]").forEach(button=>button.onclick=()=>{
  tab=button.dataset.tab;
  document.querySelectorAll("[data-tab]").forEach(b=>b.setAttribute("aria-current",b===button?"page":"false"));
  $("dashboard").hidden=tab==="apps"||tab==="settings";
  $("apps").hidden=tab!=="apps";$("settings").hidden=tab!=="settings";
  $("title").textContent=button.textContent;document.title="ActivityTracker · "+button.textContent;
  load();
});
document.querySelectorAll("[data-period]").forEach(button=>button.onclick=()=>{
  period=button.dataset.period;
  document.querySelectorAll("[data-period]").forEach(b=>b.setAttribute("aria-pressed",String(b===button)));
  $("custom").hidden=period!=="custom";load();
});
$("apply").onclick=$("refresh").onclick=load;
$("sort").onclick=()=>{desc=!desc;$("sort").textContent=desc?"时长 ↓":"时长 ↑";load()};
document.addEventListener("visibilitychange",()=>{
  if(document.hidden)clearTimeout(timer);
  else if(!$("dashboard").hidden)load();
});
load();
