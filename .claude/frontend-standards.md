# Frontend Standards

> Stack: Next.js 16 · React 19 · TypeScript · Tailwind CSS v4  
> Always read `node_modules/next/dist/docs/` before writing Next.js code — the bundled docs match the installed version exactly.

---

## Core Philosophy: Server First

Components are Server Components by default. Only add `'use client'` when the component genuinely needs the client. This keeps the JS bundle small, renders faster, and keeps secrets on the server.

```
Server Component  →  default, no directive needed
Client Component  →  add "use client" at the top of the file
```

**Use Client Components when you need:**
- `useState`, `useReducer`, `useEffect`, `useRef`
- Browser APIs (`localStorage`, `window`, `EventSource`, geolocation)
- Event handlers (`onClick`, `onChange`, form interactions)
- Custom hooks that use any of the above

**Keep Client Components at the leaf level.** A layout or page should be a Server Component that renders a small Client Component where interactivity is needed — not the other way around.

---

## Folder Structure

```
ui/
  app/
    (feature-group)/          ← route group (does not affect URL)
      feature/
        page.tsx              ← route entry point (Server Component by default)
        layout.tsx            ← shared layout for this segment
        loading.tsx           ← skeleton shown while page suspends
        error.tsx             ← error boundary for this segment  ← must be 'use client'
        _components/          ← private: components used only in this route
        _lib/                 ← private: data fetching, utils for this route
    api/
      route-name/
        route.ts              ← Route Handler (replaces Next.js API routes)
  components/
    ui/                       ← shared, reusable presentational components
  hooks/                      ← custom React hooks (always prefixed with 'use')
  lib/                        ← shared utilities, API clients, helpers
  types/                      ← shared TypeScript types and interfaces
```

**Private folders (`_name`)** are never treated as routes. Co-locate components and utilities with the route that owns them.

**Route groups (`(name)`)** organize routes without affecting the URL — use them to share a layout among a set of routes or separate concerns (e.g., `(auth)`, `(dashboard)`).

---

## File Conventions

| File | Purpose |
|------|---------|
| `page.tsx` | Defines a public URL segment. Server Component by default. |
| `layout.tsx` | Wraps child segments. Persists across navigations — doesn't re-render. |
| `loading.tsx` | Automatic Suspense boundary. Shown instantly while `page.tsx` fetches data. |
| `error.tsx` | Error boundary for the segment. **Must be `'use client'`.** |
| `not-found.tsx` | Rendered when `notFound()` is called inside the segment. |
| `route.ts` | Route Handler (API endpoint). No UI, returns `Response`. |

### params and searchParams in Next.js 16

In Next.js 16, `params` and `searchParams` are **Promises** — always `await` them:

```tsx
// page.tsx
export default async function Page({
  params,
  searchParams,
}: {
  params: Promise<{ slug: string }>;
  searchParams: Promise<{ q?: string }>;
}) {
  const { slug } = await params;
  const { q } = await searchParams;
  // ...
}
```

---

## TypeScript Rules

- **Strict mode is always on** (`tsconfig.json` → `"strict": true`).
- Use `type` for data shapes; use `interface` for component props (interfaces are extensible).
- No `any`. Use `unknown` for truly unknown values and narrow it.
- Export types from `types/index.ts` for shared types; keep component-specific types in the same file.
- Explicit return types on exported functions; infer on private ones.

```ts
// types/index.ts
export type EstimationStatus = "idle" | "streaming" | "done" | "error";

// component file
interface EstimationFormProps {
  initialSummary?: string;
}
```

---

## Server Components & Data Fetching

Fetch data directly inside Server Components using `async/await`. No `useEffect`, no `fetch` on mount.

```tsx
// app/estimations/page.tsx
export default async function EstimationsPage() {
  const data = await fetch("https://api.example.com/estimations", {
    next: { revalidate: 60 },        // ISR: revalidate every 60s
  }).then((r) => r.json());

  return <EstimationList items={data} />;
}
```

