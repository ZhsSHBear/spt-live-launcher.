// Собирает tushonka-panel-sic.css — тему для новой панели (SPT 4.1.7+).
// Запуск: node make-sic-theme.js <папка SPT_Data/wwwroot/SPTarkov.Server.Web>
// Берёт стили панели, вытаскивает только цвета и перекрашивает их в палитру Тушонки.
// Каждое правило получает одинаковую добавку к приоритету, поэтому порядок между ними не меняется.
const fs = require('fs'), path = require('path');
const web = process.argv[2];
const old = fs.readFileSync(path.join(__dirname, 'tushonka-panel.css'), 'utf8').replace(/\r\n/g, '\n');

const A = a => `rgba(var(--tsh-accent-rgb), ${a})`;
const map = {};
const put = (to, ...from) => from.forEach(f => map[f] = to);
put('var(--tsh-text-bright)', '#ececf1', '#fff', '#ffffff', '#f4f4f5', '#f8fafc', '#e5e7eb');
put('var(--tsh-text)', '#c4c4cc', '#d4d4d8');
put('var(--tsh-muted)', '#a1a1aa', '#8b8b94', '#71717a', '#6b6b73');
put('var(--tsh-border)', '#26262c', '#222228', '#1c1c21', '#1f1f23', '#27272a');
put('var(--tsh-border-strong)', '#33333a', '#2e2e35', '#3f3f46');
put('var(--tsh-accent)', '#facc15', '#38bdf8', '#7dd3fc', '#f59e0b');
put('var(--tsh-accent-strong)', '#fde047', '#fde68a', '#bae6fd', '#93c5fd', '#bfdbfe');
put(A(0.10), '#221d0a', '#18150c', '#14120a', '#1a1608', '#1f2937', '#13283b', '#0d1a2a');
put(A(0.16), '#2e260c', '#3f3a1e');
put(A(0.45), '#5c4d12', '#a16207', '#1e3a5f', '#8b8150');

