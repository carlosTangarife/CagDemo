import type { ReactNode } from "react";
import { cn } from "@/lib/utils";

interface FieldProps {
  label: string;
  htmlFor?: string;
  helper?: ReactNode;
  error?: ReactNode;
  children: ReactNode;
  className?: string;
}

export function Field({ label, htmlFor, helper, error, children, className }: FieldProps) {
  return (
    <div className={cn("space-y-1.5", className)}>
      <label htmlFor={htmlFor} className="block text-sm font-medium text-fg-muted">
        {label}
      </label>
      {children}
      {(helper || error) && (
        <div className={cn("flex justify-between text-xs", error ? "text-red-400" : "text-fg-subtle")}>
          {error ?? helper}
        </div>
      )}
    </div>
  );
}
