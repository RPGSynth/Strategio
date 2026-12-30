// Strategio's board and tray share one little atlas of polished resin tiles.
// Only the canvases passed in by the game and the offscreen stamps are used.
(() => {
  "use strict";
  const layouts = new WeakMap();
  const atlas = new Map();
  const gold = "#ffda88", ivory = "#fff6da", blue = "#159bf8", red = "#f44438";
  const clamp = x => Math.max(0, Math.min(1, x));
  const gauss = (x, w) => 2 ** (-(x * x) / (w * w));
  const smooth = x => { x = clamp(x); return x * x * (3 - 2 * x); };

  function surface(canvas) {
    const w = canvas.clientWidth, h = canvas.clientHeight;
    if (!w || !h) return null;
    const dpr = Math.min(3, window.devicePixelRatio || 1, 3072 / Math.max(w, h));
    const width = Math.round(w * dpr), height = Math.round(h * dpr);
    if (canvas.width !== width) canvas.width = width;
    if (canvas.height !== height) canvas.height = height;
    const ctx = canvas.getContext("2d");
    ctx.setTransform(1, 0, 0, 1, 0, 0);
    ctx.clearRect(0, 0, width, height);
    ctx.imageSmoothingEnabled = true;
    ctx.imageSmoothingQuality = "high";
    return ctx;
  }

  // A top-down counterpart to Resin.hlsl. Bake the rounded edge normals,
  // softbox reflections and clouded pigment once, even on a large board.
  function stamp(seat, variant) {
    const key = seat * 10 + variant;
    if (atlas.has(key)) return atlas.get(key);
    const n = 112;
    const tile = typeof OffscreenCanvas !== "undefined" ?
      new OffscreenCanvas(n, n) : document.createElement("canvas");
    tile.width = tile.height = n;
    const ctx = tile.getContext("2d");
    const image = ctx.createImageData(n, n), pixels = image.data;
    const dye = seat === 0 ? [21, 155, 248] : seat === 1 ? [244, 68, 56] : [4, 5, 6];
    const seed = variant * 2.19 + seat;
    let bits = 37271 + Math.floor(seed * 721);
    for (let j = 0; j < n; j++) {
      for (let i = 0; i < n; i++) {
        const x = (2 * i + 1) / n - 1, y = (2 * j + 1) / n - 1;
        const index = 4 * (j * n + i);
        const qx = Math.abs(x) - .775, qy = Math.abs(y) - .775;
        const u = Math.max(0, qx), v = Math.max(0, qy), r = Math.sqrt(u*u + v*v);
        const d = Math.min(Math.max(qx, qy), 0) + r - .225;
        if (d >= 0) continue;
        const bevel = smooth((d + .167) / .18);
        const nx = .125*x + bevel * (r ? u/r : Number(qx > qy)) * Math.sign(x);
        const ny = .125*y + bevel * (r ? v/r : Number(qy >= qx)) * Math.sign(y);
        const nz = 1 - bevel * .84;
        const norm = 1 / Math.sqrt(nx*nx + ny*ny + nz*nz);
        const facing = nz * norm;
        const rx = 2 * facing * nx * norm, ry = 2 * facing * ny * norm;
        const keyLight = clamp(-.624*rx - .295*ry + .72*(2*facing*facing - 1));
        const angle = x*.48 + y*.76;
        const swirl = Math.sin(6*x + 5*y + seed + Math.sin(11*y - 2*x + seed));
        const light = clamp((-.624*nx - .295*ny + .72*nz) * norm);
        const shift = .035 * Math.sin(seed);
        const cloud = .07 * swirl + .04 * Math.sin(14*x + 4*y + seed);
        const intensity = .44 + .68 * light + cloud - .13 * angle;
        const rim = .13*gauss(d + .158, .042) + .24*gauss(d + .235, .19)*clamp(.6 + angle);
        bits = (Math.imul(bits, 1664525) + 1013904223) >>> 0;
        const fleck = bits / 4294967296;
        const gloss = clamp(
          .27 * gauss(rx + .62 + shift, .098) * gauss(ry + .43, .69)
          + .32 * gauss(ry + .64, .066) * gauss(rx, .56)
          + .65 * keyLight ** 35 + .21 * (1-facing) ** 3
          + .103 * (1 - smooth((y + .32*x - .12*x*x + .6 + shift) / .11)) * (1-bevel)
          + .07 * gauss(angle + .55, .55)
          + gauss(d+.079, .025) * (.17 + .46*clamp(-angle))
          + .34*smooth((fleck-.995)/.005) + .015*(fleck-.5));
        for (let channel = 0; channel < 3; channel++) {
          const tint = dye[channel], deep = tint * tint * .62 / 255;
          const lit = deep + (tint-deep) * intensity + tint * rim + 3 + 2*swirl;
          let face = lit * (1-gloss) + 255 * gloss;
          if (seat === -2) face = .78 * face + (34 + 62 * clamp(-angle)) * gauss(d+.117, .045);
          pixels[index + channel] = face;
        }
        pixels[index + 3] = 255 * clamp(-d * n * .5);
      }
    }
    ctx.putImageData(image, 0, 0);
    atlas.set(key, tile);
    return tile;
  }

  function box(c, x, y, w, h, radius, fill, stroke, weight) {
    c.beginPath();
    if (c.roundRect) c.roundRect(x, y, w, h, radius);
    else {
      c.moveTo(x+radius, y);
      c.arcTo(x+w, y, x+w, y+h, radius);
      c.arcTo(x+w, y+h, x, y+h, radius);
      c.arcTo(x, y+h, x, y, radius);
      c.arcTo(x, y, x+w, y, radius);
      c.closePath();
    }
    if (fill) { c.fillStyle = fill; c.fill(); }
    if (stroke) { c.strokeStyle = stroke; c.lineWidth = weight; c.stroke(); }
  }

  function star(c, x, y, radius) {
    c.beginPath();
    for (let i = 0; i < 8; i++) {
      const a = i * Math.PI / 4, r = i%2 ? radius*.28 : radius;
      c.lineTo(x + r*Math.cos(a), y + r*Math.sin(a));
    }
    c.closePath();
    c.fillStyle = ivory;
    c.fill();
  }

  function shield(c) {
    c.fillStyle = "#071421df";
    c.beginPath();
    c.arc(.5,.5,.34,0,Math.PI*2);
    c.fill();
    c.beginPath();
    c.moveTo(.5,.27);
    c.lineTo(.69,.34);
    c.quadraticCurveTo(.69,.63,.5,.73);
    c.quadraticCurveTo(.31,.63,.31,.34);
    c.closePath();
    c.strokeStyle = gold; c.lineWidth = .055; c.stroke();
    c.beginPath(); c.moveTo(.5,.38); c.lineTo(.5,.61); c.stroke();
  }

  function cross(c, color) {
    c.beginPath();
    c.moveTo(.29,.29); c.lineTo(.71,.71);
    c.moveTo(.29,.71); c.lineTo(.71,.29);
    c.strokeStyle = color; c.lineWidth = .09; c.stroke();
  }

  function jewel(c, seat, variant) {
    box(c, .025, .055, .95, .94, .11, "#040913b8");
    c.drawImage(stamp(seat, variant), .025, .025, .95, .95);
  }

  const territoryColors = [blue, red, "#020407"];
  function territory(c, mask, tile) {
    if (mask && (mask & (mask-1))) {
      // Stripes use the actual tied colors, including a possible three-way tie.
      const colors = territoryColors.filter((_,seat) => mask & (1 << seat));
      box(c, .065, .065, .87, .87, .085, colors[0]);
      c.save(); c.clip();
      const w = .87 / colors.length;
      for (let i=1; i<colors.length; i++) {
        c.fillStyle = colors[i];
        c.fillRect(.065 + i*w, 0, w + .01, 1);
      }
      c.restore();
    } else if (mask) {
      const color = territoryColors[Math.log2(mask)];
      box(c, .065, .065, .87, .87, .085, tile === -1 && mask!==4 ? color+"a8" : color);
      if (tile === -1) star(c, .5, .5, .31);
    } else if (tile >= 0) cross(c, tile === 0 ? blue : red);
  }

  function preview(c, kind, legal, variant, sacrifice=false) {
    const placing = !kind;
    if (placing && legal) {
      c.globalAlpha = sacrifice ? .3 : .68; jewel(c, 0, variant); c.globalAlpha = 1;
    }
    const rim = legal ? (placing && !sacrifice ? "#baffef" : gold) : "#ff9288";
    if (sacrifice && legal) c.setLineDash([.14,.085]);
    box(c, .065, .065, .87, .87, .09, legal ? "#5ffad62b" : "#c82038ab", rim, .077);
    if (sacrifice && legal) c.setLineDash([]);
    if (!legal) cross(c, "#fff");
    else if (kind === 2) shield(c);
    else if (kind === 1 || kind === 4) {
      c.fillStyle = "#071421df";
      c.beginPath(); c.arc(.5, .5, .34, 0, Math.PI*2); c.fill();
      c.beginPath();
      c.moveTo(.32,.68); c.lineTo(.64,.36);
      c.moveTo(.32,.48); c.lineTo(.52,.68);
      c.moveTo(.52,.36); c.lineTo(.64,.36); c.lineTo(.64,.48);
      c.strokeStyle = gold; c.lineWidth = .06; c.stroke();
    }
  }

  function frame(c, cols, rows, pad) {
    const brass = c.createLinearGradient(0, 0, cols, rows);
    ["#ffe0a2", "#ac7340", "#ffda89", "#ae763d", "#ffda89"].forEach((v,i) =>
      brass.addColorStop(i / 4, v));
    function layer(d, color, drop = 0) {
      box(c, -d, -d+drop, cols+d*2, rows+d*2, Math.max(.045,d*.9), color);
    }
    layer(pad, "#50311b", pad*.23);
    layer(pad, "#b3753b", pad*.14);
    layer(pad, brass);
    layer(pad*.8, "#15273c");
    layer(pad*.32, "#a68953");
    layer(pad*.23, "#081423");
    for (const x of [-pad*.56, cols + pad*.56])
      for (const y of [-pad*.56, rows + pad*.56]) star(c, x, y, pad*.38);
  }

  function draw(canvas, state, overlay = {}) {
    const c = surface(canvas);
    if (!c || !state) { layouts.delete(canvas); return; }
    const {width:cols, height:rows, board, ids = [], lastMove} = state;
    const pad = Math.max(.16, Math.min(cols, rows) * .018);
    const unit = Math.min(canvas.width/(cols+2.1*pad), canvas.height/(rows+2.35*pad));
    // Keep the latest move legible at phone overview scale.
    const rim = Math.min(.095, Math.max(.053, 1.15 * canvas.width / canvas.clientWidth / unit));
    const left = (canvas.width - cols*unit)/2, top = (canvas.height - rows*unit)/2 - pad*unit*.115;
    layouts.set(canvas, {cols, rows, unit, left, top});
    const map = overlay?.map && state.territory;
    const growth = new Set(state.lastBlack), shields = new Set(state.shields);
    const converted = new Set(state.lastConversions), broken = new Set(state.lastShieldBreaks);
    const recent = new Set(lastMove?.cells);
    const selected = new Set(overlay?.cells);
    c.setTransform(unit, 0, 0, unit, left, top);
    c.lineJoin = c.lineCap = "round";
    frame(c, cols, rows, pad);
    const wells = ["#314960", "#344c64", "#172b42"].map(color => {
      const fill = c.createLinearGradient(.2, 0, .78, 1);
      fill.addColorStop(0, map ? "#102035" : "#24394e");
      fill.addColorStop(.11, color);
      fill.addColorStop(1, map ? "#112038" : "#2b4259");
      return fill;
    });
    for (let y = 0; y < rows; y++) {
      for (let x = 0; x < cols; x++) {
        const i = y * cols + x, tile = board[i], variant = (x + 2*y) % 3;
        c.setTransform(unit, 0, 0, unit, left + x*unit, top + y*unit);
        if (tile === -2 || (!map && tile >= 0)) {
          jewel(c, tile, variant);
          if (growth.has(i) || recent.has(i) || broken.has(i)) {
            const edge = converted.has(i) ? "#ff9d59" : broken.has(i) ? "#a3f1ff" : tile === -2 ? "#bdcbd9" : ivory;
            box(c, .055, .055, .89, .89, .1, null, edge, rim);
          }
          if (shields.has(ids[i])) shield(c);
        } else {
          box(c, .026, .026, .948, .948, .065, wells[map ? 2 : (x+y)%2], "#78a3c620", .02);
          if (map) territory(c, map[i], tile);
        }
        if (selected.has(i)) preview(c, 0, overlay.fits, variant, overlay.kind===2);
        else if (ids[i] && ids[i]===overlay.targetId) preview(c, overlay.kind, overlay.targetValid, variant);
        else if (overlay.eligible?.has(ids[i])) box(c,.055,.055,.89,.89,.09,null,gold,.06);
      }
    }
  }

  function hit(canvas, event) {
    const layout = layouts.get(canvas);
    if (!layout) return null;
    const {cols, rows, unit, left, top} = layout;
    const pt = event.touches?.[0] || event.changedTouches?.[0] || event;
    const rect = canvas.getBoundingClientRect();
    const x = Math.floor(((pt.clientX-rect.left)*canvas.width/rect.width-left)/unit);
    const y = Math.floor(((pt.clientY-rect.top)*canvas.height/rect.height-top)/unit);
    return x >= 0 && x < cols && y >= 0 && y < rows ? {x, y} : null;
  }

  function shape(canvas, cells, opts = {}) {
    const c = surface(canvas);
    if (!c || !cells?.length) return;
    const xs = cells.map(p => p[0]), ys = cells.map(p => p[1]);
    const x0 = Math.min(...xs), y0 = Math.min(...ys);
    const w = Math.max(...xs) - x0 + 1, h = Math.max(...ys) - y0 + 1;
    const unit = Math.min(.38 * Math.min(canvas.width, canvas.height),
      .95 * canvas.width / w, .95 * canvas.height / h);
    const left = (canvas.width-w*unit)/2, top = (canvas.height-h*unit)/2;
    for (const [x,y] of cells) {
      c.setTransform(unit, 0, 0, unit, left+(x-x0)*unit, top+(y-y0)*unit);
      jewel(c, opts.seat ?? 0, (x-x0+2*(y-y0)) % 3);
    }
  }

  window.DuelBoard = {draw, hit, shape};
})();
