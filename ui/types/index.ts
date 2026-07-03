export type Status = "idle" | "loading" | "done" | "error";

// Which cache (if any) served the result. Mirrors backend CacheKind.
export type CacheKind = "None" | "Exact" | "Semantic";

export type CallMetadata = {
  provider: string;
  model: string;
  inputTokens: number;
  outputTokens: number;
  fromCache: boolean;
  durationMs: number;
  finishReason: string | null;
  costEstimateUsd: number;
  // Additive fields for the two-cache chain. `similarityScore` is set only on a semantic hit.
  cacheKind: CacheKind;
  similarityScore: number | null;
};

export type CacheFile = {
  name: string;
  content: string;
};

export type ContextData = {
  systemPrompt: string;
  cacheFiles: CacheFile[];
};

export type ProjectType = "MobileApp" | "WebSaaS" | "InternalTool" | "DataPipeline";

export type DetailLevel = "Summary" | "Medium" | "Detailed";

export type OutputFormat = "PhasesTable" | "LineItems" | "Narrative";

export type EstimationRequest = {
  description: string;
  projectType: ProjectType;
  detailLevel: DetailLevel;
  outputFormat: OutputFormat;
};

// Typed result shape — mirrors backend EstimationResult / Phase / EstimationResponse.
export type Phase = {
  name: string;
  durationWeeks: number;
  costEur: number;
  confidencePct: number;
  assumptions: string[];
};

// Outcome discriminator. "Estimated" → a real estimate; the others are graceful declines (200).
export type EstimationStatus = "Estimated" | "OutOfScope" | "InsufficientInfo";

export type EstimationResult = {
  status: EstimationStatus;
  summary: string;
  totalDurationWeeks: number;
  totalCostEur: number;
  confidencePct: number;
  phases: Phase[];
};

// Uniform error payload returned by the API for every 4xx/5xx. `code` is the stable discriminator.
export type ApiErrorCode =
  | "validation"
  | "moderation_flagged"
  | "prompt_injection"
  | "pii_detected"
  | "incoherent"
  | "degraded";

export type ApiError = {
  error: string;
  code: ApiErrorCode | string;
};

export type EstimationResponse = {
  result: EstimationResult;
  metadata: CallMetadata;
  promptVersion: string;
};
