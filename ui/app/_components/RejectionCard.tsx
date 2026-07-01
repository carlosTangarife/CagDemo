import type { ApiErrorCode } from "@/types";
import { Card } from "@/components/ui/Card";
import { Badge } from "@/components/ui/Badge";

interface RejectionCardProps {
  code: ApiErrorCode | string | null;
  message: string;
}

// Maps the stable error `code` to user-facing copy. The raw `message` from the API is shown as the
// technical detail — the title/hint give the user a clear, non-technical read of what to do.
const COPY: Record<string, { title: string; hint: string; icon: string }> = {
  moderation_flagged: {
    title: "Content not allowed",
    hint: "Your description was flagged as inappropriate. Please revise the text and try again.",
    icon: "⛔",
  },
  prompt_injection: {
    title: "Couldn't process your description",
    hint: "The description looks like it contains instructions to the model. Remove them and describe only the project.",
    icon: "⛔",
  },
  pii_detected: {
    title: "Remove personal data",
    hint: "We detected personal information (e.g. an email, phone number, or account). Edit it out and try again.",
    icon: "🛡️",
  },
  validation: {
    title: "Check your input",
    hint: "The request didn't pass validation. Review the fields and try again.",
    icon: "✏️",
  },
  incoherent: {
    title: "Couldn't produce a reliable estimate",
    hint: "The model couldn't return a coherent estimate. Try rephrasing or adding more detail.",
    icon: "⚠️",
  },
  degraded: {
    title: "Service temporarily unavailable",
    hint: "All providers are unavailable right now. Please try again in a moment.",
    icon: "🌐",
  },
};

const FALLBACK = {
  title: "Something went wrong",
  hint: "The request couldn't be completed. Please try again.",
  icon: "⚠️",
};

export function RejectionCard({ code, message }: RejectionCardProps) {
  const copy = (code && COPY[code]) || FALLBACK;

  return (
    <Card className="border-red-900/60">
      <div className="space-y-3" data-testid="rejection-card">
        <div className="flex items-center gap-2">
          <span className="text-lg" aria-hidden>{copy.icon}</span>
          <h2 className="text-base font-semibold text-red-300">{copy.title}</h2>
          {code && <Badge tone="error">{code}</Badge>}
        </div>
        <p className="text-sm text-fg-muted">{copy.hint}</p>
        {message && (
          <p className="rounded-md border border-red-900/60 bg-red-950/30 px-3 py-2 font-mono text-xs text-fg-subtle">
            {message}
          </p>
        )}
      </div>
    </Card>
  );
}
