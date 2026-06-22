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

export type ProjectType = "mobile_app" | "web_saas" | "internal_tool" | "data_pipeline";

export type DetailLevel = "summary" | "medium" | "detailed";

export type OutputFormat = "phases_table" | "line_items" | "narrative";

export type EstimationRequest = {
  description: string;
  projectType: ProjectType;
  detailLevel: DetailLevel;
  outputFormat: OutputFormat;
};
