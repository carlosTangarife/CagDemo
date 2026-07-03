"use client";

import { useState, useCallback } from "react";
import ReactMarkdown from "react-markdown";
import remarkGfm from "remark-gfm";
import type { Components } from "react-markdown";
import type {
  ContextData,
  Status,
  ProjectType,
  DetailLevel,
  OutputFormat,
  EstimationResponse,
  EstimationResult,
  EstimationStatus,
  ApiErrorCode,
  CallMetadata,
} from "@/types";
import { Card } from "@/components/ui/Card";
import { Badge } from "@/components/ui/Badge";
import { Button } from "@/components/ui/Button";
import { Field } from "@/components/ui/Field";
import { Textarea } from "@/components/ui/Textarea";
import { SegmentedControl } from "@/components/ui/SegmentedControl";
import { PhasesTable } from "@/components/ui/PhasesTable";
import { RejectionCard } from "./RejectionCard";
import { DeclinedCard } from "./DeclinedCard";

const PROJECT_TYPES: { value: ProjectType; label: string }[] = [
  { value: "MobileApp", label: "Mobile App" },
  { value: "WebSaaS", label: "Web SaaS" },
  { value: "InternalTool", label: "Internal Tool" },
  { value: "DataPipeline", label: "Data Pipeline" },
];

const DETAIL_LEVELS: { value: DetailLevel; label: string }[] = [
  { value: "Summary", label: "Summary" },
  { value: "Medium", label: "Medium" },
  { value: "Detailed", label: "Detailed" },
];

const OUTPUT_FORMATS: { value: OutputFormat; label: string }[] = [
  { value: "PhasesTable", label: "Phases Table" },
  { value: "LineItems", label: "Line Items" },
  { value: "Narrative", label: "Narrative" },
];

const markdownComponents: Components = {
  h2: ({ children }) => <h2 className="mt-6 mb-3 text-xl font-bold text-fg">{children}</h2>,
  h3: ({ children }) => <h3 className="mt-4 mb-2 text-base font-semibold text-fg">{children}</h3>,
  p: ({ children }) => <p className="my-2 leading-relaxed text-fg-muted">{children}</p>,
  strong: ({ children }) => <strong className="font-semibold text-fg">{children}</strong>,
  ul: ({ children }) => <ul className="my-2 list-inside list-disc space-y-1 text-fg-muted">{children}</ul>,
  li: ({ children }) => <li className="text-fg-muted">{children}</li>,
};

const euro = (n: number): string => `€${n.toLocaleString()}`;

interface EstimatorClientProps {
  initialContext: ContextData | null;
}

