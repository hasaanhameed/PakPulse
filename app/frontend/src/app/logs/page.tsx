import type { Metadata } from "next";
import Link from "next/link";

import { PageHeader } from "@/components/PageHeader";
import { PostCard } from "@/components/PostCard";
import { Legend, ProportionBar, type Segment } from "@/components/ProportionBar";
import { getNarratives, getPostsByIds, getRunLogs, getTopic } from "@/lib/api";
import { formatDate, formatDateTime, formatNumber, formatShare } from "@/lib/format";
import { PLATFORM_LABEL, PLATFORMS, STANCE_META, STANCES } from "@/lib/labels";
import { explainStepError } from "@/lib/pipeline-errors";
import { engagementOf } from "@/lib/post-utils";
import type { Platform, RunLog, Stance } from "@/lib/types";
import styles from "./logs.module.css";

export const metadata: Metadata = { title: "Logs" };

const POSTS_PER_PAGE = 10;

/**
 * One collection round and everything run for it afterwards. "Collect now" collects and processes a round; a later
 * "fill in" or "resume" run only finishes processing the posts already collected, so it belongs to the round before it.
 */
interface Round {
  id: string;
  main: RunLog;
  followUps: RunLog[];
  status: RunLog["status"];
  costPkr: number;
}

function groupRounds(runs: RunLog[]): Round[] {
  const rounds: Round[] = [];
  for (const run of [...runs].reverse()) {
    const last = rounds[rounds.length - 1];
    if (run.kind === "collect" || !last) rounds.push({ id: run.id, main: run, followUps: [], status: run.status, costPkr: 0 });
    else last.followUps.push(run);
  }
  for (const r of rounds) {
    const all = [r.main, ...r.followUps];
    r.status = all[all.length - 1].status;
    r.costPkr = all.reduce((a, x) => a + x.costPkr, 0);
  }
  return rounds.reverse(); // newest first
}

const STATUS_LABEL = {
  succeeded: "Done",
  partial: "Partly done",
  failed: "Failed",
  running: "Running",
};

/** A round whose later step failed after it collected posts is partly done: its posts are kept and shown. */
function shownStatus(r: Round): keyof typeof STATUS_LABEL {
  return r.status === "failed" && (r.main.round?.collected ?? 0) > 0 ? "partial" : r.status;
}

const STAGE_LABEL: Record<string, string> = {
  collect: "Collecting posts",
  clean: "Cleaning",
  label: "Reading posts with AI",
  embed: "Embedding",
  narratives: "Grouping into narratives",
  brief: "Writing the brief",
};

function rupees(pkr: number): string {
  return pkr === 0 ? "Free" : pkr < 0.01 ? "under Rs 0.01" : `Rs ${pkr.toFixed(2)}`;
}

function title(r: Round): string {
  return r.main.round ? `Round ${r.main.round.number}` : "Before the first round";
}

/** "300 posts · X 12 · YouTube 300" */
function sourceLine(r: Round): string {
  const round = r.main.round;
  if (!round || round.collected === 0) return "No posts collected";
  const parts = (Object.keys(round.bySource) as Platform[]).map((p) => `${PLATFORM_LABEL[p] ?? p} ${formatNumber(round.bySource[p] ?? 0)}`);
  return `${formatNumber(round.collected)} posts · ${parts.join(" · ")}`;
}

type StanceCounts = Record<Stance | "off_topic", number>;

/** A round seen through the platform filter: its posts from that platform only (or all, with no filter). */
interface RoundView {
  collected: number;
  posts: number;
  stance: StanceCounts;
  postIds: string[];
}

function viewOf(r: Round, platform?: Platform): RoundView | null {
  const d = r.main.round;
  if (!d) return null;
  const list = d.postList.filter((p) => !platform || p.platform === platform);
  const stance: StanceCounts = { supportive: 0, neutral: 0, critical: 0, off_topic: 0 };
  for (const p of list) stance[p.stance]++;
  return {
    collected: platform ? (d.bySource[platform] ?? 0) : d.collected,
    posts: list.length,
    stance,
    postIds: list.map((p) => p.id),
  };
}

function stanceSegments(s: StanceCounts): Segment[] {
  return [
    ...STANCES.map((k) => ({ key: k, label: STANCE_META[k].label, value: s[k], token: STANCE_META[k].token })),
    { key: "off_topic", label: "Off-topic", value: s.off_topic, token: "--rule-strong" },
  ];
}

