# Mine Your Business

## [⬇ Pobierz instalator na Windows](https://github.com/KubaCh7/Mine_Your_Business/releases/latest/download/MineYourBusiness-Setup.exe)

Uruchom plik i kliknij INSTALL. Pobierze najnowszą wersję (ok. 100 MB), a gra pojawi się w wyszukiwarce Windows. Gdy Windows ostrzeże przed nieznaną aplikacją: „Więcej informacji", potem „Uruchom mimo to".

Bez instalacji: [zip z grą](https://github.com/KubaCh7/Mine_Your_Business/releases/latest/download/MineYourBusiness-win64.zip), rozpakuj cały i uruchom `MineYourBusiness.exe`. Opis i starsze wersje: [Releases](https://github.com/KubaCh7/Mine_Your_Business/releases).

Kooperacyjna gra o górnikach dla 1-4 osób. Kop, uciekaj przed potworem, wyrób normę.
Ekipa: kuba, antek, gabuloza, maks.

## Najszybciej: wklej to do AI

Potrzebujesz [Claude Code](https://code.claude.com/docs/en/quickstart) albo [Codex](https://github.com/openai/codex). Uruchom go w folderze, w którym trzymasz projekty (nie w OneDrive, iCloud ani Dropboxie), i wklej:

```text
Sklonuj https://github.com/KubaCh7/Mine_Your_Business.git (jeśli nie mam gita, najpierw pomóż mi go zainstalować), wejdź do folderu Mine_Your_Business, przeczytaj AGENTS.md i prowadź mnie dalej według niego.
```

AI sprawdzi komputer, doinstaluje, czego brakuje, i powie, co kliknąć. Nie jesteś z ekipy? Też zadziała, napisz mu, że jesteś gościem.

## Ręcznie, raz na każdym komputerze

### 1. Zainstaluj programy

**Windows** (otwórz PowerShell i wklej po kolei):

```powershell
winget install Git.Git
```
```powershell
winget install GitHub.GitLFS
```
```powershell
winget install GitHub.cli
```
```powershell
winget install Unity.UnityHub
```

**Mac** (potrzebny [Homebrew](https://brew.sh), wklej w Terminalu):

```bash
brew install git git-lfs gh
```
```bash
brew install --cask unity-hub
```

Zamknij i otwórz terminal na nowo. Potem na każdym systemie:

```bash
git lfs install
```

### 2. Przedstaw się Gitowi

Repo jest publiczne, więc ten mail będzie widoczny w commitach. Możesz użyć adresu `noreply` z GitHub > Settings > Emails.

```bash
git config --global user.name "Twoje imię"
```
```bash
git config --global user.email "twoj@mail.com"
```

### 3. Zaloguj się do GitHuba

Gość pomija ten krok. Ekipa: najpierw przyjmij zaproszenie do repo od Kuby (przyjdzie mailem). Potem:

```bash
gh auth login
```

Wybierz kolejno: **GitHub.com** > **HTTPS** > **Yes** > **Login with a web browser**. Przepisz kod w przeglądarce.

### 4. Sklonuj repo

Wejdź w terminalu do folderu, w którym trzymasz projekty, i wklej:

```bash
git clone https://github.com/KubaCh7/Mine_Your_Business.git
```

Nie klonuj do OneDrive, iCloud ani Dropboxa, bo psują projekty Unity.

### 5. Zainstaluj Unity

1. Otwórz Unity Hub (nie masz: [pobierz](https://unity.com/download)), zaloguj się i włącz darmową licencję Personal.
2. Zainstaluj **dokładnie** wersję **6000.3.31f1**: otwórz w przeglądarce adres `unityhub://6000.3.31f1/52445af23368` i potwierdź w Hubie. Dodatkowe moduły nie są potrzebne.
3. Projects > Add > Add project from disk > wybierz folder `Mine_Your_Business`.
4. Otwórz projekt. Za pierwszym razem trwa to kilka minut.

Gdy Unity proponuje zmianę wersji projektu, kliknij anuluj i napisz do Kuby.

### 6. Zainstaluj AI

Wystarczy jedno: [Claude Code](https://code.claude.com/docs/en/quickstart) albo [Codex](https://github.com/openai/codex).

## Codzienna praca

1. Otwórz projekt w Unity.
2. Otwórz terminal w folderze repo i wpisz `claude` albo `codex`.
3. Napisz **zaczynamy** albo od razu, czego potrzebujesz.

Za pierwszym razem AI zapyta, kim jesteś. Potem samo powie, co masz do zrobienia, i pokaże plan. Napisz „ok", jeśli pasuje.

AI samo robi commity i wysyła zmiany. Ty sprawdzasz w Unity, czy działa, i mówisz mu o tym szczerze.

Pracujesz na dwóch komputerach? Przed zmianą powiedz AI „wypchnij zmiany", a na drugim napisz „zaczynamy".

## Trzy zasady

- Pracuj tylko w swojej scenie `Test_`. Sceny `Main` nie ruszaj.
- Pliki przenoś i zmieniaj im nazwy tylko w Unity, nie w folderze.
- Coś się zepsuło? Nie kasuj repo. Napisz do AI, co widzisz, albo do Kuby.

## Co gdzie jest

- `tasks/`: zadania każdej osoby
- `docs/CONTRACTS.md`: jak łączą się systemy
- `AGENTS.md`: zasady dla AI
- `docs/SETUP.md`: stan setupu i to, co zostało Kubie
- `Assets/_Game/`: cała gra
