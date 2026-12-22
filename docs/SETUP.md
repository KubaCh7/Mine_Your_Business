# Setup projektu (dotyczy Kuby)

Nowy komputer albo nowa osoba w ekipie? To nie tutaj: zobacz `README.md`.

## Część A: Unity (zrobione, nie powtarzaj)

- [x] Projekt otwarty w 6000.3.31f1, kompiluje się bez błędów.
- [x] Projekt połączony z Unity Cloud (`cloudProjectId` w `ProjectSettings/ProjectSettings.asset`).
- [x] Vivox włączony, tryb testowy wyłączony. Tajnego klucza nie ma w repo i ma go nie być.

## Część B: pliki w repo (zrobione, nie powtarzaj)

- [x] `Packages/packages-lock.json` i ustawienia zapisane przez Unity są w repo.
- [x] Instrukcje dla AI i nowych osób w `AGENTS.md` i `README.md`.

## Część C: Kuba na GitHubie

1. **Ochrona main.** Sprawdź Settings > Rules > Rulesets. Jeśli nie ma tam `Protect main`, kliknij New ruleset > New branch ruleset:
   - Enforcement status: **Active**
   - Bypass list > Add bypass > **Repository admin**, tryb **For pull requests only**
   - Target branches > Add target > **Include default branch**
   - Zaznacz: **Restrict updates**, **Restrict deletions**, **Require a pull request before merging** (Required approvals: 0), **Block force pushes**
2. **Merge** pull requesta z brancha `kuba/finish-setup`. GitHub może poprosić o zaznaczenie, że omijasz reguły. To normalne: tylko ty, jako admin, możesz mergować.
3. **Ekipa:** Settings > Collaborators, wszyscy mają mieć przyjęte zaproszenie i rolę Write. Napisz im, że mogą klonować.
4. **Szybki test:** otwórz `Assets/_Game/Scenes/Main` i wciśnij Play. Masz zobaczyć puste niebo i zero czerwonych błędów.
   Wyjątek: `Exceeded budget for maximum input event throughput` to za dużo danych z podłączonego kontrolera, np. kierownicy. Kliknij Clear albo odłącz sprzęt.
