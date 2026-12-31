"use strict";
const $ = id => document.getElementById(id);
const icons = {
  play:"M6 4l13 8L6 20z",
  pause:"M6 4h3v16H6z M15 4h3v16h-3z",
  layers:"M2 7l10-5 10 5-10 5z M2 12l10 5 10-5 M2 17l10 5 10-5",
  arrow:"M3 12h17m-7-7 7 7-7 7",
  back:"M20 12H4m7-7-7 7 7 7",
  sync:"M20 7a9 9 0 0 0-15 0L3 10m0-6v6h6M4 17a9 9 0 0 0 15 0l2-3m0 6v-6h-6",
  book:"M12 6Q8 3 2 5v14q6-2 10 1 4-3 10-1V5q-6-2-10 1v14",
  rotate:"M21 10a9 9 0 1 0-2 8 M21 4v6h-6",
  flip:"M12 3v18M8 6 2 18h6zM16 6l6 12h-6z",
  zoom:"M16 16l5 5M3 10a7 7 0 1 0 14 0 7 7 0 1 0-14 0M10 7v6m-3-3h6",
  fit:"M3 9V3h6M15 3h6v6M21 15v6h-6M9 21H3v-6",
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
const preset=autoWatch && Number.isInteger(side) && side>=+$("width").min && side<=+$("width").max;
const withPlague=query.get("plague")!=="0";
const clientKey=preset ? "watchClient."+side+"."+Number(withPlague) : autoWatch?"watchClient":"client";
// Opening a keyed preset starts a fresh table. Reloading the page resumes it.
const savedClient=preset && fragment ? null : read(clientKey);
const client = savedClient || Array.from(crypto.getRandomValues(new Uint8Array(16)), x => x.toString(16).padStart(2,"0")).join("");
store(clientKey,client);
let game, policy, revision, busy = false, inGame = false, connected = false;
let slot = 0, transform = 0, kind = 0, aim = null, target = null, map = false, zoom = false, toastTimer;
const labels = ["Confirm build","Confirm attack","Confirm shield","Confirm pass","Confirm pierce","Confirm scout"];
const openingRule="Players can attack each other from round 2.";
const openingNote=g=>openingRule+(g.plague?" The Plague can be attacked or shielded now.":"");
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
  visible("decline",!!confirm);
  $("approve").onclick=()=>{
    if(!$("modal").open)return;
    $("modal").close();
    if(confirm)confirm();
  };
  clearTimeout(timer);
  $("modal").showModal();
}
$("close").onclick=$("decline").onclick=()=>$("modal").close();
$("help").onclick=()=>dialog("How to play",
  "<p><strong>Watch AI vs AI.</strong> Azure and Crimson share one policy. Each AI runs 16 search simulations per turn. Pause, advance one move with Step, change the speed or switch to the territory map. A fresh game follows after eight seconds. Open Dashboard to change settings.</p>"+
  "<p><strong>AlphaZero self-play.</strong> The AI learns continuously by playing against itself. The loaded policy shows its training step and game count when saved. The self-play panel shows the training run’s latest totals.</p>"+
  "<p><strong>Refresh policy.</strong> New games load the latest saved policy automatically. Tap Refresh policy during a match to use it from the next move and keep the board as it is.</p>"+
  "<p><strong>In a human duel you play Azure.</strong> Choose a blue piece, rotate or flip it, then tap a square to preview. Tap again to adjust. Cancel clears the preview for free. Confirming spends the shape and makes the move final.</p>"+
  "<p><strong>Large boards.</strong> Tap Zoom to enlarge your preview or the latest move. Drag to pan, then tap Fit to see the whole board.</p>"+
  "<p><strong>Deal size.</strong> Each player gets one shape per round. There is one round for every six board squares, or eight with the Plague. The deal splits leftover squares evenly by enlarging some shapes. If the board has an odd number of squares, one stays unallocated. Skips, tactics and tight spaces can leave more squares open.</p>"+
  "<p><strong>Opening round.</strong> "+openingRule+" You can attack or shield the Plague in round 1.</p>"+
  "<p><strong>Attack.</strong> In Tactics, preview your shape beside a red or black piece of equal or smaller size. Tap the target, then confirm. An unshielded target disappears and your shape stays. Skip your next turn against red. Attacking black costs no future turns.</p>"+
  "<p><strong>After a hit.</strong> Losing a piece leaves your other pieces open to attack immediately. A shield protects only the piece you reinforce.</p>"+
  "<p><strong>Shielded targets.</strong> Break removes only the shield. Pierce removes both shield and piece. Against red, Break costs one future turn and Pierce requires two. Against black, both cost zero future turns. Your attacking shape stays.</p>"+
  "<p><strong>Reinforce.</strong> Sacrifice your shape beside a blue or black piece to shield it. You keep your next turn. Shields last until broken and cannot stack.</p>"+
  "<p><strong>Pass or Scout.</strong> Check the piece you will spend before confirming. Both use this turn. Scout also reveals the territory map and exact scores.</p>"+
  "<p><strong>Final round.</strong> All tactics close, including Pass and Scout. Any skips you owe still apply. If you have a turn, place a shape.</p>"+
  "<p><strong>Win territory.</strong> Seal every path to the board edge to form a pocket. Diagonal gaps do not count. Intact walls keep neighboring pockets separate. Only the outer wall votes, once per tile. A detached piece blocks squares without voting. A detached ring can win its own interior. The color with the most votes claims the empty squares. Tied leaders split them equally.</p>"+
  "<p><strong>Score tiles.</strong> Exposed tiles earn one point each. Leaders also score their own tiles along a pocket. A divider can vote on both sides but earns at most one point. Buried tiles are judged piece by piece. The surrounding tiles vote and the piece keeps its buried points if its owner leads or ties.</p>"+
  "<p><strong>Read the map.</strong> Stars mark claimed squares, stripes show ties and crosses mark tiles worth zero.</p>"+
  "<p><strong>The Plague moves first.</strong> Before each turn, including skips, it tries to add one black tile. It starts anywhere and spreads to empty squares along black edges. If you wipe it out, it starts again anywhere before the next turn. There is no growth after the final turn.</p>"+
  "<p><strong>When blocked.</strong> If no black tile has a free edge, the Plague targets an adjacent player tile. It picks the one closest to the newest surviving black tile, counting horizontal and vertical steps. It chooses randomly among equally close tiles.</p>"+
  "<p><strong>Conversion.</strong> The target turns black and gets an orange outline. The rest of the piece stays in place. Disconnected groups become separate pieces.</p>"+
  "<p><strong>Shields.</strong> If the target has a shield, the Plague breaks it and adds no tile that turn. A pale blue outline marks the target. If still blocked, the Plague tries that tile again next turn. Opening an edge lets it spread normally.</p>"+
  "<p><strong>Beat the Plague.</strong> Black tiles always score and can win territory. The Plague wins if it matches or beats the highest individual score. Otherwise the highest scoring player wins. Tied players above the Plague share first place.</p>"+
  "<p><strong>Intelligence.</strong> In a duel, Scout reveals exact scores for one turn. The AI always sees all three scores.</p>");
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
  const stats=data.training||{};
  byId("version","Crimson · Step "+fmt(policy.step));
  byId("trained",fmt(policy.games));
  byId("policyStep",fmt(policy.step));
  const live=stats.status==="running" && Date.now()-Date.parse(stats.utc)<95000;
  byId("status",live?"Training live":stats.status==="complete"?"Training complete":"Offline");
  $("status").classList.toggle("live",live);
  byId("games",Number.isFinite(stats.games)?fmt(stats.games):"—");
  byId("speed",live && Number.isFinite(stats.moves_s)?fmt(Math.round(stats.moves_s)):"—");
  const hasRatio=stats.games>0 && Number.isFinite(stats.plague_games);
  const ratio=hasRatio?stats.plague_games/stats.games:0;
  byId("ratio",hasRatio?Math.round(ratio*100)+"%":"—");
  $("bar").style.width=(ratio*100)+"%";
  const fresh=Number.isFinite(stats.saved_step) && stats.saved_step>policy.step;
  const notice=fresh?"Policy saved at step "+fmt(stats.saved_step)+". Tap Refresh policy to load it.":"New games load the latest saved policy automatically.";
  if($("fresh").textContent!==notice)byId("fresh",notice);
  $("fresh").classList.toggle("new",fresh);
  $("refresh").classList.toggle("new",fresh);
  $("refreshInGame").classList.toggle("new",fresh);
}
async function request(op, params={}, enter=false) {
  if(busy)return;
  busy=true;
  clearTimeout(timer);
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
    // Already-running older workers finish under their original rules. Keep the
    // revision for a deliberate replacement and never preview a mismatched cost.
    if(previousRules()){
      showLobby();
      if(!autoWatch || !game.watch || op!=="status")toast("This match uses earlier rules. Start a new game to use the current rules.");
      return;
    }
    if(op==="refresh"){
      toast("Loaded policy at step "+fmt(policy.step)+" after "+fmt(policy.games)+" games.");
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
function previousRules(){return game && game.rulesVersion!=="4.8"}
async function connect() {
  if(!/^[a-zA-Z0-9_-]{32}$/.test(key))return blocked();
  await request("status",{},autoWatch||read("playing")==="yes");
  if(connected && autoWatch && (!game || (game.watch && previousRules())))start(+$("width").value,+$("height").value,prefersPlague(),true);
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
    const input=$(name);
    const n=input.value==="" ? +input.defaultValue : Math.round(input.valueAsNumber);
    input.value=Math.max(+input.min,Math.min(+input.max,n));
    if(!preset)store(name,input.value);
  }
  for(const button of document.querySelectorAll(".stepper button")) {
    const input=$(button.dataset.field);
    button.disabled=button.dataset.dir<0 ? input.valueAsNumber<=+input.min : input.valueAsNumber>=+input.max;
  }
  for(const button of document.querySelectorAll(".presets button")) {
    const n=button.dataset.side;
    button.setAttribute("aria-pressed",String($("width").value===n && $("height").value===n));
  }
  byId("switchText",prefersPlague()?"On":"Off");
  const area=Number($("width").value)*Number($("height").value);
  const plague=prefersPlague();
  const rounds=Math.floor(area/(plague?8:6));
  const tiles=Math.floor(area/2)-(plague?rounds:0);
  $("conditions").innerHTML="<strong>"+rounds+" rounds · "+tiles+" tiles per player</strong><br>"+
    (plague?"The Plague wins if it ties or beats the top player.":"Highest territory score wins.");
  if(!inGame)art();
}
for(const id of ["width","height"]){
  $(id).value=preset ? String(side) : read(id)||$(id).defaultValue;
  $(id).onchange=dimensions;
}
document.querySelectorAll(".presets button").forEach(button=>button.onclick=()=>{
  $("width").value=$("height").value=button.dataset.side;
  dimensions();
});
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
  visible("resume",!!game && !previousRules());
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
  aim=target=null; kind=0; map=game.scouting;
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
function placement(points) {
  const {width:w,height:h,board}=game;
  if(!aim)return {cells:[],fits:false};
  const dx=Math.max(...points.map(p=>p[0])),dy=Math.max(...points.map(p=>p[1]));
  const pivot=points.reduce((best,p)=>{
    const dist=([x,y])=>Math.abs(2*x-dx)+Math.abs(2*y-dy);
    return dist(p)<dist(best)?p:best;
  });
  const x=Math.max(0,Math.min(w-dx-1,aim.x-pivot[0])), y=Math.max(0,Math.min(h-dy-1,aim.y-pivot[1]));
  const cells=points.map(([a,b])=>x+a+(y+b)*w);
  return {cells,fits:cells.every(i=>board[i]===-1),x,y};
}
function overlay() {
  if(game.watch||game.finished||game.scouting)return {map};
  const points=piece();
  const o={map,kind,...placement(points)};
  if(!kind)return {...o,valid:o.fits};
  const {width:w,board,ids}=game;
  const sizes=new Map();
  for(const id of ids)if(id)sizes.set(id,(sizes.get(id)||0)+1);
  function targetError(i) {
    const owner=board[i],id=ids[i];
    if(kind===1 || kind===4) {
      if(!game.canAttackPlayers && owner!==-2)return openingRule;
      if(owner!==1 && owner!==-2)return game.plague?"Choose a red or black piece.":"Choose a red piece.";
      if(kind===4 && !game.shields.includes(id))return "Pierce requires a shielded target.";
      if(kind===4 && !game.pierceable.includes(id))return "Piercing a red shield requires two future turns.";
      if(points.length<sizes.get(id))return "Place at least "+sizes.get(id)+" tiles to attack this piece.";
    }else{
      if(owner!==0 && owner!==-2)return game.plague?"Choose a blue or black piece.":"Choose a blue piece.";
      if(game.shields.includes(id))return "This piece already has a shield.";
    }
    return "";
  }
  // Keep the placement and target independent so either tap can be adjusted.
  o.eligible=new Set();
  const check=i=>{if(ids[i] && !targetError(i))o.eligible.add(ids[i])};
  if(o.fits)for(const i of o.cells){
    if(i%w)check(i-1);
    if(i%w<w-1)check(i+1);
    check(i-w);check(i+w);
  }
  if(target){
    const i=target.x+target.y*w;
    o.targetId=ids[i];
    o.error=targetError(i);
    if(!o.error && o.fits && !o.eligible.has(o.targetId))o.error="Place your piece against an edge of the target.";
    o.targetValid=!o.error;
  }
  if(aim && !o.fits)o.error="Place your entire shape on empty squares.";
  o.valid=o.fits && o.targetValid;
  return o;
}
function targetIndex(){return target ? target.x+target.y*game.width : -1}
function paint(){
  if(!inGame||!game)return;
  const o=overlay();
  DuelBoard.draw($("board"),game,o);
  const ready=!!o.valid;
  $("commit").disabled=!ready;
  const owner=game.board[targetIndex()];
  const cost=kind===2 || owner===-2?"No skipped turns":kind===4?"Skip two turns":"Skip one turn";
  if(kind)byId("handStatus",o.targetValid?cost:"Choose a target");
  const shielded=(kind===1 || kind===4) && o.targetValid && game.shields.includes(o.targetId);
  visible("shieldChoice",!!shielded);
  if(shielded){
    byId("breakShield",owner===-2?"Break · no skip":"Break · skip 1");
    byId("pierceShield",owner===-2?"Pierce · no skip":"Pierce · skip 2");
    $("breakShield").setAttribute("aria-pressed",String(kind===1));
    $("pierceShield").setAttribute("aria-pressed",String(kind===4));
    $("pierceShield").disabled=!game.pierceable.includes(o.targetId);
  }
  byId("commit",shielded && kind===1?"Confirm break":labels[kind]);
  visible("cancel",!!aim || kind!==0);
  const msg=$("feedback");
  msg.className="feedback";
  if(game.watch){
    msg.textContent=reportMove(game);
  }else if(game.finished||game.scouting){
    msg.textContent=map?"Stars score territory. Stripes split it. Crosses score zero.":"Showing pieces and shields.";
  }else if(kind){
    if(ready || o.error)msg.classList.add(ready?"good":"warn");
    const victim=owner===-2?"the Plague’s":owner===1?"Crimson’s":"your";
    const action=kind===2?"Spend your shape to shield "+victim+" piece":kind===4?"Remove "+victim+" shield and piece":
      shielded?"Break "+victim+" shield only":"Remove "+victim+" piece";
    msg.textContent=o.error || (ready ? action+". "+cost+"." :
      !aim ? (target?"Tap empty space beside the target.":"Preview a placement beside the target.") :
      o.eligible.size?"Tap a gold outline to choose the target.":"No target here. Try a different placement.");
  }else if(aim){
    msg.classList.add(ready?"good":"warn");
    const preview=game.singleFallback?"Spend your "+game.tray[slot].length+"-tile shape to place one tile.":
      "Place "+o.cells.length+(o.cells.length===1?" tile":" tiles")+". Tap the board to adjust.";
    msg.textContent=ready?preview:o.error||"That space is occupied. Tap another square.";
  }else{
    msg.textContent=game.singleFallback?"No whole shape fits. Place one square.":"Tap a square to preview your piece.";
  }
}
function drawTray(){
  if(!inGame||game.watch||game.finished||game.scouting)return;
  const tray=$("tray");
  for(const [i,b] of [...tray.children].entries()){
    b.classList.toggle("selected",slot===i);
    b.setAttribute("aria-pressed",String(slot===i));
    // Keep the full cost visible even when the board only fits a single tile.
    DuelBoard.shape(b.firstChild,slot===i&&!game.singleFallback?piece():game.tray[i]);
  }
}
function setZoom(next){
  zoom=next;
  const view=$("viewport"), board=$("board");
  view.classList.toggle("zoomed",zoom);
  $("zoom").innerHTML=zoom?icon("fit")+"Fit":icon("zoom")+"Zoom";
  $("zoom").setAttribute("aria-pressed",String(zoom));
  // Center only when entering zoom. Later AI turns leave manual panning intact.
  const recent=game.lastMove?.cells?.[0] ?? game.lastBlack?.[0];
  const focus=aim || target || (recent!=null && {x:recent%game.width, y:Math.floor(recent/game.width)});
  const x=focus?(focus.x+.5)/game.width:.5, y=focus?(focus.y+.5)/game.height:.5;
  view.scrollLeft=zoom ? x*board.clientWidth-view.clientWidth/2 : 0;
  view.scrollTop=zoom ? y*board.clientHeight-view.clientHeight/2 : 0;
  paint();
}
$("zoom").onclick=()=>setZoom(!zoom);
$("board").onclick=event=>{
  if(busy||game.watch||game.finished||game.scouting)return;
  const p=DuelBoard.hit($("board"),event);
  if(!p)return;
  if(kind && game.ids[p.x+p.y*game.width])target=p;
  else aim=p;
  paint();
};
$("rotate").onclick=()=>{transform=(transform&4)|((transform+1)%4);drawTray();paint()};
$("flip").onclick=()=>{transform=((transform^4)&4)|((4-(transform%4))%4);drawTray();paint()};
function cancelPreview(){
  kind=0;
  aim=target=null;
  configure();
  paint();
  drawTray();
}
$("cancel").onclick=cancelPreview;
function chooseShieldAttack(id){
  if(game.finalRound || (id===4 && !game.pierceable.includes(game.ids[targetIndex()])))return;
  kind=id;
  configure();
  paint();
}
$("breakShield").onclick=()=>chooseShieldAttack(1);
$("pierceShield").onclick=()=>chooseShieldAttack(4);
function configure(){
  if(game.finalRound){kind=0;target=null}
  $("rotate").disabled=$("flip").disabled=game.singleFallback;
  $("tactics").disabled=game.finalRound;
  byId("handStatus",game.finalRound?"Final round · build only":game.tray.length+(game.tray.length===1?" piece left":" pieces left"));
}
const paces=[1,2,4,0.5];
let pace=paces.includes(+read("pace"))?+read("pace"):1;
let running=true, timer;
const seatName=seat=>seat===0?"Azure":"Crimson";
function moveName(m) {
  const victim=m.target===-2?"the Plague":m.target===m.seat?"its own piece":seatName(m.target);
  if(m.kind===1)return (m.absorbed?"broke a shield on ":"attacked ")+victim;
  if(m.kind===4)return "pierced "+victim+"’s shield and removed the piece";
  if(m.kind===2)return "reinforced "+victim;
  if(m.kind===0)return "placed "+m.cells.length+(m.cells.length===1?" tile":" tiles");
  return m.kind===3?"passed":"scouted";
}
function skipNote(g) {
  const name=seat=>seat===0&&!g.watch?"You":seatName(seat);
  return g.skipCount.map((pending,seat)=>{
    const skipped=g.skipped.filter(s=>s===seat).length;
    return (skipped?" "+name(seat)+" skipped "+(skipped===1?"a turn.":skipped+" turns."):"")+
      (pending?" "+name(seat)+" will skip "+(pending===1?"the next turn.":"two turns."):"");
  }).join("");
}
function growthNote(g) {
  if(!g.plague)return "";
  if(!g.black)return " The Plague was cleared on the last turn.";
  const converted=g.lastConversions.length, breaks=g.lastShieldBreaks.length;
  const broken=breaks===1?" The Plague broke a shield.":breaks?" The Plague broke "+breaks+" shields.":"";
  const n=g.lastBlack.length;
  if(!n)return broken;
  const tiles=n+(n===1?" black tile":" black tiles");
  if(!g.lastMove)return " The Plague opens with "+tiles+".";
  const slots=g.lastMove.skipped.length+(g.finished?0:1);
  const restart=g.lastMove.reseeded?" The Plague restarted after a wipeout.":"";
  if(converted && n===1)return broken+" The Plague converted a player tile.";
  const taken=converted?", including "+converted+" converted player "+(converted===1?"tile":"tiles"):"";
  return restart+broken+" "+tiles+" added"+(slots>1?" over "+slots+" turns":g.finished?" before the skip":" before this turn")+taken+".";
}
function reportMove(g) {
  const m=g.lastMove;
  if(!m)return (growthNote(g)+" "+seatName(g.seat)+" plays first.").trimStart();
  return seatName(m.seat)+" "+moveName(m)+"."+skipNote(g)+growthNote(g);
}
function comparison(g){return "Top player "+fmt(g.topScore)+" · Plague "+fmt(g.plagueScore)}
function showWatch(g){
  const done=g.finished;
  const result={human:"Azure wins",ai:"Crimson wins",plague:"The Plague wins",shared:"Shared victory"};
  byId("turn",done?result[g.winner]:seatName(g.seat)+(running?" to move":" · paused"));
  byId("handStatus","Turn "+(done?g.total:g.turn+1)+" / "+g.total);
  $("progress").style.width=(100*g.turn/g.total)+"%";
  $("toggleRun").innerHTML=icon(running?"pause":"play")+(running?(done?"Hold":"Pause"):"Resume");
  byId("step",done?"New game":"Step");
  byId("pace",pace+"×");
  $("pace").title="Playback speed "+pace+"×";
  byId("view",map?"Show pieces":"Show territory");
  byId("comparison",g.plague?comparison(g):g.width+" × "+g.height+" · Classic");
  byId("version","Both AIs · Step "+fmt(policy.step));
  const mode=g.plague?(g.black?"Plague on":"Plague cleared"):"Classic";
  const detail=map && g.plague?"Plague · "+g.black+" tiles + "+fmt(g.plagueScore-g.black)+" territory.":
    g.finalRound && !done?"Final round · build only. Scheduled skips still apply.":
    g.round===1?openingNote(g):
    "AI vs AI · "+g.width+" × "+g.height+" · "+mode;
  const tie=g.plague && g.topScore===g.plagueScore?"The Plague wins ties. ":"";
  byId("last",done?tie+(running?"A new match starts soon.":map?detail:"Tap New game to watch another."):detail);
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
  $("scores").innerHTML=stat("blue",g.watch?"Azure":"You",scores[0],type)+stat("red","Crimson",scores[1],type)+(g.plague?stat("black","Plague",g.plagueScore,"points"):"");
  $("board").style.aspectRatio=g.width+" / "+g.height;
  $("board").style.setProperty("--ratio",g.width/g.height);
  $("board").style.setProperty("--columns",g.width);
  const end=g.scouting||g.finished;
  document.body.classList.toggle("watching",g.watch);
  visible("controls",!end&&!g.watch); visible("outcome",end&&!g.watch);
  visible("spectator",g.watch);
  $("board").setAttribute("aria-label",g.watch?"AI vs AI game board":"Game board. Tap a square to preview.");
  if(g.watch){showWatch(g);paint();return}
  const replies=g.replies||[];
  const action=replies.length?"Crimson "+replies.map(moveName).join(", then ")+".":g.finished?"Match complete.":
    g.scouting?"Scouting spends your selected piece.":g.turn===0?(g.plague?"":"You play first."):"You play again.";
  byId("last",(action+skipNote(g)+growthNote(g)+(g.round===1&&!end?" "+openingNote(g):"")).trimStart());
  if(end){
    byId("turn",g.scouting?"Scouting":({human:"You win",ai:"Crimson wins",plague:"The Plague wins",shared:"Shared victory"})[g.winner]);
    byId("handStatus",g.scouting?"Exact scores":"Final scores");
    byId("map",map?"Show pieces":"Show territory");
    byId("finish",g.scouting?"End scouting":"Back to dashboard");
    visible("again",g.finished);
    byId("summary",g.plague?comparison(g)+(g.topScore===g.plagueScore?" · Plague wins ties.":""):"You "+fmt(scores[0])+" · Crimson "+fmt(scores[1]));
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
  if(game.finalRound && id!==0)return;
  request("move",{kind:id,slot,transform,x:o.x??0,y:o.y??0,targetX:target?.x,targetY:target?.y});
}
$("commit").onclick=()=>{const o=overlay();if(o.valid)move(kind,o)};
$("finish").onclick=()=>game.scouting?request("endScout"):showLobby();
$("again").onclick=()=>start(game.width,game.height,game.plague);
$("map").onclick=()=>{map=!map;render()};
$("tactics").onclick=()=>{
  if(game.finalRound)return;
  const black=game.black?" or black":"";
  const attackable=owner=>owner===-2 || (owner===1 && game.canAttackPlayers);
  const canAttack=game.board.some(attackable);
  const canPierce=game.pierceable.length>0;
  const canShield=game.ids.some((id,i)=>(game.board[i]===0||game.board[i]===-2) && !game.shields.includes(id));
  const targets=game.canAttackPlayers || !game.black?"red"+black:"black";
  const items=[
    [1,"Attack","Remove a "+targets+" piece or break only its shield. Your shape stays.",!canAttack],
    [4,"Pierce shield","Remove both shield and piece. Your shape stays.",!canPierce],
    [2,"Reinforce","Sacrifice your shape to shield a blue"+black+" piece. You keep your next turn.",!canShield],
    [3,"Pass turn","Discard your selected piece.",false],
    [5,"Scout territory","Reveal both scores and the territory map for this turn.",false]
  ];
  const cost=(game.canAttackPlayers?"Against red, Attack skips one turn and Pierce skips two.":openingRule)+
    (game.black?" <strong>Black targets cost no future turns.</strong>":"");
  dialog("Tactics",'<p>Touch an edge of your target. Attacks require an equal or larger shape. '+cost+'</p>'+
    items.map(([id,name,desc,off])=>'<button data-tactic="'+id+'" '+(off?'disabled':'')+'>'+name+'<small>'+desc+'</small></button>').join(""),null);
  document.querySelectorAll("[data-tactic]").forEach(b=>b.onclick=()=>{
    $("modal").close();
    const id=+b.dataset.tactic;
    if(id===1 || id===2 || id===4){kind=id;target=null;configure();drawTray();paint()}
    else {
      cancelPreview();
      const shape=game.tray[slot];
      const cost="Piece "+(slot+1)+" · "+shape.length+(shape.length===1?" tile":" tiles");
      const effect=id===3?"Discard this piece and end your turn.":"Spend this piece and your turn to see exact scores and territory.";
      dialog(id===3?"Pass turn?":"Scout territory?",
        '<div class="row"><canvas id="spentShape" aria-hidden="true"></canvas><div><strong>'+cost+'</strong><p>'+effect+'</p></div></div>',
        labels[id],()=>move(id));
      DuelBoard.shape($("spentShape"),game.singleFallback?shape:piece());
    }
  });
};
new ResizeObserver(()=>{if(inGame){paint();drawTray()}else art()}).observe(document.querySelector("main"));
connect();
