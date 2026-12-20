import type { Metadata } from "next";

import { InfoTip } from "@/components/InfoTip";
import { PageHeader } from "@/components/PageHeader";
import { getOverview, getReviewQueue, getTopic } from "@/lib/api";
import { REVIEW_THRESHOLD } from "@/lib/config";
import { formatNumber } from "@/lib/format";
import { ReviewQueue } from "./ReviewQueue";

export const metadata: Metadata = { title: "Review queue" };

export default async function ReviewPage({ searchParams }: { searchParams: Promise<{ post?: string }> }) {
  const { post } = await searchParams;
  const [queue, overview, topic] = await Promise.all([getReviewQueue(), getOverview(), getTopic()]);

  return (
    <div>
      <PageHeader
        eyebrow={topic.name}
        title="Review queue"
        meta={
          <>
            <span className="tabular">{formatNumber(overview.totals.reviewQueue)}</span> posts have a label below{" "}
            <span className="tabular">{REVIEW_THRESHOLD.toFixed(2)}</span> confidence.
          </>
        }
        actions={
          <InfoTip topic="the review queue">
            Your corrections become the test set for measuring accuracy. The 0.60 threshold is a placeholder
            until it is agreed.
          </InfoTip>
        }
      />
      <ReviewQueue posts={queue} initialId={post} />
    </div>
  );
}
