# Design direction: the campaign ledger

The league site is a weekly tool, not a showcase. People open it, enter or confirm a result, see where they stand,
and leave, mostly on a phone right after a game. Everything here serves that.

## The job, in scan order
1. **Is something waiting for me?** The bell's red dot, "Result to confirm", "Next up".
2. **Where do I stand?** Rank and league points first, then record and Elo.
3. **Who's next, and by when?** Opponent, their army, the round's "play by" date.

## Tone
Practical, dense and warm, like a well-kept campaign record that's been on the table all season. Not a SaaS
dashboard, not a grimdark fan page. No decoration: no gradients, blobs, textures or skulls. The game shows up
in the type, the palette and the growth phases, not in ornaments.

## Type
- **Display: Barlow Condensed** 600/700, self-hosted in `src/assets/fonts` (SIL OFL, licence alongside), declared in
  `league.css`, token `--font-display`. Used for `h1`, `h2`, the brand, stat numbers (`.stat .value`), rank
  numbers (`.rank-num`) and anything given `.display`.
- **Body: the system font** (`--font-body`) for everything else: text, tables, forms, buttons, pills.
- The display face runs narrow, so give it more size than body text would need (card titles 1.25rem, section
  headings 1.35rem, stat numbers 1.65–1.75rem). Small grey helper text inside a heading must set
  `font-family: var(--font-body)`.
- Numbers always use `font-variant-numeric: tabular-nums`.

## Colour
Palette and contrast notes are in `src/assets/palette.css`. Components use semantic tokens, not the raw scales,
so the dark theme is decided in one place.

| Token group | Use |
|---|---|
| `--bg`, `--surface`, `--surface-sunken`, `--border*` | page, cards, wells, lines |
| `--text`, `--text-muted` | text |
| `--primary*`, `--accent*`, `--secondary` | buttons, highlights, active nav |
| `--tone-good/bad/neutral/attention-*` | every pill and result (see below) |
| `--trend-up`, `--trend-down` | Elo and points going up or down |
| `--stat-rank-*`, `--stat-points-*` | the two highlighted stat tiles |
| `--highlight-bg` | your own row, game or card; the current phase band on the Elo chart |
| `--text-accent`, `--text-attention`, `--text-faint` | small kicker labels; "time left"; finished leagues in the switcher |
| `--inverse-*` | dark-on-light surfaces (the Elo tooltip, the rank tile) |
| `--avatar-*`, `--badge-*`, `--alert-dot` | initials, the Admin badge, the bell's red dot |
| `--chart-grid`, `--chart-axis` | chart lines |
| `--header-*` | the header, which is dark in both themes |
| `--danger*` | delete buttons on the Admin page |
| `--phase-done/current/upcoming` | the phase marker |
| `--skeleton`, `--skeleton-shine` | loading placeholders |
| `--shadow-raised`, `--shadow-pop`, `--backdrop` | depth: selected segment, menus and tooltips, dimmed page |
| `--page-title-size`, `--page-title-size-phone` | page titles (`h1`) |

Components don't use the raw scales (`--rust-500` …) or `:root[data-theme='dark']` overrides; a colour that
needs a dark version gets a token here instead.

Pills: one set of tones, two class families that share them.

| Tone | Classes | Means |
|---|---|---|
| good | `.pill-win` `.result-win` | win, accepted, unlocked, active |
| bad | `.pill-loss` `.result-loss` | loss, disputed |
| neutral | `.pill-draw` `.result-draw` | draw, expired, no-show |
| attention | `.pill-warn` `.result-default` | win by default, awaiting confirmation, manager |

## Recurring patterns
- **Stat tiles** in the order Rank, League points, Record, Elo. Rank and League points are the highlighted pair.
- **Armies** as "faction · force disposition" (`armyLine` in `utils/format.ts`).
- **Phase marker** (`components/PhaseSteps.vue`): the league's structure (500 / 1000 / 1500 / 2000) as one segment per
  phase: played in rust, the current one in the accent, upcoming ones empty. Labelled with the points limits when the
  page has the league's phases (Matches), a bare bar where it doesn't or space is tight (player card, My leagues).
- **Motion** only for state changes: a confirmed result moving into history, the bell's dot clearing. Nothing else
  animates, and `prefers-reduced-motion` turns it off.

## Layout and touch
- Targets: **390×844** (phone) and **1440×900** (desktop), the same as the design canvas.
- Phones (≤720px): sticky header, ☰ menu, ~44px tap areas (`.hit`), pop-ups rise from the bottom, compact player card.
- No cards inside cards. Long names wrap (`overflow-wrap: anywhere`); stat tiles keep a fixed grid.

## Loading
`components/PageSkeleton.vue` draws grey placeholders in the shape of the page (`layout="player" | "players" |
"matches" | "leagues" | "admin" | "invites"`), at about its final height, so nothing jumps when the data arrives. A
list that loads inside a card or panel already on screen (the Invites list, the bell) uses `layout="rows"` with a
`count`. It stays hidden for the
first 150ms (fast loads show nothing), shimmers only without `prefers-reduced-motion`, and announces "Loading…" to
screen readers. A new page gets its own layout there rather than a text "Loading…".

## Dark mode
Dark mode is the same design, not a different one: the same type, the same tone pills, the same highlighted pair of
stat tiles. Only the token values change, all in the `:root[data-theme='dark']` block of `palette.css`.
- **Warm, not black.** Backgrounds are the Night neutrals (Asphalt with a little Vulcan Mud); cards sit one step above
  the page, wells one step above cards.
- **Tints become deep shades.** A light tint background (martian-100, sea-100) becomes the 800–900 shade, and its text
  the 100–200 tint.
- **Inverse surfaces flip.** The rank tile and the Elo tooltip are dark on a light page and light (mud-100, not pure
  white) on a dark one.
- **Orange stays orange.** The accent, the focus ring, the active nav link and the current phase keep the Martian
  Colony orange; small orange text moves to martian-300/400 to stay readable.
- **Contrast is checked, not guessed:** text 4.5:1, UI parts (input borders, focus ring, chart axes, phase marker)
  3:1, in both themes. After changing any colour, run `node scripts/check-contrast.mjs` from the Front folder; it
  lists any pair that falls short and exits with 1.
- **Shape as well as colour.** Where colour alone would carry meaning, add a second cue: upcoming phases are hollow
  outlines, results carry their word (Win, Loss, Draw).

## Content states (check on every page)
| State | What it should do |
|---|---|
| Loading | Skeleton cards at their final height, so tabs and tiles don't jump |
| Empty | Say why, and the next step ("No games yet this phase. The manager draws the first round.") |
| Error | Name what failed, with Retry. A 401 goes to sign-in and comes back |
| Partial | Show what loaded and mark what didn't (e.g. Elo chart missing, card still shown) |
| Success | Confirm, then show what happens next ("Sent to Marcus to confirm") |
| Permission | Someone else's page has no edit/submit/upload buttons; players see a no-access message on Invites |

## Still to do
Nothing from the original direction. When adding a page: give it a `PageSkeleton` layout, use the tokens (never the
raw scales or a `[data-theme='dark']` override), check it in both themes at 390×844 and 1440×900, and run the
contrast check if it needed a new colour.
