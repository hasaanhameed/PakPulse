"use server";

import { refresh } from "next/cache";
import { cookies } from "next/headers";

import { API_URL, TOPIC_COOKIE } from "@/lib/config";
import type { Emotion, KeyAccount, KeywordLanguage, Sentiment, Stance } from "@/lib/types";

// Server Actions: functions that run on the Next.js server but can be called from client components
// (the topic form and the review queue). They call the backend, then refresh() reloads the current page's data.
// Their messages are shown on screen, so they use plain words (see problem()).

export interface ActionResult {
  ok: boolean;
  message?: string;
}

const OFFLINE = "PakPulse isn't responding right now. Please try again in a moment.";

/**
 * Plain words for a failed request: people using the dashboard never see status codes or stack traces. The details
 * go to the Next.js server log (the terminal running `npm run dev`). The API's own short messages for 400 (a check
 * failed, e.g. "The topic needs a name.") and 409 (e.g. "already running") are written for people, so they are shown.
 */
async function problem(res: Response, path: string): Promise<string> {
  const text = (await res.text()).replace(/^"|"$/g, "").trim();
  console.error(`PakPulse API answered ${res.status} for ${path}: ${text.slice(0, 500) || "(no message)"}`);
  const readable = text.length > 0 && text.length <= 200 && !/^[<{[]/.test(text) && !text.includes("Exception");
  if ((res.status === 400 || res.status === 409) && readable) return text;
  if (res.status === 404) return "This isn't available any more. Reload the page and try again.";
  return "Something went wrong. Please try again in a moment.";
}

async function send(method: "PUT" | "POST", path: string, body?: unknown): Promise<ActionResult> {
  try {
    const res = await fetch(`${API_URL}${path}`, {
      method,
      headers: { "Content-Type": "application/json" },
      body: body === undefined ? undefined : JSON.stringify(body),
    });
    if (!res.ok) return { ok: false, message: await problem(res, path) };
    refresh();
    return { ok: true };
  } catch (e) {
    console.error(`Can't reach the PakPulse API at ${API_URL}${path}. Is it running?`, e);
    return { ok: false, message: OFFLINE };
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
    if (!res.ok) return { ok: false, message: await problem(res, "/topics") };
    id = (await res.json()).id;
  } catch (e) {
    console.error(`Can't reach the PakPulse API at ${API_URL}/topics. Is it running?`, e);
    return { ok: false, message: OFFLINE };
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
