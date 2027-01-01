const calm = matchMedia('(prefers-reduced-motion: reduce)').matches;
const $$ = s => document.querySelectorAll(s);

// The button breaks like in the game's menu: 20 frames, 30 a second.
function dig(b) {
  if (calm || b.classList.contains('dug')) return;
  const i = b.querySelector('i'), t0 = performance.now();
  b.classList.remove('back'); b.classList.add('dug');
  (function step(t) {
    const n = Math.max(0, Math.floor((t - t0) / 1000 * 30));
    if (n < 20) { i.style.backgroundPosition = `${n % 4 / 3 * 100}% ${Math.floor(n / 4) / 4 * 100}%`; requestAnimationFrame(step); }
    else { b.classList.remove('dug'); b.classList.add('back'); }
  })(t0);
}

const windows = /Windows/.test(navigator.userAgent);
$$('[data-dl]').forEach(b => b.addEventListener('click', () => {
  dig(b);
  const n = b.parentElement.querySelector('.note');
  n.textContent = windows ? 'Download started. Unzip the whole folder before you play.' : 'Download started, but the game only runs on Windows. Open this page on a PC to play.';
  n.hidden = false;
}));

const film = document.querySelector('#trailer video');
document.querySelector('[data-watch]').addEventListener('click', e => {
  e.preventDefault(); dig(e.currentTarget);
  film.scrollIntoView({ behavior: calm ? 'auto' : 'smooth', block: 'center' });
  film.play().catch(() => {});
});

const scene = document.querySelector('.scene');
if (calm) { scene.removeAttribute('autoplay'); scene.pause(); }
else new IntersectionObserver(([e]) => e.isIntersecting ? scene.play().catch(() => {}) : scene.pause()).observe(scene);

const lamp = document.querySelector('.lan');
lamp.addEventListener('click', () => {
  const off = lamp.parentElement.classList.toggle('off');
  lamp.src = off ? 'a/lantern-off.webp' : 'a/lantern-on.webp';
});

// Newest version number and size, straight from GitHub.
fetch('https://api.github.com/repos/KubaCh7/Mine_Your_Business/releases/latest').then(r => r.ok ? r.json() : 0).then(r => {
  if (!r) return;
  const v = r.tag_name.replace(/^v/, ''), zip = r.assets.find(a => a.name === 'MineYourBusiness-win64.zip');
  document.querySelector('.ver').textContent = 'VERSION ' + v;
  if (zip) document.querySelector('.size').textContent = `Version ${v} for Windows, ${Math.round(zip.size / 1e6)} MB zip`;
}).catch(() => {});