**Caching options for `fetch`:**
- `{ cache: "force-cache" }` — cache indefinitely (default for static builds)
- `{ next: { revalidate: N } }` — ISR, revalidate after N seconds
- `{ cache: "no-store" }` — always fresh, no caching

---

## Server Actions (Mutations)

For any data mutation (create, update, delete), use Server Actions with `'use server'`. Put actions in a dedicated `lib/actions.ts` file.

```ts
// lib/actions.ts
"use server";

export async function createEstimation(formData: FormData) {
  const summary = formData.get("summary") as string;
  // validate, mutate, revalidate
}
```

In Client Components, consume actions via `useActionState`:

```tsx
"use client";

import { useActionState } from "react";
import { createEstimation } from "@/lib/actions";

export function EstimationForm() {
  const [state, action, isPending] = useActionState(createEstimation, null);

  return (
    <form action={action}>
      <textarea name="summary" />
      <button type="submit" disabled={isPending}>
        {isPending ? "Generating..." : "Generate"}
      </button>
    </form>
  );
}
```

---

## Route Handlers

Use Route Handlers (`app/api/.../route.ts`) only when you need a true HTTP endpoint — e.g., webhooks, third-party integrations, or SSE streams consumed by the frontend.

```ts
// app/api/estimate/route.ts
export async function GET(request: Request) {
  const { searchParams } = new URL(request.url);
  const summary = searchParams.get("meetingSummary") ?? "";
  // ...
  return new Response(stream, {
    headers: { "Content-Type": "text/event-stream" },
  });
}
```

**Don't** create Route Handlers as a layer between your Server Components and your database/service — just call the function directly in the Server Component.

---

## SSE Streams

Use `EventSource` (not `fetch`) for Server-Sent Events — it handles reconnection and named events natively.

**EventSource only supports GET.** Always use a Route Handler as a proxy when the upstream is on a different origin.

### Standard consumption pattern (Client Component)

```tsx
"use client";

const es = new EventSource(`/api/estimate?${params}`);

es.onmessage = (e) => {
  // default event type — text chunks
  const { text } = JSON.parse(e.data) as { text: string };
  setOutput((prev) => prev + text);
};

es.addEventListener("metadata", (e) => {
  // named event — fires once at the end of the stream
  setMetadata(JSON.parse(e.data));
});

es.addEventListener("done", () => {
  es.close();
  setStatus("done");
});

es.addEventListener("service-degraded", (e) => {
  setError(JSON.parse(e.data).error);
  es.close();
  setStatus("error");
});

es.onerror = () => {
  es.close();
  setStatus((prev) => (prev === "streaming" ? "error" : "done"));
};
```

**Why `addEventListener` for named events?** `es.onmessage` only fires for events without an `event:` field. Named events (`event: metadata`, `event: done`) require `addEventListener` — `onmessage` never receives them.

**Always call `es.close()`** on terminal events (`done`, `service-degraded`, `onerror`). The browser will otherwise keep the connection open indefinitely.

### Route Handler as SSE proxy

When the backend SSE endpoint is on a different origin (e.g., `localhost:5000` in dev, an internal service in prod), proxy it through a Route Handler so the browser only talks to the Next.js origin:

```ts
// app/api/estimate/route.ts
export const dynamic = "force-dynamic";

export async function GET(request: NextRequest): Promise<Response> {
  const summary = request.nextUrl.searchParams.get("meetingSummary") ?? "";

  if (!summary.trim()) {
    return new Response('data: {"error":"meetingSummary is required"}\n\n', {
      status: 400,
      headers: { "Content-Type": "text/event-stream" },
    });
  }

  const upstream = await fetch(`${BACKEND_URL}/estimate?meetingSummary=${encodeURIComponent(summary)}`, {
    cache: "no-store",
  });

  if (!upstream.ok || !upstream.body) {
    return new Response('data: {"error":"backend error"}\n\n', {
      status: upstream.status,
      headers: { "Content-Type": "text/event-stream" },
    });
  }

  return new Response(upstream.body, {
    headers: {
      "Content-Type": "text/event-stream",
      "Cache-Control": "no-cache",
      "X-Accel-Buffering": "no",   // disables Nginx buffering in production
    },
  });
}
```