const hex2 = n => Math.max(0, Math.min(255, Math.round(n))).toString(16).padStart(2, '0');
function recolor(c) {
  const k = c.toLowerCase().replace(/\s+/g, '');
  if (map[k]) return map[k];
  let r, g, b, a = null, m;
  if ((m = k.match(/^#([0-9a-f]{3})$/))) [r, g, b] = [...m[1]].map(x => parseInt(x + x, 16));
  else if ((m = k.match(/^#([0-9a-f]{6})$/))) [r, g, b] = [0, 2, 4].map(i => parseInt(m[1].substr(i, 2), 16));
  else if ((m = k.match(/^rgba?\((\d+),(\d+),(\d+)(?:,([\d.]+))?\)$/))) { [r, g, b] = [+m[1], +m[2], +m[3]]; a = m[4] ?? null; }
  else return c;
  // жёлтый и голубой — это акцент панели
  if ((r > 200 && g > 130 && b < 60) || (r < 90 && g > 150 && b > 220)) return A(a ?? 1);
  // серые с синевой — в тёплые; зелёный, красный, оранжевый несут смысл, их не трогаем
  if (Math.max(r, g, b) - Math.min(r, g, b) > 18 || Math.max(r, g, b) === Math.min(r, g, b)) return c;
  const l = (r + g + b) / 3, n = [l, l, l * 0.96];
  return a === null ? '#' + n.map(hex2).join('') : `rgba(${n.map(Math.round).join(', ')}, ${a})`;
}
const COLOR = /#[0-9a-fA-F]{3,8}\b|rgba?\([^()]*\)/g;

function blocks(css) {
  const out = []; let i = 0;
  while (i < css.length) {
    const o = css.indexOf('{', i); if (o < 0) break;
    const semi = css.indexOf(';', i);
    if (semi >= 0 && semi < o && css.slice(i, semi).trim().startsWith('@')) { i = semi + 1; continue; }
    let d = 1, j = o + 1;
    while (j < css.length && d) { if (css[j] === '{') d++; else if (css[j] === '}') d--; j++; }
    out.push([css.slice(i, o).trim(), css.slice(o + 1, j - 1)]); i = j;
  }
  return out;
}
function convert(css) {
  let out = '';
  for (const [sel, body] of blocks(css.replace(/\/\*[\s\S]*?\*\//g, ''))) {
    if (/^@(media|supports)/.test(sel)) { const x = convert(body); if (x) out += `${sel} {\n${x}}\n`; continue; }
    if (sel.startsWith('@') || /(^|,)\s*(html|:root|body)\b/.test(sel) || /\.inv-bg-/.test(sel)) continue;
    const keep = [];
    for (const raw of body.split(/;(?![^(]*\))/)) {
      const p = raw.indexOf(':'); if (p < 0) continue;
      const prop = raw.slice(0, p).trim(), val = raw.slice(p + 1).trim();
      if (!/color|background|border|outline|shadow|fill|stroke|^--/.test(prop) || /radius|width/.test(prop)) continue;
      const v = val.replace(COLOR, recolor);
      // берём и то, что не перекрасилось: такие правила перебивают соседние
      keep.push(`${prop}: ${v};`);
    }
    if (keep.length) out += `${sel.replace(/\s+/g, ' ')} { ${keep.join(' ')} }\n`;
  }
  return out;
}

// общая часть со старой темой: переменные, фон, MudBlazor (на нём сделаны страницы модов)
const head = old.slice(0, old.indexOf('/* Всё ниже'));
const section = name => {
  const s = old.indexOf(`/* ---------- ${name}`); if (s < 0) throw Error('нет раздела ' + name);
  const e = old.indexOf('/* ----------', s + 10);
  return old.slice(s, e < 0 ? old.lastIndexOf('\n}') : e);
};
// широкие селекторы вида [class*="-header"] в новой панели цепляют лишнее
const narrow = css => css.replace(/([^{}]+)\{/g, (m, sel) => {
  const lead = (sel.match(/^(\s*\/\*[\s\S]*?\*\/)*\s*/) || [''])[0];
  const parts = sel.slice(lead.length).split(',').map(s => s.trim()).filter(s => !/\[class[*$]=/.test(s));
  return lead + (parts.length ? parts.join(',\n') : '.tsh-unused') + ' {';
});
const mud = ['кнопки', 'вкладки', 'раскрывающиеся', 'поля ввода', 'таблицы', 'чипы', 'загрузка', 'SAIN'].map(n => narrow(section(n))).join('\n')
  .replace(/\.tsh-unused \{[^}]*\}\n?/g, '');

const sic = `
/* ---------- новая панель: форма и шрифты ---------- */
*, *::before, *::after { border-radius: 0 !important; }
.sic-page { background: transparent; font-family: var(--tsh-body); font-size: 15px; }
.mud-typography, .mud-input, .mud-select, .mud-list-item { font-family: var(--tsh-body) !important; }
h1, h2, h3, .spt-title, .sic-h1, .sic-h2, .sic-link-card-title, .sic-section-title, .sic-stat-label,
.mud-typography-h1, .mud-typography-h2, .mud-typography-h3, .mud-typography-h4, .mud-typography-h5, .mud-typography-h6 {
    font-family: var(--tsh-head) !important; font-weight: 500 !important;
    text-transform: uppercase; letter-spacing: 0.05em !important;
}
h1, h2, h3, .spt-title, .sic-link-card-title { color: var(--tsh-text-bright); }
.sic-section-title, .sic-stat-label, .spt-kicker { color: var(--tsh-accent); letter-spacing: 0.1em !important; }
.sic-btn, .sic-tab, .sic-segment-item, .sic-tag { font-family: var(--tsh-head); font-weight: 500; text-transform: uppercase; letter-spacing: 0.04em; }
.sic-rail-item { font-family: var(--tsh-body); }
.sic-card, .sic-link-card { background: linear-gradient(180deg, #161716 0%, #101111 100%); }
.sic-link-card:hover { border-color: var(--tsh-accent); background: linear-gradient(180deg, #1c1d1b 0%, #121312 100%); }
.sic-link-card-icon { border: 1px solid var(--tsh-border-strong); background: transparent; }
.sic-btn-primary, .sic-btn-primary:hover:not(:disabled) { color: #151512; }
.spt-panel, .spt-card, .mud-paper, .mud-card, .auth-box {
    background: var(--tsh-panel) !important; border: 1px solid var(--tsh-border) !important;
    box-shadow: none !important; backdrop-filter: none !important;
}
`;

const gen = ['css/spt-theme.css', 'css/sic.css', 'SPTushonka.Server.Web.styles.css'].map(f => {
  let css = fs.readFileSync(path.join(web, f), 'utf8').replace(/\r\n/g, '\n');
  css = css.replace(/\/\* >>> tushonka-panel-\w+[\s\S]*?\/\* <<< tushonka-panel-\w+ \*\//g, '');
  return `/* ${f} */\n` + convert(css);
}).join('\n');

const result = head + '/* Файл собран скриптом make-sic-theme.js, руками не править. */\nhtml:not(#tsh) {\n\n' + gen + sic + '\n' + mud.trimEnd()
  + '\n}\n\nhtml, body * { scrollbar-color: #3a3b36 transparent !important; }\n';
const depth = [...result.replace(/"(?:[^"\\]|\\.)*"/g, '""')].reduce((d, c) => d + (c === '{') - (c === '}'), 0);
if (depth) throw Error('скобки не сошлись: ' + depth);
fs.writeFileSync(path.join(__dirname, 'tushonka-panel-sic.css'), result);
console.log('ok', result.length);
