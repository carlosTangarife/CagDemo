import type { ReactNode } from "react";
import { cn } from "@/lib/utils";

type BadgeTone = "neutral" | "success" | "declined" | "error" | "brand";

interface BadgeProps {
  tone?: BadgeTone;
  children: ReactNode;
  className?: string;
}

const TONES: Record<BadgeTone, string> = {
  neutral: "bg-surface-2 text-fg-muted border-border",
  success: "bg-emerald-950/50 text-emerald-300 border-emerald-800/60",
  declined: "bg-amber-950/40 text-amber-300 border-amber-800/60",
  error: "bg-red-950/40 text-red-300 border-red-900/60",
  brand: "bg-brand/15 text-indigo-300 border-brand/40",
};

export function Badge({ tone = "neutral", children, className }: BadgeProps) {
  return (
    <span
      className={cn(
        "inline-flex items-center rounded-md border px-2 py-0.5 text-xs font-medium",
        TONES[tone],
        className,
      )}
    >
      {children}
    </span>
  );
}
