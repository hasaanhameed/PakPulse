"use server";

import { refresh } from "next/cache";
import { cookies } from "next/headers";

import { API_URL, TOPIC_COOKIE } from "@/lib/config";
import type { Emotion, KeyAccount, KeywordLanguage, Sentiment, Stance } from "@/lib/types";

// Server Actions: functions that run on the Next.js server but can be called from client components
// (the topic form and the review queue). They call the backend, then refresh() reloads the current page's data.

export interface ActionResult {
  ok: boolean;
  message?: string;
}

async function send(method: "PUT" | "POST", path: string, body?: unknown): Promise<ActionResult> {
  try {
    const res = await fetch(`${API_URL}${path}`, {
      method,
      headers: { "Content-Type": "application/json" },
      body: body === undefined ? undefined : JSON.stringify(body),
    });
    if (!res.ok) return { ok: false, message: (await res.text()).replace(/^"|"$/g, "") || `The backend answered ${res.status}.` };
    refresh();
    return { ok: true };
  } catch {
    return { ok: false, message: `Can't reach the backend at ${API_URL}. Is it running?` };
  }
}

/** Remembers the topic picked in the sidebar (for a year), then reloads the data. */
export async function selectTopic(topicId: string): Promise<void> {
  (await cookies()).set(TOPIC_COOKIE, topicId, { path: "/", maxAge: 60 * 60 * 24 * 365, httpOnly: true, sameSite: "lax" });
  refresh();
}

type TopicInput = { name: string; description: string; keywords: Record<KeywordLanguage, string[]>; accounts: KeyAccount[] };

export async function saveTopic(topicId: string, topic: TopicInput): Promise<ActionResult> {
  return send("PUT", `/topics/${encodeURIComponent(topicId)}`, topic);
}

/**
 * Creates a separate topic, then makes it the selected one. POST /topics makes the topic; PUT then saves its
 * keywords and accounts with the same checks as editing (one keyword per topic, X accounts only).
 */
export async function createTopic(topic: TopicInput): Promise<ActionResult> {
  let id: number;
  try {
    const res = await fetch(`${API_URL}/topics`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ name: topic.name, description: topic.description, keywords: [] }),
    });
    if (!res.ok) return { ok: false, message: (await res.text()).replace(/^"|"$/g, "") || `The backend answered ${res.status}.` };
    id = (await res.json()).id;
  } catch {
    return { ok: false, message: `Can't reach the backend at ${API_URL}. Is it running?` };
  }
  const saved = await send("PUT", `/topics/${id}`, topic);
  await selectTopic(String(id));
  return saved.ok ? saved : { ok: false, message: `The topic was created, but its keywords were not saved: ${saved.message}` };
}

/**
 * Starts a full pipeline run in the background: collect up to maxPosts posts (100 to 1000), clean, label,
 * group into narratives, write the brief.
 */
export async function startCollection(topicId: string, maxPosts: number): Promise<ActionResult> {
  return send("POST", `/topics/${encodeURIComponent(topicId)}/pipeline?maxPosts=${maxPosts}`);
}

/**
 * Runs the pipeline again from a step that failed or didn't start (clean, label, embed, narratives or brief),
 * without collecting new posts. Each step works on what is already saved.
 */
export async function resumeCollection(topicId: string, from: string): Promise<ActionResult> {
  return send("POST", `/topics/${encodeURIComponent(topicId)}/pipeline/resume?from=${encodeURIComponent(from)}`);
}

/** Stops a topic's run: drops it if it is still queued, otherwise stops it after the call in progress. */
export async function cancelCollection(topicId: string): Promise<ActionResult> {
  return send("POST", `/topics/${encodeURIComponent(topicId)}/pipeline/cancel`);
}

export async function saveReview(
  postId: string,
  review: { stance: Stance; sentiment: Sentiment; emotion: Emotion; sarcasm: boolean; corrected: boolean },
): Promise<ActionResult> {
  return send("POST", `/posts/${encodeURIComponent(postId)}/review`, review);
}
