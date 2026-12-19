import type { Brief, Narrative, Overview, Post, Topic } from "../types";
import { briefs } from "./briefs";
import { narratives, unclusteredBySnapshot } from "./narratives";
import { overview } from "./overview";
import { posts } from "./posts";
import { topic } from "./topic";

// MOCK DATA, used only when PAKPULSE_DATA=mock (for demos without the backend). Shaped like GET /dashboard.
export const data: {
  topic: Topic;
  overview: Overview;
  narratives: Narrative[];
  unclusteredCount: number;
  posts: Post[];
  briefs: Brief[];
} = {
  topic,
  overview,
  narratives,
  unclusteredCount: unclusteredBySnapshot.reduce((a, b) => a + b, 0),
  posts,
  briefs,
};
