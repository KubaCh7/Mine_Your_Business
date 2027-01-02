# Instalator na Windowsa

`MineYourBusiness-Setup.exe` pobiera z GitHuba najnowsze wydanie (Latest, `MineYourBusiness-win64.zip`), sprawdza sumę sha256 i instaluje grę w `%LOCALAPPDATA%\Programs\Mine Your Business`, bez administratora. Dodaje grę do menu Start (stąd wyszukiwarka Windows), skrót na pulpicie i odinstalowanie w ustawieniach Windows. Zapisy i ustawienia gracza leżą gdzie indziej i zawsze zostają.

- Nie ma w nim gry, więc **nie trzeba go budować przy każdym wydaniu**. Ten sam plik dokłada się do każdego wydania obok zipa. Wtedy `https://github.com/KubaCh7/Mine_Your_Business/releases/latest/download/MineYourBusiness-Setup.exe` zawsze działa.
- Przycisk UPDATE w grze działa też w zainstalowanej grze. Oba używają `Assets/_Game/Core/Update/UpdateFiles.cs`.
- Budowanie (.NET SDK 8): `dotnet build installer -c Release`, wynik w `installer/bin`. Gotowego exe nie commituj.
- Test: `test.ps1` naprawdę instaluje i usuwa grę. Puszcza go GitHub Actions (`.github/workflows/installer.yml`), nie uruchamiaj go na swoim komputerze.
- `/quiet` instaluje bez okna, `/uninstall` usuwa.
- Plik nie ma płatnego podpisu, więc SmartScreen może pokazać ostrzeżenie: More info > Run anyway.
- Czcionki: Bungee i Barlow, licencja SIL OFL 1.1.
