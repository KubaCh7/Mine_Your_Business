import { getCache } from '@vercel/functions';
import { beat, count, join, NEXT } from '../lib/online.js';
import { body, house, say } from '../lib/http.js';

const KEY = 'online-1', SYNC = 10_000;
let all = {}, synced = 0;

async function share(now) {
  if (now - synced < SYNC) return;
  synced = now;
  try {
    const cache = getCache();
    join(all, await cache.get(KEY), now);
    await cache.set(KEY, all, { ttl: 300 });
  } catch (e) { console.warn('cache', e.message); }
}

// A game says it is open (or, with bye, that it closes) and hears how many there are.
export async function POST(request) {
  const b = await body(request, 500), now = Date.now();
  if (!b || typeof b.id !== 'string' || !/^[0-9a-f]{32}$/.test(b.id)) return say(400, { error: 'bad' });
  join(all, null, now);
  // Before the share, so that this player is in the written list. Test games only listen.
  if (b.test !== true) beat(all, b.id, house(request), b.bye !== true, now);
  await share(now);
  return say(200, { online: count(all), next: NEXT });
}

export async function GET() {
  const now = Date.now();
  join(all, null, now);
  await share(now);
  return say(200, { online: count(all) });
}