export function EstimatorClient({ initialContext }: EstimatorClientProps) {
  const [description, setDescription] = useState("");
  const [projectType, setProjectType] = useState<ProjectType>("MobileApp");
  const [detailLevel, setDetailLevel] = useState<DetailLevel>("Medium");
  const [outputFormat, setOutputFormat] = useState<OutputFormat>("PhasesTable");
  const [response, setResponse] = useState<EstimationResponse | null>(null);
  const [status, setStatus] = useState<Status>("idle");
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const [errorCode, setErrorCode] = useState<ApiErrorCode | string | null>(null);

  const MIN_DESC = 20;
  const MAX_DESC = 2000;
  const descLen = description.trim().length;
  const isFormValid = descLen >= MIN_DESC && descLen <= MAX_DESC;

  const handleGenerate = useCallback(async () => {
    if (!isFormValid || status === "loading") {
      return;
    }

    setResponse(null);
    setErrorMessage(null);
    setErrorCode(null);
    setStatus("loading");

    try {
      const res = await fetch("/api/estimate", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        cache: "no-store",
        body: JSON.stringify({
          description: description.trim(),
          projectType,
          detailLevel,
          outputFormat,
        }),
      });
      const data = await res.json().catch(() => null);

      if (!res.ok) {
        const message =
          (data && (data.error || data.detail || data.title)) ||
          "The service is temporarily unavailable. Please try again later.";
        setErrorMessage(message);
        setErrorCode((data && data.code) || null);
        setStatus("error");
        return;
      }

      setResponse(data as EstimationResponse);
      setStatus("done");
    } catch {
      setErrorMessage("Could not reach the estimation service.");
      setStatus("error");
    }
  }, [description, projectType, detailLevel, outputFormat, isFormValid, status]);

  const handleReset = useCallback(() => {
    setDescription("");
    setProjectType("MobileApp");
    setDetailLevel("Medium");
    setOutputFormat("PhasesTable");
    setResponse(null);
    setErrorMessage(null);
    setErrorCode(null);
    setStatus("idle");
  }, []);

  const result = response?.result ?? null;

  return (
    <div className="grid grid-cols-1 items-start gap-6 lg:grid-cols-[minmax(0,1fr)_18rem]">
      <div className="min-w-0 space-y-6">
        <Card>
          <div className="space-y-4">
            <Field
              label="Description"
              htmlFor="description"
              helper={
                <>
                  <span>{descLen < MIN_DESC ? `Minimum ${MIN_DESC - descLen} more characters` : " "}</span>
                  <span className={descLen > MAX_DESC ? "text-red-400" : ""}>
                    {descLen}/{MAX_DESC}
                  </span>
                </>
              }
            >
              <Textarea
                id="description"
                value={description}
                onChange={(e) => setDescription(e.target.value)}
                rows={6}
                disabled={status === "loading"}
                placeholder="Describe the project you want to estimate..."
              />
            </Field>

            <div className="space-y-4">
              <Field label="Project Type">
                <SegmentedControl
                  options={PROJECT_TYPES}
                  value={projectType}
                  onChange={setProjectType}
                  disabled={status === "loading"}
                  aria-label="Project Type"
                />
              </Field>
              <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                <Field label="Detail Level">
                  <SegmentedControl
                    options={DETAIL_LEVELS}
                    value={detailLevel}
                    onChange={setDetailLevel}
                    disabled={status === "loading"}
                    aria-label="Detail Level"
                  />
                </Field>
                <Field label="Output Format">
                  <SegmentedControl
                    options={OUTPUT_FORMATS}
                    value={outputFormat}
                    onChange={setOutputFormat}
                    disabled={status === "loading"}
                    aria-label="Output Format"
                  />
                </Field>
              </div>
            </div>

            <div className="flex flex-wrap gap-3">
              <Button onClick={handleGenerate} disabled={!isFormValid} isPending={status === "loading"}>
                {status === "loading" ? "Generating..." : "Generate Estimation"}
              </Button>
              {(result || status === "error") && status !== "loading" && (
                <Button variant="secondary" onClick={handleReset}>
                  Reset
                </Button>
              )}
            </div>
          </div>
        </Card>

        {status === "loading" && (
          <Card>
            <div className="flex items-center gap-3 text-sm text-fg-muted">
              <span className="inline-block h-2 w-2 animate-pulse rounded-full bg-brand" />
              Analyzing requirements and generating estimation...
            </div>
          </Card>
        )}

        {/* Channel 1 — errors (4xx/5xx): pick the message by stable `code`. */}
        {status === "error" && errorMessage && (
          <RejectionCard code={errorCode} message={errorMessage} />
        )}

        {/* Channel 2 — a 200 that is a graceful decline (out-of-scope / insufficient info). */}
        {result && status === "done" && result.status !== "Estimated" && (
          <DeclinedCard
            status={result.status as Exclude<EstimationStatus, "Estimated">}
            message={result.summary}
          />
        )}

        {/* Channel 2 — a real estimate. */}
        {result && status === "done" && result.status === "Estimated" && (
          <Card
            header={
              <div className="flex items-center justify-between">
                <span className="text-xs font-semibold uppercase tracking-wider text-fg-muted">
                  Estimation
                </span>
                <Badge tone="success">Complete</Badge>
              </div>
            }
          >
            <div className="space-y-4">
              <TotalsBar result={result} />

              {outputFormat === "PhasesTable" ? (
                <PhasesTable phases={result.phases} />
              ) : (
                <ReactMarkdown remarkPlugins={[remarkGfm]} components={markdownComponents}>
                  {result.summary}
                </ReactMarkdown>
              )}
            </div>
          </Card>
        )}
      </div>

      <aside className="space-y-3 lg:sticky lg:top-8">
        <LastCallSection response={response} />
        <SystemPromptSection content={initialContext?.systemPrompt ?? null} />
        <CagContextSection files={initialContext?.cacheFiles ?? []} />
      </aside>
    </div>
  );
}

function TotalsBar({ result }: { result: EstimationResult }) {
  return (
    <div className="grid grid-cols-3 gap-3 text-center" data-testid="totals">
      <Stat label="Duration" value={`${result.totalDurationWeeks} wk`} />
      <Stat label="Total cost" value={euro(result.totalCostEur)} />
      <Stat label="Confidence" value={`${result.confidencePct}%`} />
    </div>
  );
}

