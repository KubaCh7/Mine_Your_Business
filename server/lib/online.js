// Who has the game open. A list of random numbers of running games with the time each was last heard.
// Every instance keeps its own copy and joins it with the shared one, the later time wins, so a lost write repairs itself.
export const NEXT = 90, GONE = 210_000, PER_HOUSE = 40, MOST = 5000;

export function join(a, b, now) {
  for (const [id, seen] of Object.entries(b ?? {})) if (!a[id] || a[id][0] < seen[0]) a[id] = seen;
  for (const id of Object.keys(a)) if (now - a[id][0] > GONE) delete a[id];
  return a;
}

// seen = [time, house]. A closed game just stops calling and drops out after GONE.
export function beat(all, id, house, now) {
  if (!all[id]) {
    const list = Object.values(all);
    if (list.length >= MOST || list.filter(s => s[1] === house).length >= PER_HOUSE) return false;
  }
  all[id] = [now, house];
  return true;
}

export const count = all => Object.keys(all).length;
