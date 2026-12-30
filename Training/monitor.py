"""Read-only, loopback-only monitor for a Strategio self-play run."""

import argparse
from collections import deque
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import json
import os
from pathlib import Path
from threading import Lock, Thread
import time


def _read_sample(path):
    """Keep live.json replaceable while the trainer publishes its next sample."""
    if os.name != "nt":
        return path.read_bytes()

    import ctypes
    import msvcrt
    from ctypes import wintypes as w

    create = ctypes.WinDLL("kernel32", use_last_error=True).CreateFileW
    create.argtypes = [w.LPCWSTR, w.DWORD, w.DWORD, w.LPVOID, w.DWORD, w.DWORD, w.HANDLE]
    create.restype = w.HANDLE
    # GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, OPEN_EXISTING
    handle = create(str(path), 0x80000000, 7, None, 3, 0, None)
    if handle == w.HANDLE(-1).value:
        raise ctypes.WinError(ctypes.get_last_error())
    with os.fdopen(msvcrt.open_osfhandle(handle, os.O_RDONLY | os.O_BINARY), "rb") as f:
        return f.read()


class _Run:
    """Tail the log only while someone's watching, without holding open files."""

    def __init__(self, path):
        self.path = Path(path)
        self.lock = Lock()
        self.rows = deque(maxlen=200)
        self.challenges = deque(maxlen=200)
        self.cursor = 0
        self.modified = None
        self.rules = None
        self.mode = None

    def _tail(self):
        with (self.path / "metrics.jsonl").open("rb") as f:
            stat = os.fstat(f.fileno())
            if stat.st_size < self.cursor:
                self.rows.clear()
                self.challenges.clear()
                self.cursor = 0
            # Bound work when attaching to a long-running experiment.
            f.seek(max(self.cursor, stat.st_size - 1024 * 1024))
            if f.tell() > self.cursor:
                f.readline()
            while f.tell() < stat.st_size:
                line = f.readline()
                if not line.endswith(b"\n"):
                    break  # The writer has not yet finished this record.
                self.cursor = f.tell()
                try:
                    row = json.loads(line, parse_constant=lambda _: None)
                except (ValueError, UnicodeError):
                    continue
                if isinstance(row, dict) and "step" in row:
                    # Checkpoints retain lifetime counters. Start a new window
                    # when the self-play policy changes, even under the same
                    # game rules. Paired championship results remain comparable.
                    rules = row.get("game_rules", row.get("eval_rules"))
                    mode = (row.get("training_mode"), row.get("search_every", 1))
                    if rules != self.rules or mode != self.mode or (self.rows and row["step"] < self.rows[-1]["step"]):
                        self.rows.clear()
                        self.mode = mode
                    if rules != self.rules:
                        self.challenges.clear()
                        self.rules = rules
                    self.rows.append(row)
                    # The trainer repeats the last result on each progress row.
                    # Keep one point per paired challenge. Earlier benchmarks
                    # used a different opponent and cannot be compared.
                    if (row.get("eval_kind") == "head_to_head" and row.get("eval_games")
                            and row.get("eval_step") is not None and row.get("eval_opponent") is not None):
                        step = row["eval_step"]
                        if not self.challenges or step != self.challenges[-1]["step"]:
                            result = {k: v for k, v in row.items() if k.startswith("eval_")}
                            self.challenges.append(dict(result, step=step, best_step=row.get("best_step")))
            self.modified = stat.st_mtime

    def snapshot(self):
        with self.lock:
            try:
                self._tail()
            except OSError:
                pass
            try:
                sample = json.loads(_read_sample(self.path / "live.json"), parse_constant=lambda _: None)
            except (OSError, ValueError):
                sample = None
            age = max(0, time.time() - self.modified) if self.modified else None
            recent = {}
            if self.rows:
                first, last = self.rows[0], self.rows[-1]
                for key in ("seat0_wins", "seat1_wins", "plague_wins", "ties", "classic_games", "plague_games",
                            "moves", "searched_moves", "games", "labelled_games"):
                    recent[key] = last.get(key, 0) - first.get(key, 0)
            evaluation = self.challenges[-1].get("eval_win") if self.challenges else None
            return json.dumps(dict(rows=list(self.rows), sample=sample, age=age, challenges=list(self.challenges),
                                   evaluation=evaluation, recent=recent), separators=(",", ":")).encode()


