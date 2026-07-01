// Single source of truth for every canned /api/estimate response the matrix tier uses.
// A backend contract change updates THIS file only.
//
// Shapes mirror ui/types/index.ts: success → EstimationResponse { result, metadata, promptVersion };
// error → { error, code }.

type ErrorCode =
  | "validation"
  | "moderation_flagged"
  | "prompt_injection"
  | "pii_detected"
  | "incoherent"
  | "degraded";

type EstimationStatus = "Estimated" | "OutOfScope" | "InsufficientInfo";

interface Phase {
  name: string;
  durationWeeks: number;
  costEur: number;
  confidencePct: number;
  assumptions: string[];
}

interface EstimationResult {
  status: EstimationStatus;
  summary: string;
  totalDurationWeeks: number;
  totalCostEur: number;
  confidencePct: number;
  phases: Phase[];
}

interface CallMetadata {
  provider: string;
  model: string;
  inputTokens: number;
  outputTokens: number;
  fromCache: boolean;
  durationMs: number;
  finishReason: string | null;
  costEstimateUsd: number;
}

interface EstimationResponse {
  result: EstimationResult;
  metadata: CallMetadata;
  promptVersion: string;
}

export interface Fixture {
  status: number;
  body: { error: string; code: ErrorCode } | EstimationResponse;
}

function metadata(overrides: Partial<CallMetadata> = {}): CallMetadata {
  return {
    provider: "llama3",
    model: "llama-3.2-3b-instruct",
    inputTokens: 1234,
    outputTokens: 567,
    fromCache: false,
    durationMs: 1820,
    finishReason: "stop",
    costEstimateUsd: 0,
    ...overrides,
  };
}

const ESTIMATED_RESULT: EstimationResult = {
  status: "Estimated",
  summary:
    "## Estimate\n\nA mobile booking app with auth, listings, and payments. Three phases over eight weeks.",
  totalDurationWeeks: 8,
  totalCostEur: 64000,
  confidencePct: 72,
  phases: [
    {
      name: "Discovery & Design",
      durationWeeks: 2,
      costEur: 14000,
      confidencePct: 80,
      assumptions: ["Designs signed off before build starts"],
    },
    {
      name: "Core Build",
      durationWeeks: 4,
      costEur: 38000,
      confidencePct: 70,
      assumptions: ["Payment provider sandbox available", "Single platform first"],
    },
    {
      name: "Hardening & Launch",
      durationWeeks: 2,
      costEur: 12000,
      confidencePct: 65,
      assumptions: ["App store review within 1 week"],
    },
  ],
};

const declined = (status: Exclude<EstimationStatus, "Estimated">, summary: string): EstimationResponse => ({
  result: { status, summary, totalDurationWeeks: 0, totalCostEur: 0, confidencePct: 0, phases: [] },
  metadata: metadata(),
  promptVersion: "v2",
});

const error = (status: number, code: ErrorCode, message: string): Fixture => ({
  status,
  body: { error: message, code },
});

export const FIXTURES = {
  // --- Error channel (4xx / 5xx) — { error, code } ---
  validation: error(400, "validation", "Description must be at least 20 characters."),
  moderation_flagged: error(400, "moderation_flagged", "The description was flagged by moderation."),
  prompt_injection: error(400, "prompt_injection", "The description contains instructions to the model."),
  pii_detected: error(400, "pii_detected", "The description contains personal data."),
  incoherent: error(502, "incoherent", "The model returned an incoherent estimate after retries."),
  degraded: error(503, "degraded", "All providers are currently unavailable."),

  // --- Success channel (200) — declines are NOT errors ---
  outOfScope: {
    status: 200,
    body: declined("OutOfScope", "This request is outside the scope of software project estimation."),
  } satisfies Fixture,
  insufficientInfo: {
    status: 200,
    body: declined("InsufficientInfo", "Not enough detail to estimate. Add scope, platforms, and integrations."),
  } satisfies Fixture,

  // --- Success channel (200) — a real estimate ---
  estimated: {
    status: 200,
    body: { result: ESTIMATED_RESULT, metadata: metadata(), promptVersion: "v2" },
  } satisfies Fixture,

  // --- Success channel (200) — served from cache ---
  cached: {
    status: 200,
    body: { result: ESTIMATED_RESULT, metadata: metadata({ fromCache: true }), promptVersion: "v2" },
  } satisfies Fixture,
} satisfies Record<string, Fixture>;

export type FixtureKey = keyof typeof FIXTURES;
