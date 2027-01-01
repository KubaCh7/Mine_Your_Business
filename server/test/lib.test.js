import test from 'node:test';
import assert from 'node:assert/strict';
import { beat, count, join, GONE, PER_HOUSE } from '../lib/online.js';
import { isName, nameOf, read, timeOf } from '../lib/report.js';
import { allowed, body, hash } from '../lib/http.js';

test('players come, leave and time out', () => {
  const all = {}; beat(all, 'a', 'h', true, 1000); beat(all, 'b', 'h', true, 1000); beat(all, 'a', 'h', true, 2000);
  assert.equal(count(all), 2);
  beat(all, 'b', 'h', false, 3000); assert.equal(count(all), 1);
  join(all, { b: [1000, 'h', 1] }, 3000); assert.equal(count(all), 1, 'an old copy does not bring b back');
  join(all, { c: [3000, 'x', 1] }, 3000); assert.equal(count(all), 2, 'players of another instance are added');
  join(all, null, 2001 + GONE); assert.equal(count(all), 1);
});
test('one house cannot fill the counter', () => {
  const all = {}; for (let i = 0; i < 200; i++) beat(all, 'i' + i, 'h', true, 1);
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
