# PakPulse — Notes and Findings

> **Purpose:** Things we found out while building, which the code alone doesn't tell you: what failed, why, and what we did about it. Read this before working on collection, labelling, narratives or the dashboard.

**Related docs:** [Setup](SETUP.md) · [Progress](PROGRESS.md) · [Decisions](DECISIONS.md) · [Architecture](ARCHITECTURE.md) · [Backend guide](../app/backend/CLAUDE.md) · [Frontend design](../app/frontend/DESIGN.md) · [Root guide](../CLAUDE.md)

---

## Start here (Rohail, 2026-12-20)

**Where things stand:** the whole pipeline works end to end on real X posts: collect → clean → label → embed → narratives → brief → dashboard. Five topics exist (Navy, Army & ISPR, IMF, Petrol prices, Lahore smog); four have posts, narratives and a brief. Lahore smog has too few posts so far. Details: [Progress](PROGRESS.md).

**To run it on your laptop:** follow [Setup](SETUP.md) (tools, keys, the embedding model, running the backend and dashboard, settings and spending limits). Then **Collect more** from Topic setup → **Collect now**: it runs in the background, the timeline shows each step, and it costs a few cents on Apify.

**Before you change anything:** read this file, then [Decisions](DECISIONS.md) D-024 to D-028 (the newest ones). The AI labels are the weakest part right now: see [AI labelling → Label quality](#label-quality-check-2026-12-20).

## Collecting X posts

### Scrapers we tried (2026-12-19)

| Scraper | What happened | Verdict |
|---|---|---|
| `scraping_solutions/twitter-x-scraper-…` | 0 posts in 2 runs: errors on the actor's side | Dropped |
| `xquik/x-tweet-scraper` | Worked once (20 posts); otherwise its own service was "busy" (HTTP 503 from X) for 6+ minutes per run, then gave up with 0 posts | Dropped, kept as a code fallback |
| `altimis/scweet` | "At its capacity"; free plan is a 3,000-post trial | Not used |
| `danek/twitter-scraper` | 0 posts in a test | Not used |
| `apidojo/tweet-scraper` | The most used and reliable, but the Apify **free plan can't call it through the API** (needs the $19/month plan) | Paid fallback |
| twitterapi.io | **Shut down on 2026-12-19** ("permanently discontinued") | Gone |
| **`lance_api/x-tweet-scraper-api`** | Works: 39 posts in 18 s in a test; every real round succeeded | **In use** ([D-027](DECISIONS.md#d-027-collect-x-posts-with-the-lance_api-apify-actor)) |

- **Apify's "success rate" is misleading.** A run that returns 0 posts because X was busy still counts as "succeeded". Judge an actor by posts actually returned.
- **The official X API** is the reliable, legally clean option but costs about $0.005 a post (~16× the scraper). 5 topics × 1,000 posts a day ≈ $25/day ≈ Rs 7,000/day ≈ Rs 2 lakh/month (Oct 2026 price; re-check before quoting).

### lance_api quirks (all handled in code)

1. **19 posts per keyword per round** on Apify's free plan (800 on paid plans). A round can't pass ~19 × (keywords + accounts), so the Topic setup slider (up to 1,000) only helps with more keywords or a paid plan; the page says so. More data means more rounds.
2. **About half the English search results come back empty**: a tweet id and link but `text: null`, no date, no likes. Urdu and Roman Urdu searches didn't have this. Looking the tweet up by its link returns it in full, so `ApifyXCollector` fills empties in after every search.
3. **Per-minute limit on the free tier** (`FREE_USER_MINUTE_LIMIT`, "Too many requests were started in a short time"). Lookups go in batches of 20 and the refused ones are retried after a minute (up to three rounds). Refused lookups cost nothing.
4. **A search that finds nothing still writes one blank row** (`tweetId: ""`). Both parsers skip rows with an empty id. (Before the fix, 4 blank "posts" got into the database; they were deleted.)
5. **An empty list is rejected** (`profiles` must have at least 1 item), so lists are only sent when they have items.
6. **Some keywords return almost nothing**: "pak bahriya", "bahri mashqein" and all of Lahore smog's keywords in two tries (X returned empty pages, even for "سموگ"). Lahore smog needs another round later, or broader keywords.

### Costs and money

- **Failed runs still cost money** (compute). `CollectionFailedException` carries the cost so it's recorded as spend anyway.
- **A stuck run keeps running on Apify** if the backend stops. Abort it in the Apify console (or via the API) so it stops charging.
- Apify usage so far: ≈ $0.22 of the free $5/month (tests, failed xquik runs, real collection). Our spend table records ≈ $0.09 of it, because test runs made from scripts outside the app weren't recorded.

## AI labelling

- **Now GPT-6 Luna through OpenRouter** ([D-029](DECISIONS.md#d-029-label-with-gpt-6-luna-through-openrouter), 2026-12-20). The notes below about free-plan limits and `json_validate_failed` are from the Groq days. OpenRouter is paid per token, has no daily allowance, and answers HTTP 402 when the credit runs out; it can also answer 200 with an error instead of a reply, which `LlmClient` retries.

- **Free plan limits (per model):** 100 requests a day, 8,000 tokens a minute, 200,000 tokens a day. A post costs ~140 tokens, so **about 1,400 posts a day**. When the daily allowance runs out, the label step stops with a clear message; unlabelled posts are picked up by the next run (nothing is labelled twice).
- **Prompt lesson (label-v1 → v2):** the model read "sarcasm confidence" as "how sarcastic", so 75 of 100 posts went to review. Saying "confidence = how sure you are that your answer is right" fixed it (1 in 100).
- **Strict JSON schema isn't fully strict on Groq:** it once returned the emotion "angry" instead of "anger" and Groq rejected the whole answer (HTTP 400 `json_validate_failed`). The client asks again.
- **The LLM is worse at language than our rules:** 58% vs 92% correct on test posts (it over-uses "mixed"). `posts.language` comes from the cleaning rules; the LLM's guess is kept in `post_labels.language_detected` only.
- **gpt-oss models "think" first;** `reasoning_effort: low` keeps that short and saves tokens.
- **Review queue:** with the placeholder threshold 0.6, almost nothing goes to review (2 of 455 test posts). Too few to build the test set (open question 9).

### Label quality check (2026-12-20)

An answer key for all 330 labelled real posts (stance, mood, emotion, sarcasm), written blind by Claude (not a human) following each topic's stance definition. 45 posts it couldn't judge from text alone (image-only, unclear speaker) are flagged and left out of the score. The key holds post ids and labels only, no tweet text; it isn't in the repo yet (Hasaan has it). **A human should check the flagged posts and a random sample before the key is used to choose between models**, since an AI-made key may favour models like the one that wrote it.

Current model (`gpt-oss-20b`, `label-v2`) against the key, 285 confident posts:

| Measure | Result |
|---|---|
| Stance | 72% (English 74%, Urdu 75%, Roman Urdu 64%) |
| Stance by topic | Smog 100%, IMF 80%, Army 76%, Navy 61%, Petrol 59% |
| Sarcasm | caught 14 of 28; 13 false alarms |
| Mood | 73% |

- **Two kinds of misses are about definitions, not reading** (open question 17): factual good news ("petrol cut by Rs 5", "Navy hosts AMAN") labelled *supportive* where the key says *neutral* (25 posts), and the off-topic boundary (17 posts). A clear rule in the prompt should fix most of these: roughly 87% after.
- **The rest are real misreadings (37 posts, ~13%):** all 6 Roman Urdu posts cursing the army ("napak … fauj ko barbad farmaye") labelled *supportive*; pro-army "Fake News Alert" posts labelled *critical*; sarcasm taken literally ("faujistan", "the economy is so strong the IMF will borrow from us"); Pakistanis defending the army against Indian trolls labelled off-topic.
- **Confidence doesn't flag the errors:** 74 of the 79 wrong stances had confidence 0.8 or more, so the review queue never sees them.
- **Next:** settle the definitions, update the prompt (`label-v3`), choose a model (open question 18).

### Model comparison (2026-12-20)

The same 330 posts, the same prompt (`label-v2`), schema and batches of 20, through [OpenRouter](https://openrouter.ai) with strict JSON. Run from a test program outside the repo; nothing was saved to the database. Scored on the 285 confident posts of the answer key.

| Model | Stance | Roman Urdu stance | Sarcasm caught (false alarms) | Mood | Cost for 330 posts | Time for 330 (one batch at a time) |
|---|---|---|---|---|---|---|
| `gpt-oss-20b` on Groq (now) | 72% | 64% | 14 of 28 (13) | 73% | $0 (free plan) | n/a |
| `openai/gpt-6-luna` | 86% | 92% | 23 of 28 (13) | 81% | $0.017 | 3.5 min |
| `anthropic/claude-haiku-5.5` | 85% | 79% | 23 of 28 (7) | 80% | $0.037 | 3.7 min |
| `deepseek/deepseek-v4.1-flash` | **91%** | **100%** | 26 of 28 (15) | 85% | $0.087 | 10 min |

- **All three are far better than `gpt-oss-20b`**, without any prompt change. DeepSeek is the most accurate; Luna is the cheapest and fastest; Haiku has the fewest sarcasm false alarms.
- **DeepSeek "thinks" a lot:** about 440 output tokens a post against ~100 for Luna, so it is 5× dearer and 3× slower than Luna (still cheap).
- **At production volume** (~150,000 posts a month) with this prompt: Luna ≈ $8, Haiku ≈ $17, DeepSeek ≈ $40 a month.
- **Small sample:** 285 posts, only 39 in Roman Urdu, so differences of a few points (Luna vs Haiku) are noise. DeepSeek's lead (~15 posts) is more solid.
- **Key bias check:** the key was written by Claude, yet Claude Haiku didn't come first, so the key doesn't seem to favour Claude models much. A human check of the key is still worth doing.
- **Speed:** the test sent one batch at a time. Sending several batches at once would label 1,000 posts in 1–2 minutes on any of them.

## Cleaning

- **Dropping posts without a keyword is too blunt:** many on-topic posts (complaints, sarcasm, replies) don't contain an exact keyword. Keyword hits are a relevance signal only; the LLM's `off_topic` stance handles noise ([D-024](DECISIONS.md#d-024-cleaning-rules-and-language-tagging-in-the-backend)).
- **Real Pakistani X has lots of word-for-word reposts.** Near-copy detection (Rabin-Karp) drops them; each keeps a `near_copy:<id>` reason, so copy-paste campaigns can still be counted.
- **Language rules miss Bengali or Hindi written in English letters** (seen in "Pakistan Army" results); they get tagged English or other.

## Narratives (embeddings)

- **Multilingual embeddings group by language, not meaning.** An English and a Roman Urdu post about the same rescue scored as less alike than two Roman Urdu posts on different subjects. Taking each language's average vector out first (`VectorMath.CentreByGroup`) raised narrative purity from ~50% to ~90% on test data ([D-026](DECISIONS.md#d-026-narratives-in-the-backend-with-a-local-open-source-embedding-model)).
- **k-means with the silhouette score** picks the number of narratives. Small topics get fewer groups (at least 8 posts per group, at least 16 posts in all). Fewer than 16 posts: the step fails with "too few posts", shown on the timeline.
- **Same posts → same narratives:** posts are read in a fixed order and k-means has a fixed seed. Without the fixed order the number of narratives changed between runs.
- **Off-topic posts are left out** of narratives and the dashboard.
- **Hostile cross-border posts** show up as their own narrative in the Navy and Army topics (labelled critical). That's real reaction, not a bug.

## Pipeline and backend

- **The "Collect now" queue lives in memory.** Restarting the backend loses queued and running runs. On startup, steps left "running" are marked failed ("the backend restarted"), so they don't look stuck. Re-queue after a restart.
- **Fill in and process:** `POST /topics/{id}/pipeline?collect=false` doesn't collect new posts; it fills in posts that came without text, then cleans, labels, groups and writes the brief. Use it to repair or re-process a topic.
- **Cancel run** stops a run after the call in progress (a long AI or Apify call can take a minute). Posts already saved are kept; during collection the Apify run is aborted, since it would otherwise keep running and charging.
- **Resume** (under a failed or unstarted step on the timeline) runs the pipeline again from that step, without collecting: `POST /topics/{id}/pipeline/resume?from=brief`. Every step works on what is already saved (new posts, unlabelled posts, posts without embeddings), so it picks up where the run stopped. On a failed collection the button says **Try again** and collects afresh.
- **Every step records itself in `pipeline_runs`,** including why it couldn't run. The dashboard's timeline is built from these.
- **Database-first:** schema changes are new SQL scripts in `app/database/migrations/` run in Supabase, then the C# models ([D-021](DECISIONS.md#d-021-database-first-sql-scripts-are-the-master-copy)). Script 004 (`keyword_hits`) was the latest.

### Speed (2026-12-22)

- **Every query to Supabase costs 100–160 ms**, even `SELECT 1`: that's the round trip from the laptop to Mumbai (`ap-south-1`). The queries themselves are fast. So what makes a request slow is the number of queries run one after another, not the amount of data (the largest topic, 560 posts, took no longer than an 89-post one).
- **Reads are cached until the next write** ([D-031](DECISIONS.md#d-031-cache-dashboard-reads-in-memory-cleared-on-every-database-write)). `/dashboard`, `/topics/{id}/logs` and `/topics` went from ~1 s to 2–4 ms on a repeat request, with no database query at all. Any write through the app clears the cache by itself. A change made directly in Supabase's SQL editor shows after up to 5 minutes; restart the backend to see it at once.
- **A new read endpoint** that the dashboard calls often can use `ReadCache.GetOrCreateAsync(key, ...)`. Keep anything that lives in memory rather than the database (like the pipeline's queued/running state) out of the cached part.
- **The embedding step already leaves half the cores free:** ONNX Runtime uses the physical cores by default (6–7 of 14 busy on Hasaan's laptop). Capping it at half the logical cores made no difference to speed or to the vectors (identical on 300 posts), so it was left as is.

## Dashboard (Next.js)

- **This Next.js (16.5) differs from older versions.** Read the docs bundled in `node_modules/next/dist/docs/` before writing code (see `app/frontend/AGENTS.md`).
- **"Every page fails with a Google font error"** (`next/font/google queries have exactly one entry`): delete `app/frontend/.next` (build cache) and restart.
- **"Issues" badge with `bis_skin_checked` hydration warnings:** a browser extension (Bitdefender) editing the page. Not our bug; use a window without extensions.
- **`next dev` may stop once to show an upgrade notice;** start it again. We upgraded to 16.5.3 for 7 moderate security advisories (`npm audit` now clean). Upgrades are always the team's call.
- **"Can't reach the backend":** the backend isn't running (or is restarting).

## Testing (2026-12-20)

- **No browser access for Claude** in these sessions (the Chrome extension wasn't connected), so testing was API calls, page loads with each topic's cookie, a check of the dashboard server's log for errors, and a code review. Click-through testing of the buttons is still worth doing by hand.
- **lance_api sometimes leaves out a tweet's date.** X post ids encode their time, so `TweetIds.TimeOf` reads it from the id (within a second of the real date on 308 posts).
- **Rendered HTML hides client-side errors:** with streaming, an error page can be drawn in the browser after the HTML arrives. Check the dashboard server's log (`⨯` lines), not just the status code.

## Ideas not done yet

- More collection rounds (gives growth trends; Lahore smog needs posts).
- A higher review threshold, or a random sample, to build the labelled test set (open question 9).
- DAA benchmarks on the real posts now that saved rounds exist.
- A legal view on scrapers before any client use (D-002).
