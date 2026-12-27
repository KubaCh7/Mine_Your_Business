# Zadania: kuba

Uwaga (27.12.2026): zadania 1 do 3 powstają teraz w etapach integracji. Etap 1 robi zadanie 1 bez gry przez internet, ta dojdzie w etapie 5.

Rola: sieć, głos, dni, pociąg i składanie wszystkiego w scenie Main. Tylko ty mergujesz PR.
Foldery: `Assets/_Game/Core`, scena `Main`, `ProjectSettings`, `Packages`, `docs`.

- [x] **0. Kontrakty w kodzie**
  - Branch: `kuba/finish-setup`
  - Cel: typy z `docs/CONTRACTS.md` istnieją jako kod, żeby każdy łączył się z tym samym.
  - Pliki: `Core/Contracts/*.cs`, w tym `PlayerRegistry.cs`
  - Gotowe, gdy: kod się kompiluje i zgadza się z dokumentem.
  - Sprawdź w Unity: Window > General > Console, zero czerwonych błędów.

- [ ] **1. Dwóch graczy łączy się i widzi swój ruch**
  - Branch: `kuba/network-connection`
  - Cel: jedna osoba hostuje, druga dołącza kodem. Gracz to na razie zwykła kapsuła.
  - Pliki: `Core/Network/ConnectionManager.cs`, `Core/Prefabs/NetworkManager.prefab`, `Core/Prefabs/TestPlayer.prefab`, scena `Test_Kuba`
  - Gotowe, gdy: dwie osoby na dwóch komputerach w różnych sieciach widzą swój ruch, a wyjście jednej nie psuje gry drugiej. `NetworkManager.prefab` da się wrzucić do każdej sceny `Test_`.
  - Sprawdź w Unity: Window > Play Mode > Scenarios, utwórz scenariusz (+) i dodaj jedną instancję w Additional Editor Instances. Wybierz go w menu przy przycisku Play i wciśnij Play. W jednym oknie hostuj, w drugim dołącz. Potem powtórz z drugą osobą przez internet.

- [ ] **2. Głos zależny od odległości**
  - Branch: `kuba/proximity-voice`
  - Cel: im dalej, tym ciszej, a daleko nie słychać wcale. Głos zgłasza hałas.
  - Pliki: `Core/Voice/VoiceManager.cs`, `Core/Voice/VoiceNoiseReporter.cs`, `Core/Data/VoiceSettings.asset`, scena `Test_Kuba`
  - Gotowe, gdy: głos cichnie z odległością, a mówienie wywołuje na hoście `NoiseMade` z `Kind = Voice`.
  - Sprawdź w Unity: dwie osoby na dwóch komputerach, w słuchawkach. Odchodźcie od siebie i mówcie. Na hoście w Console widać wpis o hałasie.

- [ ] **3. Dni, pociąg i powrót do lobby**
  - Branch: `kuba/day-cycle`
  - Cel: pełna pętla Lobby, Expedition, Settlement z `docs/CONTRACTS.md`.
  - Pliki: `Core/Day/DayManager.cs`, `Core/Day/TrainController.cs`, `Core/Day/TrainLever.cs` (implementuje `IInteractable`), `Core/Data/DaySettings.asset`, scena `Main`
  - Gotowe, gdy: po upływie czasu pociąg wraca z tymi, co są w `TrainZone`, reszta ginie (`ServerKill`), martwi wracają następnego dnia, a po niewyrobionej normie gra startuje od zera. Odjazd woła `LocalSounds.Play(TrainHorn)`. W `Main` jest NavMesh.
  - Sprawdź w Unity: w `DaySettings` ustaw czas na 30 sekund i przejdź 3 dni w dwóch graczy, raz z kimś zostawionym w kopalni. Na końcu wróć do 600 sekund.

## Stałe obowiązki

- Merge PR, potem otwarcie Unity i commit `Assets/DefaultNetworkPrefabs.asset`, jeśli się zmienił (na własnym branchu, przez PR).
- Wstawianie prefabów innych do `Main`.
