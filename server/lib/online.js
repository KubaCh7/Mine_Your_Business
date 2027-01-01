// Who has the game open. A list of random numbers of running games with the time each was last heard.
// Every instance keeps its own copy and joins it with the shared one, the later time wins, so a lost write repairs itself.
export const NEXT = 90, GONE = 210_000, PER_HOUSE = 40, MOST = 5000;

export function join(a, b, now) {
  for (const [id, seen] of Object.entries(b ?? {})) if (!a[id] || a[id][0] < seen[0]) a[id] = seen;
  for (const id of Object.keys(a)) if (now - a[id][0] > GONE) delete a[id];
  return a;
}

// seen = [time, house, here]. here 0: the game was closed, kept for a while so that an older copy does not bring it back.
export function beat(all, id, house, here, now) {
  if (!all[id]) {
    const list = Object.values(all);
    if (!here || list.length >= MOST || list.filter(s => s[1] === house).length >= PER_HOUSE) return false;
  }
  all[id] = [now, house, here ? 1 : 0];
  return true;
}

export const count = all => Object.values(all).filter(s => s[2]).length;