/** A round that failed before collecting anything: a dead end, listed apart so it doesn't crowd the real rounds. */
const isEmptyFailure = (r: Round) => r.status === "failed" && (r.main.round?.collected ?? 0) === 0;

/** The first sentence of a step's plain-words error, without advice like "Resume to finish" that fits only right after it. */
function reason(r: Round): string {
  const failed = [r.main, ...r.followUps].flatMap((x) => x.steps).filter((s) => s.status !== "succeeded" && s.status !== "running");
  const text = explainStepError(failed[failed.length - 1]?.error ?? null);
  return text.split(/(?<=[.:])\s/)[0].replace(/:$/, ".");
}

const hasStance = (r: Round, platform?: Platform) => !r.main.isTest && (viewOf(r, platform)?.posts ?? 0) > 0;

/** A link within the Logs page that keeps the platform filter. */
function logsHref(q: { platform?: Platform; round?: string; stance?: Stance; page?: number }): string {
  const params = new URLSearchParams();
  if (q.platform) params.set("platform", q.platform);
  if (q.round) params.set("round", q.round);
  if (q.stance) params.set("stance", q.stance);
  if (q.page && q.page > 1) params.set("page", String(q.page));
  const qs = params.toString();
  return qs ? `/logs?${qs}` : "/logs";
}

export default async function LogsPage({
  searchParams,
}: {
  searchParams: Promise<{ platform?: string; round?: string; stance?: string; page?: string }>;
}) {
  const sp = await searchParams;
  const platform = PLATFORMS.includes(sp.platform as Platform) ? (sp.platform as Platform) : undefined;
  const [runs, topic, narratives] = await Promise.all([getRunLogs(), getTopic(), getNarratives()]);
  const rounds = groupRounds(runs);
  // With a platform picked, only rounds that collected something from it.
  const real = rounds.filter((r) => !isEmptyFailure(r) && (!platform || (viewOf(r, platform)?.collected ?? 0) > 0));
  const dead = rounds.filter(isEmptyFailure);
  const selected = [...real, ...dead].find((r) => r.id === sp.round) ?? real[0];
  const totalPkr = rounds.reduce((a, r) => a + r.costPkr, 0);
  const charted = real.filter((r) => hasStance(r, platform)).reverse(); // oldest first
  const platformName = platform ? PLATFORM_LABEL[platform] : null;

  const collectedRounds = real.filter((r) => r.main.round).length;

  return (
    <div>
      <PageHeader
        eyebrow={topic.name}
        title="Logs"
        meta={
          rounds.length ? (
            <>
              <span className="tabular">{formatNumber(collectedRounds)}</span> {collectedRounds === 1 ? "collection round" : "collection rounds"} since{" "}
              {formatDate(rounds[rounds.length - 1].main.startedAt)}, costing{" "}
              <span className="tabular">{rupees(totalPkr)}</span> in all. Pick a round to see the posts it brought in.
            </>
          ) : (
            "No rounds yet. Start one with Collect now on Topic setup."
          )
        }
        actions={
          <nav className={styles.tabs} aria-label="Platform">
            <Link href={logsHref({ round: sp.round })} aria-current={!platform || undefined}>
              All platforms
            </Link>
            {PLATFORMS.map((p) => (
              <Link key={p} href={logsHref({ platform: p, round: sp.round })} aria-current={platform === p || undefined}>
                {PLATFORM_LABEL[p]}
              </Link>
            ))}
          </nav>
        }
      />

      {charted.length > 0 && (
        <section className={`panel ${styles.trend}`} aria-labelledby="trend-title">
          <div className={styles.trendHead}>
            <h2 id="trend-title" className="section-title">
              Stance round by round{platformName && ` on ${platformName}`}
            </h2>
            <Legend segments={stanceSegments(viewOf(charted[0])!.stance)} showValues={false} />
          </div>
          <ol className={styles.trendRows}>
            {charted.map((r) => (
              <li key={r.id}>
                <Link href={logsHref({ platform, round: r.id })} className={styles.trendLabel} aria-current={r.id === selected?.id || undefined}>
                  {title(r)} <span className="muted">· {formatDateTime(r.main.startedAt)}</span>
                </Link>
                <ProportionBar segments={stanceSegments(viewOf(r, platform)!.stance)} size="md" label={`Stance in ${title(r)}`} />
                <span className={`${styles.trendCount} tabular`}>{formatNumber(viewOf(r, platform)!.posts)} posts</span>
              </li>
            ))}
          </ol>
        </section>
      )}

      {!selected && platformName && (
        <p className="panel muted">No round has collected anything from {platformName} yet.</p>
      )}

      {selected && (
        <div className={styles.layout}>
          <div className={styles.side}>
          <ol className={styles.list} aria-label="Collection rounds, newest first">
            {real.map((r) => (
              <li key={r.id}>
                <Link href={logsHref({ platform, round: r.id })} className={styles.row} aria-current={r.id === selected.id || undefined}>
                  <span className={styles.rowTop}>
                    <span className={styles.rowTitle}>
                      {title(r)}
                      {r.main.isTest && <span className={styles.test}>Test</span>}
                    </span>
                    <span className={styles.status} data-status={shownStatus(r)}>
                      {STATUS_LABEL[shownStatus(r)]}
                    </span>
                  </span>
                  <span className={styles.rowMeta}>
                    {formatDateTime(r.main.startedAt)} · {rupees(r.costPkr)}
                  </span>
                  <span className={styles.rowMeta}>
                    {platform ? `${formatNumber(viewOf(r, platform)!.collected)} posts from ${platformName}` : sourceLine(r)}
                  </span>
                </Link>
              </li>
            ))}
          </ol>
          {dead.length > 0 && !platform && (
            <details className={styles.dead} open={dead.includes(selected) || undefined}>
              <summary>
                {dead.length} failed {dead.length === 1 ? "attempt" : "attempts"} that collected nothing
              </summary>
              <ul>
                {dead.map((r) => (
                  <li key={r.id}>
                    <span className="tabular">{formatDateTime(r.main.startedAt)}</span> · {reason(r)}
                  </li>
                ))}
              </ul>
            </details>
          )}
          </div>

          <RoundDetail
            round={selected}
            previous={real.slice(real.indexOf(selected) + 1).find((r) => hasStance(r, platform)) ?? null}
            platform={platform}
            stance={STANCES.includes(sp.stance as Stance) ? (sp.stance as Stance) : undefined}
            page={Math.max(1, Number(sp.page) || 1)}
            narrativeTitle={(id) => narratives.find((n) => n.id === id)?.title ?? null}
          />
        </div>
      )}
    </div>
  );
}

