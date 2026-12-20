import type { Metadata } from "next";
import { IBM_Plex_Mono, IBM_Plex_Sans, Noto_Nastaliq_Urdu } from "next/font/google";

import { Sidebar } from "@/components/Sidebar";
import { getOverview, getTopic, getTopics } from "@/lib/api";
import "./globals.css";
import styles from "./layout.module.css";

const sans = IBM_Plex_Sans({
  subsets: ["latin"],
  weight: ["400", "500", "600", "700"],
  variable: "--font-sans",
  display: "swap",
});

// Numbers, times and scores use the monospace partner of Plex Sans (DESIGN.md -> Type).
const mono = IBM_Plex_Mono({
  subsets: ["latin"],
  weight: ["400", "500", "600"],
  variable: "--font-mono",
  display: "swap",
});

const urdu = Noto_Nastaliq_Urdu({
  subsets: ["arabic"],
  weight: ["400", "600"],
  variable: "--font-urdu",
  display: "swap",
  preload: false,
});

export const metadata: Metadata = {
  title: { default: "PakPulse", template: "%s · PakPulse" },
  description: "Narrative and sentiment monitoring of posts on X and comments on YouTube.",
};

export default async function RootLayout({ children }: { children: React.ReactNode }) {
  const [topic, overview, topics] = await Promise.all([getTopic(), getOverview(), getTopics()]);

  return (
    <html lang="en" className={`${sans.variable} ${mono.variable} ${urdu.variable}`}>
      <body>
        <div className={styles.app}>
          <Sidebar
            topicId={topic.id}
            topics={topics}
            snapshotCount={topic.snapshots.length}
            postCount={overview.totals.posts}
            lastCollectedAt={topic.snapshots.at(-1)?.collectedAt ?? null}
            reviewCount={overview.totals.reviewQueue}
          />
          <main className={styles.main} id="main">
            {children}
          </main>
        </div>
      </body>
    </html>
  );
}
