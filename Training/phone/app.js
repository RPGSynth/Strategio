"use strict";
const $ = id => document.getElementById(id);
const icons = {
  play:"M6 4l13 8L6 20z",
  pause:"M6 4h3v16H6z M15 4h3v16h-3z",
  crown:"M3 6l5 4 4-7 4 7 5-4-2 12H5z M6 21h12",
  arrow:"M3 12h17m-7-7 7 7-7 7",
  back:"M20 12H4m7-7-7 7 7 7",
  sync:"M20 7a9 9 0 0 0-15 0L3 10m0-6v6h6M4 17a9 9 0 0 0 15 0l2-3m0 6v-6h-6",
  book:"M12 6Q8 3 2 5v14q6-2 10 1 4-3 10-1V5q-6-2-10 1v14",
  rotate:"M21 10a9 9 0 1 0-2 8 M21 4v6h-6",
  flip:"M12 3v18M8 6 2 18h6zM16 6l6 12h-6z",
  zoom:"M16 16l5 5M3 10a7 7 0 1 0 14 0 7 7 0 1 0-14 0M10 7v6m-3-3h6",
  sword:"M4 20 18 6m-9 5 6-7 6-1-1 6-7 6M4 11l9 9",
  cross:"M5 5l14 14M19 5 5 19"
};
function icon(name) {
  return '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="'+icons[name]+'"/></svg>';
}
document.querySelectorAll("[data-icon]").forEach(el => el.insertAdjacentHTML("afterbegin",icon(el.dataset.icon)));
const fmt = n => Number(n).toLocaleString("en-US",{maximumFractionDigits:2});
const byId = (id, text) => $(id).textContent = text;
const visible = (id, yes) => $(id).hidden = !yes;
const read = k => {try{return localStorage.getItem("duel."+k)}catch{return null}};
const store = (k,v) => {try{localStorage.setItem("duel."+k,v)}catch{}};
const fragment = location.hash.slice(1);

let key = fragment || read("key") || "";
const query=new URLSearchParams(location.search);
const autoWatch=query.get("watch")==="1";
const side=Number(query.get("size"));
const preset=autoWatch && Number.isInteger(side) && side>=8 && side<=20;
const withPlague=query.get("plague")!=="0";
const clientKey=preset ? "watchClient."+side+"."+Number(withPlague) : autoWatch?"watchClient":"client";
// Opening a keyed preset starts a fresh table. Reloading the page resumes it.
const savedClient=preset && fragment ? null : read(clientKey);
const client = savedClient || Array.from(crypto.getRandomValues(new Uint8Array(16)), x => x.toString(16).padStart(2,"0")).join("");
store(clientKey,client);
let game, policy, revision, busy = false, inGame = false, connected = false;
let slot = 0, transform = 0, kind = 0, aim = null, map = false, zoom = false, toastTimer;
const labels = ["Place piece","Siege","Fortify","Pass","Scout"];
const prefersPlague = () => $("plague").getAttribute("aria-checked") === "true";
function toast(text) {
  clearTimeout(toastTimer);
  byId("toast", text);
  visible("toast", true);
  toastTimer = setTimeout(()=>visible("toast",false),3200);
}
function blocked(msg) {
  connected = false;
  byId("gateTitle","Private duel");
  byId("gateText",msg || "Open your private link or enter the game key.");
  visible("locked",true); visible("unlock",true); visible("lobby",false); visible("match",false);
}
function dialog(title, html, label="Got it", confirm=null) {
  byId("modalTitle",title);
  $("modalBody").innerHTML=html;
  byId("approve",label || "");
  visible("approve",!!label);
  $("approve").onclick=()=>{$("modal").close();if(confirm) confirm()};
  clearTimeout(timer);
  $("modal").showModal();
}
$("close").onclick=()=>$("modal").close();
$("help").onclick=()=>dialog("How to play",
  "<p><strong>Watch AI vs AI.</strong> Azure and Crimson both use the best loaded policy. Pause, advance one move with Step, change the speed or switch to the territory map. A fresh game follows after eight seconds. Open Dashboard to change settings.</p>"+
  "<p><strong>In a human duel you play Azure.</strong> Choose a blue piece, rotate or flip it, then tap a square to preview. Confirm with Place piece. Each action spends a shape.</p>"+
  "<p><strong>Win territory.</strong> Exposed tiles earn one point. Block every horizontal and vertical route to the edge. The player with more distinct boundary tiles claims the empty squares and keeps their own enclosed pieces. Tied leaders split the space.</p>"+
  "<p><strong>The Plague.</strong> Black squares are permanent. They spread after every turn, with a 5% chance to jump. They never score for you or help seal a wall. Beat the black count together, then outscore Crimson. The Plague wins equal totals. When the players beat it but tie each other, they share first place.</p>"+
  "<p><strong>Wide boards.</strong> When both dimensions exceed 10, the Plague favors smaller shapes. A siege that clears at least two tiles increases that effect for the immediate draw and the next one.</p>"+
  "<p><strong>Intelligence.</strong> In a duel, Scout reveals exact scores for one turn. The AI always sees both scores, the Plague count and the combined lead or deficit. Everyone must build in the final round.</p>"+
  "<p><strong>Best policy.</strong> Refresh loads the saved benchmark leader for the next AI move. The percentage is its credit against a random builder. Shared wins count half.</p>");
