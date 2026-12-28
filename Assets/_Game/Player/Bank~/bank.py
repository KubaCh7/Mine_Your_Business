"""Read-only project navigator. Run from any directory inside the checkout."""

import argparse
import re
import subprocess
import sys
import unicodedata
from collections import defaultdict
from pathlib import Path


HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[3]
GAME = "Assets/_Game/"


def git(*args, allowed=(0,)):
    result = subprocess.run(
        ["git", "--no-optional-locks", "-c", "core.quotepath=false", *args],
        cwd=ROOT, capture_output=True, encoding="utf-8", errors="replace",
    )
    if result.returncode not in allowed:
        raise SystemExit(result.stderr.strip() or f"Git: {result.returncode}")
    return result.stdout


def normalize(word):
    word = word.lower().replace("ł", "l")
    return "".join(c for c in unicodedata.normalize("NFD", word) if not unicodedata.combining(c))


def topics():
    rows = {}
    for line in (HERE / "README.md").read_text(encoding="utf-8").splitlines():
        if not line.startswith("| ") or line.startswith("| Temat "):
            continue
        columns = [cell.strip() for cell in line.strip("|").split("|")]
        if len(columns) != 3 or not all(columns) or normalize(columns[0]) in rows:
            raise SystemExit(f"Błędny lub powtórzony wiersz: {line}")
        name, files, hint = columns
        rows[normalize(name)] = (files.split(), hint)
    if not rows:
        raise SystemExit("Brak tematów w README.md")
    return rows


def inventory():
    index = defaultdict(list)
    paths = git("ls-files", "-co", "--exclude-standard", "-z", "--", GAME)
    for path in sorted(set(paths.split("\0"))):
        if not path or path.endswith(".meta") or "~/" in path or not (ROOT / path).is_file():
            continue
        for key in {Path(path).name, path.removeprefix(GAME)}:
            index[key].append(path)
    return index


def resolve(index, name):
    matches = index.get(name.removeprefix(GAME), [])
    if not matches:
        raise ValueError(f"Brak pliku: {name}")
    if len(matches) > 1:
        raise ValueError(f"Wybierz ścieżkę dla {name}: {', '.join(matches)}")
    return matches[0]


def show(items, limit):
    for item in items[:limit]:
        print(item)
    if len(items) > limit:
        print(f"… pominięto {len(items) - limit} z {len(items)}. Użyj --limit {len(items)}.")


def overview(rows, limit):
    branch = git("branch", "--show-current").strip()
    print(branch or "HEAD", "·", git("log", "-1", "--format=%h %s").strip()[:130])
    task = "brak wpisu dla tej gałęzi"
    for doc in sorted((ROOT / "tasks").glob("*.md")):
        title = ""
        for number, line in enumerate(doc.read_text(encoding="utf-8").splitlines(), 1):
            if line.startswith("- ["):
                title = line.replace("**", "")
            if branch and f"Branch: `{branch}`" in line:
                task = f"tasks/{doc.name}:{number} {title}"
    print("Zadanie:", task)
    changes = git("status", "--short", "-uall", "--", GAME, "tasks", "docs").splitlines()
    print("Lokalne zmiany w Assets/_Game, tasks i docs:", len(changes))
    show(changes, limit)
    if git("rev-parse", "--verify", "--quiet", "origin/main", allowed=(0, 1)):
        base = git("merge-base", "origin/main", "HEAD", allowed=(0, 1)).strip()
        if base:
            diff = git("diff", "--name-only", base, "HEAD", "--", GAME, "tasks", "docs")
            files = [p for p in diff.splitlines() if not p.endswith(".meta")]
            if files:
                print("Commity gałęzi od wspólnej bazy z lokalnym origin/main (bez .meta):")
                show(files, limit)
    print("Tematy:", ", ".join(rows))
    print("bank.py <temat lub symbol> | --refs PlayerHealth.cs | --check")


