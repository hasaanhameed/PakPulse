"use client";

import type { MouseEvent } from "react";

/**
 * A source number under a brief claim. A plain "#source-…" link makes the browser scroll every scrollable area to
 * the post, the whole page included. Here only the Sources panel scrolls, and the post is highlighted.
 * Where the panel doesn't scroll on its own (narrow screens, where it sits below the brief), the plain link is kept.
 */
export function CiteLink({ postId, number, className }: { postId: string; number: number; className: string }) {
  const onClick = (e: MouseEvent<HTMLAnchorElement>) => {
    const post = document.getElementById(`source-${postId}`);
    const panel = post?.closest<HTMLElement>("[data-sources-panel]");
    if (!post || !panel || panel.scrollHeight <= panel.clientHeight || getComputedStyle(panel).overflowY === "visible") return;
    e.preventDefault();

    const top = panel.scrollTop + post.getBoundingClientRect().top - panel.getBoundingClientRect().top - 8;
    const reduce = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
    panel.scrollTo({ top, behavior: reduce ? "auto" : "smooth" });

    panel.querySelectorAll("[data-selected]").forEach((el) => el.removeAttribute("data-selected"));
    post.setAttribute("data-selected", "");
  };

  return (
    <a href={`#source-${postId}`} className={className} aria-label={`Source ${number}`} onClick={onClick}>
      {number}
    </a>
  );
}
