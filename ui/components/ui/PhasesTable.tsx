import type { EstimationResult } from "@/types";
import { Badge } from "@/components/ui/Badge";

const euro = (n: number): string => `€${n.toLocaleString()}`;

interface PhasesTableProps {
  phases: EstimationResult["phases"];
}

export function PhasesTable({ phases }: PhasesTableProps) {
  return (
    <div className="overflow-x-auto" data-testid="phases-table">
      <table className="w-full border-collapse text-sm">
        <thead>
          <tr className="border-b border-border">
            <th className="px-3 py-2 text-left font-medium text-fg-muted">Phase</th>
            <th className="px-3 py-2 text-right font-medium text-fg-muted">Weeks</th>
            <th className="px-3 py-2 text-right font-medium text-fg-muted">Cost (EUR)</th>
            <th className="px-3 py-2 text-right font-medium text-fg-muted">Confidence</th>
          </tr>
        </thead>
        <tbody>
          {phases.map((p, i) => (
            <tr key={`${p.name}-${i}`} className="border-b border-border/60">
              <td className="px-3 py-2.5 align-top">
                <div className="font-medium text-fg">{p.name}</div>
                {p.assumptions.length > 0 && (
                  <ul className="mt-1 list-inside list-disc space-y-0.5 text-xs text-fg-subtle">
                    {p.assumptions.map((a, j) => (
                      <li key={j}>{a}</li>
                    ))}
                  </ul>
                )}
              </td>
              <td className="px-3 py-2.5 text-right align-top font-mono tabular-nums text-fg-muted">
                {p.durationWeeks}
              </td>
              <td className="px-3 py-2.5 text-right align-top font-mono tabular-nums text-fg">
                {euro(p.costEur)}
              </td>
              <td className="px-3 py-2.5 text-right align-top">
                <Badge tone="brand">{p.confidencePct}%</Badge>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
