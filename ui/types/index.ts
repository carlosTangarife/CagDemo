export type Status = "idle" | "loading" | "done" | "error";

export type CallMetadata = {
  provider: string;
  model: string;
  inputTokens: number;
  outputTokens: number;
  fromCache: boolean;
  durationMs: number;
  finishReason: string | null;
  costEstimateUsd: number;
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

export type EstimationResult = {
  summary: string;
  totalDurationWeeks: number;
  totalCostEur: number;
  confidencePct: number;
  phases: Phase[];
};

export type EstimationResponse = {
  result: EstimationResult;
  metadata: CallMetadata;
  promptVersion: string;
};
