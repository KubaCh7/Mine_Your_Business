const calm = matchMedia('(prefers-reduced-motion: reduce)').matches;
const $ = s => document.querySelector(s), $$ = s => document.querySelectorAll(s);

// The gold breaks into its own facets, like the stone buttons in the game.
function smash(box) {
  const w = box.querySelector('svg').viewBox.baseVal;
  const out = [...box.querySelectorAll('polygon')].map(p => {
    const b = p.getBBox(), x = b.x + b.width / 2 - w.width / 2, y = b.y + b.height / 2 - w.height / 2;
    const r = Math.random;
    return p.animate([
      { transform: 'none', opacity: 1 },
      { transform: `translate(${x * .12 + r() * 20 - 10}px,${y * .5 - 26 - r() * 34}px) rotate(${r() * 120 - 60}deg)`, opacity: 1, offset: .4, easing: 'ease-in' },
      { transform: `translate(${x * .25 + r() * 30 - 15}px,${y + 90 + r() * 60}px) rotate(${r() * 320 - 160}deg) scale(.6)`, opacity: 0 }
    ], { duration: 620 + r() * 160, easing: 'ease-out', fill: 'forwards' });
  });
  return Promise.all(out.map(a => a.finished)).then(() => out);
}

const windows = /Windows/.test(navigator.userAgent);
$$('[data-dl]').forEach(b => b.addEventListener('click', () => {
  const n = b.parentElement.querySelector('.note');
  n.textContent = windows ? 'Download started. Unzip the whole folder before you play.' : 'Download started, but the game only runs on Windows. Open this page on a PC to play.';
  n.hidden = false;
  if (calm || b.dataset.busy) return;
  b.dataset.busy = 1;
  smash(b).then(a => {
    a.forEach(x => x.cancel()); delete b.dataset.busy;
    b.animate([{ opacity: 0, scale: .9 }, { opacity: 1, scale: 1 }], { duration: 300, easing: 'ease-out' });
  });
}));

// One click plays the trailer with sound. Without scripts the normal controls would be missing, so they are added here.
const screen_ = $('.screen'), film = $('.screen video');
$('.go').addEventListener('click', () => {
  film.controls = true;
  film.play().catch(() => {});
  screen_.classList.add('on'); film.focus({ preventScroll: true });
});
film.addEventListener('ended', () => { film.controls = false; film.load(); screen_.classList.remove('on'); });

const lamp = $('.lan.big');
lamp.addEventListener('click', () => {
  const off = lamp.parentElement.classList.toggle('off');
  lamp.src = off ? 'a/lantern-off.webp' : 'a/lantern-on.webp';
});

// Newest version number and size, straight from GitHub.
fetch('https://api.github.com/repos/KubaCh7/Mine_Your_Business/releases/latest').then(r => r.ok ? r.json() : 0).then(r => {
  if (!r) return;
  const v = r.tag_name.replace(/^v/, ''), zip = r.assets.find(a => a.name === 'MineYourBusiness-win64.zip');
  if (zip) $$('.size').forEach(s => s.textContent = `Version ${v} for Windows, ${Math.round(zip.size / 1e6)} MB zip`);
}).catch(() => {});
