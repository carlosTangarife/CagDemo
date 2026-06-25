import type { NextConfig } from "next";
import path from "node:path";

const nextConfig: NextConfig = {
  // Pin the workspace root to this app. Without this, Turbopack infers the repo
  // root (because of the root-level package-lock.json used for OpenSpec tooling)
  // and fails to resolve dependencies that live in ui/node_modules (e.g. react-markdown).
  turbopack: {
    root: path.join(__dirname),
  },
};

export default nextConfig;
