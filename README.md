# Mine Your Business

Kooperacyjna gra o górnikach dla 1-4 osób. Kop, uciekaj przed potworem, wyrób normę.
Ekipa: kuba, antek, gabuloza, maks.

> **Kuba:** projekt Unity nie jest jeszcze dodany. Zacznij od [docs/SETUP.md](docs/SETUP.md).
> **Reszta:** poczekajcie, aż Kuba da znać.

## Co zrobić raz, na początku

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

**Mac** (potrzebny [Homebrew](https://brew.sh), wklej w Terminalu):

```bash
brew install git git-lfs gh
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

Najpierw przyjmij zaproszenie do repo od Kuby (przyjdzie mailem). Potem:

```bash
gh auth login
```

Wybierz kolejno: **GitHub.com** > **HTTPS** > **Yes** > **Login with a web browser**. Przepisz kod w przeglądarce.

### 4. Sklonuj repo

Wejdź w terminalu do folderu, w którym trzymasz projekty, i wklej:

```bash
gh repo clone KubaCh7/Mine_Your_Business
```

Nie klonuj do OneDrive, iCloud ani Dropboxa, bo psują projekty Unity.

### 5. Zainstaluj Unity

1. Pobierz [Unity Hub](https://unity.com/download) i zaloguj się.
2. Zainstaluj **dokładnie** wersję zapisaną w `ProjectSettings/ProjectVersion.txt`: Installs > Install Editor. Nie ma jej na liście? Kliknij Archive.
3. Projects > Add > Add project from disk > wybierz folder `Mine_Your_Business`.
4. Otwórz projekt. Za pierwszym razem trwa to kilka minut.

Gdy Unity proponuje zmianę wersji projektu, kliknij anuluj i napisz do Kuby.

### 6. Zainstaluj AI

Wystarczy jedno: [Claude Code](https://code.claude.com/docs/en/quickstart) albo [Codex](https://github.com/openai/codex).

## Codzienna praca

1. Otwórz projekt w Unity.
2. Otwórz terminal w folderze repo i wpisz `claude` albo `codex`.
3. Napisz **zaczynamy**.

Za pierwszym razem AI zapyta, kim jesteś. Potem samo powie, co masz do zrobienia, i pokaże plan. Napisz „ok", jeśli pasuje.

AI samo robi commity i wysyła zmiany. Ty sprawdzasz w Unity, czy działa, i mówisz mu o tym szczerze.

## Trzy zasady

- Pracuj tylko w swojej scenie `Test_`. Sceny `Main` nie ruszaj.
- Pliki przenoś i zmieniaj im nazwy tylko w Unity, nie w folderze.
- Coś się zepsuło? Nie kasuj repo. Napisz do AI, co widzisz, albo do Kuby.

## Co gdzie jest

- `tasks/`: zadania każdej osoby
- `docs/CONTRACTS.md`: jak łączą się systemy
- `AGENTS.md`: zasady dla AI
- `Assets/_Game/`: cała gra
