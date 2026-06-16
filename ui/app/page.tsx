"use client";

import { useState, useRef, useCallback } from "react";
import ReactMarkdown from "react-markdown";
import remarkGfm from "remark-gfm";
import type { Components } from "react-markdown";

type Status = "idle" | "streaming" | "done" | "error";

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

export default function HomePage() {
  const [summary, setSummary] = useState("");
  const [output, setOutput] = useState("");
  const [status, setStatus] = useState<Status>("idle");
  const [degradedMessage, setDegradedMessage] = useState<string | null>(null);
  const esRef = useRef<EventSource | null>(null);

  const handleGenerate = useCallback(() => {
    if (!summary.trim() || status === "streaming") {
      return;
    }

    setOutput("");
    setDegradedMessage(null);
    setStatus("streaming");

    const url = `/api/estimate?meetingSummary=${encodeURIComponent(summary)}`;
    const es = new EventSource(url);
    esRef.current = es;

    es.onmessage = (event: MessageEvent) => {
      try {
        const data = JSON.parse(event.data) as { text: string };
        console.log(`[SSE] chunk at ${new Date().toISOString()}:`, JSON.stringify(data.text.slice(0, 40)));
        setOutput((prev) => prev + data.text);
      } catch {
        // ignore malformed chunks
      }
    };

    es.addEventListener("done", () => {
      console.log(`[SSE] done at ${new Date().toISOString()}`);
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
  }, [summary, status]);

  const handleStop = useCallback(() => {
    esRef.current?.close();
    setStatus("done");
  }, []);

  const handleReset = useCallback(() => {
    esRef.current?.close();
    setSummary("");
    setOutput("");
    setDegradedMessage(null);
    setStatus("idle");
  }, []);

  return (
    <main className="min-h-screen bg-gray-950 text-gray-100 p-8">
      <div className="max-w-4xl mx-auto space-y-6">
        <header>
          <h1 className="text-3xl font-bold text-white">AI Project Estimator</h1>
          <p className="text-gray-400 mt-1 text-sm">
            Powered by Gemini · Cache-Augmented Generation
          </p>
        </header>

        <section className="space-y-3">
          <label
            htmlFor="summary"
            className="block text-sm font-medium text-gray-300"
          >
            Meeting Summary / Project Requirements
          </label>
          <textarea
            id="summary"
            value={summary}
            onChange={(e) => setSummary(e.target.value)}
            rows={8}
            disabled={status === "streaming"}
            placeholder="Paste your client meeting notes or project requirements here..."
            className="w-full rounded-lg bg-gray-900 border border-gray-700 px-4 py-3 text-sm text-gray-100 placeholder-gray-500 focus:outline-none focus:ring-2 focus:ring-indigo-500 disabled:opacity-50 resize-none"
          />
          <div className="flex gap-3 flex-wrap">
            <button
              onClick={handleGenerate}
              disabled={!summary.trim() || status === "streaming"}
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
      </div>
    </main>
  );
}
