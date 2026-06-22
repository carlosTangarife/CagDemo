export const dynamic = 'force-dynamic';

import type { NextRequest } from 'next/server';
const BACKEND_URL = process.env.API_URL ?? 'http://localhost:5000';

export async function GET(request: NextRequest): Promise<Response> {
  const description = request.nextUrl.searchParams.get('description') ?? '';
  const projectType = request.nextUrl.searchParams.get('projectType') ?? '';
  const detailLevel = request.nextUrl.searchParams.get('detailLevel') ?? '';
  const outputFormat = request.nextUrl.searchParams.get('outputFormat') ?? '';

  if (!description.trim()) {
    return new Response('data: {"error":"description is required"}\n\n', {
      status: 400,
      headers: { 'Content-Type': 'text/event-stream' },
    });
  }

  if (description.length < 20) {
    return new Response('data: {"error":"description must be at least 20 characters"}\n\n', {
      status: 400,
      headers: { 'Content-Type': 'text/event-stream' },
    });
  }

  if (!projectType || !detailLevel || !outputFormat) {
    return new Response('data: {"error":"projectType, detailLevel, and outputFormat are required"}\n\n', {
      status: 400,
      headers: { 'Content-Type': 'text/event-stream' },
    });
  }

  const backendUrl = new URL('/estimate', BACKEND_URL);
  backendUrl.searchParams.set('description', description);
  backendUrl.searchParams.set('projectType', projectType);
  backendUrl.searchParams.set('detailLevel', detailLevel);
  backendUrl.searchParams.set('outputFormat', outputFormat);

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
