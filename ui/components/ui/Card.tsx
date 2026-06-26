import type { ReactNode } from "react";
import { cn } from "@/lib/utils";

interface CardProps {
  children: ReactNode;
  header?: ReactNode;
  footer?: ReactNode;
  className?: string;
}

export function Card({ children, header, footer, className }: CardProps) {
  return (
    <section className={cn("rounded-card bg-surface-1 border border-border shadow-card", className)}>
      {header && <div className="border-b border-border px-5 py-3">{header}</div>}
      <div className="p-5">{children}</div>
      {footer && <div className="border-t border-border px-5 py-3">{footer}</div>}
    </section>
  );
}
