# PakPulse — Frontend Design Guide

> **Purpose:** Design and UI guidance for the Next.js dashboard.

> **Status: prototype, not the final design.** The current screens, components and look were built for demos and are not final. Expect many components to be updated or removed as the project moves on. Treat this guide as a record of the current prototype, not a fixed spec.

**Related docs:** [Root guide](../../CLAUDE.md) · [Architecture](../../docs/ARCHITECTURE.md) · [Flow](../../docs/FLOW.md) · [Decisions](../../docs/DECISIONS.md) · [Progress](../../docs/PROGRESS.md) · [Backend guide](../backend/CLAUDE.md)

---

## Purpose and users

The dashboard is for **PR analysts** who need to understand quickly and reliably what people are saying right now about a topic: not just volume, but mood, stance and whether a post is sarcastic. It is the only user-facing part of PakPulse (see [Architecture → Components](../../docs/ARCHITECTURE.md#components)).

## Prototype screens

| Screen | What it shows |
|---|---|
| **Topic setup** | Create or edit a topic: keywords and key accounts in English, Urdu and Roman Urdu, plus a "Collect now" trigger ([Flow](../../docs/FLOW.md#prototype-vs-future-mode)). **New topic** clears the form; saving then creates a separate topic and selects it, leaving the current one untouched. A **Posts to fetch** slider in the Collection panel (100–1,000, steps of 50; shown on a new topic too, and kept when it is created) sets the round size, and warns when it is above what one round can return (19 posts per keyword or account on Apify's free plan). **Collect now** starts at once, with no confirm step (Hasaan's call, 2026-12-20). While a run is going, **Cancel run** (or **Remove from queue**) stops it after its current call. A step that failed or didn't start gets a **Resume** button right under it, which runs the pipeline again from that step without collecting (**Try again** on a failed collection). |
| **Overview** | The pulse of post volume across collection rounds, key figures, stance and mood breakdowns, narratives to watch, and three claims from the latest brief beside the posts behind them. |
| **Narratives** | Top and fast-growing narratives, each with sample posts. |
| **Daily brief** | The AI-written brief, with every claim linking to its source posts. |
| **Review queue** | Low-confidence labels for an analyst to confirm or correct ([Flow → Human review loop](../../docs/FLOW.md#human-review-loop)). |
| **Logs** | The topic's collection rounds (`GET /topics/{id}/logs`), with an **All platforms / X / YouTube** filter at the top that narrows the rounds, the stance and the posts to one platform (the cost stays the whole round's): stance round by round, then every round newest first with its status, cost and posts by platform. Picking a round shows how many posts it collected from X and YouTube, its cost, its stance and the change since the previous round, and **the posts themselves** (most engaged first, filterable by stance, 10 a page; off-topic left out as elsewhere). "Fill in" and "resume" runs count as part of the round before them; the pipeline's steps sit in a closed **Processing details** section. |

## Design principles

- **Clarity over decoration.** Analysts should get the picture at a glance.
- **Every insight links to evidence.** Charts, narratives and brief sentences lead to the real posts.
- **Show confidence visibly.** Labels show their confidence score, and low-confidence items stand out ([D-013](../../docs/DECISIONS.md#d-013-confidence-score-on-every-label)).
- **Multilingual text:** render Urdu script right-to-left alongside English and Roman Urdu, including in mixed lists.
- **Aggregate, not individual.** No screens that profile or track individual people ([Architecture → Ethical boundary](../../docs/ARCHITECTURE.md#ethical-boundary)).
- **Errors in everyday words.** Say what happened and what to do ("PakPulse isn't responding right now. Please try again in a moment."), never status codes, stack traces, URLs or words like "backend" (Hasaan's call, 2026-12-20). The technical details go to the server log; `problem()` in `src/app/actions.ts` does this for every save.

## Look and feel: the Forest frame

Chosen by Rohail on 2026-10-22 from three light mock-ups (A: Linen refined, **B: Forest frame**, C: Paper with waffle charts). The goal: livelier and easier to scan than the first version, while still looking like a serious tool for analysts rather than an AI-generated template. Decision: [D-022](../../docs/DECISIONS.md#d-022-dashboard-look-the-forest-frame).

- **One light theme with a dark green frame.** Linen pages and Card panels, framed by two Forest night surfaces: the **sidebar** and the overview's **pulse band**. Nothing else is dark.
- **No dark mode.** A full dark "monitoring console" version was tried on 2026-10-22 and rejected because it looked AI-generated. Do not reintroduce it.
- **The pulse band leads the overview.** It shows the total posts analysed and **posts per day for the 7 days up to the latest collection** (Pakistan time), as one column per day on the Forest night band: dates along the bottom, round count gridlines, the busiest day's count on its column, and each day's count and stance split on hover or keyboard focus. Older stragglers are summed in a note under the chart ([PulseChart.tsx](src/components/PulseChart.tsx)). It replaced a heartbeat-like line of 6-hour windows with round markers, which had no dates or counts and spaced its points unevenly in time; Hasaan found it confusing (2026-12-20). Narrative rows still show small trend lines ([Sparkline.tsx](src/components/Sparkline.tsx)).
- **Numbers in monospace.** Every count, percentage, time and score uses IBM Plex Mono through the `.tabular` class, so figures line up and read like instrument readouts. Words stay in IBM Plex Sans. No serif anywhere.
- **Figures get the shape that suits them,** not a row of identical boxes: e.g. critical share with a bar per round, sarcasm with its caveat, the fastest-growing narrative with its change.
- **Corners:** 2px on bars and swatches, 4px on buttons, chips and inputs, 6px on panels and cards (`--radius-sm`, `--radius`, `--radius-lg`).

### Less text

The first version explained everything in sentences. Now:

- **Explanations live behind an ⓘ button** ([InfoTip.tsx](src/components/InfoTip.tsx)), shown on hover or keyboard focus, not as a note under every heading.
- **Page subtitles are one short line.**
- **Brief claims are numbered rows** in normal-size text, with their sources as small numbered links underneath, one panel per section. The overview shows three of them as "Three things to know", beside the posts behind them.
- **Long summaries are cut to two lines** in lists; the full text is on the detail page.
- **Compact post cards** (brief sources) show stance and mood only. The post page has every label.
- **Confidence is a signal meter plus the score:** four rising bars, then the number ([ConfidenceMeter.tsx](src/components/ConfidenceMeter.tsx)).
- **Posts carry a small X mark** ([PlatformIcon.tsx](src/components/PlatformIcon.tsx)), our own simple mark, not the official logo, in a rounded square so it never reads as a close button. X is the only platform ([D-028](../../docs/DECISIONS.md#d-028-x-only-no-instagram-or-threads)).

## Color palette

One light theme with a Forest night frame (see above). The interface is built from four brand colors, with Linen as the page background. Data colors (stance, mood and emotion) are separate earthy hues and are **never green**, so a chart bar never looks like a button and no stance reads as a party color. All values are CSS variables in [globals.css](src/app/globals.css).

### Brand (interface)

| Name | Hex | Used for |
|---|---|---|
| **Linen** | `#EDE4D3` | Page background |
| **Forest night** | `#173A2A` | Main text and headings; the frame (sidebar and pulse band); selected toggles |
| **Pine** | `#2D5A43` | Primary buttons, "Emerging" and "Growing fast" badges, focus ring |
| **Moss** | `#4F7552` | Single-series bars (posts per collection round), the label meters on the post page |

### Derived from the brand

| Token | Hex | Used for |
|---|---|---|
| Card | `#F6F0E3` | Panels and cards, a lighter linen |
| Highlight | `#E4D9C3` | Hovered rows and figures; the brief's opening summary |
| Rule / Rule strong | `#D9CEB9` / `#C3B59C` | Borders and dividers |
| Sage | `#566A5C` | Secondary text (4.6:1 on Linen) |
| Moss tint | `#B9C9B3` | Earlier values beside a Moss bar |
| Leaf | `#9ED9A8` | The logo only: the mark and "Pulse" on the Forest night sidebar (added 2026-12-19 to make the logo larger and brighter) |
| On forest / soft / muted | `#EDE4D3` / `#C9D3C6` / `#A9B8A8` | Text on the frame: values, labels, small print |
| On forest rule / hover / active | Linen at 16% / 8% / 13% | Borders, hovered and current nav items on the frame |

### Data: stance

| Name | Meaning | Hex |
|---|---|---|
| **Indus** | Supportive | `#235E92` |
| **Stone** | Neutral (stance and mood) | `#ADA492` |
| **Kiln** | Critical | `#B4532A` |

### Data: mood

| Name | Meaning | Hex |
|---|---|---|
| **Haldi** | Positive | `#9A6A00` |
| **Jamun** | Negative | `#6D4590` |

Mood uses its own hues so analysts do not confuse a positive mood with a supportive stance.

### Data: emotion

Emotions take the color of the mood they lean to, so color keeps its meaning and there is no rainbow of six hues.

| Emotion | Color |
|---|---|
| Anger, worry, disappointment | **Jamun** (negative) |
| Hope | **Haldi** (positive) |
| Humour | **Slate** `#6B7487`, because humour can lean either way |
| No clear emotion | **Stone** (neutral) |

### System

| Name | Meaning | Hex |
|---|---|---|
| **Chilli** | System errors only, such as a failed collection | `#A3261F` |

Always pair Chilli with an icon and text.

### Rules

- Text never takes a data color. Labels and values stay in Forest night or Sage, with a colored swatch beside them.
- The data colors were checked with a palette validator on the Card surface for lightness, color-blind separation and contrast. Stone is deliberately light so it reads as "no lean"; it is under 3:1 contrast, so stance and mood bars always carry a legend with values.

### No new colors for these

- **Sarcasm:** a label chip with a small 45° hatched swatch.
- **Low confidence:** a dashed outline, the signal meter and the score, e.g. "Stance Critical ▂▄ 0.52" ([D-013](../../docs/DECISIONS.md#d-013-confidence-score-on-every-label)).
- **Trends:** "Emerging" and "Growing fast" badges are solid Pine (interface, because they ask for attention); "Fading" is an outline.
- **Narratives:** identified by name, with bars colored by their stance mix. No categorical narrative palette.

## Logo

The mark is a single line: a heartbeat runs in from the left and becomes the P. It says "pulse" and "P" at once. Chosen by Hasaan on 2026-10-20 from four options (a listening bubble, the Urdu letter Pe and converging threads were the others).

| Use | Version | File |
|---|---|---|
| Sidebar | Linen mark beside the "PakPulse" wordmark in IBM Plex Sans | [LogoMark.tsx](src/components/LogoMark.tsx) (draws in the current text color) |
| Browser tab | Linen mark on a Forest night rounded square | [icon.svg](src/app/icon.svg) |
| Phone home screen | Same, full-bleed square, 180px | [apple-icon.png](src/app/apple-icon.png) |
| Other uses | Forest night mark, Linen mark, app icon | [public/brand/](public/brand/) |

- Use the mark only in Forest night on Linen, or Linen on Forest night. Never in the data colors.
- Keep clear space around it of at least a quarter of its height.
- The wordmark is live text, not an image, so it always matches the interface font.

## Stack

| Item | Choice |
|---|---|
| Framework | Next.js 16 ([D-009](../../docs/DECISIONS.md#d-009-frontend-framework-is-nextjs)) |
| Router (App vs Pages) | App Router ([D-019](../../docs/DECISIONS.md#d-019-frontend-stack-app-router-css-modules-recharts)) |
| Node version | 20.9 or later (Next.js minimum). Developed on Node 24. |
| Charts | Hand-drawn SVG and CSS bars (posts-per-day columns, sparklines, proportion bars, round columns). No chart library: Recharts was removed on 2026-10-22 ([D-022](../../docs/DECISIONS.md#d-022-dashboard-look-the-forest-frame)) |
| Styling / component library | CSS Modules plus CSS variables. No component library ([D-019](../../docs/DECISIONS.md#d-019-frontend-stack-app-router-css-modules-recharts)) |
| Fonts | IBM Plex Sans (interface), IBM Plex Mono (numbers, times and scores), Noto Nastaliq Urdu (Urdu script). No serif |
| Auth / login | **TBD — to confirm with the team** |

## Running locally

```
cd app/frontend
npm install
npm run dev
```

Start the backend first (`dotnet run --project src/PakPulse.Api` from `app/backend`, on http://localhost:5186), then open http://localhost:3000. `npm run build` checks types and builds for production.

Settings (environment variables, server side only; put them in `.env.local`, which is never committed):

| Variable | Default | What it does |
|---|---|---|
| `PAKPULSE_API_URL` | `http://localhost:5186` | Where the backend runs |
| `PAKPULSE_TOPIC_ID` | unset: the newest active topic | Which topic to show until one is picked in the sidebar (the pick is kept in a cookie) |

If every page fails with a Google font error (`next/font/google queries have exactly one entry`), delete the `.next` folder (build cache) and start again.

## Code layout

| Path | What it holds |
|---|---|
| `src/app/` | One folder per screen: overview (`page.tsx`), `narratives/`, `posts/`, `brief/`, `review/`, `topic/`; `actions.ts` holds the Server Actions that save to the backend |
| `src/components/` | Shared pieces: sidebar and nav icons, logo mark, page header, info tip, post card, label chips, confidence meter, platform icons, proportion bar, pulse chart, sparkline, round columns, skeletons |
| `src/lib/api.ts` | **The only data source.** Loads everything from the backend's `GET /dashboard` once per page render (React `cache`), then filters, sorts and pages it |
| `src/lib/config.ts` | Backend address and default topic (from the environment), the topic cookie's name, review threshold (placeholder 0.60) and other settings |

## Topics

The sidebar's topic picker lists the active topics; the choice is kept in a cookie (`pakpulse-topic`), set by the `selectTopic` Server Action. A topic with no posts yet shows an empty overview that points to Topic setup. The hand-written mock data and its `PAKPULSE_DATA=mock` switch were removed on 2026-12-19.

## Data

The dashboard gets data **only from the backend API**, never directly from the database or external services: one call, `GET /dashboard` ([Backend guide](../backend/CLAUDE.md#api-endpoints)), already in the shapes of `src/lib/types.ts`.

- Language codes are the database's: `en`, `ur`, `roman_ur`, `mixed`, `other` (keywords use the first three).
- Off-topic posts are left out. "Mixed" mood is shown as neutral. Only full collection rounds are shown, not test rounds.
- **Saving** goes through Server Actions in `src/app/actions.ts`, which call the backend and then reload the page's data: the topic form (`PUT /topics/{id}`), "Collect now" (`POST /topics/{id}/pipeline`, which runs the whole pipeline in the background; the collection panel shows its progress as a bar and a vertical timeline of five plain-language steps, with a live post count while labelling, plain reasons when a step fails, and refreshes itself every 5 seconds while a run is going or waiting) and the review queue's confirm and correct (`POST /posts/{id}/review`). "Skip for now" stays in the page.

# Never use these

## Avoid the "vibe-coded" look
PakPulse should look like a serious tool built for PR analysts, not a generic AI-generated template. Don't use any of the following unless the team explicitly decides otherwise.

**Color**
- No dark theme or dark "console" look. Tried on 2026-10-22 and rejected as AI-generated; see [Look and feel](#look-and-feel-the-forest-frame).
- No harsh or showy gradients, and no rainbow coloring.
- No neon colors, no basic pastel palettes, and no purple-on-black theme.
- No pure white (`#FFFFFF`) page background. Use a slightly tinted neutral instead.
- The interface uses only the brand greens and Linen. Data colors appear only where they carry meaning, such as stance or mood (see [Color palette](#color-palette)). Never use them as decoration.

**Decoration and effects**
- No radial glow orbs and no dot-grid backgrounds.
- No "liquid glass" or glassmorphism panels, and no heavy drop shadows.
- No overly soft, pill-like corner radius everywhere. Keep corners small and consistent.
- No colored stripe down the left edge of cards or alerts.

**Layout**
- No bento grids.
- No row of three identical feature cards.
- No fake terminal or code windows used as decoration.

**Icons and type**
- No emojis in the UI.
- No sparkle ✨ icons, and no animated arrows.
- Don't just use the default Lucide icon set as-is. Choose icons deliberately and keep them consistent.
- No default "AI template" fonts: Inter, Geist or Space Grotesk.

**Motion**
- No hover animations on everything. Use motion only where it helps the user, e.g. showing that data is loading or that a chart has updated.

**Copy and text**
- No em dashes (—) in UI text.
- No "It's not X, it's Y" style phrasing.
- No checkmark-bullet lists of features.
- Write plainly and specifically.

**Content and trust**
- No fake testimonials, no made-up numbers, and no placeholder "real-time" claims. Show only real data and real sources.
- No generic three-tier pricing section.
- **Do** show the real product, i.e. the actual charts and posts, rather than mockups.
- **Do** use skeleton loaders while data is loading, never blank screens or bare spinners.
- **Do** include Terms of Use and a Privacy Policy before any public release.



