-- PakPulse 005: YouTube comments as a second source
-- Applied to Supabase on 2026-12-20. Adds 'youtube' to the platform lists and 'youtube_api' (the official
-- YouTube Data API v3) to the raw post sources. Each comment is stored as one post; its video's title and channel
-- go in posts.parent_text as context for the AI, and its video (or parent comment) id in parent_platform_post_id.

alter table pakpulse.topic_accounts drop constraint if exists topic_accounts_platform_check;
alter table pakpulse.topic_accounts add constraint topic_accounts_platform_check
  check (platform in ('x','instagram','threads','youtube'));

alter table pakpulse.raw_posts drop constraint if exists raw_posts_platform_check;
alter table pakpulse.raw_posts add constraint raw_posts_platform_check
  check (platform in ('x','instagram','threads','youtube'));

alter table pakpulse.raw_posts drop constraint if exists raw_posts_source_check;
alter table pakpulse.raw_posts add constraint raw_posts_source_check
  check (source in ('file_import','apify','twitterapi_io','threads_api','custom','youtube_api'));

alter table pakpulse.posts drop constraint if exists posts_platform_check;
alter table pakpulse.posts add constraint posts_platform_check
  check (platform in ('x','instagram','threads','youtube'));
