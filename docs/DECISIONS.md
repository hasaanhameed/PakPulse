# PakPulse — Decision Log

> **Purpose:** Records *why* PakPulse is built the way it is. Each choice is stored as a numbered decision (ADR-style).

**Related docs:** [Architecture](ARCHITECTURE.md) · [Flow](FLOW.md) · [Progress](PROGRESS.md) · [Backend guide](../app/backend/CLAUDE.md) · [Frontend design](../app/frontend/DESIGN.md) · [Root guide](../CLAUDE.md) · [README](../README.md)

---

## How this log works

- Each decision has an ID (`D-001`, `D-002`, …), a date, a status, its context, the decision itself, consequences, and the alternatives considered.
- **Status values:** `Proposed` (not yet confirmed by the team), `Accepted`, `Rejected`, `Superseded by D-xxx`.
- **Append only.** New decisions go at the bottom with the next free ID. Existing entries are never silently edited. If a decision changes, add a new entry and mark the old one `Superseded by D-xxx`.
- Prices are in Pakistani Rupees (Rs) at ~Rs 278 per USD. Services bill in USD, so rupee figures move with the exchange rate. Card payments from Pakistan may add bank or tax charges. Full cost model: [Architecture → Cost model](ARCHITECTURE.md#cost-model).

## Summary

| ID | Title | Status |
|---|---|---|
| [D-001](#d-001-do-not-build-our-own-scrapers) | Do not build our own scrapers | Accepted |
| [D-002](#d-002-use-ready-made-scraping-services-for-x-and-instagram) | Use ready-made scraping services for X and Instagram | Accepted for X; Instagram part superseded by D-028 |
| [D-003](#d-003-use-the-official-threads-api-for-threads) | Use the official Threads API for Threads | Superseded by D-028 |
| [D-004](#d-004-do-not-use-the-official-x-api-for-now) | Do not use the official X API for now | Accepted |
| [D-005](#d-005-no-historical-data) | No historical data | Accepted |
| [D-006](#d-006-monitor-key-accounts-and-a-small-keyword-set) | Monitor key accounts and a small keyword set | Accepted |
| [D-007](#d-007-collect-smart) | Collect smart | Accepted |
| [D-008](#d-008-backend-framework-is-aspnet-core) | Backend framework is ASP.NET Core | Accepted |
| [D-009](#d-009-frontend-framework-is-nextjs) | Frontend framework is Next.js | Accepted |
| [D-010](#d-010-add-a-python-nlp-service) | Add a Python NLP service | Superseded by D-026 for the prototype |
| [D-011](#d-011-single-postgresql-database-with-pgvector) | Single PostgreSQL database with pgvector | Accepted |
| [D-012](#d-012-two-tier-llm-via-api) | Two-tier LLM via API | Accepted |
| [D-013](#d-013-confidence-score-on-every-label) | Confidence score on every label | Accepted |
| [D-014](#d-014-build-a-labelled-domain-dataset) | Build a labelled domain dataset | Accepted |
| [D-015](#d-015-common-interface-for-every-data-source) | Common interface for every data source | Accepted |
| [D-016](#d-016-never-analyse-the-same-post-twice) | Never analyse the same post twice | Accepted |
| [D-017](#d-017-run-locally-with-docker-compose) | Run locally with Docker Compose | Partly superseded by D-020 |
| [D-018](#d-018-avoid-vendors-unsuitable-for-the-client) | Avoid vendors unsuitable for the client | Accepted |
| [D-019](#d-019-frontend-stack-app-router-css-modules-recharts) | Frontend stack: App Router, CSS Modules, Recharts | Accepted; Recharts part superseded by D-022 |
| [D-020](#d-020-host-the-prototype-database-on-supabase) | Host the prototype database on Supabase | Accepted |
| [D-021](#d-021-database-first-sql-scripts-are-the-master-copy) | Database-first: SQL scripts are the master copy | Accepted |
| [D-022](#d-022-dashboard-look-the-forest-frame) | Dashboard look: the Forest frame | Accepted |
| [D-023](#d-023-use-course-algorithms-only-where-they-fit-naturally) | Use course algorithms only where they fit naturally | Accepted |
| [D-024](#d-024-cleaning-rules-and-language-tagging-in-the-backend) | Cleaning rules and language tagging in the backend | Accepted |
| [D-025](#d-025-label-posts-with-groq-gpt-oss-20b-from-the-backend) | Label posts with Groq (gpt-oss-20b) from the backend | Accepted |
| [D-026](#d-026-narratives-in-the-backend-with-a-local-open-source-embedding-model) | Narratives in the backend with a local open-source embedding model | Accepted |
| [D-027](#d-027-collect-x-posts-with-the-lance_api-apify-actor) | Collect X posts with the lance_api Apify actor | Accepted |
| [D-028](#d-028-x-only-no-instagram-or-threads) | X only: no Instagram or Threads | Accepted |
| [D-029](#d-029-label-with-gpt-6-luna-through-openrouter) | Label with GPT-6 Luna through OpenRouter | Accepted |

---

## Decisions

### D-001 Do not build our own scrapers

- **Date:** 2026-10-14 · **Status:** Accepted
- **Context:** X, Instagram and Threads actively block scrapers through login walls, account bans, IP blocking and frequent page changes.
- **Decision:** We do not write our own scrapers for X, Instagram or Threads.
- **Consequences:** No ongoing scraper maintenance, and we avoid a direct breach of platform Terms of Service, which would be a reputational risk for a government-linked client. In return we depend on third-party services ([D-002](#d-002-use-ready-made-scraping-services-for-x-and-instagram), [D-003](#d-003-use-the-official-threads-api-for-threads)).
- **Alternatives considered:** In-house scrapers (rejected: fragile, ToS breach, constant upkeep).
- **See also:** [Architecture → Data sources](ARCHITECTURE.md#data-sources)

### D-002 Use ready-made scraping services for X and Instagram

- **Date:** 2026-10-14 · **Status:** Accepted for X; the Instagram part is superseded by [D-028](#d-028-x-only-no-instagram-or-threads) (2026-12-20)
- **Context:** We need X and Instagram data cheaply and reliably without running scrapers ourselves ([D-001](#d-001-do-not-build-our-own-scrapers)).
- **Decision:** Use pay-per-result scraping services (e.g. Apify, twitterapi.io) for X and Instagram.
- **Consequences:** The services handle blocking and maintenance, and they are far cheaper than the official X API ([D-004](#d-004-do-not-use-the-official-x-api-for-now)). ToS risk is reduced, because the scraping runs on their infrastructure, but it is **not zero**, so a legal view is still needed. Which provider to use for X is **TBD — to confirm with the team**.
- **Alternatives considered:** Official X API (D-004), in-house scrapers (D-001), other aggregators (Bright Data, ScrapingDog, SocialCrawl).
- **See also:** [Architecture → Data sources](ARCHITECTURE.md#data-sources) · [Progress → Open questions](PROGRESS.md#open-questions)

### D-003 Use the official Threads API for Threads

- **Date:** 2026-10-14 · **Status:** Superseded by [D-028](#d-028-x-only-no-instagram-or-threads) (2026-12-20)
- **Context:** Meta offers a free official Threads API, but keyword search is rationed (reported ~500 queries per rolling 7 days).
- **Decision:** Use Meta's official Threads API for Threads data.
- **Consequences:** Free, and the quota is enough for a few core keywords. It may require Meta app review, which can take time. **Fallback:** buy ~300 Threads posts via Apify (~Rs 250–650), or demo with X + Instagram only.
- **Alternatives considered:** Threads via scraping services (~Rs 830–2,220 per 1,000 posts).
- **See also:** [Architecture → Risks and constraints](ARCHITECTURE.md#risks-and-constraints)

### D-004 Do not use the official X API for now

- **Date:** 2026-10-14 · **Status:** Accepted
- **Context:** The official X API is pay-per-use at ~$0.005 (~Rs 1.4) per post read, about Rs 1,390 per 1,000. Recent search covers only the last 7 days, which is acceptable because we need no history ([D-005](#d-005-no-historical-data)).
- **Decision:** Do not use the official X API at this stage.
- **Consequences:** Over 10× saving compared with scraping services. **Revisit** if a scraping service fails or a legal review requires official access.
- **Alternatives considered:** Official X API (kept as the fallback).

### D-005 No historical data

- **Date:** 2026-10-14 · **Status:** Accepted
- **Context:** The use case is current trends and live reaction.
- **Decision:** PakPulse does not collect or analyse historical data.
- **Consequences:** Lower cost and complexity. We cannot compare against long-term baselines.
- **Alternatives considered:** Historical backfill (rejected for cost).

### D-006 Monitor key accounts and a small keyword set

- **Date:** 2026-10-14 · **Status:** Accepted
- **Context:** Searching a whole platform is noisy and expensive.
- **Decision:** Monitor a curated list of key accounts plus a small keyword set (English, Urdu, Roman Urdu). Accounts include official handles, defence journalists, analysts, regional commentators and major news outlets.
- **Consequences:** Less volume, cost and noise. Coverage depends on keeping the account list up to date. The list is used for aggregate analysis only, never to profile individuals (see [Architecture → Ethical boundary](ARCHITECTURE.md#ethical-boundary)).
- **Alternatives considered:** Whole-platform keyword search.

### D-007 Collect smart

- **Date:** 2026-10-14 · **Status:** Accepted
- **Context:** Data cost scales with the number of posts collected.
- **Decision:** Collect in a few manual collection rounds for the prototype (hourly later), take the most-engaged posts first, and skip retweets but count them.
- **Consequences:** Cost roughly halves without losing the overall picture.
- **Note (2026-10-20):** wording only. "Snapshots" was renamed "collection rounds"; the decision itself is unchanged.
- **Alternatives considered:** Collect everything continuously.
- **See also:** [Flow → Prototype vs future mode](FLOW.md#prototype-vs-future-mode)

### D-008 Backend framework is ASP.NET Core

- **Date:** 2026-10-14 · **Status:** Accepted
- **Context / Decision:** The team chose ASP.NET Core (with Entity Framework Core) for the backend API and collector jobs. The .NET version is **TBD — to confirm with the team**.
- **Consequences:** Some NLP tooling is Python-only (see [D-010](#d-010-add-a-python-nlp-service)).
- **See also:** [Backend guide](../app/backend/CLAUDE.md)

### D-009 Frontend framework is Next.js

- **Date:** 2026-10-14 · **Status:** Accepted
- **Context / Decision:** The team chose Next.js for the dashboard. The router, Node version and styling are **TBD — to confirm with the team**.
- **See also:** [Frontend design](../app/frontend/DESIGN.md)

### D-010 Add a Python NLP service

- **Date:** 2026-10-14 · **Status:** Superseded by [D-026](#d-026-narratives-in-the-backend-with-a-local-open-source-embedding-model) for the prototype (2026-12-19): every NLP step runs in the .NET backend. Can be revisited if the .NET results fall short.
- **Context:** Key NLP tooling, such as BERTopic topic clustering and multilingual/Roman Urdu models like fine-tuned XLM-R, exists mainly in Python.
- **Decision (proposed):** Add a small Python service (FastAPI) alongside the .NET backend. The backend calls it over HTTP.
- **Consequences:** Stronger narrative grouping and access to multilingual models, at the cost of a second language and one more service to run. **Where it lives in the repo is TBD.** No folder exists for it yet, and none will be created without approval.
- **Alternatives considered:** **.NET-only**: LLM labels + an embeddings API + simple clustering. Quicker to build, but topic grouping is weaker.
- **See also:** [Architecture → Components](ARCHITECTURE.md#components) · [Progress → Open questions](PROGRESS.md#open-questions)

### D-011 Single PostgreSQL database with pgvector

- **Date:** 2026-10-14 · **Status:** Accepted
- **Decision:** Use one PostgreSQL database with the pgvector extension for topics, raw posts (JSONB), cleaned posts, labels, embeddings, narratives and briefs.
- **Consequences:** No separate vector database, and only one store to back up and run.
- **Alternatives considered:** A dedicated vector database alongside Postgres.
- **See also:** [Architecture → Data storage](ARCHITECTURE.md#data-storage)

### D-012 Two-tier LLM via API

- **Date:** 2026-10-14 · **Status:** Accepted
- **Decision:** Call an LLM through an API at two tiers: a small, cheap model for per-post labelling and a stronger model only for the daily brief. Output must be strict JSON. Labelling sends ~20 posts per request.
- **Consequences:** Controls cost and makes parsing reliable. The provider and models are **TBD — to confirm with the team**.
- **Alternatives considered:** A single strong model for everything (too costly), or self-hosted models (more setup on a laptop).
- **See also:** [Architecture → NLP and AI layer](ARCHITECTURE.md#nlp-and-ai-layer)

### D-013 Confidence score on every label

- **Date:** 2026-10-14 · **Status:** Accepted
- **Context:** Prompted LLMs underperform fine-tuned models on sarcasm benchmarks (SarcasmBench).
- **Decision:** Every label stores a confidence score. Low-confidence posts go to a human review queue.
- **Consequences:** Human corrections become our labelled test set ([D-014](#d-014-build-a-labelled-domain-dataset)), and the dashboard must show confidence.
- **See also:** [Flow → Human review loop](FLOW.md#human-review-loop) · [Frontend design](../app/frontend/DESIGN.md)

### D-014 Build a labelled domain dataset

- **Date:** 2026-10-14 · **Status:** Accepted
- **Context:** Public Roman Urdu datasets are thin and mostly based on product reviews, not geopolitical text.
- **Decision:** Build a labelled dataset of a few hundred to ~2,000 posts in English, Urdu and Roman Urdu.
- **Consequences:** Lets us measure and prove accuracy, especially for Roman Urdu and sarcasm. It takes analyst time.
- **See also:** [Progress → Next steps after the prototype](PROGRESS.md#next-steps-after-the-prototype)

### D-015 Common interface for every data source

- **Date:** 2026-10-14 · **Status:** Accepted
- **Decision:** Each data source sits behind a common interface, `ISourceCollector`.
- **Consequences:** Switching to a different provider later is a one-class change.
- **See also:** [Backend guide](../app/backend/CLAUDE.md)

### D-016 Never analyse the same post twice

- **Date:** 2026-10-14 · **Status:** Accepted
- **Decision:** Deduplicate and cache by platform + post ID, so a post is never analysed twice.
- **Consequences:** Protects the budget, and re-runs are cheap.

### D-017 Run locally with Docker Compose

- **Date:** 2026-10-14 · **Status:** Partly superseded by [D-020](#d-020-host-the-prototype-database-on-supabase): the database is hosted on Supabase. The rest of the app still runs locally.
- **Decision:** For the prototype, all services run on a laptop under Docker Compose.
- **Consequences:** Zero hosting cost and one command to start everything. Hosting and data residency must be revisited after the prototype.

### D-018 Avoid vendors unsuitable for the client

- **Date:** 2026-10-14 · **Status:** Accepted
- **Context:** Some narrative-intelligence vendors, such as Israeli-headquartered Cyabra, are unlikely to be procurable for the client.
- **Decision:** Do not depend on vendors that are unsuitable for the client.
- **Consequences:** This is one of the reasons a custom build makes sense.

### D-019 Frontend stack: App Router, CSS Modules, Recharts

- **Date:** 2026-10-19 · **Status:** Accepted (approved by Hasaan). The Recharts part is superseded by [D-022](#d-022-dashboard-look-the-forest-frame): charts are hand-drawn SVG, and Recharts was removed on 2026-10-22.
- **Context:** [D-009](#d-009-frontend-framework-is-nextjs) left the router and styling open. The dashboard must avoid a generic template look ([Frontend design](../app/frontend/DESIGN.md)).
- **Decision:** Use the Next.js App Router, CSS Modules with the named palette as CSS variables, and Recharts for charts. No component library and no Tailwind.
- **Consequences:** Few dependencies and full control over the look. More CSS is written by hand. The dashboard reads all data through one module (`src/lib/api.ts`), which returns mock data until the backend API exists.
- **Alternatives considered:** App Router + Tailwind (faster to write, but tends toward the generic look), Pages Router, hand-built SVG charts.
- **See also:** [Frontend design → Stack](../app/frontend/DESIGN.md#stack)

### D-020 Host the prototype database on Supabase

- **Date:** 2026-10-20 · **Status:** Accepted
- **Context:** [D-017](#d-017-run-locally-with-docker-compose) planned a local Postgres in Docker. A hosted database lets both developers use the same data without passing files around.
- **Decision:** For the prototype, the database is a Supabase project on the free plan (PostgreSQL + pgvector, so [D-011](#d-011-single-postgresql-database-with-pgvector) still holds) in region ap-south-1 (Mumbai). All tables live in the `pakpulse` schema with Row Level Security on and no policies, so Supabase's public web API cannot reach them.
- **Consequences:** No hosting cost and nothing to install. Free projects pause after 7 days without use and are limited to 500 MB, which is enough for the prototype. The data sits in India: note this in the DPIA (UK GDPR). After the prototype we plan to **self-host**, which also answers the data-residency question in [Architecture → Risks and constraints](ARCHITECTURE.md#risks-and-constraints).
- **Alternatives considered:** Local Postgres in Docker (D-017); a Supabase project in London (simpler for UK GDPR, but not worth it for a prototype database that will be replaced).
- **See also:** [Database](DATABASE.md)

### D-021 Database-first: SQL scripts are the master copy

- **Date:** 2026-10-20 · **Status:** Accepted
- **Context:** The Phase 1 plan (a planning document, removed on 2026-12-19) proposed code-first, where the backend's C# models generate the tables through EF Core migrations. Rohail chose to build the tables first, so the database could be set up and checked before any backend work.
- **Decision:** Numbered SQL scripts in `app/database/migrations/` are the master copy of the schema. Changes are made by adding a new script and running it in Supabase. The backend's EF Core models are written to match the tables, and EF Core migrations are **not** used to create or change tables.
- **Consequences:** The database exists before the backend does, and anyone can rebuild it by running the scripts in order. Each schema change takes two steps (script, then models), and nothing checks automatically that the two match, so the backend should test its mappings against the real database.
- **Alternatives considered:** Code-first EF Core migrations (the standard .NET way, with only one place to change, but the tables would wait on backend code).
- **See also:** [Database → How to change the database](DATABASE.md#how-to-change-the-database) · [Backend guide](../app/backend/CLAUDE.md)

### D-022 Dashboard look: the Forest frame

- **Date:** 2026-10-22 · **Status:** Accepted
- **Context:** The first dashboard read like a newspaper: serif headings, paper colors, explanations under every heading and the brief as long paragraphs. Rohail wanted it livelier, more modern and easier to scan, without looking AI-generated.
- **Decision:** Keep the light Linen theme, framed in Forest night (the sidebar and the overview's pulse band). Drop the serif for IBM Plex Sans, with IBM Plex Mono for every number. Replace explanation sentences with ⓘ tips, show confidence as a signal meter, and lay the brief out as numbered claims with their sources underneath. Emotions take the color of the mood they lean to.
- **Consequences:** More visual variety with no new interface colors, and much less text on screen. One new data color (Slate, for humour). The overview's Recharts volume chart became a hand-drawn pulse line, so all charts are now plain SVG and CSS and the Recharts package was removed (Rohail, 2026-10-22).
- **Alternatives considered:** A full dark "monitoring console" theme (rejected as looking AI-generated), the Linen theme only tidied up, and a brighter off-white "paper" theme with 100-square waffle charts.
- **See also:** [Frontend design → Look and feel](../app/frontend/DESIGN.md#look-and-feel-the-forest-frame)

### D-023 Use course algorithms only where they fit naturally

- **Date:** 2026-12-09 · **Status:** Accepted (Rohail)
- **Context:** PakPulse is also the team's semester project for a university Design and Analysis of Algorithms course. The course asks for algorithms to be applied, chosen with reasons and analysed. Many course topics have no real problem to solve in PakPulse.
- **Decision:** Use only course algorithms that solve a problem the pipeline really has, written from scratch and analysed. The starting set is three: string matching (KMP, Rabin-Karp, naïve baseline) in cleaning, greedy bin packing (First Fit, First Fit Decreasing) for LLM batches, and a heap for top-K posts. Course topics that would have to be forced in are left out. More can be added later if they fit. The set is provisional until the course issues its project requirements document; a change to it gets a new decision entry.
- **Consequences:** The course work becomes real pipeline code, not a separate demo. Each algorithm needs a complexity analysis and measurements, and the work depends on the pipeline steps being built. Exact string matching misses Roman Urdu spelling variants, so keyword lists must include common spellings.
- **Alternatives considered:** Covering as many course topics as possible (rejected: most would be forced); a separate algorithms demo unrelated to PakPulse (rejected: the team wants the project to be one piece of work). Weaker fits that were reviewed and left out for now include sorting comparisons, MST-based narrative clustering, shortest paths on keyword graphs, linear programming for the budget split, knapsack, Huffman coding and assembly line scheduling.
- **See also:** [Architecture → Algorithms](ARCHITECTURE.md#algorithms-daa-course-project) · [Progress → DAA course project](PROGRESS.md#daa-course-project)

### D-024 Cleaning rules and language tagging in the backend

- **Date:** 2026-12-19 · **Status:** Accepted (Hasaan asked to move ahead; built on mock data)
- **Context:** Cleaning has to decide which posts reach the paid LLM step. On the mock data, 44% of on-topic posts (cost complaints, sarcasm, replies) did not contain any exact topic keyword, so dropping posts without a keyword would have thrown away real reaction. Off-the-shelf language detectors don't know Roman Urdu.
- **Decision:** The cleaning step runs in the .NET backend, next to the DAA string matching code. It:
  - normalises the text (lower case, no links, @mentions, punctuation or emoji, one spelling for Urdu letters typed on Arabic keyboards) and stores its SHA-256 hash;
  - counts keyword mentions with KMP into `posts.keyword_hits`, as a **relevance signal only**. No post is dropped for having no keyword; the LLM's `off_topic` stance handles off-topic posts;
  - drops posts with no text left (`no_text`), and **near-copies** found with Rabin-Karp fingerprints (5-word windows, 80% overlap). In each group of copies the earliest post is kept; the others get `near_copy:<kept post id>`, so copies are counted but never sent to the LLM;
  - tags the language with simple rules: Urdu script vs Latin letters, then common Roman Urdu words vs common English words.
- **Consequences:** Fewer LLM calls and no lost posts for lack of a keyword. Coordinated copy-paste is still visible through the drop reasons. The language rules scored 93% on the mock data (errors only on code-mixed posts) and must be re-checked on real posts. If [D-010](#d-010-add-a-python-nlp-service) is accepted, language tagging could move to the NLP service.
- **Alternatives considered:** Dropping posts with no keyword (loses too much); keeping near-copies as clean (pays to analyse the same text many times); a language detection library (none handles Roman Urdu); waiting for the Python NLP service (D-010 is still Proposed).
- **See also:** [Architecture → Algorithms](ARCHITECTURE.md#algorithms-daa-course-project) · [Database](DATABASE.md)

### D-025 Label posts with Groq (gpt-oss-20b) from the backend

- **Date:** 2026-12-19 · **Status:** Superseded by [D-029](#d-029-label-with-gpt-6-luna-through-openrouter) (2026-12-20): the app now uses GPT-6 Luna through OpenRouter.
- **Context:** [D-012](#d-012-two-tier-llm-via-api) left the LLM provider open (open question 3). Hasaan has a Groq key on Groq's free plan (100 requests and 200,000 tokens a day, 8,000 tokens a minute).
- **Decision:** Label posts with `openai/gpt-oss-20b` on Groq, called from the .NET backend through an `ILlmClient` interface (`GroqClient`), with a strict JSON schema, `reasoning_effort: low`, at most 20 posts and about 1,500 tokens of post text per request, packed with First Fit Decreasing. Prompt `label-v2`. The brief will use the stronger `openai/gpt-oss-120b` (not built yet).
- **Consequences:** No cost on the free plan; list prices are $0.17 / $0.36 per million input / output tokens, so 455 posts would cost about $0.02. On the mock data: stance 97% correct, 54 of 56 sarcastic posts caught. The free plan's daily limits cap one day at roughly 2,000 posts, which is enough for the prototype. Groq's strict mode can still reject an answer that breaks the schema; the client asks again. Labelling runs in .NET, which is the ".NET-only" side of [D-010](#d-010-add-a-python-nlp-service) for this step; D-010 stays Proposed for embeddings and narratives. Changing provider is one new `ILlmClient` class.
- **Alternatives considered:** `openai/gpt-oss-120b` for labels (twice the price; 20b was already accurate on the test), `qwen/qwen3.8-27b` (preview only, much dearer output), a paid Claude or OpenAI key (not needed while the free plan is enough).
- **See also:** [Progress](PROGRESS.md) · [Backend guide](../app/backend/CLAUDE.md#api-endpoints)

### D-026 Narratives in the backend with a local open-source embedding model

- **Date:** 2026-12-19 · **Status:** Accepted (Hasaan chose the local open-source model)
- **Context:** Narratives need embeddings. Groq has no embedding models, and [D-010](#d-010-add-a-python-nlp-service) (a Python service with BERTopic) was still Proposed. The team wanted to move fast with no new paid service.
- **Decision:** Build narratives in the .NET backend:
  - **Embeddings:** the open-source `intfloat/multilingual-e5-small` model (384 numbers per post), run on the laptop with ONNX Runtime. The model files (`model.onnx`, 470 MB, and `sentencepiece.bpe.model`) are downloaded once from Hugging Face into `~/.pakpulse/models/multilingual-e5-small/`, outside the repo.
  - **Language centring:** each language's average vector is taken out before grouping. Without it, posts grouped by language instead of meaning (purity about 50%).
  - **Grouping:** k-means from ML.NET for 6 to 14 groups, keeping the number with the best silhouette score (sampled). Groups under 8 posts are not shown.
  - **Naming:** `openai/gpt-oss-120b` on Groq names each group from its most typical posts. Each narrative's example posts are its most engaged, picked with the DAA top-K heap.
  - **Growth:** share of posts in the latest vs the previous full collection round; test rounds are left out.
- **Consequences:** No cost, no second service, and all steps in one language. On the mock data: 93% of posts in the right narrative (answer key from the mock generator), with every narrative mixing English, Urdu and Roman Urdu posts; 455 posts embedded in 6 seconds. The mock tweets reuse sentences, so real data will score lower and must be re-checked. Each developer downloads the model once. D-010 is superseded for the prototype.
- **Alternatives considered:** the Python service with BERTopic (D-010; more setup); an embeddings API (paid, and Groq has none); having the LLM group the posts (limited by the free plan's tokens per minute); average-linkage grouping (98% on the mock data but too slow for ~6,000 posts without a library); the larger `bge-m3` model (2 GB, kept as a fallback).
- **See also:** [Architecture → Components](ARCHITECTURE.md#components) · [Progress](PROGRESS.md)

### D-027 Collect X posts with the lance_api Apify actor

- **Date:** 2026-12-19 · **Status:** Accepted (Hasaan asked for a more reliable source)
- **Context:** [D-002](#d-002-use-ready-made-scraping-services-for-x-and-instagram) chose a pay-per-result service for X; open question 6 left the provider open. `xquik/x-tweet-scraper` was tried first, but on 2026-12-19 most of its runs returned nothing because its own service was busy (HTTP 503 from X); its "99% succeeded" figure counts those empty runs. twitterapi.io announced it was shut down the same day. `apidojo/tweet-scraper` (the most used, reliable actor) needs a paid Apify plan ($19 a month) because the free plan can't call it through the API. The official X API ([D-004](#d-004-do-not-use-the-official-x-api-for-now)) costs about $0.005 a post, ~16× more.
- **Decision:** Collect X posts with `lance_api/x-tweet-scraper-api` on Apify: one search per keyword (and one per key account), latest first, up to 19 posts per keyword on the free plan, $0.30 per 1,000 posts. `ApifyXCollector` still supports xquik, chosen by `Apify:Actor`.
- **Consequences:** It worked first time (39 posts in 18 seconds in a test; 90 posts for the Navy topic's ten keywords in about a minute). ~6,000 posts cost about $1.80, inside Apify's free $5 a month. A round can't pass 19 posts per keyword on the free plan, so niche keywords give fewer posts (Navy: 90 of 150). Reliability over many days is still to be seen; the fallbacks are a paid Apify plan with `apidojo`, or the official X API.
- **Alternatives considered:** xquik (unreliable today), `danek/twitter-scraper` (returned 0 posts in a test), `altimis/scweet` (also at capacity; 3,000-post trial), twitterapi.io (shut down), `apidojo` on a paid plan, the official X API.
- **See also:** [Progress](PROGRESS.md) · [Backend guide](../app/backend/CLAUDE.md#api-endpoints)

### D-028 X only: no Instagram or Threads

- **Date:** 2026-12-20 · **Status:** Accepted (Hasaan)
- **Context:** The plan was X, Instagram and Threads ([D-002](#d-002-use-ready-made-scraping-services-for-x-and-instagram), [D-003](#d-003-use-the-official-threads-api-for-threads)). Only the X collector was built, and the dashboard still showed empty Instagram and Threads figures and filters.
- **Decision:** PakPulse collects from **X only**. Instagram and Threads are not planned; their filters, figures and account options were removed from the dashboard and the docs, and key accounts must be X accounts.
- **Consequences:** A simpler dashboard and no Threads app review or Instagram cost. The database still lists `instagram` and `threads` as allowed platform values (changing that needs a migration script); they are unused. Adding a platform later means a new `ISourceCollector` ([D-015](#d-015-common-interface-for-every-data-source)) and bringing the dashboard's platform parts back.
- **Alternatives considered:** keeping Instagram and Threads as "planned" (they cost money or app review and weren't going to be built for the prototype).
- **See also:** [Architecture → Data sources](ARCHITECTURE.md#data-sources) · [Progress](PROGRESS.md)

### D-029 Label with GPT-6 Luna through OpenRouter

- **Date:** 2026-12-20 · **Status:** Accepted (Hasaan)
- **Context:** `gpt-oss-20b` on Groq ([D-025](#d-025-label-posts-with-groq-gpt-oss-20b-from-the-backend)) got stance right on only 72% of the 330-post answer key (Roman Urdu 64%). Three models tested through OpenRouter all did far better (open question 18; [Notes → Model comparison](NOTES.md#model-comparison-2026-12-20)).
- **Decision:** Every AI call (labelling, narrative names, the brief) uses `openai/gpt-6-luna` through OpenRouter's OpenAI-compatible API, with the same strict JSON schema and `reasoning_effort: low`. `GroqClient` became `LlmClient`, which works with any OpenAI-compatible service; the `Llm` settings section picks the service, address, models and prices, and the key comes from user secrets as `{Provider}:ApiKey` (`OpenRouter:ApiKey`).
- **Consequences:** Stance 86% (Roman Urdu 92%) on the answer key. It costs money: $0.10 / $0.50 per million input / output tokens, about $0.017 for 330 posts, so ~6,000 posts cost about $0.30; the OpenRouter key has a $2 spending limit. No free daily allowance to wait for, so a round no longer stops at ~1,400 posts a day. When the credit runs out, OpenRouter answers HTTP 402 and the step stops with a plain message. Posts labelled earlier keep their `gpt-oss-20b` labels (each label records its model); relabelling them is a separate choice. Going back to Groq is a settings change (`Llm:Provider`, `Llm:BaseUrl`, the models).
- **Alternatives considered:** DeepSeek V4.1 Flash (most accurate, 91%, but ~5× dearer and 3× slower); Claude Haiku 5.5 (85%, fewest sarcasm false alarms, ~2× dearer); staying on Groq's free plan (72%).
- **See also:** [Notes → Model comparison](NOTES.md#model-comparison-2026-12-20) · [Setup](SETUP.md) · [Progress](PROGRESS.md)

### D-030 Add YouTube comments through the official YouTube Data API

- **Date:** 2026-12-20 · **Status:** Accepted (Rohail)
- **Context:** Much of the public reaction to defence and political news in Pakistan happens in the comment sections of YouTube news videos, which X doesn't cover. This reverses the "X only" part of [D-028](#d-028-x-only-no-instagram-or-threads); Instagram and Threads stay dropped.
- **Decision:** A second collector, `YouTubeCommentCollector`, uses the official YouTube Data API v3 (free, a Google Cloud API key in user secrets as `YouTube:ApiKey`; no scraping, [D-001](#d-001-do-not-build-our-own-scrapers)). Each "Collect now" round runs X, then YouTube, in the same topic. YouTube finds recent videos (last 7 days) two ways: a keyword search (the topic's keywords grouped into at most 3 searches with YouTube's `|` OR operator) and the uploads of the topic's YouTube channels (key accounts with platform `youtube`), keeping only channel videos whose title or description mentions a keyword (KMP). It picks the 10 videos with the most comments (min-heap top-K) and takes up to 30 comments per video, replies included, most relevant first. Each comment is one post; its video's title and channel go in `parent_text` so the AI labels it in context, and a reply also carries the comment it answers. Prompt `label-v4` tells the AI to judge stance toward the topic, not the video.
- **Consequences:** Up to ~300 comments a round, free: a round uses about 330 of the 10,000 daily quota units (a search costs 100, everything else 1). One source failing no longer fails the round; it is noted on the round and the other's posts are kept. Without a key YouTube is skipped. The dashboard's Platform filter and the platform column on key accounts are back. Comments have likes and reply counts but no reposts or views. Database script `005_youtube.sql`.
- **Alternatives considered:** Apify YouTube comment scrapers (paid, and scrapers break, as seen on X); fetching every reply with a separate call per thread (more quota for little gain).
- **See also:** [Setup](SETUP.md) · [Database](DATABASE.md) · [Progress](PROGRESS.md)

### D-031 Cache dashboard reads in memory, cleared on every database write

- **Date:** 2026-12-22 · **Status:** Accepted (Hasaan)
- **Context:** Every dashboard page took 1–2.2 s (Logs ~2.4 s), and more while a run was going. Next.js took 2 ms of that. Each query to Supabase (Mumbai) costs 100–160 ms of round trip, however small, and `GET /dashboard` ran 6 queries one after another, `GET /topics/{id}/logs` 7. The dashboard rebuilt everything on every click and every 5-second refresh during a run, though the data only changes when something writes ([Notes → Speed](NOTES.md#speed-2026-12-22)).
- **Decision:** The answers of `GET /dashboard`, `GET /topics/{id}/logs` and `GET /topics` are kept in memory (`ReadCache`, ASP.NET Core's `IMemoryCache`). An EF Core interceptor (`CacheInvalidationInterceptor`) clears the whole cache after every database write: every `SaveChanges`, `ExecuteUpdate` / `ExecuteDelete`, and transaction commit. Writers don't call it themselves. Entries also expire after 5 minutes. The pipeline's live state (queued, running, cancelling) is in memory, not the database, so it is filled in fresh on every `/dashboard` request. On a cache miss the readers run their queries at the same time on separate short-lived contexts (`IDbContextFactory`).
- **Consequences:**
  - Repeat page loads take 2–4 ms at the backend; a miss takes ~0.15–0.5 s instead of ~1 s. The answers are byte-for-byte the same as before.
  - Edits made outside the app (Supabase's SQL editor) show after up to 5 minutes, or at once after a backend restart.
  - The cache is per process, which is fine for one backend on one laptop. With several backends, each would need to hear about the others' writes.
- **Alternatives considered:** caching only for a few seconds (still slow on most clicks, and out of date in between); clearing the cache by hand in each writer (easy to miss one); moving the database (Mumbai is already the nearest Supabase region).
- **See also:** [Notes → Speed](NOTES.md#speed-2026-12-22) · [Backend guide](../app/backend/CLAUDE.md) · [Progress](PROGRESS.md)

---

## Alternatives researched

Recorded as background only. None of these is a decision.

| Category | Examples | Notes |
|---|---|---|
| Enterprise social listening | Brandwatch, Meltwater, Talkwalker (now "Lumen by Talkwalker"), Pulsar | Sales-quoted annual contracts. Weak on Roman Urdu. Data-sovereignty concerns. |
| Narrative intelligence | Cyabra, Graphika | See [D-018](#d-018-avoid-vendors-unsuitable-for-the-client). |
| Data aggregators | Apify, twitterapi.io, Bright Data, ScrapingDog, SocialCrawl | Apify / twitterapi.io chosen as candidates ([D-002](#d-002-use-ready-made-scraping-services-for-x-and-instagram)). |
| Meta Content Library | — | Researcher-only, controlled access. Not suitable for commercial PR use. |
