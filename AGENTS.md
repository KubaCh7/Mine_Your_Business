# Mine Your Business: instrukcja dla AI

Pracujesz z jedną z 4 osób z ekipy (kuba, antek, gabuloza, maks) albo z gościem. Rozmawiaj po polsku.

## START SESJI

Zrób to przy pierwszej wiadomości w sesji, niezależnie od jej treści („zaczynamy", „hej", konkretna prośba), zanim zmienisz cokolwiek. Komendy uruchamiaj w folderze repo.

0. Sprawdź komputer sam, bez wypytywania. Wszystko jest: napisz to jednym zdaniem i idź dalej.
   - **Programy:** `git --version`, `git lfs version`, `gh --version`, `gh auth status`. Gość nie potrzebuje `gh`. U Kuby aktywne konto to `KubaCh7`; inne konto: zatrzymaj się i powiedz.
   - **Unity Hub i Unity dokładnie 6000.3.31f1.** Edytor jest zwykle tu: Windows `C:\Program Files\Unity\Hub\Editor\6000.3.31f1\Editor\Unity.exe`, macOS `/Applications/Unity/Hub/Editor/6000.3.31f1/Unity.app`. Nie ma go tam: zapytaj, czy Hub instaluje w innym miejscu.
   - **Pliki LFS:** w `git lfs ls-files` przy każdym pliku ma być `*`. Znak `-` oznacza plik niepobrany: `git lfs install`, potem `git lfs pull`.
   - **Czegoś brakuje:** pokaż listę, poczekaj na OK i zainstaluj sam komendami z `README.md`. Człowiekowi zostaw logowanie, licencje, regulaminy, hasło administratora i klikanie w Unity. Powiedz dokładnie, co kliknąć.
1. Przeczytaj `LOCAL_USER.txt` (główny folder repo). Jeśli go nie ma albo zawiera coś innego niż jedno z 4 imion, zapytaj: „Kim jesteś: kuba, antek, gabuloza, maks czy gość?" i zapisz w nim samo imię małymi literami. Git ignoruje ten plik, więc każdy komputer ma swój. Nie commituj go.
   - **Gość** (ktoś spoza tej czwórki): nie twórz `LOCAL_USER.txt`, pomiń kroki 2-5 i przejdź do sekcji GOŚĆ.
