"use client";

import { useState, useRef, useCallback } from "react";
import ReactMarkdown from "react-markdown";
import remarkGfm from "remark-gfm";
import type { Components } from "react-markdown";
import type { CallMetadata, ContextData, Status, ProjectType, DetailLevel, OutputFormat } from "@/types";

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
  h2: ({ children }) => (
    <h2 className="text-xl font-bold text-white mt-6 mb-3">{children}</h2>
  ),
  h3: ({ children }) => (
    <h3 className="text-base font-semibold text-gray-200 mt-4 mb-2">{children}</h3>
  ),
  table: ({ children }) => (
    <div className="overflow-x-auto my-4">
      <table className="w-full text-sm border-collapse">{children}</table>
    </div>
  ),
  th: ({ children }) => (
    <th className="text-left border border-gray-600 px-3 py-2 bg-gray-800 text-gray-300 font-medium">
      {children}
    </th>
  ),
  td: ({ children }) => (
    <td className="border border-gray-600 px-3 py-2 text-gray-300">{children}</td>
  ),
  p: ({ children }) => (
    <p className="text-gray-300 my-2 leading-relaxed">{children}</p>
  ),
  strong: ({ children }) => (
    <strong className="text-white font-semibold">{children}</strong>
  ),
  ul: ({ children }) => (
    <ul className="list-disc list-inside space-y-1 my-2 text-gray-300">{children}</ul>
  ),
  li: ({ children }) => <li className="text-gray-300">{children}</li>,
  hr: () => <hr className="border-gray-700 my-4" />,
};

interface EstimatorClientProps {
  initialContext: ContextData | null;
}

