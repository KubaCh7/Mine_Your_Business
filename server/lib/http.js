import { createHash, timingSafeEqual } from 'node:crypto';

export const say = (status, body) => Response.json(body, { status, headers: { 'Cache-Control': 'no-store' } });
export const hash = s => createHash('sha256').update(s).digest('hex');
// The address is never stored or logged, only a short hash with a secret in it, and only for minutes or an hour.
export const house = request => hash((process.env.REPORTS_KEY_SHA256 ?? '') + (request.headers.get('x-real-ip') ?? '')).slice(0, 12);

export async function body(request, most) {
  if (Number(request.headers.get('content-length') ?? 0) > most) return null;
  const raw = await request.text();
  if (raw.length > most) return null;
  try { return JSON.parse(raw); } catch { return null; }
}

// Only the hash of the key is on the server.
export function allowed(request) {
  const right = process.env.REPORTS_KEY_SHA256 ?? '', got = request.headers.get('authorization') ?? '';
  if (!/^[0-9a-f]{64}$/.test(right) || !got.startsWith('Bearer ')) return false;
  return timingSafeEqual(Buffer.from(hash(got.slice(7).trim()), 'hex'), Buffer.from(right, 'hex'));
}
