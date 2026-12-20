# PakPulse — Root Guide (for Claude Code)

> **Purpose:** The entry point for Claude Code. Read this first in every session.

**Related docs:** [README](README.md) · [Architecture](docs/ARCHITECTURE.md) · [Decisions](docs/DECISIONS.md) · [Flow](docs/FLOW.md) · [Progress](docs/PROGRESS.md) · [Notes](docs/NOTES.md) · [Setup](docs/SETUP.md) · [Backend guide](app/backend/CLAUDE.md) · [Frontend design](app/frontend/DESIGN.md)

---

## Project summary

PakPulse is a social media listening and analysis system built by **InfinityX Digital LTD** (London) for a PR client. It collects recent posts on a topic from X, then labels each post for mood, stance and sarcasm in English, Urdu and Roman Urdu. It groups the posts into narratives and reports the results on a dashboard with an evidence-linked daily brief. Full overview: [README](README.md).

## Current phase

- **Prototype / proof of concept** for demos.
- **Budget:** ~Rs 2,000 in total (one-off) for data and AI. It runs locally on a laptop with no hosting cost.
- Five demo topics (Navy, Army & ISPR, IMF, Petrol prices, Lahore smog), built up over several collection rounds toward ~6,000 posts. **Collect, save, and reuse the data for every demo.**
- **Dashboard prototype** shows the backend's data ([Frontend design](app/frontend/DESIGN.md#data)). **Database set up on Supabase** ([Database](docs/DATABASE.md)). **Backend connects to Supabase** (Core, Infrastructure and Api layers; [Backend guide](app/backend/CLAUDE.md)). **Real X posts are collected through Apify** for five demo topics ([Progress](docs/PROGRESS.md)); there is no mock data any more. **LLM labelling runs on GPT-6 Luna through OpenRouter** ([D-029](docs/DECISIONS.md#d-029-label-with-gpt-6-luna-through-openrouter)), and **narratives** are built in the backend ([D-026](docs/DECISIONS.md#d-026-narratives-in-the-backend-with-a-local-open-source-embedding-model)). **The daily brief** is written by the backend too. The dashboard shows the backend's data (`GET /dashboard`). Do not write code unless asked.
- Status and milestones: [Progress](docs/PROGRESS.md).
- **Also a DAA course project.** String matching, greedy bin packing and heaps are written from scratch for real pipeline problems and analysed ([Architecture → Algorithms](docs/ARCHITECTURE.md#algorithms-daa-course-project), [D-023](docs/DECISIONS.md#d-023-use-course-algorithms-only-where-they-fit-naturally)). Do not add course algorithms that don't fit a real problem, and do not use library versions of these algorithms. The plan is provisional until the course's project requirements document arrives.

## Documentation map

| Doc | Purpose | Read it when… |
|---|---|---|
| [README.md](README.md) | Human-facing project overview | You need the big picture |
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | Components, data sources, storage, NLP layer, costs, risks | **Before any work** |
| [docs/DECISIONS.md](docs/DECISIONS.md) | Decision log (D-001 onwards): the "why" | **Before any work**, and when making a new decision |
| [docs/PROGRESS.md](docs/PROGRESS.md) | Status, milestones, budget, open questions | **Before any work**, and when status changes |
| [docs/NOTES.md](docs/NOTES.md) | Findings from building it: scraper quirks, AI limits, fixes, gotchas | **Before any work** on collection, labelling, narratives or the dashboard; add new findings here |
| [docs/SETUP.md](docs/SETUP.md) | Tools, keys (user secrets), the embedding model, running it, spending limits | Setting up a laptop, or adding a new key or setting |
| [docs/FLOW.md](docs/FLOW.md) | Pipeline and data flow, human review loop, failure handling | Working on collection, analysis or reporting |
| [docs/DATABASE.md](docs/DATABASE.md) | Tables, allowed values, how to change the schema, connecting to Supabase | **Before any database or backend work** |
| [app/backend/CLAUDE.md](app/backend/CLAUDE.md) | Backend conventions and stack | **Before any backend work** |
| [app/frontend/DESIGN.md](app/frontend/DESIGN.md) | Dashboard screens and design principles | **Before any frontend work** |

## Working rules for Claude Code

1. **Always read** [Architecture](docs/ARCHITECTURE.md), [Decisions](docs/DECISIONS.md), [Progress](docs/PROGRESS.md) and [Notes](docs/NOTES.md) before starting work.
2. Read the [Backend guide](app/backend/CLAUDE.md) before backend work, and the [Frontend design](app/frontend/DESIGN.md) before frontend work.
3. **Ask Rohail or Hasaan when anything is ambiguous.** Do not guess on scope, cost, data sources or architecture.
4. **Never add a paid service or raise spending without approval.** Respect the spending caps.
5. **Never scrape platforms directly** or bypass platform blocking ([D-001](docs/DECISIONS.md#d-001-do-not-build-our-own-scrapers)).
6. **Never commit secrets** (API keys, tokens, `.env` files) or raw scraped data (collection round files).
7. **Do not create, rename, move or delete files or folders** without approval from Rohail or Hasaan.
8. A new architectural decision gets an entry in [Decisions](docs/DECISIONS.md) (append only). A status change gets an update in [Progress](docs/PROGRESS.md).
9. **Keep cross-links valid** when editing docs. Use relative paths from each file's own location.
10. Never invent facts, figures, endpoints, schemas, versions or dates. Write **"TBD — to confirm with the team"** and add the item to [Progress → Open questions](docs/PROGRESS.md#open-questions).
11. **Keep the client generic.** Do not name the end client or the PR company in any doc.
12. **Use existing libraries; keep it simple.** If a well-known library or built-in feature already does the job, use it instead of writing our own. Choose the simplest solution that works. **Exception:** the DAA course algorithms are written by us, because writing them is the course work ([D-023](docs/DECISIONS.md#d-023-use-course-algorithms-only-where-they-fit-naturally)). Check that a new package is free and adds no paid service (rule 4).

## Teaching as you build

Both developers are **learning ASP.NET Core and Next.js** on this project. Help them build a strong grip on both frameworks, not just working code.

- **Explain key concepts when they come up.** Whenever work uses a framework concept or standard (for example: Next.js server and client components, layouts, file-based routing; ASP.NET Core dependency injection, middleware, controllers, Entity Framework migrations), explain it in plain, simple language: what it is, why the framework works that way, and why this project uses it.
- **Keep it short and concrete.** A few sentences tied to the code just written, not a lecture. Use an analogy or a small example from this codebase where it helps.
- **Name the official term** and link the official docs, so they can read further.
- **Point out the framework's standard way** of doing something, and say so when the code deliberately differs from it, and why.
- **Explanations go in the reply.** Code comments stay brief: a one-line note where a framework convention would not be obvious to a newcomer (for example, a file that works only because of its name).

## Commit conventions

- **Format:** Conventional Commits, `type(scope): summary`. The scope is optional.
- **Types:** `feat` (new feature), `fix` (bug fix), `docs` (documentation only), `style` (formatting or CSS with no behaviour change), `refactor` (restructure with no behaviour change), `perf`, `test`, `build` (dependencies, build config), `chore` (housekeeping).
- **Scopes:** the area touched, e.g. `frontend`, `backend`, `nlp`, `docs`.
- **One line only.** A short summary in the imperative, lower case, no full stop, no body. Example: `feat(frontend): add review queue screen`.
- **No trailers.** Never add `Co-Authored-By` or any other attribution line to commits or pull requests.
- **Group by related change.** Each commit holds one logical change and only the files that belong to it. Split unrelated work into separate commits, e.g. the dashboard screens, the logo and the doc updates are three commits, not one.

## Ethical boundary

PakPulse does **aggregate narrative analysis, not profiling of individuals**. Never design features that track or profile specific private individuals, such as journalists or critics. See [Architecture → Ethical boundary](docs/ARCHITECTURE.md#ethical-boundary).

## Repository structure

```
PakPulse/
├── app/
│   ├── backend/      ← ASP.NET Core API + collector jobs (CLAUDE.md = backend guide)
│   ├── database/     ← SQL scripts for the Supabase database (migrations/ = the master copy)
│   └── frontend/     ← Next.js dashboard (DESIGN.md = design guide)
├── docs/             ← Architecture, database, decisions, flow, progress and notes docs
├── .gitignore        ← Git ignore rules (build output, secrets, local data)
├── CLAUDE.md         ← This file: Claude Code entry point
└── README.md         ← Human-facing overview
```

There is no Python NLP service: for the prototype every NLP step runs in the .NET backend ([D-026](docs/DECISIONS.md#d-026-narratives-in-the-backend-with-a-local-open-source-embedding-model), superseding [D-010](docs/DECISIONS.md#d-010-add-a-python-nlp-service)).