async function post(op, params={}) {
  const response = await fetch("/api", {method:"POST", cache:"no-store",
    headers:{"Content-Type":"application/json","Authorization":"Bearer "+key},
    body:JSON.stringify({op,client,revision,...params}),signal:AbortSignal.timeout?.(18000)});
  if(response.status===401){blocked("Use your full game link or paste the private key.");throw Error("Private key required.")}
  if(![200,409].includes(response.status)) throw Error("Connection interrupted. Sync to check your move.");
  const data=await response.json();
  if(data.error)throw Error(data.error);
  return data;
}
function stats(data) {
  policy=data.policy;
  const stats=data.training;
  byId("model","Step "+fmt(policy.step));
  byId("version","Crimson · "+fmt(policy.step));
  byId("trained",fmt(policy.games));
  byId("credit",policy.credit==null?"—":(100*policy.credit).toFixed(1)+"%");
  const live=stats.status==="running" && Date.now()-Date.parse(stats.utc)<95000;
  byId("status",live?"Training live":stats.status==="complete"?"Training complete":"Offline");
  $("status").classList.toggle("live",live);
  byId("games",fmt(stats.games || 0));
  byId("speed",live?fmt(Math.round(stats.moves_s)):"—");
  const ratio=stats.games?stats.plague_games/stats.games:0;
  byId("ratio",Math.round(ratio*100)+"%");
  $("bar").style.width=(ratio*100)+"%";
  const fresh=(stats.best_step||0)>policy.step;
  byId("fresh",fresh?"A new best is ready. Refresh to load it.":"Playing the highest-rated saved policy.");
  $("fresh").classList.toggle("new",fresh);
}
async function request(op, params={}, enter=false) {
  if(busy)return;
  busy=true;
  clearTimeout(timer);
  const old=policy?.step;
  if(op!=="next")document.body.classList.add("busy");
  if(op==="move"||op==="start"||op==="endScout")byId("feedback","Crimson is thinking…");
  try{
    const data=await post(op,params);
    connected=true;
    store("key",key);
    if (location.hash) history.replaceState(null,"",location.pathname+location.search);
    stats(data);
    const changed=revision!==data.revision;
    revision=data.revision;
    game=data.state;
    visible("locked",false);
    if(op==="refresh"){
      toast(old===policy.step?"Already using the best policy.":"Updated to step "+fmt(policy.step)+".");
      if(inGame && game) {if(changed)resetSelection();render()}
      else showLobby();
    }else if(game && (enter || inGame || op==="move" || op==="endScout")){
      if(op!=="next")resetSelection();
      if(op==="start"){running=true;setZoom(false)}
      showMatch();
    }else showLobby();
  }catch(e){
    if(inGame&&game){if(game.watch){running=false;showWatch(game)}paint()}
    const msg=e.name==="TimeoutError" || e instanceof TypeError ? "Can't reach the game. Check your connection and sync." : e.message;
    if(!connected)blocked(msg);
    else toast(msg);
  }finally{
    busy=false;
    document.body.classList.remove("busy");
    schedule();
  }
}
async function connect() {
  if(!/^[a-zA-Z0-9_-]{32}$/.test(key))return blocked();
  await request("status",{},autoWatch||read("playing")==="yes");
  if(connected && autoWatch && !game)start(+$("width").value,+$("height").value,prefersPlague(),true);
}
$("unlock").onsubmit=e=>{
  e.preventDefault();
  key=$("key").value.trim().split("#").pop();
  $("key").value="";
  connect();
};
$("refresh").onclick=$("refreshInGame").onclick=()=>request("refresh");
$("sync").onclick=()=>request("status",{},true);
setInterval(async()=>{
  if(connected&&!inGame&&!busy&&!document.hidden) {
    try{const data=await post("summary");if(!busy&&!inGame)stats(data)}
    catch{byId("status","Disconnected");$("status").classList.remove("live")}
  }
},12000);

