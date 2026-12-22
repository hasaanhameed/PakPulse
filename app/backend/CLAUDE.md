# PakPulse — Backend Guide (for Claude Code)

> **Purpose:** Rules and context for any work on the ASP.NET Core backend (API + collector jobs).

**Related docs:** [Root guide](../../CLAUDE.md) · [Architecture](../../docs/ARCHITECTURE.md) · [Decisions](../../docs/DECISIONS.md) · [Flow](../../docs/FLOW.md) · [Progress](../../docs/PROGRESS.md) · [Notes](../../docs/NOTES.md) · [Setup](../../docs/SETUP.md) · [Frontend design](../frontend/DESIGN.md)

---

## Before you code

- [ ] Read the [Root guide](../../CLAUDE.md), [Architecture](../../docs/ARCHITECTURE.md), [Decisions](../../docs/DECISIONS.md), [Flow](../../docs/FLOW.md) and [Notes](../../docs/NOTES.md) (scraper and AI quirks).
- [ ] Check [Progress](../../docs/PROGRESS.md) for the current milestone and open questions.
- [ ] **If anything is unclear, ask Rohail or Hasaan.** Do not guess on scope, cost, data sources or architecture.

## Scope

The backend is the **single front door** for the dashboard. It contains:

- **Backend API:** topic management, triggering collection and analysis runs, and serving results to the dashboard.
- **Collector jobs:** call the scraping service (Apify, for X), store the raw data, and normalise it into the common post format.

