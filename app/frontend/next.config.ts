import type { NextConfig } from "next";

const nextConfig: NextConfig = {
  reactStrictMode: true,
  // Hide the "N" development badge (dev only). Real errors still show their own badge.
  devIndicators: false,
};

export default nextConfig;
