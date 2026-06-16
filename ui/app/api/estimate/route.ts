export const dynamic = 'force-dynamic';

import type { NextRequest } from 'next/server';
const BACKEND_URL = process.env.API_URL ?? 'http://localhost:5000';

export async function GET(request: NextRequest): Promise<Response> {
  const meetingSummary = request.nextUrl.searchParams.get('meetingSummary') ?? '';

  if (!meetingSummary.trim()) {
    return new Response('data: {"error":"meetingSummary is required"}\n\n', {
      status: 400,
      headers: { 'Content-Type': 'text/event-stream' },
    });
  }

  const backendUrl = new URL('/estimate', BACKEND_URL);
  backendUrl.searchParams.set('meetingSummary', meetingSummary);

  let upstream: Response;
  try {
    upstream = await fetch(backendUrl.toString(), { cache: 'no-store' });
  } catch {
    return new Response('data: {"error":"backend unavailable"}\n\n', {
      status: 502,
      headers: { 'Content-Type': 'text/event-stream' },
    });
  }

  if (!upstream.ok || !upstream.body) {
    return new Response('data: {"error":"backend error"}\n\n', {
      status: upstream.status,
      headers: { 'Content-Type': 'text/event-stream' },
    });
  }

  return new Response(upstream.body, {
    headers: {
      'Content-Type': 'text/event-stream',
      'Cache-Control': 'no-cache',
      'X-Accel-Buffering': 'no',
    },
  });
}
