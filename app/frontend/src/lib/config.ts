/**
 * Labels below this confidence go to the review queue.
 * Placeholder value: the real threshold is TBD (PROGRESS open question 9).
 */
export const REVIEW_THRESHOLD = 0.6;

/** The backend API. Set PAKPULSE_API_URL to change it (server side only, never sent to the browser). */
export const API_URL = process.env.PAKPULSE_API_URL ?? "http://localhost:5186";

/** Which topic to show. Unset: the backend picks the newest active topic. */
export const TOPIC_ID = process.env.PAKPULSE_TOPIC_ID;

/** PAKPULSE_DATA=mock shows the hand-written mock data instead of the backend's (demos without the backend). */
export const USE_MOCK_DATA = process.env.PAKPULSE_DATA === "mock";

/** Artificial delay on mock data, so loading skeletons can be seen. */
export const MOCK_LATENCY_MS = 250;

export const POSTS_PER_PAGE = 12;

/** All times are shown in Pakistan time. */
export const DISPLAY_TIME_ZONE = "Asia/Karachi";
