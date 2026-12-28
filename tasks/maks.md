# Zadania: maks

Rola: kasa, norma, interfejs i dźwięk.
Foldery: `Assets/_Game/Economy`, `Assets/_Game/UI`, `Assets/_Game/Audio`, scena `Test_Maks`.

- [ ] **1. Oddanie rudy dodaje kasę do normy**
  - Branch: `maks/quota`
  - Cel: ruda położona w strefie znika i dodaje swoją wartość do normy.
  - Pliki: `Economy/Scripts/DeliveryZone.cs`, `Economy/Scripts/QuotaManager.cs` (implementuje `IQuotaState`), `Economy/Scripts/OreType.cs`, `Economy/Data/` (2 rudy, kryształ, `QuotaSettings.asset`), `Economy/Prefabs/DeliveryZone.prefab`, `Economy/Prefabs/QuotaManager.prefab`, atrapa rudy w `Economy/Fakes`. Bez `NetworkManager.prefab` od Kuby zrób atrapę według `docs/CONTRACTS.md`
  - Gotowe, gdy: liczy tylko host, każda ruda liczy się raz, kwotę widzą wszyscy, a po 3. dniu leci `QuotaMet` (i wyższa norma) albo `RunFailed`.
  - Sprawdź w Unity: w `Test_Maks` wciśnij Play i wrzuć atrapę rudy do strefy. `Earned` rośnie o cenę z `OreType`. Potem zasymuluj koniec 3. dnia raz z wyrobioną normą, raz bez.

- [ ] **2. HUD: norma, dzień, czas**
  - Branch: `maks/hud`
  - Cel: gracz zawsze widzi, ile brakuje do normy, który jest dzień i ile zostało do odjazdu.
  - Pliki: `UI/Scripts/HudView.cs`, `UI/Prefabs/Hud.prefab`, `UI/Fakes/FakeDayState.cs`
  - Gotowe, gdy: dane pochodzą z `GameServices`, czas ma format 9:59, polskie znaki się wyświetlają, a HUD wygląda dobrze w 16:9 i 16:10.
  - Sprawdź w Unity: w `Test_Maks` wciśnij Play, zmień wartości w atrapie i patrz, czy HUD nadąża. W oknie Game przełącz proporcje.

- [ ] **3. Menu i dołączanie do gry**
  - Branch: `maks/main-menu`
  - Cel: przyciski „Hostuj", „Dołącz" i „Wyjdź" oraz pole na kod.
  - Pliki: `UI/Scripts/MainMenuView.cs`, `UI/Prefabs/MainMenu.prefab`
  - Gotowe, gdy: menu używa `GameServices.Connection`, host widzi kod do skopiowania, a zły kod pokazuje błąd po angielsku zamiast zawieszać grę.
  - Sprawdź w Unity: najpierw z atrapą połączenia w `Test_Maks`. Gdy Kuba skończy zadanie 1, w dwóch instancjach (Window > Play Mode > Scenarios): jedna hostuje, druga wpisuje kod.

- [ ] **4. Dźwięki**
  - Branch: `maks/sounds`
  - Cel: dźwięk dla każdej pozycji `SoundId` z `docs/CONTRACTS.md`, słyszalny z miejsca, w którym powstał.
  - Pliki: `Audio/Scripts/SoundPlayer.cs`, `Audio/Prefabs/SoundPlayer.prefab`, `Audio/Data/SoundLibrary.asset`, `Audio/Clips/`, `Audio/CREDITS.md`
  - Gotowe, gdy: każdy `SoundId` gra, dźwięk cichnie z odległością, pliki są w Git LFS, a źródło i licencja każdego są w `CREDITS.md`.
  - Sprawdź w Unity: w `Test_Maks` odtwórz po kolei wszystkie dźwięki, blisko i daleko od kamery.
