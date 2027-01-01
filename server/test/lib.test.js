import test from 'node:test';
import assert from 'node:assert/strict';
import { beat, count, join, GONE, PER_HOUSE } from '../lib/online.js';
import { isName, nameOf, read, timeOf } from '../lib/report.js';
import { allowed, body, hash } from '../lib/http.js';

test('players come and time out', () => {
  const all = {}; beat(all, 'a', 'h', 1000); beat(all, 'b', 'h', 1000); beat(all, 'a', 'h', 2000);
  assert.equal(count(all), 2);
  join(all, { a: [500, 'h'], c: [3000, 'x'] }, 3000); assert.equal(count(all), 3, 'players of another instance are added'); assert.equal(all.a[0], 2000, 'an old copy changes nothing');
  join(all, null, 1001 + GONE); assert.equal(count(all), 2);
});
test('one house cannot fill the counter', () => {
  const all = {}; for (let i = 0; i < 200; i++) beat(all, 'i' + i, 'h', 1);
  assert.equal(count(all), PER_HOUSE);
});
test('a report is cut and cleaned', () => {
  for (const bad of [null, [], 'x', {}, { text: '  ' }, { text: 5 }]) assert.equal(read(bad), null);
  const r = read({ text: 'Zażółć\r\nline\u0000\u202e' + 'x'.repeat(5000), version: '0.12\nX', log: Array(99).fill('e\nf'), secret: 'no', system: { a: 1 } });
  assert.ok(r.text.startsWith('Zażółć\nline') && r.text.length <= 1000);
  assert.equal(r.version, '0.12 X'); assert.equal(r.log.length, 14); assert.equal(r.log[0], 'e f'); assert.equal(r.system, ''); assert.ok(!('secret' in r));
});
test('names sort newest first', () => {
  const a = nameOf(1000, 'a'.repeat(12)), b = nameOf(2000, 'b'.repeat(12));
  assert.ok(b < a && isName(a) && timeOf(a) === 1000); assert.ok(!isName('reports/../x'));
});
test('the key', () => {
  const ask = k => new Request('https://x', { headers: k ? { authorization: 'Bearer ' + k } : {} });
  delete process.env.REPORTS_KEY_SHA256; assert.ok(!allowed(ask('k')));
  process.env.REPORTS_KEY_SHA256 = hash('k'); assert.ok(allowed(ask('k')) && !allowed(ask('no')) && !allowed(ask()));
});
test('big or broken bodies are refused', async () => {
  const post = b => new Request('https://x', { method: 'POST', body: b });
  assert.equal(await body(post('x'.repeat(99)), 50), null); assert.equal(await body(post('{'), 50), null); assert.deepEqual(await body(post('{"a":1}'), 50), { a: 1 });
});