def start(run: Path, port: int = 8756):
    """Start the dashboard in a daemon thread. Pass port 0 for an available port."""
    state = _Run(run)

    class Handler(BaseHTTPRequestHandler):
        def log_message(self, *_):
            pass

        def do_GET(self):
            route = self.path.partition("?")[0]
            if route == "/":
                body, mime = _PAGE, "text/html"
            elif route == "/state":
                body, mime = state.snapshot(), "application/json"
            else:
                self.send_error(404)
                return
            try:
                self.send_response(200)
                self.send_header("Content-Type", mime + "; charset=utf-8")
                self.send_header("Content-Length", str(len(body)))
                self.send_header("Cache-Control", "no-store")
                self.send_header("X-Content-Type-Options", "nosniff")
                self.send_header("Content-Security-Policy",
                                 "default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; "
                                 "connect-src 'self'; img-src data:; frame-ancestors 'none'")
                self.end_headers()
                self.wfile.write(body)
            except ConnectionError:
                pass

    server = ThreadingHTTPServer(("127.0.0.1", port), Handler)
    Thread(target=server.serve_forever, name="strategio-monitor", daemon=True).start()
    return server


_PAGE = r"""<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>Strategio · Self-play</title><link rel="icon" href="data:,">
<style>
:root{color-scheme:dark;--text:#fff7e9;--gold:#f5c777;--muted:#a9bbcf;--line:#314861;
 --blue:#159bf8;--red:#f44438;--black:#050709;--mint:#47ded0}
*{box-sizing:border-box}
body{margin:0;color:var(--text);background:radial-gradient(ellipse at 30% 20%,#193550,#080f1e 74%) fixed;
 font:15px/1.4 "Segoe UI",sans-serif;font-variant-numeric:tabular-nums}
main{width:min(1210px,94%);margin:0 auto;padding:24px 0}
header,.row,.keys,.status,.title,footer{display:flex;align-items:center;gap:12px}
header,.row,footer{justify-content:space-between}
h1,h2{font:normal 29px/1.1 Georgia,serif;margin:0;letter-spacing:-.7px}
h1{font-size:clamp(34px,4vw,48px);letter-spacing:-2px}
.tag,dt,footer{color:var(--muted);font-size:13px}
.tag{font-weight:600;letter-spacing:2px;text-transform:uppercase;color:var(--gold)}
.title .tag{border-left:1px solid #967749;padding-left:16px;margin-left:4px}
.status{color:var(--muted);font-size:14px;gap:9px}
#state{display:flex;align-items:center;gap:8px;color:var(--gold)}
#state:before{content:"";width:8px;height:8px;border-radius:50%;background:currentColor}
#state[data-state="running"]{color:var(--mint)}
#state[data-state="running"]:before{box-shadow:0 0 11px #47ded0}
.layout{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:20px;margin-top:22px}
section{background:linear-gradient(145deg,#172e47,#0f1f34);border:1px solid var(--line);border-radius:18px;
 padding:22px;box-shadow:0 12px 30px #03081635;min-width:0}
.left,.match{display:flex;flex-direction:column}
.left{gap:16px;min-width:0}.match{flex:1;border-color:#967749}
.match .tag{letter-spacing:1px;white-space:nowrap;font-size:12px}
.board{position:relative;min-height:320px;flex:1;margin:18px 0;background:#081628;border-radius:10px}
canvas{position:absolute;width:100%;height:100%;inset:0}
.empty{display:grid;place-items:center;position:absolute;inset:0;color:var(--muted)}
[hidden]{display:none!important}
.stats{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));margin:0;gap:8px}
.stats div{padding:0 12px;border-right:1px solid var(--line)}
.stats div:first-child{padding-left:0}.stats div:last-child{padding-right:0;border:none}
dt{display:flex;align-items:center;gap:8px}dd{margin:2px 0 0;font-weight:600;font-size:clamp(19px,2.1vw,30px);
 line-height:1.28;letter-spacing:-.6px}
.stats small{color:var(--muted);display:block;font-size:13px}
#games_avg{color:var(--mint);font-weight:600}
.gem{display:inline-block;width:14px;height:14px;border:1px solid #ffffff44;border-radius:3px;
 background:linear-gradient(160deg,#ffffff33,transparent 50%),var(--tile);box-shadow:inset 0 -2px 3px #0004}
.sub{color:var(--muted);font-size:14px;margin-top:16px}
.right{display:grid;gap:16px;min-width:0}
.trend{flex:1}.trend .row{margin-bottom:10px}
select{font:inherit;color:var(--gold);background:#102038;padding:7px 10px;border:1px solid #49627b;border-radius:7px}
.plot{position:relative;min-height:155px}
svg{width:100%;display:block}
#readout{font-weight:600;color:var(--gold)}
#loss{color:var(--muted);font-size:13px}
.strip{display:flex;overflow:hidden;border-radius:4px;background:#344b63;height:12px;margin:17px 0}
.strip i{background:var(--tile)}
.keys{display:grid;grid-template-columns:repeat(4,1fr);margin:0;gap:4px}
.keys dd{font-size:21px}
.small{font-size:13px;color:var(--muted)}
.mode{flex-wrap:wrap;gap:6px;margin-bottom:12px}
#search{color:var(--mint);font-weight:600}
#coverage{margin-top:5px}
.arena .row{flex-wrap:wrap}
.arena .keys{margin:14px 0}
#champion{color:var(--gold);font-weight:600}
#decision{color:var(--gold);font-weight:600}
#decision[data-promoted="true"]{color:var(--mint)}
#pair{margin-top:9px}
#eval{font-size:14px}
footer{margin-top:20px;padding:0 3px;flex-wrap:wrap}
@media(max-width:940px){.layout{grid-template-columns:1fr}main{max-width:640px}.board{height:min(75vw,480px);flex:none}
 .title .tag{font-size:11px;letter-spacing:1px}.stats div{padding:0 5px}}
@media(max-width:520px){header,.row,.title,footer{gap:6px;flex-wrap:wrap}.title .tag{padding-left:9px}
 main{padding:16px 0}.layout,.right{margin-top:12px;gap:12px}.right{margin-top:0}
 section{padding:15px}h2{font-size:24px}.keys dt,.stats dt,.stats small{font-size:12px;gap:5px}
 .keys dd{font-size:18px}.gem{width:11px;height:11px}select{font-size:13px}.board{min-height:240px}}
</style></head>
<body><main>
<header><div class="title"><h1>Strategio</h1><span class="tag" id="method">Self-play</span></div>
<div class="status"><span id="state">Waiting for trainer</span><span id="elapsed"></span></div></header>
<div class="layout">
<div class="left">
<section class="match">
<div class="row"><h2>Sampled board</h2><span class="tag" id="size"></span></div>
<div class="board"><canvas id="board" role="img" aria-label="Sampled match"></canvas>
<span class="empty" id="noBoard">Waiting for a position</span></div>
<dl class="stats">
<div style="--tile:var(--blue)"><dt><i class="gem"></i>Azure</dt><dd id="a">—</dd></div>
<div style="--tile:var(--red)"><dt><i class="gem"></i>Crimson</dt><dd id="b">—</dd></div>
<div style="--tile:var(--black)"><dt><i class="gem"></i>Plague</dt><dd id="p">—</dd></div>
</dl><div class="row sub"><span id="turn">Turn —</span><span id="seat">1 vs 1</span></div>
</section>
<section class="arena">
<div class="row"><h2>Head-to-head</h2><span id="champion"></span></div>
<div id="pair" class="small">Waiting for the first challenge</div>
<div id="result" hidden>
<dl class="keys">
<div><dt>Challenger</dt><dd id="eval_wins">—</dd></div>
<div><dt>Champion</dt><dd id="eval_losses">—</dd></div>
<div><dt>Shared</dt><dd id="eval_ties">—</dd></div>
<div title="Both AIs lost to the Plague"><dt>Plague</dt><dd id="eval_plague_losses">—</dd></div>
</dl>
<div class="row"><span id="eval"></span><span id="decision"></span></div>
</div>
</section></div>
<div class="right">
<section>
<div class="row mode"><span id="search">Waiting for search settings</span><span class="small">Lifetime totals</span></div>
<dl class="stats">
<div><dt>Games</dt><dd id="games">—</dd><small id="games_s">Games/s</small><small id="games_avg"></small></div>
<div><dt>Moves</dt><dd id="moves">—</dd><small id="moves_s">Moves/s</small>
<small id="searched_moves_s" title="Moves with a full tree search each second"></small></div>
<div><dt>Updates</dt><dd id="step">—</dd><small id="updates_s">Updates/s</small><small id="nodes_s"></small></div>
</dl></section>
<section class="trend">
<div class="row"><h2>Training</h2>
<select id="metric" aria-label="Metric history">
<option value="eval_win">Challenger win rate</option><option value="best_step">Champion step</option>
<option value="moves_s" selected>Moves / second</option><option value="games_s">Games / second</option>
<option value="searched_moves_s">Searched moves / second</option><option value="updates_s">Updates / second</option>
<option value="nodes_s">Nodes / second</option><option value="policy_loss">Policy loss</option>
<option value="value_loss">Value loss</option><option value="entropy">Policy entropy</option></select></div>
<div class="plot"><svg id="chart" viewBox="0 0 500 158" role="img" aria-label="Training metric history"></svg>
<span id="noChart" class="empty">Waiting for metrics</span></div>
<div class="row"><span id="loss">Recent updates</span><span id="readout"></span></div>
</section>
<section><div class="row"><h2>Recent outcomes</h2><span class="small">Self-play</span></div>
<div class="strip" aria-hidden="true"><i style="--tile:var(--blue)"></i><i style="--tile:var(--red)"></i>
<i style="--tile:var(--black)"></i><i style="--tile:var(--gold)"></i></div>
<dl class="keys">
<div style="--tile:var(--blue)"><dt><i class="gem"></i>Azure</dt><dd id="seat0_wins">—</dd></div>
<div style="--tile:var(--red)"><dt><i class="gem"></i>Crimson</dt><dd id="seat1_wins">—</dd></div>
<div style="--tile:var(--black)"><dt><i class="gem"></i>Plague</dt><dd id="plague_wins">—</dd></div>
<div style="--tile:var(--gold)"><dt><i class="gem"></i>Shared</dt><dd id="ties">—</dd></div>
</dl>
<div id="mix" class="sub">Classic and Plague games</div>
<div id="coverage" class="small"></div>
</section></div></div>
<footer><span id="config">Local training monitor</span><span id="updated"></span></footer>
</main>
<script>
"use strict";
const $ = id => document.getElementById(id);
const set = (id,text) => { $(id).textContent = text; };
const fmt = (n, digits=1) => Number.isFinite(n) ? n.toLocaleString("en-US",{maximumFractionDigits:digits}) : "—";
const count = n => n >= 1e7 ? (n/1e6).toFixed(2)+"M" : fmt(n,0);
const duration = n => [Math.floor(n/3600), Math.floor(n/60)%60, Math.floor(n)%60].map(x=>String(x).padStart(2,"0")).join(":");
let rows=[], rates=[], challenges=[], sample=null;

function showChallenge(last) {
  const c=challenges.at(-1);
  const champion=last?.eval_kind==="head_to_head" ? last.best_step : c?.best_step;
  set("champion",Number.isFinite(champion)?"Current champion · Step "+fmt(champion):"");
  $("result").hidden=!c;
  if(!c){set("pair","Waiting for the first challenge");return}
  set("pair","Challenger "+fmt(c.eval_step)+" vs champion "+fmt(c.eval_opponent)+" · "+fmt(c.eval_games)+" games with seats swapped");
  for(const key of ["eval_wins","eval_losses","eval_ties","eval_plague_losses"])set(key,fmt(c[key]));
  set("eval",Number.isFinite(c.eval_win) ? "Challenger won "+fmt(100*c.eval_win)+"% of decisive games" : "No decisive games");
  set("decision",c.eval_promoted?"Challenger promoted":"Champion held");
  $("decision").dataset.promoted=String(!!c.eval_promoted);
}

// Rate charts and averages start at this launch's first record, which
// has zero moves per second. Championship history spans launches.
function currentRates(history) {
  let first=history.length-1;
  while(first>0) {
    const r=history[first], prev=history[first-1];
    if((prev.status && prev.status!=="running") || r.moves_s===0 || r.step<=prev.step ||
       r.elapsed<=prev.elapsed || r.games<prev.games || r.moves<prev.moves ||
       r.training_mode!==prev.training_mode || (r.search_every??1)!==(prev.search_every??1) ||
       !!r.pipeline!==!!prev.pipeline ||
       r.sims!==prev.sims || r.actors!==prev.actors)break;
    first--;
  }
  return history.slice(first).map((r,i)=>{
    const prev=history[first+i-1];
    // Older logs searched every move and recorded only the cumulative update count.
    const updates=i>0 ? (r.updates-prev.updates)/(r.elapsed-prev.elapsed) : null;
    return {...r,updates_s:r.updates_s??updates,searched_moves_s:r.searched_moves_s??((r.search_every??1)===1?r.moves_s:null)};
  });
}
function gamesAverage() {
  if(rates.length<2)return "";
  const last=rates.at(-1), start=Math.max(last.elapsed-30,rates[0].elapsed);
  const seconds=last.elapsed-start;
  if(!(seconds>0))return "";
  // Interpolate the count at the window boundary. Benchmark pauses and
  // other long batches must carry their full weight in elapsed seconds.
  let i=1;
  while(i<rates.length-1 && rates[i].elapsed<start)i++;
  const a=rates[i-1], b=rates[i];
  const count=a.games+(b.games-a.games)*(start-a.elapsed)/(b.elapsed-a.elapsed);
  const avg=(last.games-count)/seconds;
  return Number.isFinite(avg) ? fmt(avg)+" games/s · "+(seconds>=29.99?"30s avg":"since start") : "";
}
function showRates(live) {
  const r=live && rates.at(-1)?.moves_s>0 ? rates.at(-1) : {};
  for(const [key,label] of [["games_s"," games/s"],["moves_s"," moves/s"],["updates_s"," updates/s"],
                           ["searched_moves_s"," searched/s"],["nodes_s"," nodes/s"]])
    set(key,fmt(r[key])+label);
  set("games_avg",live?gamesAverage():"");
}

function drawBoard() {
  const c=$("board"), dpr=Math.min(2,window.devicePixelRatio || 1);
  c.width=Math.floor(c.clientWidth*dpr); c.height=Math.floor(c.clientHeight*dpr);
  const s=sample;
  $("noBoard").hidden=!!s;
  if(!s || !c.width || !c.height)return;
  const ctx=c.getContext("2d"), w=s.width, h=s.height;
  const side=Math.min((c.width-24*dpr)/w,(c.height-24*dpr)/h);
  if(side<=0)return;
  const left=(c.width-w*side)/2, top=(c.height-h*side)/2, gap=Math.max(1,side*.055);
  ctx.lineWidth=2*dpr;ctx.strokeStyle="#d6a960";
  ctx.strokeRect(left-dpr*4,top-dpr*4,w*side+8*dpr,h*side+8*dpr);
  // Rasterize each tile once per board so a 64 by 64 sample stays inexpensive.
  const tiles=[["#37383b","#080a0d","#020304"],["#34516a","#304960","#233950"],
               ["#63ceff","#159bf8","#0069bb"],["#ff927a","#f44438","#ba241f"]].map((palette,i)=>{
    const tile=document.createElement("canvas"), n=tile.width=tile.height=Math.ceil(side);
    const g=tile.getContext("2d"), fill=g.createLinearGradient(0,0,n*.32,n);
    palette.forEach((v,k)=>fill.addColorStop(k/2,v));
    g.beginPath(); g.roundRect(0,0,n,n,n*.1); g.fillStyle=fill; g.fill();
    if(i!==1){
      g.lineWidth=Math.max(1,n*.035);g.strokeStyle=i===0?"#a4abb4":"#ffffffaa";g.stroke();
      g.beginPath();g.moveTo(n*.12,n*.17);g.lineTo(n*.74,n*.09);g.lineTo(n*.09,n*.34);
      g.fillStyle=i===0?"#ffffff1a":"#ffffff55";g.fill();
    }
    return tile;
  });
  s.board.forEach((v,k)=>ctx.drawImage(tiles[v+2],left+k%w*side+gap/2,top+Math.floor(k/w)*side+gap/2,side-gap,side-gap));
}
function showSample(s) {
  if(!s || !Array.isArray(s.board) || s.board.length!==s.width*s.height || !s.scores)return;
  sample=s;
  set("size",s.width+" × "+s.height+" · Plague "+(s.plague?"on":"off"));
  set("a",fmt(s.scores[0],2));set("b",fmt(s.scores[1],2));set("p",s.plague?fmt(s.plagueScore??s.black,2):"Off");
  set("turn","Turn "+fmt(s.turn)+" / "+fmt(s.total));
  set("seat",s.turn>=s.total?"Finished":(s.seat===0?"Azure":"Crimson")+" to play");
  $("board").setAttribute("aria-label",$("size").textContent+", "+$("turn").textContent);
  drawBoard();
}
function plot() {
  const key=$("metric").value, percent=key==="eval_win", arena=percent || key==="best_step";
  const source=arena?challenges:key.endsWith("_s")?rates.filter(r=>r.moves_s!==0):rows;
  const data=source.filter(r=>Number.isFinite(r[key])&&Number.isFinite(r.step));
  set("noChart",arena?(percent && challenges.length?"No decisive games":"Waiting for the first challenge"):"Waiting for metrics");
  $("noChart").hidden=data.length>0;
  if(!data.length){$("chart").replaceChildren();set("readout","");return}
  const values=data.map(r=>r[key]), a=data[0].step, b=data.at(-1).step;
  const min=Math.min(...values),max=Math.max(...values),pad=(max-min)*.09 || Math.abs(max)*.1 || 1;
  const lo=percent?0:Math.max(0,min-pad), hi=percent?1:max+pad;
  const points=data.map(r=>[64+(r.step-a)/Math.max(1,b-a)*426,12+114*(hi-r[key])/(hi-lo)]);
  const [x,y]=points.at(-1);
  const ticks=percent?4:3;
  const labels=Array.from({length:ticks+1},(_,i)=>{
    const y=12+i*114/ticks, value=hi-(hi-lo)*i/ticks;
    return '<path d="M64 '+y+'H490" stroke="#30455b"/><text x="54" text-anchor="end" y="'+(y+4)+'">'+
      (percent?fmt(100*value)+"%":fmt(value,hi>=100?0:3))+'</text>';
  }).join("");
  // All dynamic SVG values are derived from finite numbers.
  $("chart").innerHTML='<defs><linearGradient id="wash" x1="0" x2="0" y1="0" y2="1">'+
    '<stop stop-color="#f5c777" stop-opacity=".27"/><stop offset="1" stop-color="#f5c777" stop-opacity=".01"/>'+
    '</linearGradient></defs><g fill="#a9bbcf" font-size="12">'+labels+
    '<text x="64" y="151">Step '+fmt(a)+'</text><text x="490" y="151" text-anchor="end">'+fmt(b)+'</text></g>'+
    '<path d="M64 126L'+points.join(" ")+'L'+x+' 126Z" fill="url(#wash)"/>'+
    '<polyline fill="none" stroke="#f5c777" stroke-width="2" points="'+points.join(" ")+'"/>'+
    '<circle cx="'+x+'" cy="'+y+'" r="3.5" fill="#ffe6ad"/>';
  set("readout",percent?(Number.isFinite(challenges.at(-1).eval_win)?fmt(values.at(-1)*100)+"%":"No decisive games"):
    fmt(values.at(-1),key.endsWith("_s")?1:4));
}
function display(state) {
  rows=state.rows;
  rates=currentRates(rows);
  challenges=state.challenges??[];
  const r=rows.at(-1);
  showChallenge(r); showSample(state.sample); plot();
  const status=!r?"waiting":r.status==="running" && state.age>90?"stale":r.status;
  set("state",({running:"Training",complete:"Complete",stopped:"Stopped",stale:"Awaiting update",waiting:"Waiting for trainer"})[status] || status);
  $("state").dataset.state=status;
  showRates(status==="running");
  if(!r)return;
  set("elapsed",duration(r.elapsed||0));
  for(const key of ["games","moves"])set(key,count(r[key]));
  set("step",count(r.updates));
  set("loss","Policy loss "+fmt(r.policy_loss,3)+"  ·  Value loss "+fmt(r.value_loss,3));
  const recent=state.recent;
  ["seat0_wins","seat1_wins","plague_wins","ties"].forEach((key,i)=>{
    set(key,count(recent[key]));document.querySelectorAll(".strip i")[i].style.flex=String(recent[key]||0);
  });
  set("mix",fmt(recent.classic_games)+" classic  ·  "+fmt(recent.plague_games)+" with Plague"+
    (recent.plague_games?"  ·  "+fmt(recent.plague_wins*100/recent.plague_games)+"% Plague wins":""));
  const full=r.training_mode==="alphago_zero";
  set("method",full?"AlphaGo Zero · Self-play":"Self-play");
  set("coverage",full && recent.moves ?
    fmt(recent.searched_moves)+" of "+fmt(recent.moves)+" decisions searched"+
    (recent.games?"  ·  "+fmt(recent.labelled_games)+" of "+fmt(recent.games)+" games labelled":"") : "");
  const config=[r.device,fmt(r.actors)+" actors"];
  if(r.pipeline)config.push("Pipelined");
  if(full)config.push(Number.isFinite(r.self_play_step)?
    "Champion at step "+fmt(r.self_play_step)+" plays both sides":"Learner plays both sides");
  const sims=fmt(r.sims)+(r.sims===1?" simulation":" simulations");
  if(r.search_every>1)set("search",sims+" · ≈ 1 in "+fmt(r.search_every)+" moves searched");
  else set("search","Full search · "+sims+" per new decision");
  set("config",config.join("   ·   "));
  set("updated",r.utc?"Updated "+new Date(r.utc).toLocaleTimeString():"");
}
async function poll(){
  if(!document.hidden){
    try {
      const response=await fetch("/state",{cache:"no-store"});
      if(!response.ok)throw Error();
      display(await response.json());
    } catch {
      showRates(false);
      set("state","Reconnecting");$("state").dataset.state="offline";
    }
  }
  setTimeout(poll,1600);
}
$("metric").addEventListener("change",plot);
new ResizeObserver(drawBoard).observe($("board").parentElement);
poll();
</script></body></html>""".encode("utf-8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--run", type=Path, required=True)
    parser.add_argument("--port", type=int, default=8756)
    args = parser.parse_args()
    httpd = start(args.run, args.port)
    print(f"Strategio monitor at http://127.0.0.1:{httpd.server_address[1]}/", flush=True)
    try:
        while True:
            time.sleep(3600)
    except KeyboardInterrupt:
        httpd.shutdown()
        httpd.server_close()
