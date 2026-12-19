# PakPulse — Workflow and Data Flow

> **Purpose:** Explains how data moves through PakPulse, from a topic definition to the dashboard and daily brief.

**Related docs:** [Architecture](ARCHITECTURE.md) · [Decisions](DECISIONS.md) · [Progress](PROGRESS.md) · [Notes](NOTES.md) · [Backend guide](../app/backend/CLAUDE.md) · [Frontend design](../app/frontend/DESIGN.md) · [Root guide](../CLAUDE.md)

---

## The pipeline in plain language

1. **Set topics.** An analyst enters keywords and key accounts in English, Urdu and Roman Urdu ([D-006](DECISIONS.md#d-006-monitor-key-accounts-and-a-small-keyword-set)).
2. **Collect.** The collector pulls the latest posts from X, Instagram and Threads. The prototype uses 2–3 manual collection rounds; later collection will be hourly ([D-007](DECISIONS.md#d-007-collect-smart)).
3. **Save the originals.** Raw responses are stored untouched so they can be re-processed when models improve.
4. **Clean.** Remove duplicates and spam, normalise all platforms into one format, and tag the language. Keyword matching uses KMP, and copy-paste duplicates are found with Rabin-Karp fingerprints ([Architecture → Algorithms](ARCHITECTURE.md#algorithms-daa-course-project)).
5. **Analyse.** AI labels each post for mood, stance toward the topic and likely sarcasm, using context such as the parent post or thread where available. Posts are packed into LLM requests with greedy bin packing (First Fit Decreasing), so fewer requests are sent. Each label gets a confidence score, and uncertain posts go to a human for checking.
6. **Spot trends.** Group posts into the main narratives, flag fast-growing ones, and (later) detect coordinated or bot activity. The most-engaged posts in each narrative are picked with a heap (top-K).
7. **Report.** The dashboard, spike alerts (future) and a daily written brief that links to the actual posts.

## System-level data flow

1. The analyst creates a topic in the dashboard, and the API saves it.
2. "Collect": the collector pulls posts and stores them raw, then cleaned.
3. The backend labels new posts with the LLM and stores an embedding for each.
4. The backend groups posts into narratives and drafts the brief.
5. The dashboard reads everything from the API and displays it.

> Steps 3–4 run inside the .NET backend ([D-026](DECISIONS.md#d-026-narratives-in-the-backend-with-a-local-open-source-embedding-model)), not in the Python service first proposed in [D-010](DECISIONS.md#d-010-add-a-python-nlp-service).

```mermaid
sequenceDiagram
    actor Analyst
    participant UI as Dashboard (Next.js)
    participant API as Backend API (ASP.NET Core)
    participant COL as Collector jobs
    participant SRC as Scraping services / Threads API
    participant DB as PostgreSQL + pgvector
    participant NLP as NLP steps (in the backend)
    participant LLM as LLM API

    Analyst->>UI: Create topic (keywords + key accounts)
    UI->>API: Save topic
    API->>DB: Store topic
    Analyst->>UI: Click "Collect now"
    UI->>API: Trigger collection
    API->>COL: Run collectors
    COL->>SRC: Fetch latest posts
    SRC-->>COL: Raw results
    COL->>DB: Save raw (JSONB), then cleaned posts
    API->>NLP: Analyse new posts
    NLP->>DB: Read unanalysed posts
    NLP->>LLM: Batched labelling (~20 posts, strict JSON)
    LLM-->>NLP: Mood, stance, sarcasm + confidence
    NLP->>DB: Save labels + embeddings
    NLP->>NLP: Group into narratives
    NLP->>LLM: Draft daily brief (stronger model)
    LLM-->>NLP: Brief with post references
    NLP->>DB: Save narratives + brief
    UI->>API: Request results
    API->>DB: Query
    DB-->>API: Data
    API-->>UI: Trends, narratives, brief, review queue
```

## Prototype vs future mode

| Aspect | Prototype (now) | Future |
|---|---|---|
| Collection trigger | Manual **"Collect now"** button: a background worker runs the whole pipeline, one topic at a time, and the dashboard shows each step | **Hangfire** schedule |
| Frequency | Several collection rounds over a few days | Hourly |
| Volume | ~6,000 posts in total, across five demo topics (up to ~190 per topic per round on Apify's free plan) | ~1,000–5,000 posts/day |
| Demo data | **Collect once, save, and reuse for every demo. Never re-scrape for a demo.** | Live |
| Alerts | None | SignalR spike alerts |
| Hosting | Local laptop (database on Supabase) | **TBD** (data residency may require Pakistan) |

## Human review loop

1. Any label with a confidence score below a threshold goes to the **review queue**. The threshold is a placeholder 0.6 (`Labelling:ReviewThreshold`) until the team agrees one (open question 9).
2. An analyst checks the post in the dashboard and confirms or corrects the label.
3. Confirmations and corrections are saved as a new **human** label; the AI's label is kept beside it.
4. The corrected posts become the **labelled test set** used to measure accuracy, especially for Roman Urdu and sarcasm ([D-013](DECISIONS.md#d-013-confidence-score-on-every-label), [D-014](DECISIONS.md#d-014-build-a-labelled-domain-dataset)).

## Failure handling

What the prototype does today. Each step records itself, with any error, in `pipeline_runs`, and the dashboard's timeline shows it in plain words. Real cases: [Notes](NOTES.md).

| Situation | Intended behaviour |
|---|---|
| Scraping service down or erroring | The round is marked failed with the reason and its cost is still recorded; data already saved is kept; the next topic in the queue continues. Tweets returned without text are looked up again by link. Switching provider is a setting or a single class ([D-015](DECISIONS.md#d-015-common-interface-for-every-data-source), [D-027](DECISIONS.md#d-027-collect-x-posts-with-the-lance_api-apify-actor)). |
| Quota hit (e.g. Threads ~500 queries / 7 days) | Stop querying that source and use the fallback in [D-003](DECISIONS.md#d-003-use-the-official-threads-api-for-threads) if approved. |
| Spending cap reached | Every Apify run has a hard charge cap (`Apify:MaxChargeUsdPerRun`). Never raise a cap without approval from Rohail or Hasaan. |
| LLM returns invalid JSON | Groq rejects answers that break the schema; the client asks again. Rate limits: wait and retry; if the daily free allowance is used up, the step stops and the next run picks up unlabelled posts. |
| Too few posts for narratives | The step fails with "too few posts" (fewer than 16); collect another round. |
| Backend restarts during a run | The in-memory queue is lost; on startup, steps left running are marked failed. Re-queue with "Collect now" (or `?collect=false` to only fill in and process). |
| Post already analysed | Skip it ([D-016](DECISIONS.md#d-016-never-analyse-the-same-post-twice)). |
