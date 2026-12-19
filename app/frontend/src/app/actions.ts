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

export async function saveTopic(
  topicId: string,
  topic: { name: string; description: string; keywords: Record<KeywordLanguage, string[]>; accounts: KeyAccount[] },
): Promise<ActionResult> {
  return send("PUT", `/topics/${encodeURIComponent(topicId)}`, topic);
}

/** Starts a full pipeline run in the background: collect, clean, label, group into narratives, write the brief. */
export async function startCollection(topicId: string): Promise<ActionResult> {
  return send("POST", `/topics/${encodeURIComponent(topicId)}/pipeline`);
}

export async function saveReview(
  postId: string,
  review: { stance: Stance; sentiment: Sentiment; emotion: Emotion; sarcasm: boolean; corrected: boolean },
): Promise<ActionResult> {
  return send("POST", `/posts/${encodeURIComponent(postId)}/review`, review);
}
