import type { NextRequest } from 'next/server';
const BACKEND_URL = process.env.API_URL ?? 'http://localhost:5000';

// Thin proxy to the .NET backend: normalizes the origin so the browser only
// talks to the Next.js origin (CORS in production) and returns a 502 fallback
// if the backend is unreachable. Forwards the JSON request/response unchanged.
export async function POST(request: NextRequest): Promise<Response> {
  const body = await request.text();

  const backendUrl = new URL('/estimate', BACKEND_URL);

  let upstream: Response;
  try {
    upstream = await fetch(backendUrl.toString(), {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body,
      cache: 'no-store',
    });
  } catch {
    return Response.json({ error: 'backend unavailable' }, { status: 502 });
  }

  const responseBody = await upstream.text();
  return new Response(responseBody, {
    status: upstream.status,
    headers: { 'Content-Type': 'application/json', 'Cache-Control': 'no-cache' },
  });
}
