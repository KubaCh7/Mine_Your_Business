# Dokończenie setupu (tylko Kuba, raz)

Projekt Unity jest już w repo: szablon URP, pakiety, 5 scen, TextMesh Pro i kod kontraktów.
Został złożony z oficjalnych plików Unity bez uruchamiania edytora, więc **trzeba go raz otworzyć i sprawdzić**. Ekipa czeka, aż to zrobisz.

## Część A: klika Kuba

**1. Otwarcie projektu**
1. Zainstaluj programy i sklonuj repo według `README.md` (kroki 1-4).
2. Unity Hub > Projects > Add > Add project from disk > wybierz folder repo.
3. Kliknij projekt. Hub zaproponuje instalację brakującej wersji **6000.3.31f1**. Zgódź się. Nie wybieraj innej.
4. Otwórz projekt. Pierwszy raz trwa kilka minut.
5. Window > General > Console. Czerwone błędy? Skopiuj je do AI i nie idź dalej.
6. W oknie Project otwórz `Assets/_Game/Scenes/Main` i wciśnij Play. Masz zobaczyć puste niebo i zero czerwonych błędów.

**2. Vivox (głos)**
1. Edit > Project Settings > Services: połącz projekt z Unity Cloud (wybierz organizację i utwórz nowy projekt).
2. Na https://cloud.unity.com otwórz ten projekt > Development > Products > **Vivox Voice and Text Chat** i przejdź onboarding.
3. W Unity: Edit > Project Settings > Services > Vivox, sprawdź, czy dane się pobrały. Nie włączaj trybu testowego i nie wpisuj ręcznie tajnego klucza. Repo jest publiczne.

Na końcu File > Save Project, otwórz AI w folderze repo i napisz „dokończ setup".

## Część B: robi AI, gdy Kuba napisze „dokończ setup"

1. Zapytaj, czy Console nie ma czerwonych błędów i czy `Main` odpala się w Play. Jeśli nie, najpierw napraw to.
2. Uruchom `git lfs install`. Sprawdź, że `git status` nie pokazuje `Library`, `Temp`, `Logs` ani `UserSettings`.
3. Sprawdź, że istnieje `Packages/packages-lock.json`, a `ProjectSettings/ProjectSettings.asset` ma wypełnione `cloudProjectId`. Bez tego nie zadziała głos ani dołączanie kodem.
4. Przejrzyj `git diff`. Zmiany, które Unity dopisało samo w `ProjectSettings`, `Packages`, `Assets/Settings` i `.meta`, są normalne. Zatrzymaj się, jeśli widzisz skasowane pliki albo tajny klucz (`key`, `secret`, `token`).
5. Odhacz zadanie 0 w `tasks/kuba.md`, z `README.md` usuń ramkę dla Kuby i reszty.
6. Utwórz branch `kuba/finish-setup`, pokaż listę plików i poczekaj na OK. Commit `Finish Unity setup` (koniecznie z `packages-lock.json`), push i pull request.

## Część C: Kuba na GitHubie

1. **Ochrona main.** Sprawdź Settings > Rules > Rulesets. Jeśli nie ma tam `Protect main`, kliknij New ruleset > New branch ruleset:
   - Enforcement status: **Active**
   - Bypass list > Add bypass > **Repository admin**, tryb **For pull requests only**
   - Target branches > Add target > **Include default branch**
   - Zaznacz: **Restrict updates**, **Restrict deletions**, **Require a pull request before merging** (Required approvals: 0), **Block force pushes**
2. **Merge** pull requesta z części B. GitHub może poprosić o zaznaczenie, że omijasz reguły. To normalne: tylko ty, jako admin, możesz mergować.
3. **Ekipa:** Settings > Collaborators, wszyscy mają mieć przyjęte zaproszenie i rolę Write. Napisz im, że mogą klonować.
