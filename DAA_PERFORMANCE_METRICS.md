# PakPulse: DAA Performance Metrics

How the four Design and Analysis of Algorithms (DAA) course algorithms improve PakPulse, measured on **1,263 real posts across 7 topics**.

All four algorithms are written from scratch in C# (`app/backend/src/PakPulse.Core/Algorithms/`). Each one is compared with a simple baseline.

**Pipeline order:** Collect → **Clean** (1. KMP, 2. Rabin-Karp) → **AI labelling** (3. First Fit Decreasing) → **Narratives and brief** (4. Min-heap Top-K)

---

## Summary

| # | Algorithm | Pipeline step | Baseline | Improvement |
|---|---|---|---|---|
| 1 | **KMP** | Cleaning | Naive matching | **25× fewer comparisons** in the worst case |
| 2 | **Rabin-Karp** | Cleaning | Check every pair of posts | 75 copies (5.9%) removed before the paid AI |
| 3 | **First Fit Decreasing** | Before AI labelling | One post per request | **1,066 fewer AI requests** (1,165 → 99) |
| 4 | **Min-heap Top-K** | Narratives and brief | Sort all posts | **10× to 17× fewer comparisons** |

- **KMP and the heap keep the system fast as data grows.**
- **Rabin-Karp and bin packing cut AI cost.**

---

## 1. KMP: counting topic keywords (cleaning step)

Each topic has 10–30 keywords in English, Urdu and Roman Urdu. Every post is searched for every keyword, and the count is saved as the post's relevance score.

**How it works**
1. A prefix table (π) is built once per keyword and reused for every post.
2. On a mismatch, KMP falls back in the keyword using π and never re-reads the post.
3. Total time: Θ(n + m), against Θ(n · m) for naive matching.

Worst-case text (`aaaa…ab`), keyword of 51 characters:

| Text length | Naive comparisons | KMP comparisons | Improvement |
|---|---|---|---|
| 1,000 | 48,450 | 1,950 | **~25× fewer** |
| 10,000 | 507,450 | 19,950 | **~25× fewer** |
| 100,000 | 5,097,450 | 199,950 | **~25× fewer** |

On normal posts both methods do about the same work (3.78M against 3.61M comparisons), because real text rarely has long partial matches. **KMP's benefit is the guarantee:** it stays linear on repetitive text such as spam ("hahahaha").

---

## 2. Rabin-Karp: catching copy-paste posts (cleaning step)

Many posts on Pakistani X are word-for-word reposts. Labelling each copy with the AI wastes money.

**How it works**
1. Every 5-word window of a post is turned into a hash with a rolling hash (mod a large prime). Sliding the window costs O(1).
2. Posts that share at least 80% of their hashes are near-copies.
3. Equal hashes can come from different text (spurious hits), so the words are re-checked before a post is dropped.
4. The earliest post is kept and the copies are dropped.

| Metric | Result |
|---|---|
| Near-copies found and removed | **75 of 1,263 posts (5.9%)** |
| Post-text tokens never sent to the AI | **~7,200** |
| Pairs a brute-force check would compare | 217,308 |
| Pairs we compare | Only posts that share a hash |

Copy share by topic:

| Topic | Copies dropped |
|---|---|
| Lahore smog | 12% |
| Pakistan Army & ISPR | 9% |
| Pakistan Navy | 8% |
| Electricity bills | 4% |
| Petrol prices | 3% |
| Pakistan Air Force | 2% |
| IMF & the economy | 0% |

---

## 3. First Fit Decreasing: fewer AI requests (labelling step)

The AI labels posts in batches, and every request repeats about 700 tokens of instructions. Fewer requests means a lower cost.

This is **bin packing**:
- **Items:** posts, sized by their token count
- **Bins:** AI requests, holding at most 1,500 tokens and 20 posts

Bin packing is **NP-hard**, so we use a greedy approximation.

**How it works:** sort the posts largest first, then put each one into the first request that has room. Open a new request only when none fits.

| Method | Guarantee | AI requests (1,165 posts) |
|---|---|---|
| One post per request | — | 1,165 |
| Next Fit | ≤ 2 · OPT | 105 |
| First Fit | ≤ 1.7 · OPT | 95 |
| **First Fit Decreasing (used)** | ≤ 11/9 · OPT + 6/9 | **99** |
| Lower bound ⌈total size ÷ capacity⌉ | — | 93 |

- **1,066 fewer requests**, saving about **750,000 tokens** of repeated instructions
- **Within 6%** of the best possible
- **Finding:** First Fit used 4 fewer requests than FFD on our data. The textbook problem has no "max 20 posts per request" rule, and our extra limit breaks FFD's 11/9 guarantee.

---

## 4. Min-heap Top-K: picking the best posts (narratives and brief steps)

The system often needs the top few posts out of hundreds:
- the 5 most-engaged posts per narrative
- the 8 most typical posts, used to name a narrative
- the evidence posts for the daily brief
- the top 10 YouTube videos (during collection)

**How it works:** keep a min-heap of size K, whose root is the weakest of the best K so far. Each new post is compared with the root. If the post is better, it replaces the root and the heap is repaired in O(log K).

**Time:** O(n log K) against O(n log n) for sorting. **Memory:** O(K) against O(n).

| Posts (n) | Heap comparisons | Sorting comparisons | Improvement |
|---|---|---|---|
| 1,165 (our data) | 1,260 | 12,372 | **~10× fewer** |
| 6,000 | 6,121 | 83,966 | **~14× fewer** |
| 50,000 | 50,175 | 871,532 | **~17× fewer** |

The saving grows as the data grows.

---

## How these were measured

- **Data:** the saved posts in our database. No new data was collected and no AI calls were made.
- **Counts:** comparisons were counted inside each algorithm with an operation counter.
- **Top-K at 6,000 and 50,000 posts:** made by repeating our real engagement scores.
- **Token estimate:** about 4 bytes of text per token, the same rule the labelling step uses.
- **Date:** 2026-12-22.