function Stat({ label, value }: { label: string; value: string }) {
  return (
    <div className="rounded-lg border border-border bg-surface-0 px-3 py-2.5">
      <div className="text-xs text-fg-subtle">{label}</div>
      <div className="mt-0.5 font-mono text-sm tabular-nums text-fg">{value}</div>
    </div>
  );
}

function LastCallSection({ response }: { response: EstimationResponse | null }) {
  const meta: CallMetadata | null = response?.metadata ?? null;
  return (
    <details open className="overflow-hidden rounded-card border border-border bg-surface-1">
      <summary className="cursor-pointer select-none px-4 py-3 text-xs font-semibold uppercase tracking-wider text-fg-muted transition-colors hover:bg-surface-2">
        Last Call
      </summary>
      <div className="px-4 pb-4 pt-1">
        {meta === null ? (
          <p className="text-xs italic text-fg-subtle">No call made yet.</p>
        ) : meta.fromCache ? (
          <div className="space-y-2" data-testid="cache-badge">
            <Badge tone="brand">
              {meta.cacheKind === "Semantic" ? "Semantic cache hit" : "Served from cache"}
            </Badge>
            {meta.cacheKind === "Semantic" && meta.similarityScore !== null ? (
              <div data-testid="similarity-score">
                <MetricRow label="Similarity" value={`${(meta.similarityScore * 100).toFixed(1)}%`} />
              </div>
            ) : null}
            <MetricRow label="Duration" value={`${(meta.durationMs / 1000).toFixed(2)}s`} />
            <MetricRow label="Prompt version" value={response!.promptVersion} />
          </div>
        ) : (
          <div className="space-y-2">
            <MetricRow label="Provider" value={meta.provider} />
            <MetricRow label="Model" value={meta.model} />
            <MetricRow label="Input tokens" value={meta.inputTokens > 0 ? meta.inputTokens.toLocaleString() : "—"} />
            <MetricRow label="Output tokens" value={meta.outputTokens > 0 ? meta.outputTokens.toLocaleString() : "—"} />
            <MetricRow label="Duration" value={`${(meta.durationMs / 1000).toFixed(2)}s`} />
            <MetricRow label="Est. cost" value={meta.costEstimateUsd > 0 ? `$${meta.costEstimateUsd.toFixed(4)}` : "—"} />
            <MetricRow label="Prompt version" value={response!.promptVersion} />
          </div>
        )}
      </div>
    </details>
  );
}

function MetricRow({ label, value }: { label: string; value: string | number }) {
  return (
    <div className="flex items-baseline justify-between gap-2">
      <span className="text-xs text-fg-subtle">{label}</span>
      <span className="text-right font-mono text-xs tabular-nums text-fg-muted">{value}</span>
    </div>
  );
}

function SystemPromptSection({ content }: { content: string | null }) {
  return (
    <details className="overflow-hidden rounded-card border border-border bg-surface-1">
      <summary className="cursor-pointer select-none px-4 py-3 text-xs font-semibold uppercase tracking-wider text-fg-muted transition-colors hover:bg-surface-2">
        System Prompt
      </summary>
      <div className="px-4 pb-4 pt-1">
        {content === null ? (
          <p className="text-xs italic text-fg-subtle">Backend unavailable.</p>
        ) : (
          <pre className="max-h-64 overflow-y-auto whitespace-pre-wrap break-words font-mono text-xs leading-relaxed text-fg-muted">
            {content}
          </pre>
        )}
      </div>
    </details>
  );
}

function CagContextSection({ files }: { files: ContextData["cacheFiles"] }) {
  return (
    <details className="overflow-hidden rounded-card border border-border bg-surface-1">
      <summary className="cursor-pointer select-none px-4 py-3 text-xs font-semibold uppercase tracking-wider text-fg-muted transition-colors hover:bg-surface-2">
        CAG Context ({files.length} {files.length === 1 ? "file" : "files"})
      </summary>
      <div className="space-y-3 px-4 pb-4 pt-1">
        {files.length === 0 ? (
          <p className="text-xs italic text-fg-subtle">No cache files found.</p>
        ) : (
          files.map((file) => (
            <details key={file.name} className="overflow-hidden rounded-lg border border-border">
              <summary className="cursor-pointer px-3 py-2 text-xs font-medium text-fg-muted transition-colors hover:bg-surface-2">
                {file.name}
              </summary>
              <pre className="max-h-48 overflow-y-auto whitespace-pre-wrap break-words bg-surface-0 px-3 py-2 font-mono text-xs leading-relaxed text-fg-subtle">
                {file.content}
              </pre>
            </details>
          ))
        )}
      </div>
    </details>
  );
}
