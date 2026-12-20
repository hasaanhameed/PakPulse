// Shared by the Topic page's progress timeline and the Logs page.

/**
 * Plain-words reason for a failed step. The step's technical error stays in pipeline_runs and the backend log;
 * an unknown one is not shown, only a general reason.
 */
export function explainStepError(error: string | null): string {
  if (!error) return "The step stopped without a reason. Resume to try again.";
  if (error.includes("returned no tweets") || error.includes("busy"))
    return "X didn't return any posts: the collection service was busy. Try again later; failed tries cost about half a cent.";
  if (error.includes("YouTube's free daily quota"))
    return "YouTube's free daily allowance is used up. Try again tomorrow; it resets at about 1 p.m. Pakistan time.";
  if (error.includes("YouTube API refused the key"))
    return "YouTube didn't accept the API key. Check the YouTube key in the secrets file, then try again.";
  if (error.includes("credit is used up"))
    return "The AI service has run out of credit. Posts not labelled yet are picked up once it is topped up.";
  if (error.includes("rate limit"))
    return "The AI service is busy right now. Resume in a while; posts not labelled yet are picked up then.";
  if (error.includes("too few")) return "Not enough posts yet to find storylines. Collect another round.";
  if (error.includes("No narratives yet")) return "No storylines yet, so there's nothing to brief on. Collect more posts first.";
  if (error.includes("backend restarted")) return "Stopped because PakPulse restarted. Resume to finish.";
  if (error.includes("Cancelled")) return "Cancelled from the dashboard. Posts saved before this step are kept.";
  if (error.includes("no keywords or key accounts")) return "This topic has no keywords or accounts yet. Add some and save first.";
  if (error.includes("took longer than") || error.includes("ended with status"))
    return "The collection service didn't finish. Try again later; it is usually a passing problem on its side.";
  if (error.includes("is missing") || error.includes("model not found"))
    return "PakPulse isn't fully set up on this computer yet (a key or model file is missing). See the setup guide.";
  if (error.includes("returned") || error.includes("timed out") || error.includes("Timeout"))
    return "An outside service didn't answer properly. Resume to try again.";
  return "Something went wrong in this step. Resume to try again.";
}
