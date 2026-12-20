"use client";

import { useRouter } from "next/navigation";
import { useEffect, useState } from "react";

import { formatNumber } from "@/lib/format";
import type { PipelineRun, Topic } from "@/lib/types";
import styles from "./PipelineProgress.module.css";

// The pipeline's steps in words an analyst understands. Each covers one or more backend stages.
const STEPS: { title: string; detail: string; stages: PipelineRun["stage"][] }[] = [
  { title: "Collecting posts", detail: "Fetching the latest posts from X. This can take a few minutes when X is busy.", stages: ["collect"] },
  { title: "Cleaning", detail: "Removing duplicates and copy-paste spam, and tagging each post's language.", stages: ["clean"] },
  { title: "Reading posts with AI", detail: "Labelling each post's mood, stance and sarcasm.", stages: ["label"] },
  { title: "Finding the main storylines", detail: "Grouping posts that say the same thing into narratives.", stages: ["embed", "narratives"] },
  { title: "Writing the brief", detail: "Summarising today's picture, with links to the posts behind it.", stages: ["brief"] },
];

type StepState = "done" | "current" | "waiting" | "failed";

// The order the backend runs its stages in, to tell which come before a resumed run's first step.
const ORDER: PipelineRun["stage"][] = ["collect", "clean", "label", "embed", "narratives", "brief"];

/**
 * The runs of the latest pipeline: newest first back to (and including) its "collect" step. A resumed run adds
 * newer runs of the same stages, so only the newest run of each stage counts.
 */
function latestPipeline(runs: PipelineRun[]): PipelineRun[] {
  const start = runs.findIndex((r) => r.stage === "collect");
  if (start === -1) return [];
  const seen = new Set<PipelineRun["stage"]>();
  return runs.slice(0, start + 1).filter((r) => {
    if (seen.has(r.stage)) return false;
    seen.add(r.stage);
    return true;
  });
}

/**
 * Plain-words reason for a failed step. The step's technical error stays in pipeline_runs and the backend log;
 * an unknown one is not shown, only a general reason.
 */
function explain(error: string | null): string {
  if (!error) return "The step stopped without a reason. Resume to try again.";
  if (error.includes("returned no tweets") || error.includes("busy"))
    return "X didn't return any posts: the collection service was busy. Try again later; failed tries cost about half a cent.";
  if (error.includes("YouTube's free daily quota"))
    return "YouTube's free daily allowance is used up. Try again tomorrow; it resets at about 1 p.m. Pakistan time.";
  if (error.includes("YouTube API refused the key"))
    return "YouTube didn't accept the API key. Check the YouTube key in the secrets file, then try again.";
  if (error.includes("credit is used up"))
    return "The AI service has run out of credit. Posts not labelled yet are picked up once it is topped up.";
  if (error.includes("rate limit"))
    return "The AI service is busy right now. Resume in a while; posts not labelled yet are picked up then.";
  if (error.includes("too few")) return "Not enough posts yet to find storylines. Collect another round.";
  if (error.includes("No narratives yet")) return "No storylines yet, so there's nothing to brief on. Collect more posts first.";
  if (error.includes("backend restarted")) return "Stopped because PakPulse restarted. Resume to finish.";
  if (error.includes("Cancelled")) return "Cancelled from the dashboard. Posts saved before this step are kept.";
  if (error.includes("no keywords or key accounts")) return "This topic has no keywords or accounts yet. Add some and save first.";
  if (error.includes("took longer than") || error.includes("ended with status"))
    return "The collection service didn't finish. Try again later; it is usually a passing problem on its side.";
  if (error.includes("is missing") || error.includes("model not found"))
    return "PakPulse isn't fully set up on this computer yet (a key or model file is missing). See the setup guide.";
  if (error.includes("returned") || error.includes("timed out") || error.includes("Timeout"))
    return "An outside service didn't answer properly. Resume to try again.";
  return "Something went wrong in this step. Resume to try again.";
}

function minutesAgo(iso: string, now: number): string {
  const mins = Math.max(0, Math.round((now - new Date(iso).getTime()) / 60000));
  return mins === 0 ? "just now" : mins === 1 ? "1 min ago" : `${mins} min ago`;
}

