import "server-only";

import { cookies } from "next/headers";
import { cache } from "react";

import { API_URL, POSTS_PER_PAGE, TOPIC_COOKIE, TOPIC_ID } from "./config";
import { EMOTIONS, LANGUAGES, PLATFORMS, SENTIMENTS, STANCES } from "./labels";
import { engagementOf, isLowConfidence, lowestConfidence } from "./post-utils";
import type {
  Brief,
  Narrative,
  NarrativeTrend,
  NarrativeWithTrend,
  Overview,
  Post,
  PostFilters,
  RunLog,
  Topic,
} from "./types";

// The dashboard's only data source. Pages never fetch or import mock data themselves.
// Everything comes from the backend's GET /dashboard in one response (see app/backend/CLAUDE.md),
// for the topic picked in the sidebar (a cookie), or PAKPULSE_TOPIC_ID, or the backend's newest active topic.

interface DashboardData {
  topic: Topic;
  overview: Overview;
  narratives: Narrative[];
  unclusteredCount: number;
  posts: Post[];
  briefs: Brief[];
}

/** fetch, with a plain message when the backend isn't running (instead of "fetch failed / ECONNREFUSED"). */
async function get(url: string): Promise<Response> {
  try {
    return await fetch(url, { cache: "no-store" });
  } catch {
    throw new Error(`Can't reach the backend at ${API_URL}. Is it running? Start it with: dotnet run --project src/PakPulse.Api`);
  }
}

// React's cache(): every function below calls loadData(), but within one page render it runs only once.
const loadData = cache(async (): Promise<DashboardData> => {
  const topicId = (await cookies()).get(TOPIC_COOKIE)?.value ?? TOPIC_ID;
  let url = `${API_URL}/dashboard${topicId ? `?topicId=${encodeURIComponent(topicId)}` : ""}`;
  // no-store: fetch fresh data on every request, since a collection or labelling run can change it at any time.
  let res = await get(url);
  if (res.status === 404 && topicId) {
    // The picked topic no longer exists: fall back to the newest active topic.
    url = `${API_URL}/dashboard`;
    res = await get(url);
  }
  if (!res.ok) throw new Error(`The backend answered ${res.status} for ${url}. Is it running, and does a topic exist?`);
  return res.json();
});

/** Every topic, for the sidebar's picker. */
export const getTopics = cache(async (): Promise<{ id: string; name: string }[]> => {
  const res = await get(`${API_URL}/topics`);
  if (!res.ok) throw new Error(`The backend answered ${res.status} for /topics.`);
  const topics: { id: number; name: string; isActive: boolean }[] = await res.json();
  return topics.filter((t) => t.isActive).map((t) => ({ id: String(t.id), name: t.name }));
});

export async function getTopic(): Promise<Topic> {
  return (await loadData()).topic;
}

export async function getOverview(): Promise<Overview> {
  return (await loadData()).overview;
}

function withTrend(n: Narrative): NarrativeWithTrend {
  const total = n.bySnapshot.reduce((a, b) => a + b, 0);
  const last = n.bySnapshot[n.bySnapshot.length - 1];
  const prev = n.bySnapshot[n.bySnapshot.length - 2];
  const change = prev ? (last - prev) / prev : null;
  let trend: NarrativeTrend = "steady";
  if (n.bySnapshot[0] < last * 0.1) trend = "emerging";
  else if (change !== null && change > 0.25) trend = "growing";
  else if (change !== null && change < -0.05) trend = "fading";
  return { ...n, posts: total, change, trend };
}

export async function getNarratives(sort: "size" | "growth" = "size"): Promise<NarrativeWithTrend[]> {
  const list = (await loadData()).narratives.map(withTrend);
  return list.sort((a, b) =>
    sort === "growth" ? (b.change ?? 0) - (a.change ?? 0) : b.posts - a.posts,
  );
}

/** Posts that did not fit any narrative. */
export async function getUnclusteredCount(): Promise<number> {
  return (await loadData()).unclusteredCount;
}

export async function getNarrative(id: string): Promise<NarrativeWithTrend | null> {
  const n = (await loadData()).narratives.find((x) => x.id === id);
  return n ? withTrend(n) : null;
}

function matches(post: Post, f: PostFilters): boolean {
  if (f.q && !post.text.toLowerCase().includes(f.q.toLowerCase())) return false;
  if (f.stance && post.labels.stance.value !== f.stance) return false;
  if (f.sentiment && post.labels.sentiment.value !== f.sentiment) return false;
  if (f.emotion && post.labels.emotion.value !== f.emotion) return false;
  if (f.language && post.language !== f.language) return false;
  if (f.platform && post.platform !== f.platform) return false;
  if (f.sarcasm && post.labels.sarcasm.value !== (f.sarcasm === "likely")) return false;
  if (f.confidence === "low" && !isLowConfidence(post)) return false;
  if (f.narrative && post.narrativeId !== f.narrative) return false;
  return true;
}

