// Checks the colour tokens in src/assets/palette.css against WCAG contrast, in the light and the dark theme.
// Text pairs need 4.5:1, UI parts (borders, focus ring, chart axes, phase marker) need 3:1.
// Run it after changing a colour:   node scripts/check-contrast.mjs
// Exits with 1 if any pair falls short, so it can go in a pre-commit hook or CI later.
import { readFileSync } from 'node:fs'

const css = readFileSync(new URL('../src/assets/palette.css', import.meta.url), 'utf8')

/** The declarations inside the rule that starts with `selector {`. */
function block(selector) {
  const start = css.indexOf(selector)
  if (start < 0) throw new Error(`palette.css has no ${selector}`)
  const open = css.indexOf('{', start)
  let depth = 0
  for (let i = open; i < css.length; i++) {
    if (css[i] === '{') depth++
    else if (css[i] === '}' && --depth === 0) return css.slice(open + 1, i)
  }
  throw new Error(`unclosed ${selector}`)
}
const tokens = (text) =>
  Object.fromEntries([...text.matchAll(/--([\w-]+):\s*([^;]+);/g)].map((m) => [m[1], m[2]]))

const light = tokens(block(':root {'))
const dark = { ...light, ...tokens(block(":root[data-theme='dark'] {")) }

function resolve(theme, name) {
  const value = theme[name]
  if (value === undefined) throw new Error(`unknown token --${name}`)
  const ref = value.trim().match(/^var\(--([\w-]+)\)/)
  return ref ? resolve(theme, ref[1]) : value.split('/*')[0].trim()
}
function rgb(hex) {
  let h = hex.replace('#', '')
  if (h.length === 3) h = [...h].map((c) => c + c).join('')
  if (!/^[0-9a-f]{6}$/i.test(h)) throw new Error(`not a hex colour: ${hex}`)
  return [0, 2, 4].map((i) => parseInt(h.slice(i, i + 2), 16))
}
function luminance([r, g, b]) {
  const ch = (x) => ((x /= 255) <= 0.03928 ? x / 12.92 : ((x + 0.055) / 1.055) ** 2.4)
  return 0.2126 * ch(r) + 0.7152 * ch(g) + 0.0722 * ch(b)
}
function ratio(a, b) {
  const [hi, lo] = [luminance(a), luminance(b)].sort((x, y) => y - x)
  return (hi + 0.05) / (lo + 0.05)
}

const TEXT = 4.5
const UI = 3
const pairs = [
  // Page and cards
  ...[
    'text',
    'text-muted',
    'link',
    'text-accent',
    'text-attention',
    'success-text',
    'trend-up',
    'trend-down',
    'danger-text',
    'error-text',
  ].flatMap((fg) => ['bg', 'surface'].map((bg) => [fg, bg, TEXT])),
  ['text', 'surface-sunken', TEXT],
  ['text-muted', 'surface-sunken', TEXT],
  ['text-faint', 'surface', TEXT],
  ['text', 'highlight-bg', TEXT],
  ['text-muted', 'highlight-bg', TEXT],
  ['link', 'highlight-bg', TEXT],
  ['text-accent', 'highlight-bg', TEXT],
  // Feedback, pills, stat tiles
  ['info-text', 'info-bg', TEXT],
  ['error-text', 'error-bg', TEXT],
  ...['good', 'bad', 'neutral', 'attention'].map((t) => [`tone-${t}-text`, `tone-${t}-bg`, TEXT]),
  ['status-active-text', 'status-active-bg', TEXT],
  ['status-used-text', 'status-used-bg', TEXT],
  ['status-expired-text', 'status-expired-bg', TEXT],
  ['stat-rank-label', 'stat-rank-bg', TEXT],
  ['stat-rank-value', 'stat-rank-bg', TEXT],
  ['stat-rank-sub', 'stat-rank-bg', TEXT],
  ['stat-rank-border', 'surface', UI],
  ['stat-points-text', 'stat-points-bg', TEXT],
  ['inverse-text', 'inverse-bg', TEXT],
  ['inverse-muted', 'inverse-bg', TEXT],
  ['inverse-accent', 'inverse-bg', TEXT],
  ['avatar-text', 'avatar-bg', TEXT],
  ['badge-text', 'badge-bg', TEXT],
  // Buttons
  ['text-on-dark', 'primary', TEXT],
  ['text-on-dark', 'primary-hover', TEXT],
  ['danger-solid-text', 'danger', TEXT],
  ['danger-text', 'danger-hover-bg', TEXT],
  // Header (dark in both themes)
  ['header-text', 'header-bg', TEXT],
  ['header-link', 'header-bg', TEXT],
  ['header-link-active', 'header-bg', TEXT],
  ['header-text-muted', 'header-bg', TEXT],
  // UI parts
  ['border-strong', 'surface', UI],
  ['focus-ring', 'surface', UI],
  ['focus-ring', 'bg', UI],
  ['focus-ring', 'header-bg', UI],
  ['primary-accent', 'bg', UI],
  ['chart-axis', 'surface', UI],
  ['alert-dot', 'header-bg', UI],
  ['header-control-border', 'header-bg', UI],
  ...['done', 'current', 'upcoming'].flatMap((s) =>
    ['surface', 'bg'].map((bg) => [`phase-${s}`, bg, UI]),
  ),
]

let failures = 0
for (const [name, theme] of [
  ['light', light],
  ['dark', dark],
]) {
  for (const [fg, bg, need] of pairs) {
    const r = ratio(rgb(resolve(theme, fg)), rgb(resolve(theme, bg)))
    if (r < need) {
      failures++
      console.log(`${name.padEnd(5)} ${r.toFixed(2)}:1 (needs ${need}:1)  --${fg} on --${bg}`)
    }
  }
}
console.log(`${pairs.length * 2} pairs checked, ${failures} below the bar.`)
process.exit(failures ? 1 : 0)