export function PipelineProgress({
  pipeline,
  onResume,
}: {
  pipeline: NonNullable<Topic["pipeline"]>;
  /** Runs the pipeline again from this stage ("collect" means a fresh collection). */
  onResume: (from: PipelineRun["stage"]) => void;
}) {
  const router = useRouter();
  const [now, setNow] = useState(() => Date.now());
  const active = pipeline.state !== "idle";
  // "cancelling": asked to stop, still finishing its current call; shown like a running one.
  const running = pipeline.state === "running" || pipeline.state === "cancelling";

  // While a run is going, reload the page's data every 5 seconds so the steps move on their own.
  useEffect(() => {
    if (!active) return;
    const timer = setInterval(() => {
      setNow(Date.now());
      router.refresh();
    }, 5000);
    return () => clearInterval(timer);
  }, [active, router]);

  // While a run is going, only its own steps count: older runs' steps would show a finished or failed run that isn't this one.
  // A resumed run keeps the earlier steps it builds on, and drops older tries of the steps it runs again.
  const fromIndex = ORDER.indexOf(pipeline.from);
  const isOwn = (r: PipelineRun) => pipeline.since !== null && Date.parse(r.startedAt) >= Date.parse(pipeline.since) - 1000;
  const runs =
    active && fromIndex > 0
      ? latestPipeline(pipeline.runs.filter((r) => ORDER.indexOf(r.stage) < fromIndex || isOwn(r)))
      : pipeline.state === "queued"
        ? []
        : running && pipeline.since
          ? latestPipeline(pipeline.runs.filter(isOwn))
          : latestPipeline(pipeline.runs);
  if (!active && runs.length === 0) return null;   // never collected

  const states: StepState[] = STEPS.map((step) => {
    const mine = runs.filter((r) => step.stages.includes(r.stage));
    if (mine.some((r) => r.status === "failed")) return "failed";
    if (mine.some((r) => r.status === "running")) return "current";
    if (mine.length > 0 && step.stages.every((s) => mine.some((r) => r.stage === s && r.status === "succeeded"))) return "done";
    if (mine.length > 0) return "current";   // part of the step done, the rest about to start
    return "waiting";
  });
  // Between two steps nothing is "running" for a moment: show the next one as current.
  if (running && !states.includes("current") && !states.includes("failed")) {
    const next = states.indexOf("waiting");
    if (next !== -1) states[next] = "current";
  }
  // A run that ended part-way without an error (e.g. the backend restarted): mark where it stopped.
  let stoppedBefore = -1;
  if (!active && !states.includes("failed") && states.includes("waiting")) {
    stoppedBefore = states.indexOf("waiting");
    states[stoppedBefore] = "failed";
    for (let i = 0; i < stoppedBefore; i++) if (states[i] === "current") states[i] = "done";
  }

  const label = runs.find((r) => r.stage === "label");
  const labelling = label?.status === "running" && label.itemsIn ? (label.itemsOut ?? 0) / label.itemsIn : 0;
  const done = states.filter((s) => s === "done").length;
  const share = pipeline.state === "queued" ? 0 : (done + (states[2] === "current" ? labelling : 0)) / STEPS.length;
  const failed = states.indexOf("failed");
  const finished = !active && failed === -1 && done === STEPS.length;
  const startedAt = pipeline.since ?? runs.at(-1)?.startedAt ?? null;

  const failedError = failed === -1 ? "" : (runs.find((r) => STEPS[failed].stages.includes(r.stage) && r.status === "failed")?.error ?? "");
  const cancelled = failedError.includes("Cancelled");
  const heading =
    pipeline.state === "queued"
      ? "Waiting to start"
      : pipeline.state === "cancelling"
        ? "Cancelling: stopping after the current call"
        : pipeline.state === "running"
          ? `Step ${Math.min(done + 1, STEPS.length)} of ${STEPS.length}: ${STEPS[Math.min(done, STEPS.length - 1)].title}`
          : failed !== -1
            ? `${cancelled ? "Cancelled at" : "Stopped at"}: ${STEPS[failed].title}`
            : finished
              ? "Last collection finished"
              : "Last collection did not finish";

  return (
    <div className={styles.progress} role="status" aria-live="polite">
      <div className={styles.head}>
        <span className={styles.heading}>{heading}</span>
        {startedAt && (
          <span className={`${styles.when} tabular`} suppressHydrationWarning>
            {active ? "Started" : "Ran"} {minutesAgo(startedAt, now)}
          </span>
        )}
      </div>

      <div
        className={styles.bar}
        role="progressbar"
        aria-label="Collection progress"
        aria-valuemin={0}
        aria-valuemax={100}
        aria-valuenow={Math.round(share * 100)}
        data-failed={failed !== -1 || undefined}
      >
        <span style={{ width: `${Math.round(share * 100)}%` }} data-active={running || undefined} />
      </div>

      {pipeline.state === "queued" && (
        <p className={styles.note}>Another topic is being collected first. This one starts automatically after it.</p>
      )}
      <ol className={styles.timeline}>
        {STEPS.map((step, i) => {
          const state = states[i];
          const failedRun = runs.find((r) => step.stages.includes(r.stage) && r.status === "failed");
          const status =
            state === "done"
              ? "Done"
              : state === "failed"
                ? i === stoppedBefore
                  ? "Didn't start: the run stopped before this step."
                  : explain(failedRun?.error ?? null)
                : state === "current"
                  ? i === 2 && label?.itemsIn
                    ? `In progress: ${formatNumber(label.itemsOut ?? 0)} of ${formatNumber(label.itemsIn)} posts read`
                    : `In progress. ${step.detail}`
                  : "Waiting";
          return (
            // data-line: the line below this circle is highlighted once this step is done
            <li key={step.title} className={styles.event} data-state={state} data-line={state === "done" || undefined}>
              <span className={styles.dot} aria-hidden="true">
                {state === "done" ? "✓" : state === "failed" ? "!" : null}
              </span>
              <div className={styles.text}>
                <span className={styles.stepTitle}>{step.title}</span>
                <span className={styles.status}>{status}</span>
                {state === "failed" && !active && (
                  <button
                    type="button"
                    className={`btn ${styles.resume}`}
                    onClick={() => onResume(step.stages[0])}
                  >
                    {i === 0 ? "Try again" : "Resume"}
                  </button>
                )}
              </div>
            </li>
          );
        })}
      </ol>
    </div>
  );
}