`export const dynamic = "force-dynamic"` is required — without it Next.js may try to statically cache the route at build time.

---

## State Management

| Need | Tool |
|------|------|
| Local UI state | `useState` / `useReducer` |
| Async form state | `useActionState` (React 19) |
| Optimistic UI | `useOptimistic` (React 19) |
| Non-blocking updates | `useTransition` |
| URL state | `useSearchParams` + `useRouter` |
| Global client state | Zustand (when truly needed) |
| Server state / cache | Server Components + `revalidatePath` / `revalidateTag` |

Avoid global state for things that belong in the URL or in Server Components.

---

## React 19 Hooks Reference

### `useActionState`
Manages the state and pending status of a Server Action.
```tsx
const [state, action, isPending] = useActionState(serverAction, initialState);
```

### `useOptimistic`
Immediately shows an optimistic value while an async operation completes.
```tsx
const [optimisticItems, addOptimistic] = useOptimistic(items);
```

### `useTransition`
Marks a state update as non-urgent, keeps the UI responsive during it.
```tsx
const [isPending, startTransition] = useTransition();
startTransition(() => setFilter(newFilter));
```

### `use` (hook)
Unwraps a Promise or Context inside a component (works in Client Components too).
```tsx
const data = use(dataPromise);
```

---

## Styling: Tailwind CSS v4

Tailwind v4 uses CSS-based configuration — no `tailwind.config.js`.

```css
/* globals.css */
@import "tailwindcss";

/* Custom tokens go inside @theme */
@theme inline {
  --color-brand: #4f46e5;
  --radius-card: 0.75rem;
}
```

**Always use the `cn()` utility** for conditional class names. Create it in `lib/utils.ts`:

```ts
// lib/utils.ts
import { clsx, type ClassValue } from "clsx";
import { twMerge } from "tailwind-merge";

export function cn(...inputs: ClassValue[]) {
  return twMerge(clsx(inputs));
}
```

Install: `npm install clsx tailwind-merge`

```tsx
<button className={cn("px-4 py-2 rounded", isActive && "bg-indigo-600")} />
```

---

## Component Guidelines

- **Naming:** PascalCase for components (`EstimationCard.tsx`), camelCase for hooks (`useEstimation.ts`), camelCase for utilities (`formatCurrency.ts`).
- **One component per file.** Co-locate the component's types in the same file if they're not shared.
- **Props with `interface`.** Destructure props in the signature.
- **Default exports for pages and layouts** (required by Next.js). Named exports for everything else.

```tsx
// components/ui/StatusBadge.tsx
interface StatusBadgeProps {
  status: "streaming" | "done" | "error";
}

export function StatusBadge({ status }: StatusBadgeProps) {
  // ...
}
```

---

## Performance

- Use `next/image` (`<Image />`) for all images — automatic optimization, lazy loading, WebP.
- Use `next/link` (`<Link />`) for all internal navigation — prefetching, client-side routing.
- Use `next/font` for fonts — zero layout shift, automatic subsetting.
- Use `next/dynamic` for heavy Client Components that don't need to be in the initial bundle:

```tsx
const HeavyChart = dynamic(() => import("@/components/HeavyChart"), {
  ssr: false,
  loading: () => <ChartSkeleton />,
});
```

---

## Error Handling

- `error.tsx` handles errors thrown in a route segment. Must be `'use client'`.
- `notFound()` function triggers the nearest `not-found.tsx`.
- Never swallow errors silently. Let them bubble to the nearest boundary.

```tsx
// app/error.tsx
"use client";

export default function ErrorPage({
  error,
  reset,
}: {
  error: Error;
  reset: () => void;
}) {
  return (
    <div>
      <p>{error.message}</p>
      <button onClick={reset}>Try again</button>
    </div>
  );
}
```
