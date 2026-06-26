import type { TextareaHTMLAttributes } from "react";
import { cn } from "@/lib/utils";

type TextareaProps = TextareaHTMLAttributes<HTMLTextAreaElement>;

export function Textarea({ className, ...props }: TextareaProps) {
  return (
    <textarea
      className={cn(
        "w-full rounded-lg bg-surface-0 border border-border px-4 py-3 text-sm text-fg placeholder-fg-subtle resize-none",
        "focus:outline-none focus:border-brand focus:ring-2 focus:ring-brand/40",
        "disabled:opacity-50",
        className,
      )}
      {...props}
    />
  );
}
