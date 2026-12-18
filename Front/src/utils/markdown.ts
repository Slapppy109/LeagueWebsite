// League rules are imported as Markdown. They only need headings, lists and paragraphs, so this reads those and
// shows anything else (tables, code, images) as plain text. Inline marks (**bold**, `code`, [links](…)) are dropped
// to their words; nothing is ever turned into HTML, so a file can't inject markup into the page.

export type RulesBlock =
  | { kind: 'heading'; text: string }
  | { kind: 'subheading'; text: string }
  | { kind: 'item'; text: string }
  | { kind: 'paragraph'; text: string }

const plain = (s: string) =>
  s
    .replace(/!?\[([^\]]*)\]\([^)]*\)/g, '$1')
    .replace(/\*\*|__|`/g, '')
    .trim()

/** "# A" and "## A" are headings, "### A" and deeper subheadings, "- a" / "* a" / "1. a" list items. */
export function parseRules(markdown: string): RulesBlock[] {
  const blocks: RulesBlock[] = []
  let paragraph: string[] = []
  const flush = () => {
    if (paragraph.length) blocks.push({ kind: 'paragraph', text: plain(paragraph.join(' ')) })
    paragraph = []
  }
  for (const raw of markdown.replace(/\r/g, '').split('\n')) {
    const line = raw.trim()
    let m: RegExpMatchArray | null
    if (!line) flush()
    else if ((m = line.match(/^(#{1,6})\s+(.*)$/))) {
      flush()
      blocks.push({ kind: m[1]!.length <= 2 ? 'heading' : 'subheading', text: plain(m[2]!) })
    } else if ((m = line.match(/^(?:[-*+]|\d+[.)])\s+(.*)$/))) {
      flush()
      blocks.push({ kind: 'item', text: plain(m[1]!) })
    } else paragraph.push(line)
  }
  flush()
  return blocks
}

/** An id for each heading and subheading, by block index ("rule-scoring", then "rule-scoring-2" for a repeat). */
export function headingAnchors(blocks: RulesBlock[]): Map<number, string> {
  const anchors = new Map<number, string>()
  const used = new Set<string>()
  blocks.forEach((b, i) => {
    if (b.kind !== 'heading' && b.kind !== 'subheading') return
    const base =
      'rule-' +
      (b.text
        .toLowerCase()
        .replace(/[^a-z0-9]+/g, '-')
        .replace(/^-|-$/g, '') || 'section')
    let id = base
    for (let n = 2; used.has(id); n++) id = `${base}-${n}`
    used.add(id)
    anchors.set(i, id)
  })
  return anchors
}

const headings = (blocks: RulesBlock[]) =>
  blocks.filter((b) => b.kind === 'heading' || b.kind === 'subheading').map((b) => b.text)

/** "New: No-shows · Removed: Painting", from the sections of the current rules and a new file. */
export function sectionChanges(current: RulesBlock[], next: RulesBlock[]): string {
  const before = headings(current)
  const after = headings(next)
  const added = after.filter((h) => !before.includes(h))
  const removed = before.filter((h) => !after.includes(h))
  const parts = [
    ...(added.length ? [`New: ${added.join(', ')}`] : []),
    ...(removed.length ? [`Removed: ${removed.join(', ')}`] : []),
  ]
  return parts.length ? parts.join(' · ') : 'Same sections as now; the wording may differ'
}