export async function getPosts(
  filters: PostFilters,
): Promise<{ items: Post[]; total: number; page: number; pages: number }> {
  const sorted = (await loadData()).posts.filter((p) => matches(p, filters)).sort((a, b) => {
    if (filters.sort === "engagement") return engagementOf(b) - engagementOf(a);
    if (filters.sort === "confidence") return lowestConfidence(a) - lowestConfidence(b);
    return (b.postedAt ?? "").localeCompare(a.postedAt ?? ""); // posts without a date go last
  });
  const pages = Math.max(1, Math.ceil(sorted.length / POSTS_PER_PAGE));
  const page = Math.min(Math.max(1, filters.page ?? 1), pages);
  const items = sorted.slice((page - 1) * POSTS_PER_PAGE, page * POSTS_PER_PAGE);
  return { items, total: sorted.length, page, pages };
}

export async function getPost(id: string): Promise<Post | null> {
  return (await loadData()).posts.find((p) => p.id === id) ?? null;
}

/** Posts in the order of `ids`. Unknown IDs are skipped. */
export async function getPostsByIds(ids: string[]): Promise<Post[]> {
  const { posts } = await loadData();
  return ids.map((id) => posts.find((p) => p.id === id)).filter((p): p is Post => Boolean(p));
}

export async function getNarrativePosts(narrativeId: string, limit: number): Promise<Post[]> {
  return (await loadData()).posts
    .filter((p) => p.narrativeId === narrativeId)
    .sort((a, b) => engagementOf(b) - engagementOf(a))
    .slice(0, limit);
}

export async function listBriefs(): Promise<Pick<Brief, "id" | "date" | "snapshotId">[]> {
  return (await loadData()).briefs.map(({ id, date, snapshotId }) => ({ id, date, snapshotId }));
}

export async function getBrief(id?: string): Promise<Brief | null> {
  const { briefs } = await loadData();
  if (!id) return briefs[0] ?? null;
  return briefs.find((b) => b.id === id) ?? null;
}

/** Briefs that cite a given post. */
export async function getBriefsCiting(postId: string): Promise<Pick<Brief, "id" | "date">[]> {
  return (await loadData()).briefs
    .filter((b) => b.sections.some((s) => s.items.some((i) => i.cites.includes(postId))))
    .map(({ id, date }) => ({ id, date }));
}

/** Posts with at least one label below the review threshold, least certain first. */
export async function getReviewQueue(): Promise<Post[]> {
  return (await loadData()).posts.filter(isLowConfidence).sort((a, b) => lowestConfidence(a) - lowestConfidence(b));
}

/** The topic's pipeline runs, newest first, for the Logs page. */
export async function getRunLogs(): Promise<RunLog[]> {
  const { id } = await getTopic();
  const res = await get(`${API_URL}/topics/${encodeURIComponent(id)}/logs`);
  if (!res.ok) throw new Error(`The backend answered ${res.status} for /topics/${id}/logs.`);
  return res.json();
}

type SearchParams = Record<string, string | string[] | undefined>;

function pick<T extends string>(value: string | string[] | undefined, allowed: readonly T[]): T | undefined {
  const v = Array.isArray(value) ? value[0] : value;
  return allowed.includes(v as T) ? (v as T) : undefined;
}

/** Turns URL search params into validated post filters. Unknown values are ignored. */
export function parsePostFilters(sp: SearchParams): PostFilters {
  const q = Array.isArray(sp.q) ? sp.q[0] : sp.q;
  const page = Number(Array.isArray(sp.page) ? sp.page[0] : sp.page);
  const narrative = Array.isArray(sp.narrative) ? sp.narrative[0] : sp.narrative;
  return {
    q: q?.trim() || undefined,
    stance: pick(sp.stance, STANCES),
    sentiment: pick(sp.sentiment, SENTIMENTS),
    emotion: pick(sp.emotion, EMOTIONS),
    language: pick(sp.language, LANGUAGES),
    platform: pick(sp.platform, PLATFORMS),
    sarcasm: pick(sp.sarcasm, ["likely", "unlikely"] as const),
    confidence: pick(sp.confidence, ["low"] as const),
    narrative: narrative?.trim() || undefined, // an unknown id simply matches no posts
    sort: pick(sp.sort, ["newest", "engagement", "confidence"] as const),
    page: Number.isFinite(page) && page > 0 ? page : undefined,
  };
}
