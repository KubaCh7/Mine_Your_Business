#!/bin/bash
# Starts the signed game on this Mac and lets it test itself. start.sh <the .app> <folder with the zip> <folder for logs and pictures>
# Each run writes "END errors N" at the end of its host.txt and client.txt, see NetSmoke.cs.
set -u
mkdir -p "$3"; out=$(cd "$3" && pwd); zip="$(cd "$2" && pwd)/MineYourBusiness-mac.zip"
home=$(mktemp -d); app="$home/Mine Your Business.app"; ditto "$1" "$app"
window="-screen-fullscreen 0 -screen-width 1280 -screen-height 720"
bad=0
bin() { echo "$app/Contents/MacOS/$(ls "$app/Contents/MacOS" | head -1)"; }
game() { # name, role, then the arguments of the game
  local dir="$out/$1" role=$2; shift 2; mkdir -p "$dir"
  "$(bin)" $window -netsmoke "$role" -out "$dir" -shots "$dir/shots" -logFile "$dir/$role.log" "$@" &
}
ends() { # file, seconds
  for _ in $(seq "$2"); do grep -q "^.*END errors" "$1" 2>/dev/null && break; sleep 1; done
  echo "== $1"; grep -E "FAIL|END errors" "$1" || echo "no end"
  grep -q "END errors 0" "$1" 2>/dev/null || bad=1
}
done_with() { sleep 5; pkill -f "$app/Contents/MacOS" ; sleep 2; }

game menu host -menu -gfx medium; sleep 5; game menu client -menu -gfx medium
ends "$out/menu/host.txt" 400; ends "$out/menu/client.txt" 60; done_with
game day host -day -nomonster -shift 60 -fps 30 -gfx medium
sleep 5
game day client -day -nomonster -shift 60 -fps 30 -gfx medium
ends "$out/day/host.txt" 900; ends "$out/day/client.txt" 120; done_with
# UPDATE, with the very zip of the release. The last run, because it replaces the game.
game update host -update -updatezip "$zip"; ends "$out/update/host.txt" 300; ends "$out/update/client.txt" 180; done_with

echo "== Errors in the logs"
grep -hiE "shader.*(error|not supported)|Metal: .*error|Exception|DllNotFound" -r "$out" --include='*.log' | sort | uniq -c | sort -rn | head -40
echo "== The first exceptions, with where they came from"
for log in $(find "$out" -name '*.log'); do
  n=$(grep -nm1 Exception "$log" | cut -d: -f1); [ -n "$n" ] && { echo "-- $log"; sed -n "$((n > 15 ? n - 15 : 1)),$((n + 25))p" "$log"; }
done
echo "== The end of the menu run"; tail -n 25 "$out"/menu/*.txt
exit $bad
