import type { Platform } from "@/lib/types";

/** Simple outline marks for each platform, drawn on the same grid as the nav icons. Not the official logos. */
const PATHS: Record<Platform, React.ReactNode> = {
  // X sits in a rounded square so it reads as a platform mark, not a close button.
  x: (
    <>
      <rect x="3.5" y="3.5" width="17" height="17" rx="4" />
      <path d="M9 9l6 6M15 9l-6 6" />
    </>
  ),
  // YouTube: a play triangle in a wide rounded rectangle.
  youtube: (
    <>
      <rect x="2.5" y="5.5" width="19" height="13" rx="4" />
      <path d="M10 9.5v5l4.5-2.5z" />
    </>
  ),
};

export function PlatformIcon({ platform, size = 14 }: { platform: Platform; size?: number }) {
  return (
    <svg
      width={size}
      height={size}
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      strokeWidth={2}
      strokeLinecap="round"
      strokeLinejoin="round"
      aria-hidden="true"
      focusable="false"
    >
      {PATHS[platform]}
    </svg>
  );
}
