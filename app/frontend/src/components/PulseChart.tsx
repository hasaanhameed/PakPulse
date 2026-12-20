import { DISPLAY_TIME_ZONE } from "@/lib/config";
import { formatNumber, formatTime } from "@/lib/format";
import type { Snapshot, VolumeBin } from "@/lib/types";
import styles from "./PulseChart.module.css";

interface PulseChartProps {
  bins: VolumeBin[];
  snapshots: Snapshot[];
}

const DAYS = 7;
const DAY_MS = 86_400_000;

// A day's key in Pakistan time ("2026-12-19"). The 6-hour windows start at 00:00, 06:00, 12:00 and 18:00 PKT,
// so each one falls inside a single day.
const dayKeyFormat = new Intl.DateTimeFormat("en-CA", {
  timeZone: DISPLAY_TIME_ZONE,
  year: "numeric",
  month: "2-digit",
  day: "2-digit",
});
// Day keys are dates, not instants: format them in UTC so the label is the key's own day.
const weekdayFormat = new Intl.DateTimeFormat("en-GB", { weekday: "short", timeZone: "UTC" });
const dayMonthFormat = new Intl.DateTimeFormat("en-GB", { day: "numeric", month: "short", timeZone: "UTC" });

interface Day {
  key: string;
  weekday: string;
  date: string;
  total: number;
  supportive: number;
  neutral: number;
  critical: number;
}

/** A round scale with at most 3 steps above zero: 31 -> 0, 20, 40. */
function scaleFor(max: number): { step: number; top: number } {
  for (let magnitude = 1; ; magnitude *= 10) {
    for (const s of [1, 2, 5]) {
      const step = s * magnitude;
      if (max / step <= 3) return { step, top: Math.max(step, Math.ceil(max / step) * step) };
    }
  }
}

const plural = (n: number) => `${formatNumber(n)} ${n === 1 ? "post" : "posts"}`;

/**
 * The Overview's headline chart: posts per day over the 7 days up to the latest collection, by when they were
 * posted (Pakistan time). One column per day, a few round gridlines, the busiest day's count on its column, and
 * each day's count and stance split on hover or keyboard focus. Older stragglers are counted in a note instead of
 * stretching the time axis. Drawn on the Forest night band.
 */
export function PulseChart({ bins, snapshots }: PulseChartProps) {
  const lastCollected = snapshots.map((s) => s.collectedAt).sort().at(-1);
  const lastBin = bins.map((b) => b.start).sort().at(-1);
  const end = [lastCollected, lastBin].filter((t): t is string => !!t).sort().at(-1);
  if (!end) return null;

  const endKey = dayKeyFormat.format(new Date(end));
  const endMs = Date.parse(`${endKey}T00:00:00Z`);
  const days: Day[] = Array.from({ length: DAYS }, (_, i) => {
    const date = new Date(endMs - (DAYS - 1 - i) * DAY_MS);
    return {
      key: date.toISOString().slice(0, 10),
      weekday: weekdayFormat.format(date),
      date: dayMonthFormat.format(date),
      total: 0,
      supportive: 0,
      neutral: 0,
      critical: 0,
    };
  });
  const byKey = new Map(days.map((d) => [d.key, d]));
  let older = 0;
  for (const b of bins) {
    const n = b.supportive + b.neutral + b.critical;
    const day = byKey.get(dayKeyFormat.format(new Date(b.start)));
    if (!day) {
      if (dayKeyFormat.format(new Date(b.start)) < days[0].key) older += n;
      continue;
    }
    day.total += n;
    day.supportive += b.supportive;
    day.neutral += b.neutral;
    day.critical += b.critical;
  }

  const max = Math.max(...days.map((d) => d.total));
  const peak = max > 0 ? days.findIndex((d) => d.total === max) : -1;
  const { step, top } = scaleFor(Math.max(max, 1));
  const ticks = Array.from({ length: top / step + 1 }, (_, i) => i * step);
  // The last day usually isn't over: say up to when it was collected.
  const lastNote = lastCollected && dayKeyFormat.format(new Date(lastCollected)) === endKey ? `, up to ${formatTime(lastCollected)}` : "";

  return (
    <figure className={styles.figure}>
      <div className={styles.plot}>
        <div className={styles.yAxis} aria-hidden="true">
          {ticks.map((t) => (
            <span key={t} className="tabular" style={{ bottom: `${(t / top) * 100}%` }}>
              {formatNumber(t)}
            </span>
          ))}
        </div>

        <div className={styles.area}>
          {ticks.map((t) => (
            <span key={t} className={styles.grid} style={{ bottom: `${(t / top) * 100}%` }} aria-hidden="true" />
          ))}
          {days.map((d, i) => {
            const height = `${(d.total / top) * 100}%`;
            const when = `${d.weekday} ${d.date}${i === DAYS - 1 ? lastNote : ""}`;
            const split = `${formatNumber(d.supportive)} supportive · ${formatNumber(d.neutral)} neutral · ${formatNumber(d.critical)} critical`;
            return (
              // A slot is the whole day's width, so the hover target is bigger than the column.
              <div
                key={d.key}
                className={styles.slot}
                tabIndex={0}
                role="img"
                aria-label={`${when}: ${d.total ? `${plural(d.total)}, ${split}` : "no posts"}`}
                data-edge={i === 0 ? "start" : i === DAYS - 1 ? "end" : undefined}
              >
                {d.total > 0 && <span className={styles.column} style={{ height }} />}
                {i === peak && (
                  <span className={`${styles.peak} tabular`} style={{ bottom: height }} aria-hidden="true">
                    {formatNumber(d.total)}
                  </span>
                )}
                <span className={styles.tip} style={{ bottom: height }} aria-hidden="true">
                  <strong className="tabular">{d.total ? plural(d.total) : "No posts"}</strong>
                  <span>{when}</span>
                  {d.total > 0 && <span className={styles.tipSplit}>{split}</span>}
                </span>
              </div>
            );
          })}
        </div>

        <div className={styles.xAxis} aria-hidden="true">
          {days.map((d) => (
            <span key={d.key}>
              <span className={styles.weekday}>{d.weekday}</span>
              <span>{d.date}</span>
            </span>
          ))}
        </div>
      </div>

      {older > 0 && (
        <figcaption className={styles.note}>
          Plus {plural(older)} from before {days[0].date}, counted in the total but not drawn.
        </figcaption>
      )}
    </figure>
  );
}