export function EstimatorClient({ initialContext }: EstimatorClientProps) {
  const [description, setDescription] = useState("");
  const [projectType, setProjectType] = useState<ProjectType>("MobileApp");
  const [detailLevel, setDetailLevel] = useState<DetailLevel>("Medium");
  const [outputFormat, setOutputFormat] = useState<OutputFormat>("PhasesTable");
  const [output, setOutput] = useState("");
  const [status, setStatus] = useState<Status>("idle");
  const [degradedMessage, setDegradedMessage] = useState<string | null>(null);
  const [callMetadata, setCallMetadata] = useState<CallMetadata | null>(null);
  const esRef = useRef<EventSource | null>(null);

  const MIN_DESC = 20;
  const MAX_DESC = 2000;
  const descLen = description.trim().length;
  const isFormValid = descLen >= MIN_DESC && descLen <= MAX_DESC;

  const handleGenerate = useCallback(() => {
    if (!isFormValid || status === "streaming") {
      return;
    }

    setOutput("");
    setDegradedMessage(null);
    setCallMetadata(null);
    setStatus("streaming");

    const params = new URLSearchParams({
      description: description.trim(),
      projectType,
      detailLevel,
      outputFormat,
    });

    const url = `/api/estimate?${params.toString()}`;
    const es = new EventSource(url);
    esRef.current = es;

    es.onmessage = (event: MessageEvent) => {
      try {
        const data = JSON.parse(event.data) as { text: string };
        setOutput((prev) => prev + data.text);
      } catch {
        // ignore malformed chunks
      }
    };

    es.addEventListener("metadata", (event: MessageEvent) => {
      try {
        setCallMetadata(JSON.parse(event.data) as CallMetadata);
      } catch {
        // ignore malformed metadata
      }
    });

    es.addEventListener("done", () => {
      es.close();
      setStatus("done");
    });

    es.addEventListener("service-degraded", (event: MessageEvent) => {
      try {
        const data = JSON.parse(event.data) as { error: string };
        setDegradedMessage(data.error);
      } catch {
        setDegradedMessage("The service is temporarily unavailable. Please try again later.");
      }
      es.close();
      setStatus("error");
    });

    es.onerror = () => {
      es.close();
      setStatus((prev) => (prev === "streaming" ? "error" : "done"));
    };
  }, [description, projectType, detailLevel, outputFormat, isFormValid, status]);

  const handleStop = useCallback(() => {
    esRef.current?.close();
    setStatus("done");
  }, []);

  const handleReset = useCallback(() => {
    esRef.current?.close();
    setDescription("");
    setProjectType("MobileApp");
    setDetailLevel("Medium");
    setOutputFormat("PhasesTable");
    setOutput("");
    setDegradedMessage(null);
    setCallMetadata(null);
    setStatus("idle");
  }, []);

  return (
    <div className="flex gap-6 items-start">
      <main className="flex-1 min-w-0 space-y-6">
        <header>
          <h1 className="text-3xl font-bold text-white">AI Project Estimator</h1>
          <p className="text-gray-400 mt-1 text-sm">
            Powered by Gemini · Cache-Augmented Generation
          </p>
        </header>

        <section className="space-y-4">
          <div className="space-y-3">
            <label htmlFor="description" className="block text-sm font-medium text-gray-300">
              Description
            </label>
            <textarea
              id="description"
              value={description}
              onChange={(e) => setDescription(e.target.value)}
              rows={6}
              disabled={status === "streaming"}
              placeholder="Describe the project you want to estimate..."
              className="w-full rounded-lg bg-gray-900 border border-gray-700 px-4 py-3 text-sm text-gray-100 placeholder-gray-500 focus:outline-none focus:ring-2 focus:ring-indigo-500 disabled:opacity-50 resize-none"
            />
            <div className="flex justify-between text-xs text-gray-500">
              <span>{descLen < MIN_DESC ? `Minimum ${MIN_DESC - descLen} more characters` : "\u00A0"}</span>
              <span className={descLen > MAX_DESC ? "text-red-400" : ""}>
                {descLen}/{MAX_DESC}
              </span>
            </div>
          </div>

          <div className="grid grid-cols-3 gap-4">
            <div className="space-y-1.5">
              <label htmlFor="projectType" className="block text-sm font-medium text-gray-300">
                Project Type
              </label>
              <select
                id="projectType"
                value={projectType}
                onChange={(e) => setProjectType(e.target.value as ProjectType)}
                disabled={status === "streaming"}
                className="w-full rounded-lg bg-gray-900 border border-gray-700 px-3 py-2.5 text-sm text-gray-100 focus:outline-none focus:ring-2 focus:ring-indigo-500 disabled:opacity-50"
              >
                {PROJECT_TYPES.map((opt) => (
                  <option key={opt.value} value={opt.value}>{opt.label}</option>
                ))}
              </select>
            </div>

            <div className="space-y-1.5">
              <label htmlFor="detailLevel" className="block text-sm font-medium text-gray-300">
                Detail Level
              </label>
              <select
                id="detailLevel"
                value={detailLevel}
                onChange={(e) => setDetailLevel(e.target.value as DetailLevel)}
                disabled={status === "streaming"}
                className="w-full rounded-lg bg-gray-900 border border-gray-700 px-3 py-2.5 text-sm text-gray-100 focus:outline-none focus:ring-2 focus:ring-indigo-500 disabled:opacity-50"
              >
                {DETAIL_LEVELS.map((opt) => (
                  <option key={opt.value} value={opt.value}>{opt.label}</option>
                ))}
              </select>
            </div>

            <div className="space-y-1.5">
              <label htmlFor="outputFormat" className="block text-sm font-medium text-gray-300">
                Output Format
              </label>
              <select
                id="outputFormat"
                value={outputFormat}
                onChange={(e) => setOutputFormat(e.target.value as OutputFormat)}
                disabled={status === "streaming"}
                className="w-full rounded-lg bg-gray-900 border border-gray-700 px-3 py-2.5 text-sm text-gray-100 focus:outline-none focus:ring-2 focus:ring-indigo-500 disabled:opacity-50"
              >
                {OUTPUT_FORMATS.map((opt) => (
                  <option key={opt.value} value={opt.value}>{opt.label}</option>
                ))}
              </select>
            </div>
          </div>

          <div className="flex gap-3 flex-wrap">
            <button
              onClick={handleGenerate}
              disabled={!isFormValid || status === "streaming"}
              className="px-5 py-2 rounded-lg bg-indigo-600 hover:bg-indigo-500 disabled:opacity-40 disabled:cursor-not-allowed text-sm font-semibold transition-colors"
            >
              {status === "streaming" ? "Generating..." : "Generate Estimation"}
            </button>
            {status === "streaming" && (
              <button
                onClick={handleStop}
                className="px-5 py-2 rounded-lg bg-gray-700 hover:bg-gray-600 text-sm font-semibold transition-colors"
              >
                Stop
              </button>
            )}
            {output && status !== "streaming" && (
              <button
                onClick={handleReset}
                className="px-5 py-2 rounded-lg bg-gray-700 hover:bg-gray-600 text-sm font-semibold transition-colors"
              >
                Reset
              </button>
            )}
          </div>
        </section>

        {status === "streaming" && !output && (
          <section className="rounded-lg bg-gray-900 border border-gray-700 p-6">
            <div className="flex items-center gap-3 text-sm text-gray-400">
              <span className="inline-block w-2 h-2 rounded-full bg-indigo-400 animate-pulse" />
              Analyzing requirements and generating estimation...
            </div>
          </section>
        )}

        {output && (
          <section className="rounded-lg bg-gray-900 border border-gray-700 p-6">
            <div className="flex items-center justify-between mb-4">
              <span className="text-xs font-semibold text-gray-400 uppercase tracking-wider">
                Estimation
              </span>
              {status === "streaming" && (
                <span className="flex items-center gap-2 text-xs text-indigo-400">
                  <span className="inline-block w-2 h-2 rounded-full bg-indigo-400 animate-pulse" />
                  Streaming
                </span>
              )}
              {status === "done" && (
                <span className="text-xs text-green-400">Complete</span>
              )}
              {status === "error" && (
                <span className="text-xs text-red-400">
                  {degradedMessage ? "Service degraded" : "Connection error"}
                </span>
              )}
            </div>
            {degradedMessage && (
              <p className="text-sm text-red-400 bg-red-950/40 border border-red-800 rounded-md px-4 py-3 mb-4">
                {degradedMessage}
              </p>
            )}
            <ReactMarkdown remarkPlugins={[remarkGfm]} components={markdownComponents}>
              {output}
            </ReactMarkdown>
          </section>
        )}
      </main>

      <aside className="w-72 shrink-0 space-y-3 sticky top-8">
        <LastCallSection metadata={callMetadata} />
        <SystemPromptSection content={initialContext?.systemPrompt ?? null} />
        <CagContextSection files={initialContext?.cacheFiles ?? []} />
      </aside>
    </div>
  );
}

