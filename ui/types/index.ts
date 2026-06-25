export type Status = "idle" | "streaming" | "done" | "error";

export type CallMetadata = {
  provider: string;
  model: string;
  inputTokens: number;
  outputTokens: number;
  fromCache: boolean;
  durationMs: number;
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
