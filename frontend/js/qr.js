/* ===== 5a. QR CODE: makes the code printed on a batch label (no outside library, so the page's security rules stay strict) =====
   Byte mode, error correction level M, versions 1 to 10 (up to 213 characters). The batch label holds a link like
   https://app.example/#trace-BT-20261206-001, far below that limit. Based on the public QR specification (ISO/IEC 18004). */
const QR = (() => {
  const ECC_PER_BLOCK = [0, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26], BLOCKS = [0, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5], MAX_VERSION = 10;
  const EXP = new Uint8Array(512), LOG = new Uint8Array(256);              // arithmetic in GF(256) for the error-correction bytes
  for (let i = 0, x = 1; i < 255; i++) { EXP[i] = x; LOG[x] = i; x <<= 1; if (x & 256) x ^= 0x11d; }
  for (let i = 255; i < 512; i++) EXP[i] = EXP[i - 255];
  const mul = (a, b) => a && b ? EXP[LOG[a] + LOG[b]] : 0;
  const bit = (n, i) => ((n >>> i) & 1) === 1;

  function generator(degree) {
    let g = [1];
    for (let i = 0; i < degree; i++) { const n = new Array(g.length + 1).fill(0); g.forEach((c, j) => { n[j] ^= c; n[j + 1] ^= mul(c, EXP[i]); }); g = n; }
    return g;
  }
  function remainder(data, gen) {
    const rem = new Array(gen.length - 1).fill(0);
    for (const b of data) { const f = b ^ rem.shift(); rem.push(0); for (let i = 0; i < rem.length; i++) rem[i] ^= mul(gen[i + 1], f); }
    return rem;
  }
  const alignPositions = v => {
    if (v === 1) return [];
    const n = Math.floor(v / 7) + 2, size = v * 4 + 17, step = Math.ceil((v * 4 + 4) / (n * 2 - 2)) * 2, out = [6];
    for (let pos = size - 7; out.length < n; pos -= step) out.splice(1, 0, pos);
    return out;
  };
  const rawModules = v => { let r = (16 * v + 128) * v + 64; if (v >= 2) { const n = Math.floor(v / 7) + 2; r -= (25 * n - 10) * n - 55; if (v >= 7) r -= 36; } return r; };
  const dataBytes = v => Math.floor(rawModules(v) / 8) - ECC_PER_BLOCK[v] * BLOCKS[v];

  function matrix(text) {
    const bytes = Array.from(new TextEncoder().encode(String(text)));
    let ver = 1;
    while (4 + (ver < 10 ? 8 : 16) + bytes.length * 8 > dataBytes(ver) * 8) { if (++ver > MAX_VERSION) throw new Error("That text is too long for a QR code."); }
    // 1. bits: mode, length, data, terminator, padding
    const bits = [], put = (v, n) => { for (let i = n - 1; i >= 0; i--) bits.push((v >>> i) & 1); }, cap = dataBytes(ver) * 8;
    put(4, 4); put(bytes.length, ver < 10 ? 8 : 16); bytes.forEach(b => put(b, 8));
    put(0, Math.min(4, cap - bits.length)); while (bits.length % 8) bits.push(0);
    for (let pad = 0xEC; bits.length < cap; pad ^= 0xEC ^ 0x11) put(pad, 8);
    const data = []; for (let i = 0; i < bits.length; i += 8) data.push(parseInt(bits.slice(i, i + 8).join(""), 2));
    // 2. split into blocks, add error correction, interleave
    const nb = BLOCKS[ver], ecl = ECC_PER_BLOCK[ver], raw = Math.floor(rawModules(ver) / 8), shortCount = nb - raw % nb, shortLen = Math.floor(raw / nb), gen = generator(ecl), blocks = [];
    for (let i = 0, k = 0; i < nb; i++) { const len = shortLen - ecl + (i < shortCount ? 0 : 1), d = data.slice(k, k + len); k += len; blocks.push({d, e:remainder(d, gen)}); }
    const out = [];
    for (let i = 0; i <= shortLen - ecl; i++) blocks.forEach(b => { if (i < b.d.length) out.push(b.d[i]); });
    for (let i = 0; i < ecl; i++) blocks.forEach(b => out.push(b.e[i]));
    // 3. draw the fixed patterns
    const size = ver * 4 + 17, mod = Array.from({length:size}, () => new Array(size).fill(false)), fn = Array.from({length:size}, () => new Array(size).fill(false));
    const set = (x, y, dark) => { mod[y][x] = dark; fn[y][x] = true; };
    for (let i = 0; i < size; i++) { set(6, i, i % 2 === 0); set(i, 6, i % 2 === 0); }
    const finder = (cx, cy) => { for (let dy = -4; dy <= 4; dy++) for (let dx = -4; dx <= 4; dx++) { const d = Math.max(Math.abs(dx), Math.abs(dy)), x = cx + dx, y = cy + dy; if (x >= 0 && x < size && y >= 0 && y < size) set(x, y, d !== 2 && d !== 4); } };
    finder(3, 3); finder(size - 4, 3); finder(3, size - 4);
    const ap = alignPositions(ver), last = ap.length - 1;
    ap.forEach((cx, i) => ap.forEach((cy, j) => { if ((i === 0 && j === 0) || (i === 0 && j === last) || (i === last && j === 0)) return; for (let dy = -2; dy <= 2; dy++) for (let dx = -2; dx <= 2; dx++) set(cx + dx, cy + dy, Math.max(Math.abs(dx), Math.abs(dy)) !== 1); }));
    const drawFormat = mask => {   // level M is 00; 5 data bits + 10 error bits, xor 0x5412
      let rem = mask; for (let i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >>> 9) * 0x537);
      const bits15 = ((mask << 10) | rem) ^ 0x5412;
      for (let i = 0; i <= 5; i++) set(8, i, bit(bits15, i));
      set(8, 7, bit(bits15, 6)); set(8, 8, bit(bits15, 7)); set(7, 8, bit(bits15, 8));
      for (let i = 9; i < 15; i++) set(14 - i, 8, bit(bits15, i));
      for (let i = 0; i < 8; i++) set(size - 1 - i, 8, bit(bits15, i));
      for (let i = 8; i < 15; i++) set(8, size - 15 + i, bit(bits15, i));
      set(8, size - 8, true);
    };
    drawFormat(0);
    if (ver >= 7) { let rem = ver; for (let i = 0; i < 12; i++) rem = (rem << 1) ^ ((rem >>> 11) * 0x1F25); const v18 = (ver << 12) | rem; for (let i = 0; i < 18; i++) { const a = size - 11 + i % 3, b = Math.floor(i / 3); set(a, b, bit(v18, i)); set(b, a, bit(v18, i)); } }
    // 4. place the data bits in the zig-zag order
    for (let i = 0, right = size - 1; right >= 1; right -= 2) {
      if (right === 6) right = 5;
      for (let vert = 0; vert < size; vert++) for (let j = 0; j < 2; j++) {
        const x = right - j, y = ((right + 1) & 2) === 0 ? size - 1 - vert : vert;
        if (!fn[y][x] && i < out.length * 8) { mod[y][x] = bit(out[i >>> 3], 7 - (i & 7)); i++; }
      }
    }
    // 5. try the 8 masks, keep the one with the fewest hard-to-scan patterns
    const masks = [(x, y) => (x + y) % 2 === 0, (x, y) => y % 2 === 0, x => x % 3 === 0, (x, y) => (x + y) % 3 === 0, (x, y) => (Math.floor(x / 3) + Math.floor(y / 2)) % 2 === 0,
      (x, y) => x * y % 2 + x * y % 3 === 0, (x, y) => (x * y % 2 + x * y % 3) % 2 === 0, (x, y) => ((x + y) % 2 + x * y % 3) % 2 === 0];
    const apply = m => { for (let y = 0; y < size; y++) for (let x = 0; x < size; x++) if (!fn[y][x] && masks[m](x, y)) mod[y][x] = !mod[y][x]; };
    const penalty = () => {
      let p = 0, dark = 0;
      const line = get => { let run = 1; for (let i = 1; i < size; i++) { if (get(i) === get(i - 1)) { run++; if (run === 5) p += 3; else if (run > 5) p++; } else run = 1; } };
      const finderLike = get => { const s = Array.from({length:size}, (_, i) => get(i) ? "1" : "0").join(""); for (const pat of ["10111010000", "00001011101"]) for (let i = s.indexOf(pat); i >= 0; i = s.indexOf(pat, i + 1)) p += 40; };
      for (let y = 0; y < size; y++) { line(i => mod[y][i]); finderLike(i => mod[y][i]); line(i => mod[i][y]); finderLike(i => mod[i][y]); }
      for (let y = 0; y < size - 1; y++) for (let x = 0; x < size - 1; x++) if (mod[y][x] === mod[y][x + 1] && mod[y][x] === mod[y + 1][x] && mod[y][x] === mod[y + 1][x + 1]) p += 3;
      mod.forEach(r => r.forEach(c => { if (c) dark++; }));
      return p + (Math.ceil(Math.abs(dark * 20 - size * size * 10) / (size * size)) - 1) * 10;
    };
    let best = 0, bestScore = Infinity;
    for (let m = 0; m < 8; m++) { apply(m); drawFormat(m); const s = penalty(); if (s < bestScore) { best = m; bestScore = s; } apply(m); }
    apply(best); drawFormat(best);
    return mod;
  }

  // The code as an SVG string (dark squares merged into runs, so it stays small and crisp when printed).
  function svg(text, {margin = 2, fg = "#000", bg = "#fff", label = "QR code"} = {}) {
    const m = matrix(text), n = m.length, total = n + margin * 2;
    let d = "";
    m.forEach((row, y) => { for (let x = 0; x < n;) { if (!row[x]) { x++; continue; } let e = x; while (e < n && row[e]) e++; d += `M${x + margin} ${y + margin}h${e - x}v1h-${e - x}z`; x = e; } });
    return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${total} ${total}" shape-rendering="crispEdges" role="img" aria-label="${label}"><rect width="${total}" height="${total}" fill="${bg}"/><path d="${d}" fill="${fg}"/></svg>`;
  }
  return {matrix, svg};
})();
