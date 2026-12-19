# PakPulse — Architecture

> **Purpose:** Describes what PakPulse is made of, how the parts connect, and the limits it works within.

**Related docs:** [Decisions (the "why")](DECISIONS.md) · [Flow (runtime behaviour)](FLOW.md) · [Progress](PROGRESS.md) · [Notes](NOTES.md) · [Backend guide](../app/backend/CLAUDE.md) · [Frontend design](../app/frontend/DESIGN.md) · [Root guide](../CLAUDE.md) · [README](../README.md)

---

## Overview

PakPulse collects recent social media posts on an analyst-defined topic and labels each one for mood, stance and sarcasm. It then groups the posts into narratives and reports the results on a dashboard with an evidence-linked daily brief. The current build is a **local prototype** (see [Progress](PROGRESS.md)).

### Design goals

- **Low cost:** pay-per-result data, a cheap model for labelling, no hosting cost, and spending caps.
- **Swappable sources:** every platform sits behind one interface ([D-015](DECISIONS.md#d-015-common-interface-for-every-data-source)).
- **Multilingual:** English, Urdu (Urdu script) and Roman Urdu (often mixed with English).
- **Evidence-linked outputs:** every insight and brief links back to the real posts.
- **Honest uncertainty:** every label carries a confidence score ([D-013](DECISIONS.md#d-013-confidence-score-on-every-label)).

### Ethical boundary

PakPulse does **aggregate narrative analysis, not profiling of individuals**. Do not design features that track or profile specific private individuals, such as journalists or critics. Key accounts ([D-006](DECISIONS.md#d-006-monitor-key-accounts-and-a-small-keyword-set)) are only a collection source.

## Diagram

```mermaid
flowchart TB
    UI[Dashboard<br/>Next.js] --> API[Backend API<br/>ASP.NET Core]
    API --> COL[Collector jobs<br/>.NET background worker]
    API --> DB[(PostgreSQL + pgvector<br/>Supabase)]
    API --> NLP[NLP steps in the backend<br/>clean, label, embed, narratives]
    COL --> DB
    NLP --> DB
    COL --> SRC[Scraping services<br/>Apify lance_api for X; Threads API later]
    NLP --> LLM[LLM API, Groq<br/>labels, narrative names, briefs]
    NLP --> EMB[Embedding model<br/>local, open source]
```

## Components

| Component | Tech | Responsibility | Boundary |
|---|---|---|---|
| **Dashboard** | Next.js, with hand-drawn SVG charts ([D-022](DECISIONS.md#d-022-dashboard-look-the-forest-frame)) | Create topics and keywords. View trend charts, the mood and stance breakdown, top narratives, sample posts and the AI daily brief. Work the human review queue. | Talks **only** to the Backend API. See [Frontend design](../app/frontend/DESIGN.md). |
| **Backend API** | ASP.NET Core + Entity Framework Core | The single front door for the dashboard. Manages topics, serves results, and triggers collection and analysis runs. | See [Backend guide](../app/backend/CLAUDE.md). |
| **Collector jobs** | Inside the .NET backend: "Collect now" queues a full run that a background worker (`PipelineWorker`) runs one topic at a time. Hangfire is the plan for scheduled collection later | Call the scraping services and the Threads API, save raw results, and normalise every platform into one common post format. | One `ISourceCollector` per source. |
| **Database** | PostgreSQL + pgvector, hosted on Supabase for the prototype ([D-020](DECISIONS.md#d-020-host-the-prototype-database-on-supabase)) | Topics, raw posts, cleaned posts, labels, embeddings, narratives and briefs. | The single store ([D-011](DECISIONS.md#d-011-single-postgresql-database-with-pgvector)). Details: [Database](DATABASE.md). |
| **NLP steps** | Inside the .NET backend ([D-026](DECISIONS.md#d-026-narratives-in-the-backend-with-a-local-open-source-embedding-model); the Python service of [D-010](DECISIONS.md#d-010-add-a-python-nlp-service) is not used for the prototype) | Clean text and detect language. Send posts to the LLM in batches for mood, stance and sarcasm. Compute embeddings with a local open-source model, group posts into narratives with k-means, and draft the daily brief. | Part of the backend. |
| **LLM API** | External: Groq, free plan ([D-025](DECISIONS.md#d-025-label-posts-with-groq-gpt-oss-20b-from-the-backend)) | Labelling (`gpt-oss-20b`) and brief writing (`gpt-oss-120b`). | [D-012](DECISIONS.md#d-012-two-tier-llm-via-api) |
| **Scraping services** | External: Apify, the `lance_api/x-tweet-scraper-api` actor for X ([D-027](DECISIONS.md#d-027-collect-x-posts-with-the-lance_api-apify-actor)); Instagram via Apify and the Meta Threads API later | Source data. | [D-001](DECISIONS.md#d-001-do-not-build-our-own-scrapers) to [D-004](DECISIONS.md#d-004-do-not-use-the-official-x-api-for-now) |

> The NLP work was first planned as a separate Python service (D-010). For the prototype it all runs in the .NET backend ([D-026](DECISIONS.md#d-026-narratives-in-the-backend-with-a-local-open-source-embedding-model)).

## Data sources

| Platform | Approach | Decision |
|---|---|---|
| X (Twitter) | Pay-per-result scraping service: Apify, `lance_api/x-tweet-scraper-api` ($0.30 per 1,000; 19 posts per keyword on the free plan). Quirks: [Notes](NOTES.md#collecting-x-posts) | [D-002](DECISIONS.md#d-002-use-ready-made-scraping-services-for-x-and-instagram), [D-004](DECISIONS.md#d-004-do-not-use-the-official-x-api-for-now) |
| Instagram | Apify, pay per result (not built yet) | [D-002](DECISIONS.md#d-002-use-ready-made-scraping-services-for-x-and-instagram) |
| Threads | Meta's free official Threads API (rationed). Fallback: buy via Apify (not built yet) | [D-003](DECISIONS.md#d-003-use-the-official-threads-api-for-threads) |

- No in-house scraping ([D-001](DECISIONS.md#d-001-do-not-build-our-own-scrapers)) and no historical data ([D-005](DECISIONS.md#d-005-no-historical-data)).
- Collection targets curated key accounts plus a small keyword set ([D-006](DECISIONS.md#d-006-monitor-key-accounts-and-a-small-keyword-set)), with the most-engaged posts first and retweets counted, not collected ([D-007](DECISIONS.md#d-007-collect-smart)).

## Data storage

These are conceptual layers in one PostgreSQL + pgvector database:

| Layer | What it holds |
|---|---|
| **Topics** | Analyst-defined keywords (English / Urdu / Roman Urdu), categories and key accounts. |
| **Raw posts** | Untouched source responses as JSONB, kept so they can be re-processed when models improve. |
| **Cleaned posts** | Deduplicated, normalised common post format with a language tag. Unique on platform + post ID ([D-016](DECISIONS.md#d-016-never-analyse-the-same-post-twice)). |
| **Labels** | Mood, stance and sarcasm per post, each with a confidence score, plus human corrections. |
| **Embeddings** | Vector per post (pgvector), used for narrative grouping. |
| **Narratives** | Groups of posts, growth indicators and links to member posts. |
| **Briefs** | AI-written daily briefs with links to source posts. |

**Detailed schema:** see [Database](DATABASE.md). The SQL scripts are the master copy ([D-021](DECISIONS.md#d-021-database-first-sql-scripts-are-the-master-copy)).

## NLP and AI layer

1. **Language detection:** English, Urdu (Urdu script) or Roman Urdu, including mixed text, by simple rules in the cleaning step ([D-024](DECISIONS.md#d-024-cleaning-rules-and-language-tagging-in-the-backend)).
2. **Per-post labels** (cheap LLM: Groq `gpt-oss-20b`, ~20 posts per request, strict JSON; [D-025](DECISIONS.md#d-025-label-posts-with-groq-gpt-oss-20b-from-the-backend)):
   - **Mood:** sentiment and emotion.
   - **Stance toward the topic:** supportive, critical or neutral.
   - **Sarcasm likelihood.**
   - Every label carries a **confidence score**. Low confidence sends the post to human review ([D-013](DECISIONS.md#d-013-confidence-score-on-every-label)).
   - Context such as the parent post or thread is used where available.
3. **Embeddings** for each post from the open-source `multilingual-e5-small` model, run locally, stored in pgvector.
4. **Narratives:** take each language's average out of the embeddings, group posts with k-means (number chosen by silhouette score), name each group with the stronger LLM, and flag growing narratives between full rounds ([D-026](DECISIONS.md#d-026-narratives-in-the-backend-with-a-local-open-source-embedding-model)).
5. **Daily brief:** the stronger LLM (`gpt-oss-120b`) writes the sentences; the code works out every figure, and each claim must cite real posts ([D-012](DECISIONS.md#d-012-two-tier-llm-via-api)).

**Biggest technical risk:** Roman Urdu accuracy and sarcasm detection. Both stay unproven until tested on our labelled domain set ([D-014](DECISIONS.md#d-014-build-a-labelled-domain-dataset)).

## Engineering practices

- Source collectors sit behind one interface, `ISourceCollector` ([D-015](DECISIONS.md#d-015-common-interface-for-every-data-source)).
- LLM calls are batched (~20 posts per request) with strict JSON output.
- Every label stores a confidence score. Low-confidence labels go to a human review queue, and corrections become the test set.
- Deduplicate and cache, so a post is never analysed twice ([D-016](DECISIONS.md#d-016-never-analyse-the-same-post-twice)).
- Test every pipeline step on ~100 posts before running the full collection.
- Set a **spending cap** on every paid service.
- Run the app locally (backend and dashboard on a laptop; Docker Compose from [D-017](DECISIONS.md#d-017-run-locally-with-docker-compose) isn't set up); the prototype database is on Supabase ([D-020](DECISIONS.md#d-020-host-the-prototype-database-on-supabase)).
- Never commit API keys or secrets.

## Algorithms (DAA course project)

PakPulse is also the team's semester project for a university **Design and Analysis of Algorithms** course. Three pipeline problems are solved with algorithms from the course, written from scratch and analysed ([D-023](DECISIONS.md#d-023-use-course-algorithms-only-where-they-fit-naturally)). Only problems the pipeline really has are included; nothing is added just to cover a course topic.

- **Course project title:** *PakPulse: Faster, Cheaper Processing for a Multilingual Social Media Listening System*.
- **Research question:** every post passes through the same pipeline, so each step's algorithm decides how fast it runs and how much the AI calls cost. Which algorithm gives the best speed and cost at each step?
- **Provisional plan.** The course has not yet issued a project requirements document. When it does, this section may change: algorithms may be added, swapped or dropped ([Progress → Open questions](PROGRESS.md#open-questions), question 16).
- **Another course group** is working on Roman Urdu spelling variants with string matching. Our string matching is for keyword filtering and copy-paste detection, not spelling variants, and should stay clearly separate. If the instructor sees too much overlap, the bin packing part is our most distinctive work.

| # | Pipeline problem | Course topic | Algorithms | Where it runs |
|---|---|---|---|---|
| 1 | Does a post mention the topic's keywords? Which posts are copy-paste duplicates or spam? | String matching | **KMP** for keyword matching; **Rabin-Karp** rolling hashes for copy-paste detection; **naïve** matching as the baseline | Cleaning step |
| 2 | Pack posts of different lengths into as few LLM requests as possible without going over the request size limit | Greedy algorithms, NP-completeness | **First Fit** and **First Fit Decreasing** bin packing | Analysis step, before labelling |
| 3 | Pick the most-engaged posts, overall and per narrative, for the dashboard and as evidence for the brief | Heaps / priority queues | **Top-K with a size-K min-heap**, compared with sorting everything | Narratives and reporting steps |

### 1. String matching

- **Keyword matching:** each topic keyword (`topic_keywords`) is searched for in each cleaned post. KMP runs in O(n + m) for a post of length n and a keyword of length m, while the naïve method is O(n·m) in the worst case. The text is normalised first (for example lower case for English and Roman Urdu). Urdu script is matched character by character in the same way.
- **Copy-paste detection:** Rabin-Karp hashes every run of k words in a post with a rolling hash, so each post becomes a set of fingerprints. Posts that share most of their fingerprints are near-copies (the same text posted again with small changes). This sits beside [D-016](DECISIONS.md#d-016-never-analyse-the-same-post-twice), which only catches the *same post* collected twice. Expected time is O(n + m); hash collisions make the worst case O(n·m), so matches are checked character by character.
- **Known limit:** exact matching does not catch Roman Urdu spelling variants (the same word spelt several ways). Keyword lists should include the common spellings.

### 2. Greedy bin packing for LLM batches

- Each post is an item whose size is its estimated token count, including any parent-post context. Each LLM request is a bin. Its capacity is the request size limit, and it holds at most about 20 posts ([D-012](DECISIONS.md#d-012-two-tier-llm-via-api)). The token limit depends on the LLM provider, which is not chosen yet (**TBD — to confirm with the team**).
- Fewer requests means less overhead and lower cost.
- Bin packing is **NP-hard**, so the best packing cannot be found quickly in general. First Fit uses at most about 1.7 × the best number of bins, and First Fit Decreasing at most 11/9 × the best + 6/9. First Fit Decreasing sorts the posts by size first, using a sort from the course. Results are compared against the lower bound ⌈total size ÷ capacity⌉.

### 3. Top-K with a heap

- A min-heap holding K posts gives the K most-engaged posts (from `post_metrics`) in O(n log K), compared with O(n log n) for sorting everything. That's a big saving when K (about 5–20 posts on a screen or in a brief) is much smaller than n (about 6,000 posts).
- It is used per narrative and for the brief's evidence posts, where the posts are already in memory during the pipeline run. Lists the dashboard reads straight from the database are still sorted by the database.

### How they are analysed

For each algorithm the project records:

- why it fits the problem
- its time and space complexity
- a short correctness argument
- measured performance on post data at increasing sizes (for example 100 to 6,000 posts): running time and the number of basic operations, such as character comparisons or heap swaps
- for bin packing, the number of LLM requests saved compared with fixed batches of about 20 posts

The deliverables are the algorithms running inside the pipeline and dashboard, plus a report with the complexity analysis and graphs.

Measurements use saved collection rounds only, never fresh scraping. The algorithm code lives in `PakPulse.Core/Algorithms/` in the backend ([Backend guide](../app/backend/CLAUDE.md#project-layout)). **Where the benchmarks run is TBD — to confirm with the team** ([Progress → Open questions](PROGRESS.md#open-questions)).

## Cost model

All figures are in Pakistani Rupees, converted at ~Rs 278 per USD. Services bill in USD, so rupee figures move with the exchange rate, and card payments from Pakistan may add bank or tax charges. Prices are approximate, as researched in Oct 2026, and **must be re-verified before purchase**.

**Unit prices**

| Source | Approx. cost per 1,000 posts |
|---|---|
| X via scraping services | Rs 40–110 |
| Instagram via Apify | Rs 420–750 |
| Threads via scraping services | Rs 830–2,220 (official API free but rationed) |
| Official X API (comparison) | ~Rs 1,390 |

**Prototype (one-off, ~Rs 2,000 budget):** an estimated ~Rs 1,000–2,000 in total for data and AI, with no hosting cost. The itemised budget and actual spend are tracked in [Progress → Budget tracker](PROGRESS.md#budget-tracker).

**Future monthly running cost** (data + AI + hosting only; excludes developer time)

| Scenario | Est. per month |
|---|---|
| Pilot (one topic, ~1,000 posts/day) | Rs 20,000–40,000 |
| Full system (~5,000 posts/day) | Rs 40,000–125,000 |
| Same volume via official X API | Rs 181,000–250,000 |

## Risks and constraints

- **Legal:** a legal view is needed on using scraping services for a government-linked client, because of ToS risk.
- **Data protection:** InfinityX Digital LTD is UK-based, so UK GDPR applies. Public posts are still personal data. A DPIA and a legitimate-interest basis are needed. Keep to aggregate analysis (see [Ethical boundary](#ethical-boundary)).
- **Hosting and data residency:** the client may require hosting in Pakistan. This matters beyond the prototype. The prototype database is on Supabase in Mumbai; we plan to self-host afterwards ([D-020](DECISIONS.md#d-020-host-the-prototype-database-on-supabase)).
- **Accuracy:** Roman Urdu and sarcasm detection are unproven until tested on a labelled domain set.
- **Threads API app review** may delay Threads data ([D-003](DECISIONS.md#d-003-use-the-official-threads-api-for-threads)).
- **Pakistan X access history:** X was blocked in Pakistan from Feb 2024 to May 2025. This affects comparisons with older local data, but API access from servers abroad is unaffected.
- **Existing subscriptions:** check whether the client already has a monitoring subscription whose data could be used.
- **Prices** are point-in-time estimates and must be re-verified.

Risks being tracked are listed in [Progress → Risks to watch](PROGRESS.md#risks-to-watch).

## Future extensions

- More sources: YouTube, Telegram, Bluesky, news via GDELT/RSS, and Reddit.
- **SignalR** live spike alerts on the dashboard (not needed for the demo).
- **Coordinated or bot activity detection:** bursts of near-identical posts, synchronised timing, and new accounts amplifying one hashtag. Mostly graph analysis plus heuristics.
- **BERTrend-style** early "weak signal" detection.
- Hourly scheduled collection via Hangfire (see [Flow](FLOW.md#prototype-vs-future-mode)).
