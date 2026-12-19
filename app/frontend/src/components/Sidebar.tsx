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