NLP work (cleaning, labelling, embeddings, narratives, brief) also runs in the backend ([D-026](../../docs/DECISIONS.md#d-026-narratives-in-the-backend-with-a-local-open-source-embedding-model)); the separate Python service first proposed in D-010 is not used for the prototype. See [Architecture → Components](../../docs/ARCHITECTURE.md#components).

## Stack

| Item | Choice |
|---|---|
| Framework | ASP.NET Core ([D-008](../../docs/DECISIONS.md#d-008-backend-framework-is-aspnet-core)) |
| .NET version | .NET 10 |
| ORM | Entity Framework Core with the Npgsql provider. Models map onto the existing tables; EF Core migrations are **not** used ([D-021](../../docs/DECISIONS.md#d-021-database-first-sql-scripts-are-the-master-copy)) |
| Database | PostgreSQL + pgvector on Supabase, schema `pakpulse` ([D-011](../../docs/DECISIONS.md#d-011-single-postgresql-database-with-pgvector), [D-020](../../docs/DECISIONS.md#d-020-host-the-prototype-database-on-supabase)) |
| Scheduling | Prototype: "Collect now" queues a run (`PipelineQueue`, an in-memory `Channel`) that `PipelineWorker` (a `BackgroundService`) runs. Hangfire later for scheduled collection |
| Local run | `dotnet run --project src/PakPulse.Api` on the developer's laptop (http://localhost:5186); connects to Supabase |
| Auth | **TBD — to confirm with the team** |

## Responsibilities

1. **Topic management:** keywords (English / Urdu / Roman Urdu), categories and key accounts.
2. **Collection triggering:** "Collect now" for the prototype (background worker), Hangfire later ([Flow → Prototype vs future mode](../../docs/FLOW.md#prototype-vs-future-mode)).
3. **Normalisation:** map every platform into one common post format: `CollectedPost` in `PakPulse.Core/Collection/`, saved to the `posts` table.
4. **NLP steps** for new posts: clean, label, embed, group into narratives, write the brief.
5. **Serving dashboard data:** trends, mood and stance breakdowns, narratives, sample posts, briefs and the review queue.

## Conventions (must follow)

- **One `ISourceCollector` implementation per source** (only X today, [D-028](../../docs/DECISIONS.md#d-028-x-only-no-instagram-or-threads)), so swapping a provider is a single-class change ([D-015](../../docs/DECISIONS.md#d-015-common-interface-for-every-data-source)).
- **Never scrape platforms directly** or bypass platform blocking ([D-001](../../docs/DECISIONS.md#d-001-do-not-build-our-own-scrapers)).
- **Deduplicate by platform + post ID.** Never analyse a post twice ([D-016](../../docs/DECISIONS.md#d-016-never-analyse-the-same-post-twice)).
- **Store raw responses as JSONB, untouched.** Cleaning writes to separate records.
- **Spending caps:** respect the cap on every paid service. Never add a paid service or raise spending without approval from Rohail or Hasaan.
- **Secrets:** use .NET user secrets (or environment variables) only. Never put them in code or committed config. See [Secrets and connection](#secrets-and-connection).
- **Test on ~100 posts** before any full collection run.
- **Aggregate analysis only.** No features that track or profile individuals ([Architecture → Ethical boundary](../../docs/ARCHITECTURE.md#ethical-boundary)).
- Any new architectural decision gets an entry in [Decisions](../../docs/DECISIONS.md). Any status change gets an update in [Progress](../../docs/PROGRESS.md).
- **Count round trips, not rows.** Each Supabase query costs ~0.1–0.16 s ([Notes → Speed](../../docs/NOTES.md#speed-2026-12-22)). In read paths, run independent queries at the same time, each on its own context from `IDbContextFactory<PakPulseDbContext>` (one DbContext runs one query at a time).
- **Read cache:** `/dashboard`, `/topics/{id}/logs` and `/topics` go through `ReadCache` (`Data/ReadCache.cs`) and are kept until the next database write ([D-031](../../docs/DECISIONS.md#d-031-cache-dashboard-reads-in-memory-cleared-on-every-database-write)). **Writers need do nothing:** `CacheInvalidationInterceptor` clears it after every `SaveChanges`, `ExecuteUpdate` / `ExecuteDelete` and commit. Never cache state that lives only in memory (the pipeline queue's queued/running state); add it fresh, as `DashboardReader.ReadAsync` does.

## Prototype priorities

These follow the milestones in [Progress](../../docs/PROGRESS.md#prototype-milestones):

1. Backend project setup, with models matching the [existing tables](../../docs/DATABASE.md) and a connection test against Supabase.
2. The X collector, tested on 100 posts (X only, [D-028](../../docs/DECISIONS.md#d-028-x-only-no-instagram-or-threads)).
3. Cleaning + language tagging.
4. Hand-off to labelling, embeddings and narratives, then the endpoints the dashboard needs.

## Project layout

```
app/backend/
├── PakPulse.slnx              ← solution: groups the projects
└── src/
    ├── PakPulse.Core/            ← entities (one per table), enums (one per allowed-values list), Algorithms/ (DAA course algorithms) Collection/ (ISourceCollector and the common post format) and Cleaning/ (text normaliser, language detector) and Labelling/ (ILlmClient, the labelling prompt), Embeddings/ (IEmbedder, vector helpers), Narratives/ (naming prompt) and Briefs/ (brief prompt and Markdown format); no packages
    ├── PakPulse.Infrastructure/  ← database access: DbContext, one configuration per table, enum converter, ReadCache (the dashboard's read cache); Collection/ (the Apify X collector and its parser, PostIngestion, CollectionRunner); Cleaning/PostCleaner; Llm/LlmClient (any OpenAI-compatible service; OpenRouter now); Labelling/PostLabeller; Embeddings/ (E5Embedder, PostEmbedder); Narratives/NarrativeBuilder; Briefs/BriefWriter; Dashboard/DashboardReader; Logs/RunLogReader; Topics/TopicEditor; Labelling/HumanReview; Pipeline/ (queue and background worker)
    └── PakPulse.Api/             ← the app you run: Program.cs (startup + endpoints); reads the connection string from user secrets
```

Core depends on nothing; Infrastructure uses Core; Api uses both. Run it with `dotnet run --project src/PakPulse.Api` from `app/backend`. `GET /health/db` checks the database connection.

## API endpoints

First endpoints (2026-12-19), for loading data. Provisional: the dashboard's endpoints are still to be agreed as a team, then listed here. Enums are snake_case text in JSON (`"roman_ur"`).

| Method and path | Does |
|---|---|
| `GET /health/db` | Checks the database connection |
| `POST /topics` | Creates a topic with keywords: `{ "name", "description", "keywords": [{ "keyword", "language" }] }` |
| `GET /topics` | Lists topics with keyword, post and round counts |
| `POST /topics/{id}/collect?maxPosts=100&test=true` | Runs one collection round through the X collector (Apify; costs money, capped per run) |
| `POST /topics/{id}/clean` | Cleans the topic's new posts and tags their language ([D-024](../../docs/DECISIONS.md#d-024-cleaning-rules-and-language-tagging-in-the-backend)); safe to run again |
| `POST /topics/{id}/label?maxPosts=100&test=true` | Labels clean posts that have no label yet, with GPT-6 Luna through OpenRouter ([D-029](../../docs/DECISIONS.md#d-029-label-with-gpt-6-luna-through-openrouter)); safe to run again. Costs a little OpenRouter credit |
| `POST /topics/{id}/embed` | Stores an embedding for each clean post that has none (local model, no cost); safe to run again |
| `POST /topics/{id}/narratives` | Groups embedded posts into narratives and names them, replacing the topic's previous narratives ([D-026](../../docs/DECISIONS.md#d-026-narratives-in-the-backend-with-a-local-open-source-embedding-model)) |
| `GET /topics/{id}/narratives` | The topic's narratives, biggest first, with shares, growth and example posts |
| `POST /topics/{id}/brief` | Writes today's brief with the stronger model; replaces today's earlier one |
| `GET /topics/{id}/brief` | The latest brief as sections of claims, each with the ids of the posts it cites, plus those posts |
| `PUT /topics/{id}` | Saves the topic form: name, description, and the full keyword and account lists (replacing the old ones) |
| `POST /posts/{id}/review` | Saves an analyst's confirmation or correction as a new human label (the AI label is kept) and resolves the post's review items |
| `POST /topics/{id}/pipeline` | "Collect now": queues collect, clean, label, embed, narratives and brief to run in the background (`PipelineWorker`). 202 = started, 409 = already running. Round size: `?maxPosts=100…1000` (the dashboard's slider; 400 outside that range), else `Collection:MaxPostsPerRound`. The real ceiling is `Apify:MaxResultsPerQuery` (19) × keywords and accounts |
| `POST /topics/{id}/pipeline/resume?from=…` | "Resume" on the timeline: queues the pipeline from a later step (`clean`, `label`, `embed`, `narratives` or `brief`; 400 otherwise), without collecting. 202 = started, 409 = already running. `GET /dashboard` gives a running or queued run's first step as `pipeline.from` |
| `POST /topics/{id}/pipeline/cancel` | "Cancel run": drops a queued run, or stops a running one after its current call; its step is marked "Cancelled from the dashboard." and an Apify run in progress is aborted (its cost is still recorded). 202 = done, 409 = nothing to cancel |
| `GET /topics/{id}/logs` | The Logs page: every pipeline run for the topic, newest first. `pipeline_runs` has a row per step and no run id, so `RunLogReader` groups steps by order (a step at or before the previous step's stage starts a new run). Each run has its steps, cost, its round's posts by platform and stance, the labelling prompt and the brief it wrote. Read only |
| `GET /dashboard?topicId=` | Everything the dashboard shows, in its own shapes (`app/frontend/src/lib/types.ts`); without `topicId`, the newest active topic. Off-topic posts and test rounds are left out |

**X source:** `ApifyXCollector` runs an Apify actor for real tweets: `lance_api/x-tweet-scraper-api` by default (`LanceTweetParser`, one search per keyword, up to `Apify:MaxResultsPerQuery` = 19 on the free plan), or xquik (`XquikTweetParser`), chosen by `Apify:Actor` ([D-027](../../docs/DECISIONS.md#d-027-collect-x-posts-with-the-lance_api-apify-actor)). Every run has a hard charge cap (`Apify:MaxChargeUsdPerRun`); a round collects up to `Collection:MaxPostsPerRound` posts (150 for now). The mock collector and its 500 fictional tweets were removed on 2026-12-19.

**YouTube source:** `YouTubeCommentCollector` uses the official YouTube Data API v3 ([D-030](../../docs/DECISIONS.md#d-030-add-youtube-comments-through-the-official-youtube-data-api)). `CollectionRunner` runs every registered `ISourceCollector` (X, then YouTube) in one round; one failing is noted on the round, and the round fails only if every source failed. Settings in the `YouTube` section of `appsettings.json`.

## Database schema

The tables already exist in Supabase. What each one holds, the allowed values and how to change them: [Database](../../docs/DATABASE.md).

- **The SQL scripts in [app/database/migrations/](../database/migrations/) are the master copy** ([D-021](../../docs/DECISIONS.md#d-021-database-first-sql-scripts-are-the-master-copy)). Write C# models to match the tables. Do not create or alter tables from EF Core.
- A schema change is a new numbered SQL script, then a matching model change, in the same commit.
- Map to the `pakpulse` schema with snake_case names. Allowed values (stance, language, emotion…) are stored as lowercase text, e.g. `roman_ur`, `off_topic`.
- **All `DateTime` values are UTC.** Use `DateTime.UtcNow`. Npgsql refuses non-UTC values for `timestamptz` columns.

**How the mapping works** (`PakPulse.Infrastructure/Data/`):
- Column names come from `UseSnakeCaseNamingConvention()` (`CostUsd` → `cost_usd`); each configuration file sets its table name and anything EF can't guess.
- Enums use `SnakeCaseEnumConverter` (`RomanUr` ↔ `roman_ur`). A new enum must be added to `ConfigureConventions` in `PakPulseDbContext`.
- `now()` columns use `HasDefaultValueSql("now()")`; `updated_at` is set in `SaveChanges`, since the database has no trigger.
- Don't add `HasDefaultValue(true)` for `IsActive` / `IsCurrent`: an explicit `false` would be saved as `true`. The C# initial values already cover the default.
- `PostEmbedding.Embedding` is `float[]` in Core and converted to `Pgvector.Vector` for the `vector` column.
- After any model or configuration change, check EF's view against the SQL scripts: `db.Database.GenerateCreateScript()` prints the tables EF expects (it needs no database connection).

## Secrets and connection

- Connect through Supabase's **session pooler**. The host, port and user are in [Database → Connecting](../../docs/DATABASE.md#connecting).
- The **password** lives only in .NET **user secrets** on each developer's laptop, never in `appsettings.json`, a committed `.env` file, code or chat:
  ```
  dotnet user-secrets set "ConnectionStrings:PakPulse" "Host=aws-0-ap-south-1.pooler.supabase.com;Port=5432;Database=postgres;Username=postgres.mwbhrzvhloqlrcrcrlwh;Password=<password>;SSL Mode=Require;Search Path=pakpulse,extensions,public;Maximum Pool Size=10"
  ```
  Run it from `src/PakPulse.Api`. User secrets are stored outside the repo, in your user profile, so they can never be committed by accident. `Maximum Pool Size=10` keeps us under the pooler's connection limit.
- **Or edit the file directly:** the same setting lives in `%APPDATA%\Microsoft\UserSecrets\<UserSecretsId>\secrets.json` (the id is in `PakPulse.Api.csproj`), as `{ "ConnectionStrings:PakPulse": "<the string above>" }`.
- Committed config (`appsettings.json`) may hold the connection string **without** the password, or nothing at all.
- **Other secrets** go in user secrets the same way: `Apify:Token` (the real X collector), `YouTube:ApiKey` (YouTube comments, [D-030](../../docs/DECISIONS.md#d-030-add-youtube-comments-through-the-official-youtube-data-api); skipped if empty) and `OpenRouter:ApiKey` (labelling, narrative names, the brief; `Groq:ApiKey` only if `Llm:Provider` is switched back to Groq). Non-secret settings (the `Llm` service, models and prices, labelling batch sizes, review threshold, embedding model folder, narrative settings, exchange rate) are in `appsettings.json`.
- **Embedding model (one-time download, not a secret):** put `model.onnx` (470 MB) and `sentencepiece.bpe.model` from the `onnx` folder of [intfloat/multilingual-e5-small](https://huggingface.co/intfloat/multilingual-e5-small/tree/main/onnx) into `~/.pakpulse/models/multilingual-e5-small/` (on Windows `C:\Users\<you>\.pakpulse\...`). The embed step says so if they are missing.
- **If `/health/db` fails with `tenant/user ... not found`,** the Supabase project has probably paused itself. Free projects pause after 7 days without use. Open the project in the Supabase dashboard and click **Restore**, wait until it is running, then try again.
