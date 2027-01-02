import { del, get, list } from '@vercel/blob';
import { isName, timeOf } from '../lib/report.js';
import { allowed, say } from '../lib/http.js';

// The reports, newest first. Only with the key.
export async function GET(request) {
  if (!allowed(request)) return say(401, { error: 'key' });
  const cursor = new URL(request.url, 'https://x').searchParams.get('cursor') ?? undefined;
  const found = await list({ prefix: 'reports/', limit: 25, cursor });
  const reports = await Promise.all(found.blobs.filter(b => isName(b.pathname)).map(async b => {
    try {
      const file = await get(b.pathname, { access: 'private' });
      return { ...JSON.parse(await new Response(file.stream).text()), name: b.pathname, time: timeOf(b.pathname) };
    } catch { return { name: b.pathname, time: timeOf(b.pathname), text: '(could not be read, try again)', log: [] }; }
  }));
  return say(200, { reports, cursor: found.hasMore ? found.cursor : null });
}

export async function DELETE(request) {
  if (!allowed(request)) return say(401, { error: 'key' });
  const name = new URL(request.url, 'https://x').searchParams.get('name');
  if (!isName(name)) return say(400, { error: 'bad' });
  await del(name);
  return say(200, { ok: true });
}
