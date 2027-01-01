const $ = id => document.getElementById(id), KEY = 'hotline-key';
let key = '', cursor = null;
try { key = localStorage.getItem(KEY) ?? ''; } catch {}
// The link from the file carries the key after #, which never reaches the server or its logs.
if (location.hash.length > 1) { key = decodeURIComponent(location.hash.slice(1)); history.replaceState(null, '', '/'); }

const el = (tag, cls, text) => { const e = document.createElement(tag); if (cls) e.className = cls; if (text !== undefined) e.textContent = text; return e; };
const ask = (path, method = 'GET') => fetch(path, { method, headers: { Authorization: 'Bearer ' + key } });

function card(r) {
  const a = el('article'), top = el('div', 'top'), done = el('button', '', 'Usuń');
  top.append(el('span', '', new Date(r.time).toLocaleString('pl-PL')), done);
  let sure = 0;
  done.onclick = async () => {
    if (Date.now() - sure > 4000) { sure = Date.now(); done.textContent = 'Na pewno?'; setTimeout(() => { done.textContent = 'Usuń'; }, 4000); return; }
    done.disabled = true;
    try { if ((await ask('/api/reports?name=' + encodeURIComponent(r.name), 'DELETE')).ok) return a.remove(); } catch {}
    done.disabled = false; $('note').textContent = 'Nie udało się usunąć. Spróbuj jeszcze raz.';
  };
  a.append(top, el('div', 'text', r.text));
  a.append(el('div', 'facts', [r.version && 'wersja ' + r.version, r.place, r.crew, r.played, r.system, r.graphics, r.processor, r.memory, r.screen].filter(Boolean).join(' · ')));
  if (r.log?.length) a.append(el('pre', '', r.log.join('\n')));
  return a;
}

async function load(more) {
  $('note').textContent = 'Wczytuję...';
  try {
    const res = await ask('/api/reports' + (more && cursor ? '?cursor=' + encodeURIComponent(cursor) : ''));
    if (res.status === 401) { $('door').hidden = false; $('again').hidden = $('more').hidden = true; $('list').replaceChildren(); $('note').textContent = key ? 'Zły klucz.' : 'Wpisz klucz.'; return; }
    if (!res.ok) throw new Error(res.status);
    const d = await res.json();
    try { localStorage.setItem(KEY, key); } catch {}
    if (!more) $('list').replaceChildren();
    $('list').append(...d.reports.map(card)); cursor = d.cursor; $('more').hidden = !cursor; $('door').hidden = true; $('again').hidden = false;
    $('note').textContent = $('list').childElementCount ? '' : 'Nic jeszcze nie przyszło.';
  } catch { $('note').textContent = 'Serwer nie odpowiada. Spróbuj za chwilę.'; $('again').hidden = false; }
}
async function online() { try { const d = await (await fetch('/api/online')).json(); $('online').textContent = 'Teraz w grze: ' + d.online; } catch {} }

$('door').onsubmit = e => { e.preventDefault(); key = $('key').value.trim(); load(); };
$('again').onclick = () => { load(); online(); };
$('more').onclick = () => load(true);
load(); online();
