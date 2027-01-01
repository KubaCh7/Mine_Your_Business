const $ = s => document.querySelector(s);

// One click plays the trailer with sound. Without scripts the normal controls would be missing, so they are added here.
const screen_ = $('.screen'), film = $('.screen video');
$('.go').addEventListener('click', () => {
  film.controls = true;
  film.play().catch(() => {});
  screen_.classList.add('on'); film.focus({ preventScroll: true });
});
film.addEventListener('ended', () => { film.controls = false; film.load(); screen_.classList.remove('on'); });