function LastCallSection({ metadata }: { metadata: CallMetadata | null }) {
  return (
    <details open className="rounded-lg bg-gray-900 border border-gray-700 overflow-hidden">
      <summary className="px-4 py-3 text-xs font-semibold text-gray-400 uppercase tracking-wider cursor-pointer select-none hover:bg-gray-800 transition-colors">
        Last Call
      </summary>
      <div className="px-4 pb-4 pt-1">
        {metadata === null ? (
          <p className="text-xs text-gray-500 italic">No call made yet.</p>
        ) : metadata.fromCache ? (
          <div className="space-y-2">
            <span className="inline-block text-xs font-medium bg-indigo-900/60 text-indigo-300 border border-indigo-700 rounded px-2 py-0.5">
              Served from cache
            </span>
            <MetricRow label="Duration" value={`${(metadata.durationMs / 1000).toFixed(2)}s`} />
          </div>
        ) : (
          <div className="space-y-2">
            <MetricRow label="Provider" value={metadata.provider} />
            <MetricRow label="Model" value={metadata.model} />
            <MetricRow label="Input tokens" value={metadata.inputTokens > 0 ? metadata.inputTokens.toLocaleString() : "\u2014"} />
            <MetricRow label="Output tokens" value={metadata.outputTokens > 0 ? metadata.outputTokens.toLocaleString() : "\u2014"} />
            <MetricRow label="Duration" value={`${(metadata.durationMs / 1000).toFixed(2)}s`} />
          </div>
        )}
      </div>
    </details>
  );
}

function MetricRow({ label, value }: { label: string; value: string | number }) {
  return (
    <div className="flex justify-between items-baseline gap-2">
      <span className="text-xs text-gray-500">{label}</span>
      <span className="text-xs font-mono text-gray-300 text-right">{value}</span>
    </div>
  );
}

function SystemPromptSection({ content }: { content: string | null }) {
  return (
    <details className="rounded-lg bg-gray-900 border border-gray-700 overflow-hidden">
      <summary className="px-4 py-3 text-xs font-semibold text-gray-400 uppercase tracking-wider cursor-pointer select-none hover:bg-gray-800 transition-colors">
        System Prompt
      </summary>
      <div className="px-4 pb-4 pt-1">
        {content === null ? (
          <p className="text-xs text-gray-500 italic">Backend unavailable.</p>
        ) : (
          <pre className="text-xs text-gray-400 whitespace-pre-wrap break-words max-h-64 overflow-y-auto font-mono leading-relaxed">
            {content}
          </pre>
        )}
      </div>
    </details>
  );
}

function CagContextSection({ files }: { files: ContextData["cacheFiles"] }) {
  return (
    <details className="rounded-lg bg-gray-900 border border-gray-700 overflow-hidden">
      <summary className="px-4 py-3 text-xs font-semibold text-gray-400 uppercase tracking-wider cursor-pointer select-none hover:bg-gray-800 transition-colors">
        CAG Context ({files.length} {files.length === 1 ? "file" : "files"})
      </summary>
      <div className="px-4 pb-4 pt-1 space-y-3">
        {files.length === 0 ? (
          <p className="text-xs text-gray-500 italic">No cache files found.</p>
        ) : (
          files.map((file) => (
            <details key={file.name} className="border border-gray-700 rounded overflow-hidden">
              <summary className="px-3 py-2 text-xs font-medium text-gray-400 cursor-pointer hover:bg-gray-800 transition-colors">
                {file.name}
              </summary>
              <pre className="px-3 py-2 text-xs text-gray-500 whitespace-pre-wrap break-words max-h-48 overflow-y-auto font-mono leading-relaxed bg-gray-950">
                {file.content}
              </pre>
            </details>
          ))
        )}
      </div>
    </details>
  );
}
