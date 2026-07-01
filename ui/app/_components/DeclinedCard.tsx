import type { EstimationStatus } from "@/types";
import { Card } from "@/components/ui/Card";
import { Badge } from "@/components/ui/Badge";

interface DeclinedCardProps {
  status: Exclude<EstimationStatus, "Estimated">;
  message: string;
}

// Shown for a 200 response that is a graceful decline (out-of-scope / insufficient info). It is NOT
// an error — the API answered correctly that it cannot estimate, so we render a clear message
// instead of a phases table.
const COPY: Record<DeclinedCardProps["status"], { title: string; icon: string }> = {
  OutOfScope: { title: "Can't estimate this", icon: "🚫" },
  InsufficientInfo: { title: "Need more details", icon: "❓" },
};

export function DeclinedCard({ status, message }: DeclinedCardProps) {
  const copy = COPY[status];

  return (
    <Card className="border-amber-800/50">
      <div className="space-y-3" data-testid="declined-card">
        <div className="flex items-center gap-2">
          <span className="text-lg" aria-hidden>{copy.icon}</span>
          <h2 className="text-base font-semibold text-amber-300">{copy.title}</h2>
          <Badge tone="declined">{status}</Badge>
        </div>
        <p className="text-sm leading-relaxed text-fg-muted">{message}</p>
      </div>
    </Card>
  );
}
