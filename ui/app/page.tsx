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
    <main className="min-h-screen bg-gray-950 text-gray-100 p-8">
      <div className="max-w-7xl mx-auto">
        <EstimatorClient initialContext={context} />
      </div>
    </main>
  );
}
