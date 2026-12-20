"use client";

import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { useTransition } from "react";

import { selectTopic } from "@/app/actions";
import { formatDateTime, formatNumber } from "@/lib/format";
import { LogoMark } from "./LogoMark";
import { NavIcon, type NavIconName } from "./NavIcon";
import styles from "./Sidebar.module.css";

const NAV: { href: string; label: string; icon: NavIconName; countKey?: "review" }[] = [
  { href: "/", label: "Overview", icon: "overview" },
  { href: "/narratives", label: "Narratives", icon: "narratives" },
  { href: "/posts", label: "Posts", icon: "posts" },
  { href: "/brief", label: "Daily brief", icon: "brief" },
  { href: "/review", label: "Review queue", icon: "review", countKey: "review" },
  { href: "/logs", label: "Logs", icon: "logs" },
  { href: "/topic", label: "Topic setup", icon: "topic" },
];

interface SidebarProps {
  topicId: string;
  topics: { id: string; name: string }[];
  snapshotCount: number;
  postCount: number;
  /** Null until the topic's first full collection round. */
  lastCollectedAt: string | null;
  reviewCount: number;
}

export function Sidebar({ topicId, topics, snapshotCount, postCount, lastCollectedAt, reviewCount }: SidebarProps) {
  const pathname = usePathname();
  const router = useRouter();
  const [switching, startSwitch] = useTransition();

  // Saves the choice in a cookie (Server Action), then opens the overview: other pages may belong to the old topic.
  const switchTopic = (id: string) =>
    startSwitch(async () => {
      await selectTopic(id);
      router.push("/");
    });
  const isActive = (href: string) => (href === "/" ? pathname === "/" : pathname.startsWith(href));

  return (
    <aside className={styles.sidebar}>
      <Link href="/" className={styles.brand}>
        <LogoMark className={styles.mark} />
        <span>
          Pak<span className={styles.brandAccent}>Pulse</span>
        </span>
        {/* A curved line under the mark and the name, fading out to the right like a pulse settling */}
        <svg className={styles.swoosh} viewBox="0 0 200 14" preserveAspectRatio="none" aria-hidden="true" focusable="false">
          <defs>
            <linearGradient id="brand-swoosh" x1="0" x2="1" y1="0" y2="0">
              <stop offset="0" stopColor="currentColor" stopOpacity="0.95" />
              <stop offset="0.7" stopColor="currentColor" stopOpacity="0.45" />
              <stop offset="1" stopColor="currentColor" stopOpacity="0" />
            </linearGradient>
          </defs>
          <path d="M3 9 C 38 1, 70 1, 104 7 S 168 13, 197 5" fill="none" stroke="url(#brand-swoosh)" strokeWidth="2.25" strokeLinecap="round" vectorEffect="non-scaling-stroke" />
        </svg>
      </Link>

      <nav aria-label="Main" className={styles.nav}>
        <ul>
          {NAV.map((item) => (
            <li key={item.href}>
              <Link
                href={item.href}
                className={styles.navLink}
                aria-current={isActive(item.href) ? "page" : undefined}
              >
                <NavIcon name={item.icon} />
                <span className={styles.navLabel}>{item.label}</span>
                {item.countKey === "review" && (
                  <span className={`${styles.count} tabular`} aria-label={`${reviewCount} waiting`}>
                    {formatNumber(reviewCount)}
                  </span>
                )}
              </Link>
            </li>
          ))}
        </ul>
      </nav>

      <div className={styles.topic}>
        <label className={styles.topicLabel} htmlFor="topic-select">
          Topic
        </label>
        <select
          id="topic-select"
          className={styles.topicSelect}
          value={topicId}
          disabled={switching}
          onChange={(e) => switchTopic(e.target.value)}
        >
          {topics.map((t) => (
            <option key={t.id} value={t.id}>
              {t.name}
            </option>
          ))}
        </select>
        <span className={`${styles.topicMeta} tabular`}>
          {snapshotCount} rounds · {formatNumber(postCount)} posts
        </span>
        <span className={`${styles.topicMeta} tabular`}>
          {lastCollectedAt ? `Last collected ${formatDateTime(lastCollectedAt)}` : "Not collected yet"}
        </span>
      </div>
    </aside>
  );
}
