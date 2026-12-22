# PakPulse — Progress

> **Purpose:** Tracks the current status, milestones, budget, open questions and next steps.

**Related docs:** [Architecture](ARCHITECTURE.md) · [Decisions](DECISIONS.md) · [Flow](FLOW.md) · [Notes](NOTES.md) · [Setup](SETUP.md) · [Backend guide](../app/backend/CLAUDE.md) · [Frontend design](../app/frontend/DESIGN.md) · [Root guide](../CLAUDE.md) · [README](../README.md)

---

## Current status

**Phase:** Prototype / proof of concept (last updated 2026-12-20)

**Picking this up?** Set up your laptop with [Setup](SETUP.md), then read [Notes → Start here](NOTES.md#start-here-rohail-2026-12-20): what we found and what to watch out for.

The pipeline works **end to end on real X posts**: collect (Apify, `lance_api` actor) → clean → label (GPT-6 Luna on OpenRouter) → embed (local model) → narratives → brief → dashboard. Everything runs in the .NET backend; the dashboard reads it through `GET /dashboard`, saves through the API, and shows each collection run as a step timeline.

| Topic | Posts | Narratives | Brief |
|---|---|---|---|
| Pakistan Navy & maritime security | 63 | 5 | yes |
| Pakistan Army & ISPR | 88 | 5 | yes |
| IMF programme & the economy | 93 | 6 | yes |
| Petrol prices | 24 | 2 | yes |
| Lahore smog | 11 | 0 (too few posts) | no |

Figures from 2026-12-19, one round per topic. Spend so far: Apify ≈ $0.22 of the free $5/month; Groq $0 (free plan).

**Next up:** settle the label definitions (open question 17) and improve the labelling prompt (labels are 72% right on stance, see [Notes → Label quality](NOTES.md#label-quality-check-2026-12-20)), then choose a stronger model (open question 18; three tested, all 85–91%); more collection rounds for every topic (growth trends need at least two full rounds; Lahore smog needs posts), reading the real narratives and labels for quality, and the review threshold (open question 9). Then the DAA benchmarks on the saved rounds.

PakPulse is also the team's **Design and Analysis of Algorithms course project** (presentations in the last weeks of the semester). The plan is in [DAA course project](#daa-course-project).

## Update log

### 2026-12-22: Faster dashboard (Hasaan)

- **What:** the dashboard had grown slow: 1–2.2 s a page, ~2.4 s for Logs, worse during a run. The cause was ~100–160 ms of round trip per Supabase query, with 6–7 queries run one after another on every click and every refresh. Two backend changes, no change to what is shown:
  - the dashboard's reads are kept in memory until the next database write ([D-031](DECISIONS.md#d-031-cache-dashboard-reads-in-memory-cleared-on-every-database-write));
  - on a cache miss, their queries run at the same time.
- **Checked:**
  - All 16 answers (`/dashboard` and `/logs` for 7 topics, `/topics`) are byte-for-byte the same as before.
  - Repeat requests take 2–4 ms with no database query; misses take ~0.15–0.5 s (was ~1 s).
  - Saving a topic clears the cache.
- **Not checked yet:** the cache during a real "Collect now" (steps and counts moving, Cancel). Watch it on the next run.
- **Not done (frontend):** the Logs page still loads the whole dashboard to find the topic id before calling `/logs`. With the cache this costs milliseconds.

### 2026-12-20: Logs page (Rohail)

- **What:** a **Logs** tab in the dashboard with the topic's collection rounds, read from what the pipeline already saves (no database change). At the top, the stance of each round as one bar per round. Below, every round newest first; picking one shows the posts it collected by platform, its cost, its stance and the change since the previous round, and the posts themselves (filterable by stance). "Fill in" and "resume" runs are folded into the round before them; the pipeline's steps are in a closed Processing details section. New endpoint `GET /topics/{id}/logs`. An **All platforms / X / YouTube** filter narrows the rounds, stance chart, stance and posts to one platform; on Pakistan Air Force round 4, X alone is 33% supportive and 17% critical (12 posts), YouTube alone 35% and 20% (282 posts).
- **Checked:** on Pakistan Air Force, round 4 shows X 12 and YouTube 300 with its 206 on-topic posts, and critical up 20 points since round 3; on Army, round 4 shows its 117 X posts with the later fill-in runs' cost included (Rs 10.70). No rounds were run to test it.
- **Not done:** which videos a YouTube round picked, and a record of topic and setting changes (keywords, description); both need a small database change.

### 2026-12-20: YouTube comments (Rohail)

- **What:** "Collect now" collects YouTube comments as well as X posts, in the same topic ([D-030](DECISIONS.md#d-030-add-youtube-comments-through-the-official-youtube-data-api)): recent videos from a keyword search and from the topic's YouTube channels, the 10 with the most comments, up to 30 comments each with replies. The video title goes to the AI as context (prompt `label-v4`). The Posts page has a Platform filter again, and Topic setup takes YouTube channels as key accounts. Database script `005_youtube.sql` applied.
- **Checked:** a full "Collect now" on Pakistan Air Force (100 posts): YouTube found 132 videos and took 300 comments from the top 10; X gave 12 posts. All steps through to the brief succeeded (216 posts in narratives). YouTube stances: 99 supportive, 57 critical, 40 neutral, 86 off-topic.
- **Fixed on the way:** unquoted multi-word keywords joined with `|` matched no videos on YouTube (it reads `Pakistan Air Force | PAF pilots` as an AND of the words), so each keyword is now quoted. A pre-existing bug: when the narratives step failed inside a full pipeline (e.g. too few posts), it re-saved earlier steps' spend entries, failed with a duplicate key and stayed "running"; it now keeps only its own unsaved spend.
- **Not done:** no YouTube channels added to any topic yet (keyword search only). Some comments are in Bengali (a Bangladeshi JF-17 video); the language tagger marks them `other`.

### 2026-12-20: Pakistan Air Force topic and labelling prompt v3 (Rohail)

- **New topic:** Pakistan Air Force, with 29 keywords (16 English, 7 Urdu, 6 Roman Urdu) and no key accounts. `Air Chief Marshal` was dropped after it pulled in an Indian Air Force tribute post; the description now says posts about other countries' air forces with no link to the PAF are off-topic.
- **Prompt `label-v3`:** a post about another country's military, government or economy is off-topic unless it involves the topic's subject (a joint exercise, a clash, a deal or a comparison). Mood is now the writer's own tone, so a tribute is positive even when its stance is critical or off-topic. Under `label-v2`, the Indian tribute post was labelled critical and negative, both at 0.99. Part of open question 17.
- **Not done:** not yet tested on a collection round. Posts labelled earlier keep their `label-v2` labels.

### 2026-12-20: AI switched to GPT-6 Luna on OpenRouter (Hasaan)

- **What:** every AI call (labels, narrative names, the brief) now uses `openai/gpt-6-luna` through OpenRouter ([D-029](DECISIONS.md#d-029-label-with-gpt-6-luna-through-openrouter)), closing open question 18. `GroqClient` became the provider-neutral `LlmClient`; the `Llm` section of `appsettings.json` picks the service and models.
- **Checked:** a test call returned the right JSON at the expected price, and Lahore smog's brief for 20 Dec was rewritten with Luna through the app (9 claims, 7 cited posts).
- **Not done:** posts labelled before the switch keep their `gpt-oss-20b` labels.

### 2026-12-20: Label quality check and setup guide (Hasaan)

- **Answer key:** all 330 labelled real posts labelled blind by Claude (an AI, not a human; 45 unsure posts flagged). The current model gets stance right on 72% (Roman Urdu 64%) and catches half the sarcasm; nearly all its errors carry high confidence, so the review queue misses them. Details: [Notes → Label quality](NOTES.md#label-quality-check-2026-12-20).
- **Paid model options checked:** Groq bills after use with no minimum and a monthly spend cap; OpenAI and Anthropic need $5 of prepaid credit; OpenRouter gives OpenAI, Anthropic, Google, DeepSeek and other models through one account.
- **Model comparison on OpenRouter:** GPT-6 Luna 86%, Claude Haiku 5.5 85%, DeepSeek V4.1 Flash 91% on stance, against 72% for `gpt-oss-20b`; all three cost cents for the 330 posts ($0.29 in all, including a run lost to a bug in the test program). Details: [Notes → Model comparison](NOTES.md#model-comparison-2026-12-20). The app still uses Groq until a model is chosen (open question 18).
- **Setup guide:** [Setup](SETUP.md) lists everything to configure before running it.

Newest first. One entry per round of work: what changed and where to read about it.

### 2026-12-20: End-to-end test, bug fixes, X only (Hasaan)

- **Tested:** 47 API checks (good and bad input for every endpoint, data consistency for all five topics) and 254 dashboard page loads (every page and filter for every topic, unknown ids, an Urdu search), plus an independent code review. All pass after the fixes, with no server errors. Test data was removed afterwards.
- **Fixed:** the Posts page crashed on posts with no date (44 posts; dates now come from the tweet id, which encodes the time, checked to within a second on 308 dated posts); a network timeout in the background worker could stop the whole backend; an empty search result could overwrite a known post's likes with zeros; a failed fill-in threw away search results already paid for; the brief counted off-topic posts; "Confirm" in the review queue saved the dashboard's simplified values (mixed mood as neutral); the same keyword in two languages gave an error; creating a topic accepted a blank name or keywords marked mixed; the overview could show "NaN"; the timeline briefly showed the previous run when a new one started; a brief written before 5 a.m. Pakistan time got the day before's date; narrative naming spend was lost when the step failed.
- **X only:** Instagram and Threads removed from the dashboard (filters, figures, account options) and the docs ([D-028](DECISIONS.md#d-028-x-only-no-instagram-or-threads)).
- **Known, not fixed:** unknown post, narrative or brief ids answer HTTP 200 with a "Nothing here" message instead of 404 (Next.js streams the page before it knows); the manual step endpoints don't check whether the background pipeline is running the same topic.

### 2026-12-19: First real data on the dashboard (Hasaan)

- **Result:** four of the five topics have real posts, narratives and a brief: Navy 63 posts (5 narratives), Army & ISPR 88 (5), IMF 93 (6), Petrol prices 24 (2). Lahore smog has 11 on-topic posts, too few for narratives yet (X returned almost nothing for its keywords twice).
- **Found in lance_api's output:** about half the English search results came back as empty shells (an id and a link, no text or date); Urdu and Roman Urdu searches didn't. Looking a tweet up by its link fills it in, so the collector now does that after every search. Lookups have a free-plan per-minute limit (`FREE_USER_MINUTE_LIMIT`): they go in batches of 20 and retry after a minute. A search that finds nothing writes a blank row with an empty tweet id; both parsers now skip those (4 such blank posts were deleted).
- **Pipeline:** "Collect now" has a second mode, fill in and process (`POST /topics/{id}/pipeline?collect=false`), which fills in posts collected without text and then runs cleaning, labelling, narratives and the brief, shown on the timeline like a normal run. `POST /topics/{id}/refill` does the fill-in step alone. Narratives now adapt to small topics (fewer groups; at least 16 posts), and narratives and the brief record why they couldn't run. A run that stopped part-way shows where on the timeline.
- **Cost today:** Apify ≈ $0.10 in total so far (tests, failed xquik runs and real collection), all from the free credit. Groq labelling stayed within the free plan.
- **Next:** more rounds for every topic (especially Lahore smog), review the real narratives and labels, and decide the review threshold (open question 9).

### 2026-12-19: Switched the X scraper to lance_api (Hasaan)

- **Why:** xquik kept returning nothing (its service busy); twitterapi.io shut down the same day; the reliable `apidojo` actor needs a $19/month Apify plan. Decision: [D-027](DECISIONS.md#d-027-collect-x-posts-with-the-lance_api-apify-actor).
- **Test:** `lance_api` returned 39 posts in 18 seconds for three Navy keywords ($0.011); `danek` returned none. The new `LanceTweetParser` parsed 38 of 39 rows (one was an empty-search placeholder, skipped).
- **First real round:** the Navy topic collected 90 posts in about a minute (some Roman Urdu keywords had almost no recent posts); cleaning kept 46, dropping 44 copy-paste repeats. The other topics follow in the queue.
- **Fixed on the way:** lance_api rejects an empty account list, so lists are only sent when they have items (the failed tries were refused before running, at no cost).

### 2026-12-19: Collection progress on Topic setup (Hasaan)

- **What:** the collection panel shows where a run is: a progress bar and a vertical timeline of five steps in plain words (collecting posts, cleaning, reading posts with AI, finding the main storylines, writing the brief). Circles and lines are highlighted up to the current step; labelling shows "60 of 150 posts read"; a failed step says why in plain words; a topic waiting behind another says "Waiting to start". The page refreshes itself every 5 seconds while a run is going.
- **Backend:** the queue now tells "running" from "queued" and when a run started; labelling saves its count after each batch; on startup the worker marks steps left "running" by a restart as failed, so they don't look stuck.
- **Collection:** the first Navy run stayed busy for 10 minutes and was aborted ($0.009, no tweets); after the restart all five topics were queued again.

### 2026-12-19: Five real topics; mock data removed (Hasaan)

- **Topics (open question 2):** Hasaan chose five from ten suggestions: Pakistan Navy & maritime security, Pakistan Army & ISPR, IMF programme & the economy, Petrol prices, Lahore smog. Each has 10 keywords (4 English, 3 Urdu, 3 Roman Urdu) and a description for stance. First round: 150 posts per topic, queued through the background pipeline.
- **Why 150:** Groq's free plan labels about 1,400 posts a day (200,000 tokens, ~140 per post), and part of the day's allowance had gone on testing. Later rounds add more.
- **Mock data removed:** the mock topic and its 500 posts, labels, narratives and briefs were deleted from Supabase (spend history kept); the mock collector and its file, and the dashboard's hand-written mock data and `PAKPULSE_DATA=mock`, were removed. The X collector is always Apify now.
- **Dashboard:** a topic picker in the sidebar (kept in a cookie, also shown on phones); an empty overview for topics with no posts yet (it used to crash); the logo is larger (24px, bold) and brighter, with a new Leaf accent (`#9ed9a8`) for the mark and "Pulse".
- **Collection:** xquik was busy again when the first topic started (repeated HTTP 503 from X). Failed runs cost about half a cent each and are recorded as spend.

### 2026-12-19: Real X collector (Hasaan)

- **What:** `ApifyXCollector` runs the xquik actor with the topic's keywords (and `from:handle` for key accounts), latest first, waits for it, reads all results and parses them with the same `XquikTweetParser` as the mock. Each run has Apify's own hard charge cap (`Apify:MaxChargeUsdPerRun`, $1 by default). `Collection:XSource` picks `apify` or `mock`; it stays `mock` until the demo topic exists.
- **Failed runs still cost money:** a run that returns nothing now raises `CollectionFailedException` with its cost, and the cost is saved as a spend entry anyway. The collect endpoint answers 502 with the reason instead of an error page.
- **Test:** a 100-tweet run on a separate test topic ("pakistan army", "پاک فوج", "pak fauj", cap $0.05) got nothing: xquik's own service was busy for 6 minutes (HTTP 503 from X for every search), 4 minutes after the successful 20-tweet test. Cost $0.0055. The empty test topic was deleted.
- **Risk:** xquik works but is often overloaded. Collecting ~6,000 tweets may need several tries at quieter times, or a second actor as a fallback (`altimis/scweet` allows a 3,000-tweet trial on the free plan).

### 2026-12-19: xquik actor works (Hasaan)

- **Test:** 20 tweets for "pakistan army" (latest first) from `xquik/x-tweet-scraper` in 46 seconds, for $0.0035 in total. Earlier the same day the actor's own service was overloaded.
- **Parser checked on real data:** all 20 rows parsed with dates, authors, links, text, engagement, replies (9), quotes with their text (3) and hashtags. One fix: images are in `mediaUrl` (the parser had taken the `t.co` short link).
- **Seen in real posts:** besides English, Urdu and Roman Urdu, there are posts from across the border, some in Bengali written in English letters, and hostile or offensive posts. The language rules will tag Bengali in English letters as English or other, and the LLM's off-topic and stance labels have to cope with propaganda.
- **Next:** `ApifyXCollector` (same parser) in place of `MockXCollector`, then the demo topic and keywords (open question 2).

### 2026-12-19: Dashboard saves to the backend (Hasaan)

- **Topic form:** "Save topic" saves the name, description, keywords and key accounts (`PUT /topics/{id}`).
- **Review queue:** "Confirm" and "Save correction" save the analyst's labels as a new human label with confidence 1.0; the AI's label is kept beside it, so each pair goes into the test set ([D-013](DECISIONS.md#d-013-confidence-score-on-every-label), [D-014](DECISIONS.md#d-014-build-a-labelled-domain-dataset)). The post's review items are resolved and it leaves the queue. "Skip for now" is not saved.
- **"Collect now":** runs the whole pipeline (collect, clean, label, embed, narratives, brief) in the background with .NET's `BackgroundService` and a `Channel` queue, so a run of several minutes doesn't hold the page. The collection panel shows the latest steps from `pipeline_runs`, including errors. A second start while one runs is refused.
- **Checked** through the API: the topic and review saves (then undone), and a full background run on the mock topic in about a minute. It added a second full round, identical to the first, because the mock file is the same 500 tweets. The buttons themselves were not clicked (no browser access in this session).
- **Next:** real tweets (retry xquik; demo topic and keywords, open question 2).

### 2026-12-19: Dashboard connected to the backend (Hasaan)

- **What:** the backend's `GET /dashboard` (`DashboardReader`, `PakPulse.Infrastructure/Dashboard/`) returns everything the dashboard shows in one response, already in the dashboard's shapes. The dashboard's `src/lib/api.ts` loads it once per page and keeps its own filtering, sorting and paging. `PAKPULSE_DATA=mock` still shows the old hand-written mock ([Frontend design → Running locally](../app/frontend/DESIGN.md#running-locally)).
- **Codes aligned (open question 12):** the dashboard now uses the database's language codes (`roman_ur`, plus `mixed` and `other`).
- **Choices:** off-topic posts are left out of the dashboard and of narratives (the "navy blue suit" group is gone; 7 narratives now). "Mixed" mood shows as neutral. Test rounds are hidden. Mock posts get no source link.
- **Checked:** every screen loads with the mock topic's data (411 on-topic posts); `GET /dashboard` takes under a second. Not checked by eye yet (no browser access in this session).
- **Found:** after the changes every page failed on the Urdu Google font; deleting the `.next` build cache fixed it. Next.js 16.4.2 also printed a security upgrade notice when starting: 7 moderate advisories (caching, Edge runtime, image optimisation). Upgraded to 16.5.3 the same day; `npm audit` now finds 0 vulnerabilities, the build passes and every screen loads.

### 2026-12-19: Daily brief (Hasaan)

- **What:** `BriefWriter` (`PakPulse.Infrastructure/Briefs/`) writes the daily brief with `gpt-oss-120b` on Groq; `BriefPrompt` and `BriefFormat` are in `PakPulse.Core/Briefs/`. Endpoints: `POST /topics/{id}/brief` (one brief per topic per day; running it again replaces that day's) and `GET /topics/{id}/brief`.
- **How it stays honest:** the code works out every figure (stance, mood, sarcasm and language shares); the model only writes the sentences. It gets each narrative's most-engaged posts and the most-engaged posts overall (top-K heap), without authors, and every claim must cite at least one of those posts, or it is dropped. A "Data notes" section is written by the code.
- **Format (open question 11):** sections of numbered claims, as the dashboard shows them, stored as Markdown in `briefs.content_markdown` with each claim's post ids at the end (`[cites: 101, 205]`); `brief_citations` lists every cited post. The GET endpoint returns sections, claims and the cited posts.
- **Result on the mock topic:** 13 claims in Summary, Narratives to watch and Mood and tone, citing 18 posts in English, Urdu and Roman Urdu; no claim dropped. Every percentage in the brief matched the database. One claim called the 53% supportive share "celebrating pride", which is a little broader than the figure. Cost $0 (free plan).
- **Next:** connect the dashboard to the API, replacing its mock data.

### 2026-12-19: Embeddings and narratives (Hasaan)

- **What:** narratives built in the .NET backend ([D-026](DECISIONS.md#d-026-narratives-in-the-backend-with-a-local-open-source-embedding-model)). `E5Embedder` runs the open-source `intfloat/multilingual-e5-small` model locally with ONNX Runtime; `PostEmbedder` stores a vector per clean post; `NarrativeBuilder` groups them with ML.NET k-means and names each group with `gpt-oss-120b` on Groq. Endpoints: `POST /topics/{id}/embed`, `POST /topics/{id}/narratives`, `GET /topics/{id}/narratives`. New packages: Microsoft.ML.OnnxRuntime, Microsoft.ML.Tokenizers, Microsoft.ML.
- **Model files:** downloaded once (475 MB) into `~/.pakpulse/models/multilingual-e5-small/`, outside the repo; SHA-256 checked against Hugging Face. Rohail needs to download them too ([Backend guide](../app/backend/CLAUDE.md#secrets-and-connection)).
- **Found:** raw embeddings grouped posts by language: an English and a Roman Urdu post about the same rescue were less alike than two Roman Urdu posts on different subjects. Taking each language's average out of the vectors fixed it: narrative purity went from about 50% to about 90%.
- **Result on the mock topic:** 11 narratives (the silhouette score chose 11 of 6–14), 93% of posts in the right narrative, every narrative mixing all languages. 455 posts embedded in 6 seconds; narratives built and named in about 15 seconds. The same posts give the same narratives every run.
- **Growth:** only full collection rounds count (test rounds are samples), so with one full round the mock narratives show no growth yet.
- **Caveat:** the mock tweets reuse sentences, which flatters these scores. Re-check on real posts.
- **Next:** the daily brief (`gpt-oss-120b`), then connect the dashboard to the API.

### 2026-12-19: LLM labelling with Groq (Hasaan)

- **What:** `ILlmClient` and the labelling prompt (`PakPulse.Core/Labelling/`), `GroqClient` (`PakPulse.Infrastructure/Llm/`) and `PostLabeller` (`PakPulse.Infrastructure/Labelling/`), run by `POST /topics/{id}/label`. Provider and model: [D-025](DECISIONS.md#d-025-label-posts-with-groq-gpt-oss-20b-from-the-backend). Settings in `appsettings.json` (`Groq`, `Labelling`); the key in user secrets as `Groq:ApiKey`.
- **Result on the mock topic:** all 455 clean posts labelled, scored against the intended storyline of each mock tweet. Stance 97% correct (437 of 451; spam left out), sarcasm caught in 54 of 56 sarcastic posts. 2 posts went to the review queue. Cost $0 (free plan; about $0.02 at list price).
- **Prompt fix:** with `label-v1` the model read "sarcasm confidence" as "how sarcastic", so 75 of 100 posts went to review. `label-v2` says confidence means "how sure you are" and lists common sarcasm signs. The v1 test labels were deleted.
- **Found:** Groq rejected one answer that wrote the emotion "angry" instead of "anger" (HTTP 400, `json_validate_failed`); the client now asks again.
- **Found:** the LLM's language guess matched the answer key for only 58% of posts (it over-uses "mixed"), against 92% for the cleaning rules. `posts.language` from cleaning stays the official tag; the LLM's guess is kept in `post_labels.language_detected`.
- **DAA finding:** bin packing used 14 requests, the same as fixed batches of 20 and the lower bound. Mock posts are short, so the 20-posts-per-request limit binds before the token limit. Bin packing should save requests on real data with long posts and reply context, or with a higher post limit. Worth covering in the report.
- **Open:** with the placeholder threshold 0.6, only 2 of 455 posts go to review, too few to build the labelled test set ([D-014](DECISIONS.md#d-014-build-a-labelled-domain-dataset)). The threshold is open question 9.
- **Next:** embeddings and narrative grouping, then the daily brief.

### 2026-12-19: Cleaning and language tagging (Hasaan)

- **What:** the cleaning step ([D-024](DECISIONS.md#d-024-cleaning-rules-and-language-tagging-in-the-backend)): `TextNormaliser` and `LanguageDetector` (`PakPulse.Core/Cleaning/`), and `PostCleaner` (`PakPulse.Infrastructure/Cleaning/`), run by `POST /topics/{id}/clean`. It uses the DAA code: KMP counts keyword mentions, and Rabin-Karp fingerprints find near-copies.
- **Database:** [004_post_keyword_hits.sql](../app/database/migrations/004_post_keyword_hits.sql) adds `posts.keyword_hits`. Run on Supabase on 2026-12-19.
- **Mock data fixed:** the first mock file built ~470 posts from ~95 sentences, so cleaning dropped 271 of 500 as near-copies. The tweets now add varied follow-up sentences, places and figures (487 distinct texts of 500).
- **Result on the mock topic (topic 5):** 455 clean, 45 near-copies dropped (20 from the 3 spam-bot clusters, 25 ordinary repeats). Languages: 204 English, 151 Roman Urdu, 83 Urdu, 17 mixed. Keyword hits: 204 clean posts have none, so dropping on keywords would have lost them. A second run changes nothing.
- **Language check:** 93% correct on mock posts whose language is known; English, Urdu and Roman Urdu were all right, and the misses were code-mixed posts.
- **Next:** LLM labelling (mood, stance, sarcasm + confidence), which needs the LLM provider (open question 3) and the request size limit for bin packing (open question 15).

### 2026-12-19: X collection on mock data, Apify actor tests (Hasaan)

- **What:** added `ISourceCollector` and the common types a collector returns (`PakPulse.Core/Collection/`), and `PostIngestion` (`PakPulse.Infrastructure/Collection/`), which saves a batch to `raw_posts`, `posts` and `post_metrics`. A post repeated in a batch or already in the round is skipped; a post seen again in a later round has its engagement updated, not a second row ([D-016](DECISIONS.md#d-016-never-analyse-the-same-post-twice)). No Apify collector yet.
- **Checked:** a throwaway smoke test (not committed) against Supabase ingested fake posts over two rounds and checked every count and link, then deleted its rows.
- **Apify account:** created on the Free plan, which gives $5 of credit a month. The token is in user secrets as `Apify:Token`.
- **Actor tests** (20 tweets for "pak navy", latest first), all on 2026-12-19:
  - `scraping_solutions/twitter-x-scraper-post-timeline-search-replies` ($1 per 1,000): 0 tweets in 2 runs, provider errors on the actor's side. Charged nothing.
  - `apidojo/tweet-scraper`: not tested. Its README says Free plan users can't call it through the API and get at most 10 items per run.
  - `xquik/x-tweet-scraper` ($0.15 per 1,000, ~99% of its runs succeeded over the last 30 days): 0 tweets in 3 runs over an hour; its own service was busy (HTTP 503).
  - `apidojo/twitter-scraper-lite`, `codeperfection`, `danek`, `lance_api`, `apisamurai`: not tested. On the Free plan they allow only about 10–20 tweets per run.
  - `altimis/scweet` ($0.30 per 1,000 + $0.006 per run; at least 100 tweets per run): 0 tweets in 1 run, "at its capacity". On the Free plan it is a trial of 3,000 tweets in total.
  - Three actors were overloaded at the same time, so the cause may be on X's side. Spent ≈ $0.01 in total (compute for the failed runs).
- **Mock data instead, for now (Hasaan's call):** 500 fictional tweets about a fictional naval exercise ("Exercise Blue Horizon 26"), in xquik's output shape: English, Urdu, Roman Urdu and mixed, several narratives, sarcasm, off-topic noise and copy-paste spam clusters, plus 25 retweets and 5 repeated rows to exercise the filters. All accounts are invented. File: `PakPulse.Infrastructure/Collection/MockData/x-mock-tweets.json`.
- **Code:** `XquikTweetParser` (one xquik row → common post format; skips retweets), `MockXCollector` (reads the mock file through that parser), `CollectionRunner` (opens a round, collects, saves, logs `pipeline_runs` and any cost in `spend_entries`) and the first endpoints ([Backend guide → API endpoints](../app/backend/CLAUDE.md#api-endpoints)).
- **Loaded into Supabase:** "Pak Navy: Exercise Blue Horizon (MOCK DATA)", with 10 keywords. Round 1 was a 100-post test run; round 2 the full file. Result: 500 posts. (Reloaded as topic 5 after the cleaning update below made the mock text more varied.)
- **Next:** cleaning and language tagging on these 500 posts. Retry xquik later; when it works, write `ApifyXCollector` (same parser) and swap it in for `MockXCollector` in `DependencyInjection.cs`.

### 2026-12-19: DAA algorithms written (Hasaan)

- **What:** added `PakPulse.Core/Algorithms/`: naïve, KMP and Rabin-Karp keyword matchers behind one `IStringMatcher` interface, a Rabin-Karp copy-paste detector, First Fit and First Fit Decreasing bin packing with a lower bound, a binary min-heap, and top-K (heap and sort-everything baseline). Each takes an optional `OperationCounter` that counts comparisons for the benchmarks. Written by us, as [D-023](DECISIONS.md#d-023-use-course-algorithms-only-where-they-fit-naturally) says.
- **Checked:** a throwaway test program (not committed) compared every algorithm with a simple reference answer on thousands of random inputs, including Urdu text. All passed.
- **First numbers:** on a worst case for naïve matching (10,000 characters), naïve made 507,450 comparisons, KMP 19,950 and Rabin-Karp 9,950. Top 10 of 6,000 posts took 6,298 comparisons with the heap and 80,146 by sorting.
- **Found:** with a limit of 20 posts per request, First Fit Decreasing can use *more* requests than First Fit (503 vs 468 on random sizes); without the limit it matches the lower bound. The 11/9 guarantee is for plain bin packing only. Worth covering in the report.
- **Added:** root rule 12, use existing libraries and keep it simple, except the course algorithms ([Root guide](../CLAUDE.md#working-rules-for-claude-code)).
- **Next:** a relevance score (keyword hits + engagement) ranked with top-K, then benchmarks and API endpoints.

### 2026-12-09: DAA course project plan (Rohail)

- **What:** PakPulse will also be the semester project for the Design and Analysis of Algorithms course. Three course topics that fit the pipeline naturally were chosen: string matching, greedy bin packing (with NP-completeness) and heaps for top-K. Topics that would have to be forced in were left out.
- **Decided:** [D-023](DECISIONS.md#d-023-use-course-algorithms-only-where-they-fit-naturally).
- **Course post:** drafted under the title *PakPulse: Faster, Cheaper Processing for a Multilingual Social Media Listening System*, in the same format as other groups' posts (title, members, research question, algorithms with complexities, evaluation, output).
- **Provisional:** the plan may change once the course issues its project requirements document (open question 16).
- **Read first:** [Architecture → Algorithms](ARCHITECTURE.md#algorithms-daa-course-project).
- **Docs only.** No code yet.

### 2026-11-16: Backend Api layer and first database connection (Rohail)

- **What:** added `PakPulse.Api` (an empty ASP.NET Core web project) with `GET /health/db`. `Program.cs` reads the connection string from user secrets, calls `AddInfrastructure()` and checks the connection with `CanConnectAsync()`.
- **Checked:** `/health/db` returns "Database connection OK" against the real Supabase database. This is the first time the backend has connected.
- **Found:** the Supabase project had paused itself (free projects pause after 7 days without use). The error was `tenant/user ... not found`. Restoring the project in the Supabase dashboard fixed it.
- **Smoke test passed** (temporary endpoint, not committed): saved a Topic and a TopicKeyword with `Language.RomanUr`. The database stored `roman_ur`, `created_at` was filled by `now()`, reading back through EF returned `RomanUr` and `IsActive = true`, editing the topic moved `updated_at` forward, and both rows were deleted afterwards.

### 2026-11-16: Backend Infrastructure layer (Hasaan)

- **What:** added `PakPulse.Infrastructure`: the `DbContext`, one configuration per table, a snake_case enum converter and `AddInfrastructure()` for the Api to call. Packages: Npgsql EF Core provider, EFCore.NamingConventions, Pgvector.EntityFrameworkCore.
- **Checked:** EF's generated view of the tables matches `001_initial_schema.sql` (columns, types, keys, delete rules), and every enum round-trips to its database text. Not yet tested against Supabase.
- **Next:** `PakPulse.Api` with the connection string in user secrets and a `/health/db` check.

### 2026-11-11: Backend Core layer (Hasaan)

- **What:** created the backend solution (`app/backend/PakPulse.slnx`) and the `PakPulse.Core` project: 16 entity classes matching the tables and 14 enums matching the allowed-value lists. No database connection yet.
- **Reviewed:** an independent review found it matches the SQL scripts exactly; its notes for the next layer are in the [Backend guide](../app/backend/CLAUDE.md#database-schema).
- **Next:** `PakPulse.Infrastructure` (EF Core mapping and Supabase connection), then `PakPulse.Api` with a `/health/db` check.

### 2026-10-22: Dashboard redesign, the Forest frame (Rohail)

- **What:** every screen restyled after comparing mock-ups. The light theme stays, framed in dark green (sidebar and the overview's pulse band). There's no serif, and numbers are in monospace. Explanations moved behind ⓘ buttons. Confidence is shown as a signal meter, and the brief is laid out as numbered claims with their sources.
- **Overview:** a new pulse line of post volume, varied key figures, "Narratives to watch" with trend lines, and "Three things to know" beside the posts behind them.
- **Decided:**
  - [D-022](DECISIONS.md#d-022-dashboard-look-the-forest-frame)
  - no dark mode (tried and rejected as AI-looking)
  - emotions colored by the mood they lean to
- **Read first:** [Frontend design → Look and feel](../app/frontend/DESIGN.md#look-and-feel-the-forest-frame).
- **Removed:** the unused Recharts chart and the Recharts package. All charts are now plain SVG and CSS.

### 2026-10-20: Database set up on Supabase (Rohail)

- **What:** created the Supabase project (free plan, Mumbai) and built all 16 tables in the `pakpulse` schema, with Row Level Security on. No data yet.
- **Decided:**
  - tables first, with SQL scripts as the master copy ([D-021](DECISIONS.md#d-021-database-first-sql-scripts-are-the-master-copy))
  - Supabase for the prototype only, self-host later ([D-020](DECISIONS.md#d-020-host-the-prototype-database-on-supabase))
  - the emotion list now matches the dashboard's
  - "snapshot" renamed to "collection round" everywhere in the docs
- **Added:**
  - SQL scripts in [app/database/migrations/](../app/database/migrations/)
  - the database guide [DATABASE.md](DATABASE.md)
  - a root `.gitignore`
- **Read first:** [DATABASE.md](DATABASE.md), then D-020 and D-021.
- **For the dashboard:** the frontend code still says "snapshot" and uses `ru` for Roman Urdu (see open questions 11–12).

### 2026-10-19: Dashboard prototype on mock data (Hasaan)

- All screens built on made-up data, plus the logo and palette ([Frontend design](../app/frontend/DESIGN.md)) and the frontend stack decision ([D-019](DECISIONS.md#d-019-frontend-stack-app-router-css-modules-recharts)).

## Completed so far

- [x] Research: data access, platforms, NLP approaches and existing tools (see [Decisions → Alternatives researched](DECISIONS.md#alternatives-researched)).
- [x] Data collection strategy ([D-006](DECISIONS.md#d-006-monitor-key-accounts-and-a-small-keyword-set), [D-007](DECISIONS.md#d-007-collect-smart)).
- [x] Cost estimates ([Architecture → Cost model](ARCHITECTURE.md#cost-model)).
- [x] Prototype scope: one topic, ~6,000 posts, 2–3 collection rounds, local run.
- [x] Proposed architecture ([Architecture](ARCHITECTURE.md)).
- [x] Database created on Supabase: schema `pakpulse`, 16 tables, RLS on (2026-10-20; [Database](DATABASE.md)).
- [x] Backend layers, collection, cleaning, labelling, narratives, brief and dashboard connection (2026-11 to 2026-12-19; see the update log).

## Prototype milestones

- [ ] 1. Confirm the [open questions](#open-questions). *Most resolved; 7, 9, 13, 14 and 16 still open.*
- [x] 2. Choose the demo topic, ~10 keywords (English / Urdu / Roman Urdu) and key accounts. *Five topics with 10 keywords each (2026-12-19); no key accounts yet.*
- [ ] 3. Set up accounts and spending caps (Apify / twitterapi.io, LLM provider). *Apify (free plan, $5/month, hard cap per run) and Groq (free plan) done 2026-12-19; twitterapi.io shut down.*
- [ ] 4. Repo scaffolding: database *done (Supabase, 2026-10-20)*; backend Core layer *done (2026-11-11)*, Infrastructure *done (2026-11-16)*, Api with database health check *done (2026-11-16)*; no separate NLP service ([D-026](DECISIONS.md#d-026-narratives-in-the-backend-with-a-local-open-source-embedding-model)).
- [x] 5. X collector, tested on 100 posts. *X done on real data (2026-12-19, [D-027](DECISIONS.md#d-027-collect-x-posts-with-the-lance_api-apify-actor)); Instagram and Threads dropped 2026-12-20, [D-028](DECISIONS.md#d-028-x-only-no-instagram-or-threads).*
- [x] 6. Cleaning + language tagging (2026-12-19, first on mock data, now on real posts; [D-024](DECISIONS.md#d-024-cleaning-rules-and-language-tagging-in-the-backend)).
- [x] 7. LLM labelling (mood, stance, sarcasm + confidence) (2026-12-19, first on mock data, now on real posts; [D-025](DECISIONS.md#d-025-label-posts-with-groq-gpt-oss-20b-from-the-backend)).
- [x] 8. Embeddings + narrative grouping (2026-12-19, first on mock data, now on real posts; [D-026](DECISIONS.md#d-026-narratives-in-the-backend-with-a-local-open-source-embedding-model)).
- [x] 9. Daily brief generation (2026-12-19, first on mock data, now on real posts).
- [x] 10. Dashboard screens ([Frontend design](../app/frontend/DESIGN.md)). *Built on mock data (2026-10-19), redesigned (2026-10-22, [D-022](DECISIONS.md#d-022-dashboard-look-the-forest-frame)), connected to the backend with saving, a topic picker and the collection timeline (2026-12-19).*
- [ ] 11. Run 2–3 collection rounds (~6,000 posts) and save them. *Round 1 done for five topics (≈ 280 posts kept after cleaning); more rounds next.*
- [ ] 12. Demo rehearsal using saved data only.

## DAA course project

The algorithms and how they are analysed: [Architecture → Algorithms](ARCHITECTURE.md#algorithms-daa-course-project). Why only these: [D-023](DECISIONS.md#d-023-use-course-algorithms-only-where-they-fit-naturally).

- [x] Project description drafted for the course post (2026-12-09).
- [ ] Get the course's project requirements document and update this plan to match (open question 16).
- [ ] Decide where the algorithm code and benchmarks live (open question 13). *Code: `PakPulse.Core/Algorithms/` (2026-12-19). Benchmarks: still open.*
- [x] String matching: naïve, KMP and Rabin-Karp, with keyword matching and copy-paste detection (code 2026-12-19; used in the cleaning step since 2026-12-19).
- [x] Greedy bin packing: First Fit and First Fit Decreasing for LLM batches (code 2026-12-19; used for labelling batches since 2026-12-19).
- [x] Top-K with a min-heap (code 2026-12-19; used for narrative example posts and brief evidence since 2026-12-19).
- [ ] Benchmarks on post data at increasing sizes (real collection rounds are now saved; mock data was removed).
- [ ] Written analysis per algorithm: fit, complexity, correctness, measured results.
- [ ] Presentation. Date **TBD — to confirm with the team**.

Later additions are possible if a new course topic fits a real pipeline problem.

## Budget tracker

Prototype budget: **Rs 2,000 (one-off)**. All figures are in Pakistani Rupees at ~Rs 278 per USD. Services bill in USD, so the rupee cost moves with the exchange rate, and card payments from Pakistan may add bank or tax charges. Re-verify prices before buying.

| Item | Estimated | Actual |
|---|---|---|
| X data (~5,000 tweets) | Rs 200–550 | ≈ Rs 62 so far (≈ $0.22 of Apify's free $5 credit: tests, failed xquik runs, round 1) |
| AI analysis | Rs 300–800 | Groq: Rs 0 until 2026-12-20 (free plan). OpenRouter from 2026-12-20 (GPT-6 Luna, ≈ $0.05 per 1,000 posts): credit bought TBD — to confirm with Hasaan; ≈ $0.29 used by the model comparison, key capped at $2 |
| Hosting | Rs 0 (local app + Supabase free plan) | Rs 0 |
| **Total** | **~Rs 1,000–2,000** | **OpenRouter credit only** (everything else within free plans) |

Budget tips:
- Test on 100 posts first.
- Set a spending cap on each service.
- Never re-scrape for a demo.
- Apify's Free plan gives $5 of credit a month (account created 2026-12-19).

## Open questions

| # | Question | Status |
|---|---|---|
| 1 | **Python NLP service ([D-010](DECISIONS.md#d-010-add-a-python-nlp-service))**: accept it or go .NET-only? If accepted, where does it live in the repo? | Resolved 2026-12-19: .NET only for the prototype ([D-026](DECISIONS.md#d-026-narratives-in-the-backend-with-a-local-open-source-embedding-model)) |
| 2 | **Demo topic** (a recent naval exercise or geopolitical event). | Resolved 2026-12-19: five topics (Navy, Army & ISPR, IMF, Petrol prices, Lahore smog) |
| 3 | **LLM provider and models** for labelling and briefs ([D-012](DECISIONS.md#d-012-two-tier-llm-via-api)). | Resolved 2026-12-19: Groq, `gpt-oss-20b` for labels, `gpt-oss-120b` for the brief ([D-025](DECISIONS.md#d-025-label-posts-with-groq-gpt-oss-20b-from-the-backend)) |
| 4 | **Versions.** | Resolved: .NET 10; Next.js 16.5.3 App Router and Node 20.9+ ([D-019](DECISIONS.md#d-019-frontend-stack-app-router-css-modules-recharts)) |
| 5 | **Frontend styling.** | Resolved: CSS Modules, no component library ([D-019](DECISIONS.md#d-019-frontend-stack-app-router-css-modules-recharts)); logo chosen 2026-10-20; look and feel 2026-10-22 ([D-022](DECISIONS.md#d-022-dashboard-look-the-forest-frame)) |
| 6 | **X scraping provider:** Apify or twitterapi.io ([D-002](DECISIONS.md#d-002-use-ready-made-scraping-services-for-x-and-instagram)). | Resolved 2026-12-19: Apify with the `lance_api/x-tweet-scraper-api` actor ([D-027](DECISIONS.md#d-027-collect-x-posts-with-the-lance_api-apify-actor)) |
| 7 | **Auth:** does the prototype need a login, or is it single-user and local? | Open |
| 8 | **`.gitignore`.** | Resolved 2026-10-20: root `.gitignore` added (app/frontend keeps its own) |
| 9 | **Review-queue confidence threshold** ([Flow → Human review loop](FLOW.md#human-review-loop)). | Open. Placeholder 0.6 in `appsettings.json` sends almost nothing to review (2 of 455 test posts; similar on real posts). A higher value, or a random sample, is needed to build the test set |
| 10 | **API endpoints.** | Resolved for the prototype (2026-12-19): listed in the [Backend guide](../app/backend/CLAUDE.md#api-endpoints); the dashboard uses `GET /dashboard` plus the save endpoints |
| 11 | **Brief format:** keep it as plain text, or store it as structured sections with links per claim, as the dashboard shows it? | Resolved 2026-12-19: sections of numbered claims with post citations, stored as Markdown (`[cites: …]` after each claim) and returned as JSON by `GET /topics/{id}/brief` |
| 12 | **Roman Urdu code:** the dashboard uses `ru`, the database uses `roman_ur` (`ru` is the standard code for Russian). Suggested: change the dashboard to `roman_ur`. | Resolved 2026-12-19: the dashboard uses `roman_ur` (and `mixed`, `other`) |
| 13 | **DAA algorithm code:** where does it live (a .NET class library in the backend, or the proposed Python NLP service, which depends on open question 1), and where do the benchmarks run? | Partly resolved 2026-12-19: code in `PakPulse.Core/Algorithms/`, used in the pipeline. Where the benchmarks run: open |
| 14 | **DAA submission:** what can be shown and submitted to the course? Docs stay client-generic; check that the presentation and any submitted code do too, and that raw scraped data is never shared. | Open |
| 15 | **LLM request size limit** for bin packing: depends on the provider and model chosen in open question 3. | Resolved 2026-12-19: about 1,500 tokens of post text and at most 20 posts per request, to stay under the free plan's 8,000 tokens a minute |
| 16 | **DAA project requirements document:** not issued yet. Once it is, check the plan against it (number of algorithms, report format, deadlines, presentation) and update the docs. | Open |
| 17 | **Label definitions:** is factual good news (a price cut, an IMF tranche arriving) *neutral* or *supportive*? Is regional maritime news not involving Pakistan's navy *neutral* or *off-topic*? 42 of the 79 stance disagreements in the label check come from these ([Notes → Label quality](NOTES.md#label-quality-check-2026-12-20)). | Open |
| 18 | **Stronger labelling model:** which model should label posts, replacing `gpt-oss-20b` on Groq? Tested on OpenRouter 2026-12-20: DeepSeek V4.1 Flash 91% stance (≈ $40/month at 150,000 posts), GPT-6 Luna 86% (≈ $8), Claude Haiku 5.5 85% (≈ $17), against 72% now ([Notes → Model comparison](NOTES.md#model-comparison-2026-12-20)). Switching needs code (an OpenRouter client) and Hasaan's approval (spending). | Resolved 2026-12-20: GPT-6 Luna through OpenRouter (Hasaan; [D-029](DECISIONS.md#d-029-label-with-gpt-6-luna-through-openrouter)) |
| — | Project name: **PakPulse**. | Resolved 2026-10-14 |
| — | Client naming: **fully generic in all docs** (neither the end client nor the PR company is named). | Resolved 2026-10-14 |
| — | Raw scraped data (collection round files): **not committed** (kept out via `.gitignore`). | Resolved 2026-10-14 |
| — | Decision date 2026-10-14; owner InfinityX Digital LTD; team: Rohail and Hasaan. | Resolved 2026-10-14 |

## Risks to watch

See [Architecture → Risks and constraints](ARCHITECTURE.md#risks-and-constraints) for the full list. The ones to watch most closely:

- Legal view on scraping services; UK GDPR / DPIA.
- Scraper reliability: X scrapers on Apify fail or return empty results at busy times ([Notes](NOTES.md#collecting-x-posts)); the paid fallbacks are Apify's $19/month plan (`apidojo`) or the official X API.
- OpenRouter credit: the key is capped at $2; labelling stops when it runs out.
- Roman Urdu and sarcasm accuracy.
- Price changes and exchange-rate movement.

## Next steps after the prototype

1. Get a **legal view** on using scraping services for a government-linked client.
2. Complete a **DPIA** and document the legitimate-interest basis (UK GDPR).
3. Build the **labelled domain dataset** ([D-014](DECISIONS.md#d-014-build-a-labelled-domain-dataset)).
4. Plan a **pilot**: one topic, ~1,000 posts/day, ~Rs 20,000–40,000 / month. This includes decisions on hosting and data residency.
5. Ask whether the client already has a **monitoring subscription** whose data could be used.
