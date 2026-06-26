import { EstimatorClient } from "./_components/EstimatorClient";
import type { ContextData } from "@/types";

async function fetchContext(): Promise<ContextData | null> {
  try {
    const res = await fetch("http://localhost:5000/estimation-context", {
      cache: "no-store",
    });
    if (!res.ok) { return null; }
    return res.json() as Promise<ContextData>;
  } catch {
    return null;
  }
}

export default async function HomePage() {
  const context = await fetchContext();

  return (
    <main className="min-h-screen bg-surface-0 text-fg">
      <div className="mx-auto max-w-7xl px-6 py-10">
        <header className="mb-8">
          <h1 className="text-3xl font-bold tracking-tight text-fg">AI Project Estimator</h1>
          <p className="mt-1.5 text-sm text-fg-muted">
            Powered by Gemini · Cache-Augmented Generation · Structured Output
          </p>
        </header>
        <EstimatorClient initialContext={context} />
      </div>
    </main>
  );
}
