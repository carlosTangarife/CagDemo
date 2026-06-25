import type { EstimationStatus } from "@/types";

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
    <section className="rounded-lg bg-gray-900 border border-amber-700 p-6 space-y-3">
      <div className="flex items-center gap-2">
        <span className="text-lg" aria-hidden>{copy.icon}</span>
        <h2 className="text-base font-semibold text-amber-300">{copy.title}</h2>
      </div>
      <p className="text-sm text-gray-300 leading-relaxed">{message}</p>
    </section>
  );
}