def symbols(name):
    if not re.fullmatch(r"[A-Za-z_]\w*", name):
        raise ValueError("Podaj jeden temat lub identyfikator C#, np. NoiseMade.")
    pattern = re.compile(r"\b(?:Raise)?" + re.escape(name) + r"\b", re.I)
    definition = re.compile(
        r"\b(?:interface|class|enum|struct|event\s+[^;]+)\s+" + name + r"\b"
        r"|^(?:(?:public|private|internal|protected|static|override|virtual|async)\s+)*"
        r"(?!return\b|new\b|throw\b)[\w.<>?\[\]]+\s+" + name + r"\s*\(", re.I,
    )
    subscription = re.compile(r"\b" + name + r"\s*[-+]=", re.I)
    hits = defaultdict(list)
    for path in git("ls-files", "-co", "--exclude-standard", "-z", "--", GAME + "*.cs").split("\0"):
        if not path or "~/" in path or not (ROOT / path).is_file():
            continue
        for n, line in enumerate((ROOT / path).read_text(encoding="utf-8-sig").splitlines(), 1):
            code = line.partition("//")[0].strip()
            if not pattern.search(code):
                continue
            rank = 0 if definition.search(code) else 1 if subscription.search(code) else 2
            hits[path].append((rank, n, code))

    # One row per file. Prefer the declaration or subscription over ordinary uses.
    result = []
    for path, matches in hits.items():
        rank, n, code = min(matches)
        others = [str(line) for _, line, _ in matches if line != n]
        extra = " +" + ",".join(others[:6]) if others else ""
        if len(others) > 6:
            extra += f"… ({len(matches)})"
        raise_call = re.search(r"GameEvents\.Raise\w+", code)
        if raise_call and rank == 2:
            code = raise_call.group() + "(…)"
        elif len(code) > 85:
            code = code[:84] + "…"
        result.append((rank, f"{path}:{n}{extra}  {code}"))
    return [line for _, line in sorted(result)]


def references(index, name):
    path = resolve(index, name)
    meta = ROOT / (path + ".meta")
    if not meta.is_file():
        raise ValueError(f"Brak {path}.meta. Sprawdź import Unity.")
    match = re.search(r"^guid: ([a-f0-9]{32})$", meta.read_text(encoding="utf-8-sig"), re.M)
    if not match:
        raise ValueError(f"Brak GUID w {path}.meta")
    output = git("grep", "--untracked", "-I", "-n", "-F", match[1], "--",
                 "Assets/*.prefab", "Assets/*.unity", "Assets/*.asset", allowed=(0, 1))
    first = {}
    for line in output.splitlines():
        source, number, _ = line.split(":", 2)
        first.setdefault(source, number)
    print(path, "→ pierwsze bezpośrednie odwołanie w każdym pliku")
    return [f"{source}:{number}" for source, number in first.items()]


def main():
    parser = argparse.ArgumentParser(description="Bank wiedzy Mine Your Business")
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("query", nargs="?", help="temat lub symbol C#")
    mode.add_argument("--refs", metavar="PLIK", help="bezpośrednie odwołania Unity")
    mode.add_argument("--check", action="store_true", help="sprawdź wszystkie ścieżki w mapie")
    parser.add_argument("--limit", type=int, default=12, help="liczba wyników (domyślnie 12)")
    args = parser.parse_args()
    if args.limit < 1:
        parser.error("--limit wymaga dodatniej liczby")
    rows = topics()
    if args.check:
        index = inventory()
        names = {name for files, _ in rows.values() for name in files}
        errors = []
        for name in sorted(names):
            try:
                resolve(index, name)
            except ValueError as error:
                errors.append(str(error))
        for link in re.findall(r"\]\((\.[^)]+)\)", (HERE / "README.md").read_text(encoding="utf-8")):
            if not (HERE / link).exists():
                errors.append(f"Brak celu odnośnika: {link}")
        if errors:
            raise SystemExit("\n".join(errors))
        print(f"OK · {len(rows)} tematów · {len(names)} jednoznacznych ścieżek")
    elif args.refs:
        show(references(inventory(), args.refs) or ["Brak odwołań tekstowych."], args.limit)
    elif not args.query:
        overview(rows, args.limit)
    elif normalize(args.query) in rows:
        names, hint = rows[normalize(args.query)]
        print(hint)
        index = inventory()
        show([resolve(index, name) for name in names], args.limit)
    else:
        show(symbols(args.query) or ["Brak trafień w C#. Tematy: " + ", ".join(rows)], args.limit)


if __name__ == "__main__":
    # Windows pipes can default to a legacy code page even in a UTF-8 terminal.
    sys.stdout.reconfigure(encoding="utf-8")
    sys.stderr.reconfigure(encoding="utf-8")
    try:
        main()
    except (ValueError, OSError) as exc:
        raise SystemExit(str(exc)) from None