async function RoundDetail({
  round,
  previous,
  platform,
  stance,
  page,
  narrativeTitle,
}: {
  round: Round;
  previous: Round | null;
  platform?: Platform;
  stance?: Stance;
  page: number;
  narrativeTitle: (id: string | null) => string | null;
}) {
  const data = round.main.round;
  const view = viewOf(round, platform);
  const prev = previous ? viewOf(previous, platform) : null;
  const platformName = platform ? PLATFORM_LABEL[platform] : null;
  const all = [round.main, ...round.followUps];
  const failed = all.flatMap((r) => r.steps).filter((s) => s.status === "failed" || s.status === "stopped_budget");
  const lastFailure = round.status === "failed" ? failed[failed.length - 1] : undefined;

  // The round's posts, most engaged first. Off-topic posts aren't in the dashboard's data, as everywhere else.
  const posts = (await getPostsByIds(view?.postIds ?? []))
    .filter((p) => !stance || p.labels.stance.value === stance)
    .sort((a, b) => engagementOf(b) - engagementOf(a));
  const pages = Math.max(1, Math.ceil(posts.length / POSTS_PER_PAGE));
  const current = Math.min(page, pages);
  const shown = posts.slice((current - 1) * POSTS_PER_PAGE, current * POSTS_PER_PAGE);
  const href = (q: { stance?: Stance; page?: number }) => logsHref({ platform, round: round.id, ...q });

  return (
    <article className={styles.detail} aria-labelledby="round-title">
      <section className={`panel ${styles.summary}`}>
        <header className={styles.detailHead}>
          <div>
            <h2 id="round-title" className={styles.detailTitle}>
              {title(round)}
              {round.main.isTest && <span className={styles.test}>Test</span>}
            </h2>
            <p className="section-note">Collected {formatDateTime(round.main.startedAt)}</p>
          </div>
          <span className={styles.status} data-status={shownStatus(round)}>
            {STATUS_LABEL[shownStatus(round)]}
          </span>
        </header>

        <dl className={styles.facts}>
          <div>
            <dt>{platformName ? `Posts from ${platformName}` : "Posts collected"}</dt>
            <dd className="tabular">{formatNumber(view?.collected ?? 0)}</dd>
          </div>
          {data &&
            !platform &&
            (Object.keys(data.bySource) as Platform[]).map((p) => (
              <div key={p}>
                <dt>From {PLATFORM_LABEL[p] ?? p}</dt>
                <dd className="tabular">{formatNumber(data.bySource[p] ?? 0)}</dd>
              </div>
            ))}
          <div>
            <dt>{platform ? "Cost of the whole round" : "Cost"}</dt>
            <dd className="tabular">{rupees(round.costPkr)}</dd>
          </div>
        </dl>

        {lastFailure && <p className={styles.warning}>{reason(round)}</p>}
        {data?.sourceFailures.map((f) => (
          <p key={f} className={styles.warning}>
            {f.split(" failed: ")[0].replace("Youtube", "YouTube")} failed: {explainStepError(f)}
          </p>
        ))}

        {view && view.posts > 0 && (
          <div className={styles.stance}>
            <ProportionBar segments={stanceSegments(view.stance)} size="lg" label="Stance in this round" />
            <Legend segments={stanceSegments(view.stance)} />
            {previous && prev && (
              <p className="section-note">
                Since {title(previous)}:{" "}
                {(["supportive", "neutral", "critical", "off_topic"] as const)
                  .map((k) => {
                    const pts = Math.round(
                      (view.stance[k] / view.posts - prev.stance[k] / prev.posts) * 100,
                    );
                    const name = k === "off_topic" ? "off-topic" : STANCE_META[k].label.toLowerCase();
                    return `${name} ${pts === 0 ? "no change" : `${pts > 0 ? "+" : "−"}${Math.abs(pts)} pts`}`;
                  })
                  .join(", ")}
              </p>
            )}
          </div>
        )}
      </section>

      {view && view.posts > 0 && (
        <section aria-labelledby="posts-title">
          <div className={styles.postsHead}>
            <h3 id="posts-title" className="section-title">
              Posts from this round
            </h3>
            <nav className={styles.tabs} aria-label="Filter by stance">
              <Link href={href({})} aria-current={!stance || undefined}>
                All
              </Link>
              {STANCES.map((s) => (
                <Link key={s} href={href({ stance: s })} aria-current={stance === s || undefined}>
                  {STANCE_META[s].label} <span className="tabular">{formatNumber(view.stance[s])}</span>
                </Link>
              ))}
            </nav>
          </div>
          <p className="section-note">
            Most engaged first. {view.stance.off_topic > 0 && `${formatNumber(view.stance.off_topic)} off-topic posts are left out.`}
            {pages > 1 && ` Page ${current} of ${pages}.`}
          </p>
          <div className={styles.posts}>
            {shown.map((p) => (
              <PostCard key={p.id} post={p} narrativeTitle={narrativeTitle(p.narrativeId)} />
            ))}
            {shown.length === 0 && <p className="muted">No posts here.</p>}
          </div>
          {pages > 1 && (
            <nav className={styles.pager} aria-label="Pages">
              {current > 1 ? (
                <Link href={href({ stance, page: current - 1 })} className="btn">
                  Previous
                </Link>
              ) : (
                <span />
              )}
              {current < pages && (
                <Link href={href({ stance, page: current + 1 })} className="btn">
                  Next
                </Link>
              )}
            </nav>
          )}
        </section>
      )}

      <details className={`panel ${styles.processing}`}>
        <summary>Processing details</summary>
        {all.map((run, i) => (
          <div key={run.id} className={styles.runBlock}>
            <p className="eyebrow">
              {i === 0 ? "Collect now" : run.kind === "refill" ? "Filled in posts that came without text" : "Resumed"} ·{" "}
              {formatDateTime(run.startedAt)}
            </p>
            <ol className={styles.steps}>
              {run.steps.map((s, j) => (
                <li key={j} className={styles.step} data-status={s.status}>
                  <span>{STAGE_LABEL[s.stage] ?? s.stage}</span>
                  <span className="tabular">{s.itemsOut ?? "—"}</span>
                  <span className="tabular muted">{s.costPkr > 0 ? rupees(s.costPkr) : ""}</span>
                </li>
              ))}
            </ol>
          </div>
        ))}
        {round.main.labelPrompt && (
          <p className="section-note">
            Labelled with prompt {round.main.labelPrompt}
            {round.main.model && ` on ${round.main.model}`}.
          </p>
        )}
      </details>
    </article>
  );
}
