# Dokończenie setupu (tylko Kuba, raz)

W repo są zasady i foldery, ale nie ma jeszcze projektu Unity. Ekipa niech nie klonuje, dopóki to nie jest gotowe.

## Część A: klika Kuba

**1. Projekt**
1. Zainstaluj Git, Git LFS i GitHub CLI według `README.md`, sklonuj repo.
2. Unity Hub > Installs > Install Editor > najnowsze Unity **6.3 LTS**.
3. Unity Hub > Projects > New project > szablon **Universal 3D** > nazwa `MineYourBusiness`, lokalizacja **poza** sklonowanym repo. Jeśli jest opcja połączenia z Unity Cloud, włącz ją. Create project.
4. Gdy projekt się otworzy, zamknij Unity.
5. Skopiuj do sklonowanego repo tylko foldery `Assets`, `Packages` i `ProjectSettings`. `Assets` połącz z istniejącym, niczego nie zastępuj. **Nie kopiuj `Library`.**
6. Unity Hub > Projects > Add > Add project from disk > wybierz folder repo i otwórz. Stary projekt z punktu 3 możesz później usunąć.

**2. Pakiety**
Window > Package Management > Package Manager > **Unity Registry**. Wyszukaj i kliknij Install:
- **Netcode for GameObjects**, wersja 2.x (3.x wymaga Unity 6.7). Gdy nie ma go na liście: + > Install package by name > `com.unity.netcode.gameobjects`
- **Vivox** (`com.unity.services.vivox`): głos
- **Multiplayer Services** (`com.unity.services.multiplayer`): dołączanie kodem przez internet
- **Multiplayer Play Mode** (`com.unity.multiplayer.playmode`): test kilku graczy na jednym komputerze
- **AI Navigation** (`com.unity.ai.navigation`): chodzenie potwora, może być już zainstalowane

**3. Vivox**
1. Edit > Project Settings > Services: połącz projekt z Unity Cloud, jeśli jeszcze nie jest.
2. Na https://cloud.unity.com otwórz projekt > Development > Products > **Vivox Voice and Text Chat** i przejdź onboarding.
3. W Unity: Edit > Project Settings > Services > Vivox, sprawdź, czy dane się pobrały. Nie włączaj trybu testowego i nie wpisuj ręcznie tajnego klucza. Repo jest publiczne.

**4. Ustawienia**
1. Edit > Project Settings > Player > Product Name: `Mine Your Business`.
2. Edit > Project Settings > Editor > Asset Serialization > Mode: **Force Text**.
3. Edit > Project Settings > Version Control > Mode: **Visible Meta Files**.
4. Window > TextMeshPro > Import TMP Essential Resources > Import.

**5. Sceny**
Powtórz 5 razy: File > New Scene > Basic (URP) > Create, potem Ctrl+S (Cmd+S na Macu) i zapisz w `Assets/_Game/Scenes` jako:
`Main`, `Test_Kuba`, `Test_Antek`, `Test_Gabuloza`, `Test_Maks`

Potem File > Build Profiles > Scene List: dodaj wszystkie 5 scen, `Main` jako pierwszą, resztę usuń. Bez tego drugi gracz nie dołączy w scenie testowej.
Na końcu File > Save Project, otwórz AI w folderze repo i napisz „dokończ setup".

## Część B: robi AI, gdy Kuba napisze „dokończ setup"

To jedyny moment, w którym wolno pushować na `main`.

1. Sprawdź, że istnieją: `ProjectSettings/ProjectVersion.txt`, 5 scen i 5 pakietów w `Packages/manifest.json` (Netcode w wersji 2.x). Jeśli czegoś brakuje, powiedz, co dokładnie kliknąć.
2. Sprawdź `git lfs version` i uruchom `git lfs install`.
3. Sprawdź, że `git status` nie pokazuje `Library`, `Temp`, `Logs` ani `UserSettings`.
4. Przeszukaj `ProjectSettings` pod kątem tajnych kluczy (`key`, `secret`, `token`). Gdy coś znajdziesz, zatrzymaj się i pokaż Kubie, w którym pliku to jest.
5. Sprawdź, że każdy plik i folder w `Assets` ma `.meta`, także foldery w `Assets/_Game`.
6. W `AGENTS.md` wpisz wersję Unity w miejsce „DO UZUPEŁNIENIA". Z `README.md` usuń ramkę „projekt Unity nie jest jeszcze dodany".
7. Pokaż Kubie listę plików i poczekaj na OK. Potem commit `Add Unity project` i push na `main`.
8. Sprawdź `git lfs ls-files` (szablon może nie mieć żadnych plików LFS, to nie błąd).

## Część C: Kuba, przed zaproszeniem ekipy

1. **Ochrona main.** GitHub > repo > Settings > Rules > Rulesets > New ruleset > New branch ruleset:
   - Enforcement status: **Active**
   - Bypass list > Add bypass > **Repository admin**, tryb **For pull requests only**
   - Target branches > Add target > **Include default branch**
   - Zaznacz: **Restrict updates**, **Restrict deletions**, **Require a pull request before merging** (Required approvals: 0), **Block force pushes**
   - Create. Od tej chwili nikt nie wrzuci nic prosto na `main`, a mergować może tylko admin repo, czyli Kuba.
2. **Kontrakty.** Otwórz AI, napisz „zaczynamy" i zrób zadanie 0 z `tasks/kuba.md`. Zmerguj PR.
3. **Ekipa.** Settings > Collaborators > Add people: antek, gabuloza, maks. Rola Write, nie Admin. Napisz im, że mogą klonować.
