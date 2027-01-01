import { randomBytes } from 'node:crypto';
import { put } from '@vercel/blob';
import { getCache } from '@vercel/functions';
import { BIGGEST, nameOf, read } from '../lib/report.js';
import { body, house, say } from '../lib/http.js';

// One house may send 6 an hour, all together 50 a day: the free store takes 2000 writes a month.
const HOUSE = 6, DAY = 50;

async function room(key, most, ttl) {
  const cache = getCache(), n = (await cache.get(key)) ?? 0;
  if (n >= most) return false;
  await cache.set(key, n + 1, { ttl });
  return true;
}

export async function POST(request) {
  const b = await body(request, BIGGEST), report = read(b), now = Date.now();
  if (!report) return say(400, { error: 'bad' });
  // Test games go the whole way except the store.
  if (b.test === true) return say(200, { ok: true, test: true });
  try {
    if (!await room(`house-${house(request)}-${Math.floor(now / 3_600_000)}`, HOUSE, 3600)) return say(429, { error: 'many' });
    if (!await room(`day-${Math.floor(now / 86_400_000)}`, DAY, 86_400)) return say(429, { error: 'many' });
    await put(nameOf(now, randomBytes(6).toString('hex')), JSON.stringify(report), { access: 'private', contentType: 'application/json', addRandomSuffix: false });
  } catch (e) {
    console.error('report', e.message);
    return say(503, { error: 'store' });
  }
  return say(200, { ok: true });
}
