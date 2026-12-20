# PakPulse — Setup

> **Purpose:** Everything to install and configure before running PakPulse on a laptop, in order. About 30 minutes the first time.

**Related docs:** [Notes](NOTES.md) · [Progress](PROGRESS.md) · [Backend guide](../app/backend/CLAUDE.md) · [Frontend design](../app/frontend/DESIGN.md) · [Database](DATABASE.md) · [Root guide](../CLAUDE.md)

---

## 1. Install

| Tool | Version | Check with |
|---|---|---|
| .NET SDK | 10 | `dotnet --version` |
| Node.js | 20.9 or newer | `node -v` |
| Git | any recent | `git --version` |

## 2. Get the keys

Each developer keeps their own copy of these on their own laptop. **Never put them in the repo, a `.env` file that gets committed, or chat.**

| Secret name | What it's for | Where to get it | Cost |
|---|---|---|---|
| `ConnectionStrings:PakPulse` | The Supabase database | Ask Hasaan for the password. The format is in the [Backend guide](../app/backend/CLAUDE.md) | Free plan |
| `Groq:ApiKey` | Only if you switch the AI back to Groq (`Llm:Provider`) | Ask Hasaan, or make your own free key at [console.groq.com](https://console.groq.com) | Free plan (about 1,400 posts a day) |
| `Apify:Token` | Collecting X posts | Ask Hasaan, or make your own free [Apify](https://apify.com) account and copy its API token | Free plan, $5 of credit a month |
| `YouTube:ApiKey` | Collecting YouTube comments ([D-030](DECISIONS.md#d-030-add-youtube-comments-through-the-official-youtube-data-api)) | Make one in [Google Cloud Console](https://console.cloud.google.com): create a project, enable **YouTube Data API v3**, then **Credentials → Create credentials → API key** | Free (10,000 quota units a day; a round uses about 330) |
| `OpenRouter:ApiKey` | AI labelling, narrative names and the brief, with GPT-6 Luna ([D-029](DECISIONS.md#d-029-label-with-gpt-6-luna-through-openrouter)) | Ask Hasaan (his account; the key has a $2 spending limit) | Paid, a few cents per 1,000 posts |

The database, Apify and OpenRouter keys are needed; the YouTube key is needed for YouTube comments (without it YouTube is skipped); the Groq key is optional. Don't raise the OpenRouter limit or buy credit without Hasaan's OK.

## 3. Store the keys (user secrets)

From `app/backend/src/PakPulse.Api`:

```
dotnet user-secrets set "ConnectionStrings:PakPulse" "<connection string>"
dotnet user-secrets set "Groq:ApiKey" "<key>"
dotnet user-secrets set "Apify:Token" "<token>"
dotnet user-secrets set "OpenRouter:ApiKey" "<key>"
dotnet user-secrets set "YouTube:ApiKey" "<key>"
```

**What this is:** .NET [user secrets](https://learn.microsoft.com/en-us/aspnet/core/security/app-secrets) store settings in a file in your Windows profile (`%APPDATA%\Microsoft\UserSecrets\`), outside the repo, and the backend reads them as if they were in `appsettings.json`. It is like a FastAPI `.env` file that can never be committed by accident.

`dotnet user-secrets list` shows what is set. It prints the values, so don't share its output.

## 4. Download the embedding model (one time, 475 MB)

The narratives step runs an open-source model on your laptop.

1. Open the `onnx` folder of [intfloat/multilingual-e5-small](https://huggingface.co/intfloat/multilingual-e5-small/tree/main/onnx).
2. Download `model.onnx` and `sentencepiece.bpe.model`.
3. Put both in `C:\Users\<you>\.pakpulse\models\multilingual-e5-small\` (the folder `Embeddings:ModelDir` points to).

Without it, everything works except the narratives step, which fails with a clear message on the timeline.

## 5. Run it

**Backend** (first):

```
cd app/backend
dotnet run --project src/PakPulse.Api
```

It runs at http://localhost:5186. Open http://localhost:5186/health/db: it should say `"Database connection OK"`.

**Dashboard** (second terminal):

```
cd app/frontend
npm install
npm run dev
```

Open http://localhost:3000 and pick a topic in the sidebar. You should see the five demo topics with their posts, narratives and briefs.

The dashboard finds the backend at http://localhost:5186 by default. Only if the backend runs elsewhere, put `PAKPULSE_API_URL=<address>` in `app/frontend/.env.local` (never committed).

## 6. Settings and spending limits

Non-secret settings live in `app/backend/src/PakPulse.Api/appsettings.json`. The ones you're most likely to touch:

| Setting | Now | What it does |
|---|---|---|
| `Collection:MaxPostsPerRound` | 150 | Most posts one "Collect now" round fetches |
| `Apify:MaxChargeUsdPerRun` | 1.0 | Hard cap on what one Apify run may cost |
| `Llm:Provider` / `Llm:BaseUrl` | `OpenRouter` / `https://openrouter.ai/api/v1/` | Which AI service to call; the key is read from `{Provider}:ApiKey` |
| `Llm:Model` / `Llm:StrongModel` | `openai/gpt-6-luna` / `openai/gpt-6-luna` | Model for labels / for narrative names and the brief |
| `Labelling:ReviewThreshold` | 0.6 | Labels less sure than this go to the review queue |
| `YouTube:MaxVideos` / `YouTube:MaxCommentsPerVideo` | 10 / 30 | Videos per round, and comments (replies included) per video |
| `YouTube:DaysBack` | 7 | Only videos published in the last this many days |
| `Budget:UsdToPkrRate` | 278 | Rate used to show spend in rupees |

**Money rules:** "Collect now" costs a few cents on Apify and a few cents of OpenRouter credit for the AI. Don't upgrade any plan, add a card, or raise a cap without Hasaan's OK (total budget about Rs 2,000). If the backend stops during a collection, the Apify run keeps going: stop it in the Apify console.

## 7. Waiting on decisions

Not setup steps, but settle these before changing the labelling (details in [Progress → Open questions](PROGRESS.md#open-questions)):

1. **Label definitions** (open question 17): is factual good news (a price cut, an IMF tranche arriving) *neutral* or *supportive*? Is regional maritime news that doesn't involve Pakistan's navy *neutral* or *off-topic*?
2. **Relabelling old posts:** posts labelled before the switch to GPT-6 Luna ([D-029](DECISIONS.md#d-029-label-with-gpt-6-luna-through-openrouter)) keep their older, less accurate labels. Relabelling them is Hasaan's call (it costs a little OpenRouter credit).

## When something goes wrong

Known problems and fixes (font errors, "Can't reach the backend", scraper limits, AI limits) are in [Notes](NOTES.md).
