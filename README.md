# PakPulse

> **Purpose:** An overview of PakPulse for people new to the project.

**Related docs:** [Architecture](docs/ARCHITECTURE.md) · [Decisions](docs/DECISIONS.md) · [Flow](docs/FLOW.md) · [Progress](docs/PROGRESS.md) · [Notes](docs/NOTES.md) · [Setup](docs/SETUP.md) · [Claude Code guide](CLAUDE.md)

---

## What is PakPulse?

PakPulse is a **social media listening and analysis system**. It shows PR analysts **what people are saying right now** about a topic, and **what they actually mean**: their mood, whether they support or criticise the topic, and whether they are being sarcastic.

It is built by **InfinityX Digital LTD** for a public relations client whose work covers naval and defence affairs, geopolitics and current world events.

Simple keyword tools count mentions. PakPulse reads them.

## Key features

1. **Collection:** gathers the latest posts on a topic from curated key accounts and a small set of keywords.
2. **Cleaning:** removes duplicates and spam, puts all platforms into one format, and tags each post's language.
3. **Analysis:** labels each post for mood, stance (supportive / critical / neutral) and sarcasm likelihood. Every label has a confidence score, and uncertain posts go to a human reviewer.
4. **Narratives:** groups posts into the main storylines and flags fast-growing ones.
5. **Reporting:** a dashboard plus an AI-written daily brief that **links back to the real posts** as evidence.

PakPulse does aggregate analysis only. It does not profile individuals.

## Platforms and languages

- **Platform:** X (Twitter) only. Other sources (e.g. news via GDELT/RSS) may be added later.
- **Languages:** English, Urdu (Urdu script) and Roman Urdu (Urdu written in Latin script, often mixed with English).
- **Current trends only.** There is no historical analysis.

## Tech stack

| Part | Technology |
|---|---|
| Dashboard | Next.js |
| Backend API + collectors | ASP.NET Core (.NET 10), Entity Framework Core, a background worker for "Collect now" |
| Database | PostgreSQL + pgvector (Supabase for the prototype) |
| NLP steps | Inside the .NET backend: ONNX Runtime with the open-source multilingual-e5-small model, ML.NET k-means |
| AI | Groq LLM API (gpt-oss-20b for labels, gpt-oss-120b for narrative names and briefs) |
| Data source | X, through the `lance_api` scraper on Apify |
| Local run | Backend and dashboard run on a laptop; the database is on Supabase |

## Course project

PakPulse is also the team's semester project for a university **Design and Analysis of Algorithms** course. Three pipeline problems use algorithms written from scratch and analysed:

- **String matching** (KMP, Rabin-Karp) for keyword matching and copy-paste detection.
- **Greedy bin packing** (First Fit Decreasing) to send fewer LLM requests.
- **Heaps** to pick the most-engaged posts.

The plan is provisional until the course issues its project requirements. Details: [Architecture → Algorithms](docs/ARCHITECTURE.md#algorithms-daa-course-project).

## Architecture at a glance

The dashboard talks to the backend API. The backend runs the collectors, stores everything in PostgreSQL, and runs the NLP steps itself: it labels posts with the LLM, groups them into narratives and writes the brief. Full details are in [Architecture](docs/ARCHITECTURE.md), and the reasons for each choice are in [Decisions](docs/DECISIONS.md).

## Getting started

Step by step (tools, keys, the embedding model download, running the backend and the dashboard, spending limits): [Setup](docs/SETUP.md).

In short: set the user secrets, then `dotnet run --project src/PakPulse.Api` in `app/backend` and `npm run dev` in `app/frontend`, and open http://localhost:3000.

## Documentation

| Doc | What it covers |
|---|---|
| [docs/SETUP.md](docs/SETUP.md) | What to install and configure before running it |
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | Components, data sources, storage, AI layer, costs, risks |
| [docs/FLOW.md](docs/FLOW.md) | How data moves through the system |
| [docs/DATABASE.md](docs/DATABASE.md) | The tables, and how to change and connect to the database |
| [docs/DECISIONS.md](docs/DECISIONS.md) | Why things are built the way they are |
| [docs/PROGRESS.md](docs/PROGRESS.md) | Status, milestones, budget, open questions |
| [docs/NOTES.md](docs/NOTES.md) | Findings and gotchas from building it: scrapers, AI limits, fixes |
| [app/backend/CLAUDE.md](app/backend/CLAUDE.md) | Backend guide |
| [app/frontend/DESIGN.md](app/frontend/DESIGN.md) | Dashboard design guide |
| [CLAUDE.md](CLAUDE.md) | Working rules for Claude Code |

## Status

**Prototype / proof of concept, working end to end on real X posts** for five topics (collect, clean, label, narratives, brief, dashboard). See [Progress](docs/PROGRESS.md).

## Owner

**InfinityX Digital LTD**, London. Team: Rohail and Hasaan.
