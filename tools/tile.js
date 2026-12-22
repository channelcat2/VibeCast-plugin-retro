// The picture of the tile on VibeCast's home page: ..\VibeCast\tools\tiles\tiles.py tools\tile.js src\tile
// An invented level in big pixels.
SCENES.retro = () => {
  const P = 5, d = dice(6);
  const px = (x, y, w, h, c) => `<rect x="${x * P - 15}" y="${y * P - 10}" width="${w * P}" height="${h * P}" fill="${c}"/>`; // 73 by 48 pixels
  const draw = (x, y, rows, colours) => rows.map((row, j) => [...row].map((c, i) => colours[c] ? px(x + i, y + j, 1, 1, colours[c]) : "").join("")).join("");
  const crisp = s => `<g shape-rendering="crispEdges">${s}</g>`;
  const sky = ["#1d1052", "#2f1a75", "#4a2596", "#6d31b0", "#9a3fbd", "#c94fb8", "#ee6aa6", "#ff9a94"];
  let back = sky.map((c, i) => px(0, i * 5, 74, 6, c)).join("") + px(0, 40, 74, 10, "#ffb58c");
  for (let i = 0; i < 44; i++) back += px(Math.floor(d(73)), Math.floor(d(20)), 1, 1, d() < .3 ? "#ffd1f3" : "#a98be8");
  const r = 11; // A sun with stripes.
  for (let y = -r; y <= r; y++) { const w = Math.round(Math.sqrt(r * r + r - y * y)); if (y > 1 && y % 3 === 0) continue; back += px(52 - w, 19 + y, 2 * w, 1, ["#fff2a8", "#ffe07a", "#ffc05e", "#ff9560", "#ff6f7d"][Math.floor((y + r) / (2 * r + 1) * 5)]); }
  const land = (seed, base, up, c, top) => { const e = dice(seed); let s = "", h = base; for (let x = 0; x < 74; x += 3) { h += Math.round(e(1.500, -1.500)); h = Math.max(base - up, Math.min(base + 2, h)); s += px(x, h, 3, 50 - h, c) + px(x, h, 3, 1, top); } return s; };
  back += land(3, 32, 7, "#6b2f9c", "#8b45b8") + land(9, 37, 4, "#4a2282", "#6733a3");
  let front = "";
  const ground = (x, y, w) => { let s = px(x, y, w, 50 - y, "#7a3b2e") + px(x, y, w, 2, "#46d17a") + px(x, y + 2, w, 1, "#1f8f5a"); for (let i = x; i < x + w; i++) { if ((i * 7) % 5 < 2) s += px(i, y + 3, 1, 1, "#1f8f5a"); if ((i * 11) % 7 === 0) s += px(i, y + 5, 2, 1, "#a05a3c"); if ((i * 5) % 9 === 0) s += px(i, y + 7, 1, 1, "#55261f"); } return s; };
  front += ground(0, 43, 27) + ground(34, 40, 40);
  const coin = ["..yy..", ".ywoo.", ".ywoo.", ".ywoo.", ".ywoo.", "..oo.."], gold = { y: "#ffe26a", w: "#fffbd0", o: "#f2a21e" };
  front += draw(61, 23, coin, gold);
  front += draw(48, 31, ["....r....", "....g....", ".ccccccc.", "cckkkkkcc", "cckykykcc", "cckkkkkcc", ".ccccccc.", "..g...g..", ".ggg.ggg.", "........."], { c: "#4fd3e8", k: "#1b1038", y: "#fff2a8", g: "#b9c3e6", r: "#ff5a6e" });
  front += draw(60, 33, ["..m...m.", "...m.m..", "..mmmmm.", ".mwkmwkm", "mmmmmmmm", "mdmmdmmd", "mmmmmmmm"], { m: "#7be04a", d: "#4fae35", w: "#fff", k: "#1b1038" });
  front += draw(60, 6, ["...wwww...", ".wwwwwwww.", "wwwwwwwwww", ".llllllll."], { w: "#fff", l: "#d9b8f5" }) + draw(35, 10, ["..www..", "wwwwwww", ".lllll."], { w: "#ffe9fb", l: "#c79be8" });
  return { back: crisp(back), front: crisp(front) };
};
