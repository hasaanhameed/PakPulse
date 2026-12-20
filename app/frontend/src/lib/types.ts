// Shapes the dashboard gets from the backend API (GET /dashboard, built by DashboardReader in the backend).
// Label values are the database's codes, e.g. "roman_ur". Collection rounds are called snapshots here.

/** PakPulse collects X posts and YouTube comments (Instagram and Threads were dropped on 2026-12-20). */
export type Platform = "x" | "youtube";
/** `roman_ur` is Roman Urdu (Urdu written in Latin script); `mixed` is a post that mixes languages. */
export type Language = "en" | "ur" | "roman_ur" | "mixed" | "other";
/** Keywords are only in these three. */
export type KeywordLanguage = "en" | "ur" | "roman_ur";
export type Stance = "supportive" | "neutral" | "critical";
export type Sentiment = "positive" | "neutral" | "negative";
export type Emotion = "anger" | "worry" | "humour" | "disappointment" | "hope" | "none";

/** Every label carries a confidence score (D-013). */
export interface Scored<T> {
  value: T;
  confidence: number;
}

export interface PostLabels {
  stance: Scored<Stance>;
  sentiment: Scored<Sentiment>;
  emotion: Scored<Emotion>;
  sarcasm: Scored<boolean>;
}

export type LabelKey = keyof PostLabels;

export interface Post {
  id: string;
  platform: Platform;
  language: Language;
  text: string;
  /** Null when the source didn't give a date. */
  postedAt: string | null;
  snapshotId: string;
  narrativeId: string | null;
  engagement: { likes: number; reposts: number; replies: number };
  /** Link to the original post. Null for mock posts. */
  sourceUrl: string | null;
  /** True when the labeller saw the parent post or thread as context. */
  usedContext: boolean;
  labels: PostLabels;
}

export type StanceCounts = Record<Stance, number>;

export interface Snapshot {
  id: string;
  label: string;
  collectedAt: string;
  windowStart: string;
  posts: number;
  byStance: StanceCounts;
}

export interface KeyAccount {
  platform: Platform;
  handle: string;
  category: "official" | "news" | "analyst" | "commentator";
}

export interface Topic {
  id: string;
  name: string;
  description: string;
  keywords: Record<KeywordLanguage, string[]>;
  accounts: KeyAccount[];
  snapshots: Snapshot[];
  /**
   * "Collect now" status: running, queued behind another topic, or idle; when it started; the step a running or
   * queued run starts at ("collect", or a later step when resumed); the latest steps, newest first.
   */
  pipeline?: {
    running: boolean;
    state: "running" | "cancelling" | "queued" | "idle";
    since: string | null;
    from: PipelineRun["stage"];
    runs: PipelineRun[];
  };
  /** For the posts slider: the default round size, and the most posts one search (a keyword or an account) returns. */
  collection: { defaultPosts: number; postsPerSearch: number };
}

export interface PipelineRun {
  stage: "collect" | "normalise" | "clean" | "language_tag" | "label" | "embed" | "narratives" | "brief";
  status: "running" | "succeeded" | "failed" | "stopped_budget";
  startedAt: string;
  finishedAt: string | null;
  itemsIn: number | null;
  itemsOut: number | null;
  error: string | null;
}

export interface KeyTerm {
  text: string;
  language: Language;
}

export type NarrativeTrend = "emerging" | "growing" | "steady" | "fading";

export interface Narrative {
  id: string;
  title: string;
  summary: string;
  keyTerms: KeyTerm[];
  /** Post counts per snapshot, in snapshot order. */
  bySnapshot: number[];
  stance: StanceCounts;
  sarcasmShare: number;
  mainLanguages: Language[];
}

export interface NarrativeWithTrend extends Narrative {
  posts: number;
  change: number | null;
  trend: NarrativeTrend;
}

export interface VolumeBin {
  start: string;
  supportive: number;
  neutral: number;
  critical: number;
}

export interface Overview {
  totals: {
    posts: number;
    stance: StanceCounts;
    sentiment: Record<Sentiment, number>;
    emotion: Record<Emotion, number>;
    sarcasmLikely: number;
    reviewQueue: number;
  };
  stanceByLanguage: Record<Language, StanceCounts>;
  volume: VolumeBin[];
}

export interface BriefItem {
  text: string;
  /** Post IDs this claim rests on. Empty only for data notes. */
  cites: string[];
}

export interface BriefSection {
  heading: string;
  items: BriefItem[];
}

export interface Brief {
  id: string;
  date: string;
  snapshotId: string;
  generatedAt: string;
  sections: BriefSection[];
}

export interface PostFilters {
  q?: string;
  stance?: Stance;
  sentiment?: Sentiment;
  emotion?: Emotion;
  language?: Language;
  platform?: Platform;
  sarcasm?: "likely" | "unlikely";
  confidence?: "low";
  narrative?: string;
  sort?: "newest" | "engagement" | "confidence";
  page?: number;
}

/** One pipeline run for the Logs page (GET /topics/{id}/logs): the steps of one "Collect now" or resume, in order. */
export interface RunLog {
  id: string;
  /** collect: new posts; refill: filled in posts that came without text; resume: started at a later step. */
  kind: "collect" | "refill" | "resume";
  status: "running" | "failed" | "succeeded";
  isTest: boolean;
  startedAt: string;
  finishedAt: string | null;
  steps: (Pick<PipelineRun, "stage" | "status" | "startedAt" | "finishedAt" | "itemsIn" | "itemsOut" | "error"> & {
    costUsd: number;
    costPkr: number;
  })[];
  costUsd: number;
  costPkr: number;
  /** What the run's collection round brought in; null for refills and resumes. */
  round: {
    number: number;
    collected: number;
    bySource: Partial<Record<Platform, number>>;
    /** A source that failed while the others worked, e.g. "Youtube failed: …". */
    sourceFailures: string[];
    /** Cleaned, labelled posts seen in this round, off-topic included. */
    posts: number;
    stance: Record<Stance | "off_topic", number>;
    sentiment: Record<Sentiment | "mixed", number>;
    /** Those posts, with their platform and stance, so the Logs page can list and count them per platform. */
    postList: { id: string; platform: Platform; stance: Stance | "off_topic" }[];
  } | null;
  briefId: string | null;
  briefDate: string | null;
  /** The labelling prompt version and AI model used, if the run labelled posts. */
  labelPrompt: string | null;
  model: string | null;
}