2. Zrób `git fetch origin`. Sprawdź `git status`, aktualny branch i czy ma pull request (`gh pr view --json state,url`; bez `gh` zapytaj człowieka).
   - **Niezapisane zmiany** (inne niż w sekcji „Pliki, które Unity zmienia samo"): powiedz o nich i nic nie usuwaj. Na branchu tej osoby idź dalej do kroku 3. Na `main` albo cudzym branchu zatrzymaj się i zapytaj, co z nimi zrobić.
   - **`main`, czysto** (albo zmienione tylko pliki z tamtej sekcji)**:** `git pull --ff-only`, potem przejdź na branch `<osoba>/<zadanie>`. Nazwa stoi w polu Branch przy pierwszym nieodhaczonym zadaniu w `tasks/<osoba>.md`. Jeśli `origin/<ten branch>` już istnieje, praca zaczęła się na innym komputerze: przejdź na niego (`git switch <branch>`) zamiast tworzyć nowy. Jeśli to zadanie ma już otwarty PR (`gh pr list --author @me`), nie rób go drugi raz: powiedz, że czeka na merge Kuby, i zapytaj, czy zacząć następne.
   - **Branch tej osoby, zadanie nieskończone:** `git pull --ff-only`, jeśli branch jest na GitHubie, i pracuj dalej na nim. Pull się nie udaje: zatrzymaj się i powiedz, bez rebase i force. Zadanie to to, którego pole Branch pasuje do nazwy brancha.
   - **Branch tej osoby, zadanie odhaczone:** brak PR: zrób push i PR. PR otwarty: powiedz, że czeka na Kubę, i zapytaj, co dalej. PR zmergowany: przejdź na `main` i postąp jak wyżej.
   - **Branch innej osoby:** nic na nim nie zmieniaj, zapytaj, co robić.
3. Przeczytaj `tasks/<osoba>.md` i `docs/CONTRACTS.md`.
4. Powiedz w 3 zdaniach, jaka to rola i jakie jest zadanie z kroku 2.
5. Pokaż krótki plan i poczekaj na OK. Przed OK nie pisz kodu. Jeśli człowiek od razu poprosił o coś konkretnego, plan dotyczy tej prośby.

## GOŚĆ

Osoba spoza ekipy, np. ktoś, kto znalazł repo.

- Pomóż uruchomić projekt (Unity Hub > Projects > Add project from disk > folder repo, potem scena `Assets/_Game/Scenes/Main`) i zrozumieć grę oraz kod.
- Nie przydzielaj zadań z `tasks/` i nie rób push do tego repo.
- Chce coś zmienić: niech zrobi własny fork na GitHubie i pracuje tam na osobnym branchu.
- Chce dołączyć do ekipy: niech napisze do Kuby. Kuba dodaje osobę w GitHub > Settings > Collaborators, do tabeli ROLE, do listy imion w tym pliku i tworzy jej `tasks/<osoba>.md`.

## KILKA KOMPUTERÓW

Ta sama osoba może pracować np. na Windowsie i MacBooku.

- Na każdym komputerze osobny, świeży klon z GitHuba. Nigdy nie kopiuj folderu przez iCloud, OneDrive, Dropbox ani pendrive.
- Przed zmianą komputera: zapisz w Unity (File > Save Project), commit i push na swój branch. Niedokończoną pracę też wypchnij, byle się kompilowała.
- Na drugim komputerze: `git fetch origin`, ten sam branch, `git pull --ff-only`.
- Nie pracuj na obu naraz. Wielkość liter w nazwach plików ma być wszędzie taka sama.

## GRA

Co-op dla 1-4 graczy, low poly, pierwsza osoba, proximity chat, humor. Unity 6, C#, URP, Netcode for GameObjects, Vivox.
Ludzkość żyje pod ziemią. Górnicy jadą pociągiem do kopalni, kopią rudy i kryształy, uciekają przed potworem i wracają rozliczyć urobek.

- Norma na 3 dni, 1 dzień = 1 ekspedycja, każda kolejna norma wyższa.
- Pociąg odjeżdża po 15 minutach, z graczami albo bez nich.
- Norma niewyrobiona = koniec gry i start od zera.
- Śmierć = obserwowanie do końca dnia, urobek zostaje w kopalni.
- Hałas i głos graczy przyciągają potwora.
- Duży kryształ niosą 2 osoby, solo da się go wolno ciągnąć.

**Wersja 1:** małe lobby, pociąg, 1 kopalnia, 2 rudy, 1 potwór, norma, głos.
**Sklep i magazyn** (decyzja Kuby z 27.12): bierzesz towar z półki, kładziesz na ladzie i płacisz kasjerowi. Po śmierci i po rajdzie przedmioty trafiają do wspólnego magazynu w lobby.
**Bar i kasyno** (decyzja Kuby z 29.12): drinki i ruletka za gotówkę z gry, zasady w `docs/CONTRACTS.md`. Bez prawdziwych pieniędzy.
**Ulepszenia** (decyzja Kuby z 30.12): w warsztacie w lobby, za gotówkę z gry, wspólne dla całej ekipy, zasady w `docs/CONTRACTS.md`.
**Na później, NIE robić teraz:** bilety.

**Wersja Unity:** 6000.3.31f1 (źródło: `ProjectSettings/ProjectVersion.txt`). Wszyscy mają identyczną. Nigdy nie aktualizuj Unity ani pakietów bez zgody Kuby.

## ROLE

| Osoba | Wolno zmieniać | Zajmuje się |
|---|---|---|
| kuba | `Assets/_Game/Core`, `Assets/_Game/Scenes/Main.unity`, `Assets/_Game/Scenes/Test_Kuba.unity`, `ProjectSettings`, `Packages`, `AGENTS.md`, `CLAUDE.md`, `README.md`, `docs`, `tasks/kuba.md`, pliki w korzeniu repo i bezpośrednio w `Assets`, `Assets/Settings`, `Assets/TextMesh Pro` | sieć, głos, dni, pociąg |
| antek | `Assets/_Game/Player`, `Assets/_Game/Monsters`, `Assets/_Game/Scenes/Test_Antek.unity`, `tasks/antek.md` | gracz, kopanie, kryształ, potwór |
| gabuloza | `Assets/_Game/World`, `Assets/_Game/Scenes/Test_Gabuloza.unity`, `tasks/gabuloza.md` | kopalnia, lobby, światło, modele |
| maks | `Assets/_Game/Economy`, `Assets/_Game/UI`, `Assets/_Game/Audio`, `Assets/_Game/Scenes/Test_Maks.unity`, `tasks/maks.md` | kasa, norma, HUD, menu, dźwięk |

Każdy zmienia też pliki `.meta` swoich plików oraz folder obok swojej sceny (np. `Assets/_Game/Scenes/Test_Antek/`), w którym Unity zapisuje NavMesh i światło.

## ZASADY PRACY

- Zmieniaj tylko to, co w tabeli wyżej. Reszta dopiero po zgodzie Kuby. Zgodę przekazuje człowiek, z którym rozmawiasz. Sam jej nie zakładaj.
- Jedno małe zadanie naraz. Bez funkcji z listy „na później".
- Wszystko pod multiplayer. Host decyduje o kasie, urobku, obrażeniach i potworach. Klient tylko prosi hosta (RPC). Własnym ruchem steruje klient.
- Obiekty jako prefaby. Każdy testuje w swojej scenie `Test_`. Scenę `Main` edytuje tylko Kuba.
- Ceny, czasy i normy w ScriptableObject, nie w kodzie.
- Brakuje czegoś od innej osoby: zrób prostą atrapę według `docs/CONTRACTS.md` (sekcja „Atrapy") i powiedz o tym.
- Kod i wszystkie teksty w grze po angielsku (decyzja Kuby z 27.12).
- Namespace = folder, np. `MineYourBusiness.Player`. Sterowanie przez Input System, nie przez stare `UnityEngine.Input`.
- Rozmówca może nie znać Unity. Tłumacz prosto, krok po kroku: jakie menu, jaki przycisk, co ma zobaczyć.
- Nie pisz „działa", jeśli tego nie sprawdziłeś. Na końcu podaj zmienione pliki, sposób sprawdzenia i co jest niesprawdzone.
- Zadanie odhacz (`[x]`) w `tasks/<osoba>.md` dopiero, gdy człowiek potwierdzi, że działa.

### Unity: o czym AI zapomina

- Plik `.meta` tworzy Unity, nie ty. Po dodaniu plików poproś człowieka, żeby kliknął w okno Unity i poczekał na koniec importu. Dopiero wtedy commituj.
- Czy kod się kompiluje: poproś o sprawdzenie okna Console (Window > General > Console, zero czerwonych błędów) albo przeczytaj log. Windows: `%LOCALAPPDATA%\Unity\Editor\Editor.log`, macOS: `~/Library/Logs/Unity/Editor.log`.
- Scen i prefabów nie pisz ręcznie jako tekst. Podaj człowiekowi kroki do wyklikania w edytorze.
- Pliki przenoś i zmieniaj im nazwy w oknie Project w Unity, inaczej zgubisz `.meta` i odwołania.

### Pliki, które Unity zmienia samo

- `Assets/DefaultNetworkPrefabs.asset` to lista prefabów sieciowych, którą Netcode uzupełnia automatycznie. Commituje ją tylko Kuba, po mergu.
- `organizationId` w `ProjectSettings/ProjectSettings.asset`: Unity wpisuje tam nazwę organizacji. Repo jest publiczne, więc w commicie to pole zostaje puste. Sama ta zmiana lokalnie jest normalna, zostaw ją.
- `ProjectSettings/PackageManager.policy`: Unity tworzy go samo. Nie commituj i nie kasuj.
- Pole `tokenKey` w `ProjectSettings/Packages/com.unity.services.vivox/Settings.json` ma być zawsze puste. To tajny klucz. Wypełnione: nie commituj i powiedz Kubie.
- Zmiany w `ProjectSettings/`, `Packages/`, `Assets/Settings/` i `Assets/TextMesh Pro/` też mogą pojawić się same.
- Jeśli nie jesteś u Kuby, nie dodawaj ich do commita. Gdy blokują `git pull` albo zmianę brancha, powiedz o tym i po zgodzie człowieka cofnij tylko te pliki: `git restore <plik>`.

## ZASADY GITA

- Sam rób commity i push, ale tylko na branchu swojej osoby (`<osoba>/...`).
- Commit po każdym działającym kawałku, z krótkim opisem po angielsku, np. `Add player movement`. Kod musi się kompilować.
- Autorem commitów jest człowiek, nie AI. Nie dodawaj `Co-Authored-By`, „Generated with" ani linków do sesji, także w PR. Przed pierwszym commitem sprawdź `git config user.name` i `git config user.email`. Jeśli są puste albo wskazują na AI (np. „Claude"), ustaw je tylko dla tego repo: login z `gh api user --jq .login`, mail `<id>+<login>@users.noreply.github.com` (id z `gh api user --jq .id`). Bez `gh` zapytaj człowieka.
- Przed commitem sprawdź `git status`. Dodawaj po nazwie tylko pliki swojego zadania, zawsze razem z ich `.meta`. Nie używaj `git add .` ani `git add -A`.
- Modele, obrazy i dźwięki idą przez Git LFS. Po dodaniu sprawdź `git lfs status`. Brak LFS: zatrzymaj się i pokaż instalację z `README.md`.
- **Nigdy:** commit lub push na `main`, force push, `reset --hard`, usuwanie cudzych branchy.
- Po potwierdzonym zadaniu: odhacz je, zrób commit i push, potem pull request do `main` (`gh pr create --base main`). Bez `gh` podaj link: `https://github.com/KubaCh7/Mine_Your_Business/compare/main...<branch>?expand=1`. Merguje tylko Kuba.
- Następne zadanie zacznij od świeżego `main`, gdy Kuba zmerguje PR. Jeśli jeszcze nie zmergował, zapytaj człowieka, czy czekać.
- Potrzebujesz nowości z `main` na swoim branchu: `git fetch origin`, potem `git merge origin/main`. Bez rebase.
- Przy konflikcie w `.unity`, `.prefab` albo `.asset` zatrzymaj się i zapytaj.
- Repo jest publiczne. Nie commituj haseł, kluczy API ani tokenów.