function art() {
  const rows=[".rr..bb.",".r...b..","rr.ppb..","..pp.rrr",".bb...r.","..b.pp..","r.b..pp.","rrr..bb."];
  const board=rows.join("").split("").map(t=>t==="b"?0:t==="r"?1:t==="p"&&prefersPlague()?-2:-1);
  DuelBoard.draw($("art"),{width:8,height:8,board,ids:[],shields:[],lastBlack:[]});
}
function dimensions() {
  for(const name of ["width","height"]) {
    const n=Number($(name).value);
    $(name).value=Math.max(8,Math.min(20,Math.round(n)||12));
    if(!preset)store(name,$(name).value);
  }
  for(const button of document.querySelectorAll(".stepper button")) {
    const n=Number($(button.dataset.field).value);
    button.disabled=button.dataset.dir<0 ? n<=8:n>=20;
  }
  byId("switchText",prefersPlague()?"On":"Off");
  const area=Number($("width").value)*Number($("height").value);
  const rounds=Math.max(prefersPlague()?4:7,Math.round(.06*area));
  // Match uses nearest-even rounding for exact half rounds.
  const deal=(area*6%200===50 && rounds> (prefersPlague()?4:7))?rounds-1:rounds;
  $("conditions").innerHTML="<strong>"+deal+" rounds</strong> · "+(prefersPlague()?"Combined points must beat the Plague.":"Highest territory score wins.");
  if(!inGame)art();
}
for(const id of ["width","height"]){
  $(id).value=preset ? String(side) : read(id)||"12";
  $(id).onchange=dimensions;
}
document.querySelectorAll(".stepper button").forEach(button=>button.onclick=()=>{
  const input=$(button.dataset.field);
  input.value=Number(input.value)+Number(button.dataset.dir);
  dimensions();
});
$("plague").setAttribute("aria-checked",preset ? String(withPlague) : read("plague")||"true");
$("plague").onclick=()=>{
  const value=String(!prefersPlague());
  $("plague").setAttribute("aria-checked",value);
  if(!preset)store("plague",value);
  dimensions();
};
function showLobby() {
  inGame=false;
  clearTimeout(timer);
  document.body.classList.remove("watching");
  store("playing","no");
  visible("lobby",true); visible("match",false); visible("sync",false);
  visible("resume",!!game);
  byId("resume",game?.finished?"Review result":game?.watch?"Resume AI match":"Resume duel");
  dimensions();
  window.scrollTo(0,0);
}
$("home").onclick=$("back").onclick=()=>{if(connected&&(!busy||game?.watch))showLobby()};
function start(width,height,plague,watch=false) { request("start",{width,height,plague,watch},true) }
function begin(watch){
  dimensions();
  const go=()=>start(+$("width").value,+$("height").value,prefersPlague(),watch);
  if(game&&!game.finished && !game.watch)dialog("Replace duel?","Your unfinished game will end.","Start new game",go);
  else go();
};
$("watch").onclick=()=>begin(true);
$("start").onclick=()=>begin(false);
$("resume").onclick=()=>{running=true;request("status",{},true)};
function resetSelection() {
  slot=Math.max(0,game.selectedSlot);
  transform=Math.max(0,game.selectedTransform);
  aim=null; kind=0; map=game.scouting;
}
function showMatch() {
  const first=!inGame;
  inGame=true; store("playing","yes");
  visible("lobby",false); visible("match",true); visible("sync",true);
  render();
  if(first)window.scrollTo(0,0);
}
function piece() {
  if(game.singleFallback)return [[0,0]];
  const points=game.tray[slot].map(([x,y])=>{
    if(transform>=4)x=-x;
    for(let i=0;i<transform%4;i++) [x,y]=[-y,x];
    return [x,y];
  });
  const a=Math.min(...points.map(p=>p[0])),b=Math.min(...points.map(p=>p[1]));
  return points.map(([x,y])=>[x-a,y-b]);
}
function overlay() {
  const {width:w,height:h,board,ids}=game;
  if(!aim||game.finished||game.scouting)return {map};
  const cells=[];
  if(kind) {
    const i=aim.x+aim.y*w, id=ids[i];
    if(id)ids.forEach((v,j)=>{if(v===id)cells.push(j)});
    else cells.push(i);
    const touching=cells.some(j=> (j%w>0 && board[j-1]===0) || (j%w+1<w && board[j+1]===0)
      || board[j-w]===0 || board[j+w]===0);
    let error="";
    if(board[i]===-2) error="The Plague is permanent.";
    else if(kind===1){
      if(board[i]!==1) error="Choose a red piece.";
      else if(game.tray[slot].length<cells.length) error="Choose a shape with at least "+cells.length+" tiles.";
      else if(!touching) error="Your tiles must share an edge with that piece.";
    }else if(board[i]!==0) error="Choose a blue piece.";
    else if(game.shields.includes(id)) error="That piece already has a shield.";
    return {map,kind,cells,valid:!error,error,x:aim.x,y:aim.y};
  }
  const points=piece();
  const dx=Math.max(...points.map(p=>p[0])),dy=Math.max(...points.map(p=>p[1]));
  const pivot=points.reduce((best,p)=>{
    const dist=([x,y])=>Math.abs(2*x-dx)+Math.abs(2*y-dy);
    return dist(p)<dist(best)?p:best;
  });
  const x=Math.max(0,Math.min(w-dx-1,aim.x-pivot[0])), y=Math.max(0,Math.min(h-dy-1,aim.y-pivot[1]));
  for(const [a,b] of points)cells.push(x+a+(y+b)*w);
  return {map,kind,cells,valid:cells.every(i=>board[i]===-1),x,y};
}
function paint(){
  if(!inGame||!game)return;
  const o=overlay();
  DuelBoard.draw($("board"),game,o);
  const ready=!!o.valid;
  $("commit").disabled=!ready;
  byId("commit",labels[kind]);
  visible("cancel",kind!==0);
  const msg=$("feedback");
  msg.className="feedback";
  if(game.watch){
    msg.textContent=reportMove(game);
  }else if(game.finished||game.scouting){
    msg.textContent=map?"Stars score territory. Stripes split it. Crosses score zero.":"Showing pieces and shields.";
  }else if(aim){
    msg.classList.add(ready?"good":"warn");
    msg.textContent=ready?"Preview ready. Confirm below or tap to adjust.":o.error||"That space is occupied. Tap another square.";
  }else{
    msg.textContent=kind===1?"Tap a red piece touching your tiles.":kind===2?"Tap a blue piece to shield it.":
      game.singleFallback?"No whole shape fits. Place one square.":"Tap a square to preview your piece.";
  }
}
function drawTray(){
  if(!inGame||game.watch||game.finished||game.scouting)return;
  const tray=$("tray");
  for(const [i,b] of [...tray.children].entries()){
    b.classList.toggle("selected",slot===i);
    b.setAttribute("aria-pressed",String(slot===i));
    DuelBoard.shape(b.firstChild,slot===i&&!kind?piece():game.tray[i]);
  }
}
function setZoom(next){
  zoom=next;
  $("viewport").classList.toggle("zoomed",zoom);
  $("zoom").innerHTML=icon("zoom")+(zoom?"Fit":"Zoom");
  if(!zoom){$("viewport").scrollLeft=0;$("viewport").scrollTop=0}
  paint();
}
$("zoom").onclick=()=>setZoom(!zoom);
$("board").onclick=event=>{
  if(busy||game.watch||game.finished||game.scouting)return;
  const p=DuelBoard.hit($("board"),event);
  if(p){aim=p;paint()}
};
$("rotate").onclick=()=>{transform=(transform&4)|((transform+1)%4);drawTray();paint()};
$("flip").onclick=()=>{transform=((transform^4)&4)|((4-(transform%4))%4);drawTray();paint()};
$("cancel").onclick=()=>{kind=0;aim=null;configure();paint();drawTray()};
function configure(){
  $("rotate").disabled=$("flip").disabled=!!kind || game.singleFallback;
  $("tactics").disabled=game.finalRound;
  byId("handStatus",game.finalRound?"Final round · build only":game.tray.length+(game.tray.length===1?" piece left":" pieces left"));
}
const paces=[1,2,4,0.5];
let pace=paces.includes(+read("pace"))?+read("pace"):1;
let running=true, timer;
const seatName=seat=>seat===0?"Azure":"Crimson";
function reportMove(g) {
  const m=g.lastMove;
  if(!m)return seatName(g.seat)+" opens this game.";
  const move=["placed "+m.cells.length+(m.cells.length===1?" tile":" tiles"),"besieged a piece","fortified a piece","passed"][m.kind];
  return seatName(m.seat)+" "+move+"."+(g.plague && g.lastBlack.length?"  Plague +"+g.lastBlack.length:"");
}
function showWatch(g){
  const done=g.finished;
  const result={human:"Azure wins",ai:"Crimson wins",plague:"The Plague wins",shared:"Shared victory"};
  byId("turn",done?result[g.winner]:seatName(g.seat)+(running?" to move":" · paused"));
  byId("handStatus","Move "+g.turn+" / "+g.total);
  $("progress").style.width=(100*g.turn/g.total)+"%";
  $("toggleRun").innerHTML=icon(running?"pause":"play")+(running?(done?"Hold":"Pause"):"Resume");
  byId("step",done?"New game":"Step");
  byId("pace",pace+"×");
  $("pace").title="Playback speed "+pace+"×";
  byId("view",map?"Show pieces":"Show territory");
  const sum=g.scores[0]+g.scores[1];
  byId("combined",g.plague?"Team "+fmt(sum)+" · Plague "+g.black:g.width+" × "+g.height+" · Classic");
  byId("version","Both AIs · "+fmt(policy.step));
  byId("last",done?(running?"Next match starts in a few seconds.":"Match over. Tap New game to watch another."):
    g.smallerNextDraw?"Siege · Next Plague draw favors small shapes.":"AI vs AI · "+g.width+" × "+g.height+" · "+(g.plague?"Plague on":"Classic"));
  if(!done)$("scores").children[g.seat].classList.add("moving");
}
function schedule(){
  clearTimeout(timer);
  if(!connected || !inGame || !game?.watch || !running || busy || document.hidden || $("modal").open)return;
  timer=setTimeout(()=>{
    if(game.finished)start(game.width,game.height,game.plague,true);
    else request("next");
  },game.finished?8000:1500/pace);
}
$("toggleRun").onclick=()=>{running=!running;showWatch(game);schedule()};
$("step").onclick=()=>{
  if(game.finished)start(game.width,game.height,game.plague,true);
  else {running=false;showWatch(game);request("next")}
};
$("pace").onclick=()=>{
  pace=paces[(paces.indexOf(pace)+1)%paces.length];
  store("pace",String(pace));showWatch(game);schedule();
};
$("view").onclick=()=>{map=!map;showWatch(game);paint()};
document.addEventListener("visibilitychange",schedule);
$("modal").addEventListener("close",schedule);
function render(){
  const g=game;
  byId("round","Round "+g.round+" / "+g.rounds);
  const scores=g.scores||g.tiles;
  const stat=(seat,name,val,label)=>'<div><b><i class="gem '+seat+'"></i>'+name+'</b><small>'+fmt(val)+' '+(val===1?label.slice(0,-1):label)+'</small></div>';
  const type=g.scores?"points":"tiles";
  $("scores").innerHTML=stat("blue",g.watch?"Azure":"You",scores[0],type)+stat("red","Crimson",scores[1],type)+(g.plague?stat("black","Plague",g.black,"points"):"");
  $("board").style.aspectRatio=g.width+" / "+g.height;
  $("board").style.setProperty("--ratio",g.width/g.height);
  const end=g.scouting||g.finished;
  document.body.classList.toggle("watching",g.watch);
  visible("controls",!end&&!g.watch); visible("outcome",end&&!g.watch);
  visible("spectator",g.watch);
  $("board").setAttribute("aria-label",g.watch?"AI vs AI game board":"Game board. Tap a square to preview.");
  if(g.watch){showWatch(g);paint();return}
  const replies=g.replies||[];
  const moveName=m=>["built "+m.cells.length+(m.cells.length===1?" tile":" tiles"),"attacked","fortified","passed","scouted"][m.kind];
  byId("last",replies.length?"Crimson "+replies.map(moveName).join(", then ")+".":g.finished?"Match complete.":g.scouting?"Scouting spends your selected piece.":g.turn===0?"You open this duel.":"You open the next round and play again.");
  if(g.smallerNextDraw)byId("last",$("last").textContent+" The next Plague draw favors small shapes.");
  if(end){
    byId("turn",g.scouting?"Scouting":({human:"You win",ai:"Crimson wins",plague:"The Plague wins",shared:"Shared victory"})[g.winner]);
    byId("handStatus",g.scouting?"Exact scores":"Final scores");
    byId("map",map?"Show pieces":"Show territory");
    byId("finish",g.scouting?"End scouting":"Back to dashboard");
    visible("again",g.finished);
    const sum=scores[0]+scores[1];
    byId("summary",g.plague?"Combined score "+fmt(sum)+" · Plague "+g.black+(sum===g.black?" · Plague wins ties.":""):"You "+fmt(scores[0])+" · Crimson "+fmt(scores[1]));
  }else{
    byId("turn","Your turn");
    configure();
    const tray=$("tray");
    tray.replaceChildren();
    g.tray.forEach((cells,i)=>{
      const b=document.createElement("button");
      b.setAttribute("aria-label","Piece "+(i+1)+", "+cells.length+(cells.length===1?" tile":" tiles"));
      b.append(document.createElement("canvas"));
      b.onclick=()=>{slot=i;transform=0;drawTray();paint()};
      tray.append(b);
    });
    drawTray();
    const chosen=tray.children[slot];
    tray.scrollLeft=chosen.offsetLeft-tray.children[0].offsetLeft;
    tray.scrollTop=chosen.offsetTop-tray.children[0].offsetTop;
  }
  paint();
}
function move(id,o={}) {
  request("move",{kind:id,slot,transform,x:o.x??0,y:o.y??0});
}
$("commit").onclick=()=>{const o=overlay();if(o.valid)move(kind,o)};
$("finish").onclick=()=>game.scouting?request("endScout"):showLobby();
$("again").onclick=()=>start(game.width,game.height,game.plague);
$("map").onclick=()=>{map=!map;render()};
$("tactics").onclick=()=>{
  const items=[
    ["Siege · "+game.sieges[0]+" left","Spend an equal or larger piece to attack a touching rival.", !game.sieges[0]||!game.tiles[0]||game.protected[1]],
    ["Fortify","Shield one of your pieces against a siege.",!game.tiles[0]],
    ["Pass turn","Discard your selected piece.",false],
    ["Scout territory","Reveal both scores and the territory map for this turn.",false]
  ];
  dialog("Tactics",'<p>Spend the selected '+game.tray[slot].length+'-tile piece.'+(game.plague?' The Plague still gets a turn.':'')+'</p>'+
    items.map(([name,desc,off],i)=>'<button data-tactic="'+(i+1)+'" '+(off?'disabled':'')+'>'+name+'<small>'+desc+'</small></button>').join(""),null);
  document.querySelectorAll("[data-tactic]").forEach(b=>b.onclick=()=>{
    $("modal").close();
    const id=+b.dataset.tactic;
    if(id<3){kind=id;aim=null;configure();drawTray();paint()}
    else dialog(labels[id]+"?",items[id-1][1]+" This costs your selected shape and one turn.",labels[id],()=>move(id));
  });
};
new ResizeObserver(()=>{if(inGame){paint();drawTray()}else art()}).observe(document.querySelector("main"));
connect();
