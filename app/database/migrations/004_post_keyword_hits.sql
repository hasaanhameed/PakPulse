-- PakPulse 004: how many times a post mentions the topic's keywords
-- Applied to Supabase on 2026-12-19. Filled in by the cleaning step (KMP keyword matching).
-- Null means the post has not been cleaned yet. Used for the relevance score; it does not drop posts.

alter table pakpulse.posts add column if not exists keyword_hits int check (keyword_hits >= 0);
