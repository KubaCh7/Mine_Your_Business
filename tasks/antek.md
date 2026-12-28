# Zadania: antek

Rola: wszystko, co robi gracz, i potwór.
Foldery: `Assets/_Game/Player`, `Assets/_Game/Monsters`, scena `Test_Antek`.

**Bank wiedzy dla agentów** — po starcie z `AGENTS.md` uruchom w katalogu repo
`python Assets/_Game/Player/Bank~/bank.py` lub otwórz [mapę projektu](../Assets/_Game/Player/Bank~/README.md).
Dodaj temat lub symbol, np. `potwor` albo `NoiseMade`, żeby dostać tylko potrzebne ścieżki i numery linii.

- [ ] **1. Ruch i kamera**
  - Branch: `antek/player-movement`
  - Cel: chodzenie, bieganie, skok i rozglądanie się z pierwszej osoby. Każdy steruje tylko swoją postacią.
  - Pliki: `Player/Scripts/PlayerMovement.cs`, `Player/Scripts/PlayerLook.cs`, `Player/Input/PlayerControls.inputactions`, `Player/Data/PlayerSettings.asset`, `Player/Prefabs/Player.prefab`. Bez `NetworkManager.prefab` od Kuby zrób atrapę według `docs/CONTRACTS.md`
  - Gotowe, gdy: ruch jest płynny, postać nie przechodzi przez ściany, a drugi gracz widzi twój ruch. Działa tylko twoja kamera.
  - Sprawdź w Unity: otwórz `Test_Antek`, wciśnij Play, przejdź się po scenie. Potem Window > Play Mode > Scenarios, dodaj drugą instancję edytora i sprawdź, czy obie postacie widać w obu oknach.

- [ ] **2. Kopanie i podnoszenie rudy**
  - Branch: `antek/mining`
  - Cel: gracz uderza kilofem w złoże, wypada ruda, da się ją podnieść i odłożyć.
  - Pliki: `Player/Scripts/Pickaxe.cs`, `Player/Scripts/OreDeposit.cs`, `Player/Scripts/OreItem.cs` (implementuje `ICargo`), `Player/Scripts/PlayerCarry.cs`, `Player/Scripts/PlayerInteractor.cs` (używa `IInteractable`), prefaby w `Player/Prefabs`, `Player/Data/MiningSettings.asset`
  - Gotowe, gdy: o wykopaniu i podniesieniu decyduje host, dwie osoby nie podniosą tej samej rudy, a kopanie i kroki zgłaszają `NoiseMade` i wołają `LocalSounds.Play`. Na `DayEnded` urobek z kopalni znika, na `DayStarted` złoża się odnawiają.
  - Sprawdź w Unity: w `Test_Antek` postaw złoża z ID 1 i 2, wykop, podnieś i odłóż. Zrób to samo jako drugi gracz (nie host).

- [ ] **3. Noszenie kryształu we dwóch**
  - Branch: `antek/heavy-crystal`
  - Cel: dwie osoby niosą duży kryształ normalnie, jedna może go tylko wolno ciągnąć.
  - Pliki: `Player/Scripts/HeavyCrystal.cs` (implementuje `ICargo`), `Player/Prefabs/HeavyCrystal.prefab`, `Player/Data/CrystalSettings.asset`
  - Gotowe, gdy: puszczenie przez jedną osobę przełącza na ciągnięcie, wyjście gracza z gry nie blokuje kryształu, a ciągnięcie zgłasza hałas.
  - Sprawdź w Unity: dwie instancje w `Test_Antek`. Złapcie kryształ razem, przejdźcie kawałek, potem jedna osoba puszcza.

- [ ] **4. Potwór reagujący na hałas**
  - Branch: `antek/monster`
  - Cel: potwór krąży, idzie do hałasu, goni gracza i zadaje obrażenia. Gracz może zginąć i obserwować innych.
  - Pliki: `Monsters/Scripts/MonsterAI.cs`, `Monsters/Scripts/MonsterHearing.cs`, `Monsters/Prefabs/Monster.prefab`, `Monsters/Data/MonsterSettings.asset`, `Player/Scripts/PlayerHealth.cs` (implementuje `IPlayer`), `Player/Scripts/SpectatorCamera.cs`
  - Gotowe, gdy: potworem steruje tylko host, reaguje na hałas w zasięgu, gubi cichego gracza, a śmierć zgłasza `PlayerDied` i upuszcza urobek. Gracz ma wszystkie metody `IPlayer` (też `ServerTeleport`, `ServerKill`, `ServerRevive`) i rejestruje się w `PlayerRegistry`. Ryk i śmierć wołają `LocalSounds.Play`.
  - Sprawdź w Unity: w `Test_Antek` dodaj NavMesh Surface i kliknij Bake. Kop daleko i blisko potwora, daj się złapać, sprawdź obserwowanie drugiego gracza.

- [ ] **5. Bank wiedzy dla agentów**
  - Branch: `antek/bank-wiedzy`
  - Cel: odnaleźć kod, powiązania i testy w bieżącej gałęzi bez czytania całych scen.
  - Sprawdź: uruchom bank z `--check`, wyszukaj `NoiseMade` i sprawdź `--refs PlayerHealth.cs`.
