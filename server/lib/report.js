// Checks a report from the game. Everything that comes in is foreign text: known fields only, cut to length, no control characters.
export const BIGGEST = 16_384, LINES = 14;
const SHORT = ['version', 'system', 'graphics', 'processor', 'memory', 'screen', 'place', 'crew', 'played'];

const clean = (s, most) => typeof s !== 'string' ? '' :
  s.replace(/\r\n?/g, '\n').replace(/[\u0000-\u0009\u000b-\u001f\u007f-\u009f\u200b-\u200f\u2028-\u202e\u2066-\u2069\ufeff]/g, ' ').slice(0, most).trim();
const line = (s, most) => clean(s, most).replace(/\n/g, ' ');

// null: this is no report.
export function read(body) {
  if (!body || typeof body !== 'object' || Array.isArray(body)) return null;
  const text = clean(body.text, 1000);
  if (text.length < 3) return null;
  const out = { text };
  for (const key of SHORT) out[key] = line(body[key], 120);
  out.log = Array.isArray(body.log) ? body.log.slice(0, LINES).map(s => line(s, 160)).filter(Boolean) : [];
  return out;
}

// Newest first when sorted by name.
export const nameOf = (now, random) => `reports/${String(9_999_999_999_999 - now).padStart(13, '0')}-${random}.json`;
export const timeOf = name => 9_999_999_999_999 - Number(name.slice(8, 21));
export const isName = name => typeof name === 'string' && /^reports\/\d{13}-[0-9a-f]{12}\.json$/.test(name);
