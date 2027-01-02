# Kontrakty: jak łączą się systemy

Foldery nie używają nawzajem swoich klas. Rozmawiają przez typy z `Assets/_Game/Core/Contracts` (namespace `MineYourBusiness.Core`).
Zmiana kontraktu wymaga zgody Kuby, bo psuje kod innym.

**Stan:** kod kontraktów jest w `Assets/_Game/Core/Contracts`. Gdyby różnił się od tego dokumentu, rację ma kod, a różnicę zgłoś Kubie. Systemy, które mają zgłaszać i słuchać zdarzeń, dopiero powstają.

## Trzy zasady

1. `GameEvents` działa **tylko na hoście**. Zgłaszasz i słuchasz tylko, gdy `IsServer`.
2. Klienci poznają stan przez `NetworkVariable` (udostępnione w `GameServices`) albo przez RPC od hosta.
3. Subskrybuj w `OnNetworkSpawn`, wypisz się w `OnNetworkDespawn`.

## Przebieg gry

`Lobby` → `Expedition` → `Settlement` → noc → następny dzień albo `GameOver`

1. **Lobby:** ktoś używa `TrainLever` i pociąg rusza. DayManager zgłasza `DayStarted`, gracze trafiają do kopalni.
2. **Expedition:** 15 minut. Potem pociąg wraca z graczami i urobkiem, które są w `TrainZone`.
3. **Settlement:** gracze oddają urobek i idą spać do kwater. Pociąg jedzie raz dziennie, dzień kończy dopiero sen (sekcja „Sen i noc”).
4. Po powrocie pociągu DayManager ożywia martwych przez `IPlayer.ServerRevive`, a gdy ekipa zaśnie, zgłasza `DayEnded`. Kod Player usuwa na `DayEnded` urobek pozostawiony w kopalni, a na `DayStarted` odnawia złoża.
5. Po 3. dniu normy, po rozliczeniu u pracodawcy, QuotaManager w odpowiedzi na `DayEnded` od razu zgłasza `QuotaMet` albo `RunFailed`.
6. `RunFailed` → `GameOver` → cutscenka przegranej → `RunStarted` i nowa gra od zera, bez zamawiania pociągu.

## Kto zgłasza, kto słucha (host)

| Zdarzenie | Zgłasza | Słucha | Kiedy |
|---|---|---|---|
| `RunStarted` | DayManager (Core) | QuotaManager | nowa gra, zerowanie kasy i normy |
| `DayStarted` | DayManager (Core) | Player (odnowienie złóż), Monsters | pociąg dojechał do kopalni |
| `NoiseMade` | Player: kroki, kopanie, kryształ. Core: głos | Monsters | każdy hałas |
| `PlayerDied` | Player | DayManager | HP spadło do 0 |
| `PlayerLeaving` | Player (tylko host) | StorageRack | gracz wychodzi z trwającej gry, kieszenie są jeszcze pełne |
| `OreDelivered` | DeliveryZone (Economy) | QuotaManager | urobek przyjęty w strefie |
| `DayEnded` | DayManager (Core) | QuotaManager, Player (sprzątanie urobku), Monsters | koniec rozliczenia |
| `QuotaMet` | QuotaManager (Economy) | DayManager | norma wyrobiona |
| `RunFailed` | QuotaManager (Economy) | DayManager | norma niewyrobiona |
| `RunWon` | QuotaManager (Economy) | DayManager | ostatnia norma spłacona, gra trwa dalej |
| `QuotaFilmDue` | QuotaManager (Economy) | DayManager | spłacona norma 1-4, w nocy leci jej cutscenka |

## Kod kontraktów

```csharp
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // ---------- Dane zdarzeń ----------

    public enum NoiseKind { Footstep, Mining, Voice, CrystalDrag, ItemDrop }
    public enum DeathCause { Monster, LeftBehind, Other }
    public enum DayPhase { Lobby, Expedition, Settlement, GameOver }

    public struct NoiseInfo
    {
        public Vector3 Position;
        public float Radius;          // metry; potwór słyszy, gdy jest bliżej niż Radius
        public NoiseKind Kind;
        public ulong SourceClientId;
    }

    public struct PlayerDiedInfo
    {
        public ulong ClientId;
        public Vector3 Position;
        public DeathCause Cause;
    }

    public struct OreDeliveredInfo
    {
        public int OreTypeId;
        public int Value;             // kasa dodana do normy
        public ulong ClientId;        // kto ostatni niósł
    }

    public struct DayInfo
    {
        public int DayNumber;         // 1, 2, 3, 4... od początku gry
        public int DayInQuota;        // 1..3
        public bool IsQuotaDay;       // true w 3. dniu normy
    }

    public struct QuotaResultInfo
    {
        public int Earned;
        public int Target;
    }

    // ---------- Zdarzenia, tylko host ----------

    public static class GameEvents
    {
        public static event Action RunStarted;
        public static event Action<DayInfo> DayStarted;
        public static event Action<DayInfo> DayEnded;
        public static event Action<NoiseInfo> NoiseMade;
        public static event Action<PlayerDiedInfo> PlayerDied;
        public static event Action<OreDeliveredInfo> OreDelivered;
        public static event Action<QuotaResultInfo> QuotaMet;
        public static event Action<QuotaResultInfo> RunFailed;
        public static event Action RunWon;
        public static event Action<int> QuotaFilmDue;

        public static void RaiseRunStarted() => RunStarted?.Invoke();
        public static void RaiseDayStarted(DayInfo info) => DayStarted?.Invoke(info);
        public static void RaiseDayEnded(DayInfo info) => DayEnded?.Invoke(info);
        public static void RaiseNoiseMade(NoiseInfo info) => NoiseMade?.Invoke(info);
        public static void RaisePlayerDied(PlayerDiedInfo info) => PlayerDied?.Invoke(info);
        public static void RaiseOreDelivered(OreDeliveredInfo info) => OreDelivered?.Invoke(info);
        public static void RaiseQuotaMet(QuotaResultInfo info) => QuotaMet?.Invoke(info);
        public static void RaiseRunFailed(QuotaResultInfo info) => RunFailed?.Invoke(info);
        public static void RaiseRunWon() => RunWon?.Invoke();
        public static void RaiseQuotaFilmDue(int quota) => QuotaFilmDue?.Invoke(quota);

        // Czyści zdarzenia przy każdym Play, także gdy Unity nie przeładowuje domeny.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            RunStarted = null;
            DayStarted = null;
            DayEnded = null;
            NoiseMade = null;
            PlayerDied = null;
            OreDelivered = null;
            QuotaMet = null;
            RunFailed = null;
            RunWon = null;
            QuotaFilmDue = null;
        }
    }

    // ---------- Obiekty w świecie. Metody Server... woła tylko host ----------

    // Implementuje Player. Rejestruje się w PlayerRegistry na hoście i u klientów.
    public interface IPlayer
    {
        ulong ClientId { get; }
        bool IsAlive { get; }
        Transform Body { get; }
        void ServerTakeDamage(int amount, DeathCause cause);
        void ServerKill(DeathCause cause);         // od razu, bez liczenia HP
        void ServerRevive(Vector3 position);
        void ServerTeleport(Vector3 position, Quaternion rotation);
    }

    // Lista graczy na hoście i u klientów. Potwór szuka przez nią celu.
    public static class PlayerRegistry
    {
        private static readonly List<IPlayer> Players = new List<IPlayer>();

        public static IReadOnlyList<IPlayer> All => Players;

        public static void Register(IPlayer player)
        {
            if (player != null && !Players.Contains(player)) Players.Add(player);
        }

        public static void Unregister(IPlayer player) => Players.Remove(player);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => Players.Clear();
    }

    // Obiekt, którego gracz używa klawiszem, np. dźwignia pociągu (Core).
    // Player wykrywa go przed kamerą i prosi hosta, host woła ServerInteract.
    public interface IInteractable
    {
        void ServerInteract(ulong clientId);
    }

    // Implementuje Player: mała ruda i duży kryształ.
    public interface ICargo
    {
        int OreTypeId { get; }
        float WeightKg { get; }
        int Value { get; }            // w dolarach, już po uszkodzeniach
        bool IsCarried { get; }
        ulong LastCarrierId { get; }
        void ServerTeleport(Vector3 position);
        void ServerConsume();         // Economy woła po oddaniu; obiekt znika
    }

    // ---------- Stan do odczytu, u każdego gracza ----------

    // Implementuje DayManager (Core).
    public interface IDayState
    {
        DayPhase Phase { get; }
        int DayNumber { get; }
        int DayInQuota { get; }
        string GameId { get; }        // ta sama po wczytaniu zapisu, inna po przegranej, pusta przed startem
        float SecondsLeft { get; }    // do odjazdu pociągu
    }

    // Implementuje QuotaManager (Economy).
    public interface IQuotaState
    {
        int Earned { get; }
        int Target { get; }
    }

    // Implementuje ConnectionManager (Core).
    public interface IConnectionService
    {
        string JoinCode { get; }
        Task<bool> HostAsync();
        Task<bool> JoinAsync(string joinCode);
        void Leave();
    }

    // Właściciel wpisuje się tu przy starcie. Wartość może być null, zawsze sprawdź.
    public static class GameServices
    {
        public static IDayState Day { get; set; }
        public static IQuotaState Quota { get; set; }
        public static IConnectionService Connection { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Day = null;
            Quota = null;
            Connection = null;
        }
    }

    // ---------- Dźwięki, lokalnie u każdego gracza ----------

    public enum SoundId { Footstep, PickaxeHit, OrePickup, OreDelivered, MonsterRoar, PlayerDeath, TrainHorn }

    // Prosi kod danego systemu, odtwarza SoundPlayer (Audio).
    // Żeby usłyszeli wszyscy, wywołaj to u każdego w RPC od hosta.
    public static class LocalSounds
    {
        public static event Action<SoundId, Vector3> Requested;

        public static void Play(SoundId id, Vector3 position) => Requested?.Invoke(id, position);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => Requested = null;
    }
}
```

## Sklep i magazyn

Kod: `Core/Contracts/IGoods.cs` i `IGoodsReceiver.cs`, prefaby `Economy/Prefabs/Shop.prefab` i `StorageRack.prefab`. Oba spawnuje host, przód to lokalne -Z. Prefaby i scenę `Test_Kuba` buduje menu Mine Your Business > Build shop.

- **Zakup:** przedmiot z półki jest nieopłacony (`IGoods.IsPaid` = false). Nie da się go użyć, a po odejściu od sklepu wraca na półkę. Gracz kładzie go na ladzie, płaci kasjerowi i zabiera.
- **Pieniądze** to tylko stosy gotówki (`ICash`), wspólnej kasy nie ma. Kasjer bierze stos z ręki albo z lady, dopóki `PaidIn` < `Total`, a resztę kładzie na ladzie (stosy do 500 $). Za mało: E u kasjera oddaje wpłatę. Zakupy nie zmniejszają normy.
- **Start:** nowa gra kładzie na ladzie stos z `ShopSettings.startingCash` (200 $).
- **Wózek** zamawia się małym wózkiem na dolnej półce, po zapłacie (1370 $) staje przed sklepem.
- **Kilof** ze ściany kosztuje 150 $. Jest tą samą rzeczą (`LooseItem`) co cztery kilofy na stojaku przed windą. Gdy nigdzie nie ma kilofa (w slotach, w rękach, na stojaku, w lobby) ani 150 $, szef kładzie jeden za darmo (`HelpOut`).
- **Kasjer** (`Economy/Prefabs/Clerk.prefab`, `Clerk.cs`) ma 4 wyglądy, zmienia się co dzień. Prefab da się wstawić w inny sklep.
- **Śmierć:** na `PlayerDied` opłacone przedmioty, które gracz ostatni niósł, i bandaże z kieszeni trafiają na regał. Urobek nie, on zostaje w kopalni.
- **Wyjście z gry:** na `PlayerLeaving` bandaże z kieszeni wychodzącego gracza trafiają na regał. To, co trzymał w rękach, spada na ziemię.
- **Koniec rajdu:** gdy faza wyjdzie z `Expedition` albo na pierwsze `DayEnded` po `DayStarted`, na regał trafia wszystko, co ekipa miała. Zakupy zrobione po powrocie zostają u graczy.
- **`RunStarted`:** wpłata przepada, na ladzie leży nowy stos startowy, regał się opróżnia. W prawdziwej grze przychodzi raz na starcie i potem zaraz po cutscence przegranej.

| ItemId | Co to |
|---|---|
| 1 | grzechotka |
| 2 | piwo |
| 3 | wódka |
| 4 | ??? |
| 5 | whisky |
| 6 | bandaż |
| 7 | kilof |

## Rudy

Tabela wszystkich rud to `OreCatalog` (kod w `Core/Contracts`, dane w `Core/Resources/OreCatalog.asset`). `OreTypeId` to pozycja w tabeli liczona od 1, więc nowe rudy dopisuj tylko na końcu.

- **Wartość** = waga x cena za kg x stan. Gotową kwotę podaje `ICargo.Value`.
- **Rozmiar** wynika z wagi tak samo dla każdej rudy (`OreCatalog.RadiusOf`).
- **Mnożnik jaskini** decyduje, ile dolarów w niej leży i jak dobre są rudy (`PoolFor`, `Roll`). Nie mnoż przez niego drugi raz przy sprzedaży.
- **Złoże** (`OreDeposit`): każde uderzenie odłupuje kawałek kamienia (w ścianie jaskini wgniata samą ścianę). Gdy zostanie około 1/3, ruda wypada.
- **Uszkodzenia** liczy host w `OreItem`: mocny upadek obniża stan, bardzo mocny niszczy rudę. Pierwszy upadek ze złoża jest za darmo.
- `HeavyCrystal` to „Heart of the Mountain" (`OreCatalog.HeavyTypeId`), niosą je dwie osoby. Nie losuje się go w `Roll`.

## Kto robi który obiekt

| Obiekt | Kod i prefab bazowy | Wygląd i ustawienie |
|---|---|---|
| Gracz | antek | antek |
| Złoże (`OreDeposit`), ruda (`OreItem`), kryształ (`HeavyCrystal`) | antek, `Player/Prefabs` | gabuloza, warianty prefabów w `World/Prefabs` |
| Potwór | antek | gabuloza robi model, Kuba stawia w Main |
| Dźwignia pociągu | kuba | kuba, w miejscu punktu `TrainLever` |
| `QuotaManager`, `Hud`, `MainMenu`, `SoundPlayer` | maks, każdy jako prefab | Kuba wstawia do Main |
| NavMesh, mgła i światło otoczenia w Main | kuba | wartości podaje gabuloza |
| Strefa oddawania (`DeliveryZone`) | maks, `Economy/Prefabs` | Kuba stawia w Main |
| Kopalnia (`Mine_01`), lobby z peronem (`Lobby`) | gabuloza, `World/Prefabs` | Kuba stawia w Main |

Lobby i kopalnia stoją w jednej scenie `Main`, daleko od siebie. Pociąg przenosi graczy przez `IPlayer.ServerTeleport`, a leżący urobek przez `ICargo.ServerTeleport`.

## Punkty w prefabach świata

Puste obiekty o dokładnie takich nazwach. Kuba podpina je w `Main`.

- `Lobby`: `LobbySpawn_1` do `LobbySpawn_4`, `DeliveryPoint`, `TrainLever`
- `Mine_01`: `MineSpawn_1` do `MineSpawn_4`, `MonsterSpawn`, `TrainZone` (Box Collider z Is Trigger)

## Szczegóły, na których łatwo się wyłożyć

- **Dźwięki:** autor danej akcji sam woła `LocalSounds.Play`, np. antek przy uderzeniu kilofa. Maks tylko odtwarza.
- **Głos a hałas:** głośność mikrofonu zna tylko klient. Wysyła ją RPC do hosta kilka razy na sekundę, host ogranicza wartość i zgłasza `NoiseMade` z `Kind = Voice`.
- **Teleport gracza:** ruchem steruje właściciel, więc `ServerTeleport` wysyła RPC do właściciela, a ten wyłącza `CharacterController`, zmienia pozycję i włącza go z powrotem.
- **Śmierć:** gracz upuszcza wszystko tam, gdzie zginął.
- **Śmierć w lobby:** gracz wraca po 6 sekundach na plac, w każdej fazie dnia, najpóźniej gdy zamykają się drzwi pociągu. Kto zginął na dole szybu albo w windzie, gdy winda jest na dole i ktoś z ekipy tam żyje, budzi się u szefa obok windy (`IWorldService.GetRoomSpawn`).
- **Śmierć na wyprawie** (decyzja Kuby z 30.12): gdy choć jedna osoba wróci pociągiem żywa, martwi budzą się w kwaterach nad barem, każdy w innej (`IWorldService.GetQuarters`), gdy tylko ich komputer zbuduje lobby. Ręce i sloty mają puste: kilof i urobek zostają tam, gdzie zginęli, a opłacony towar i bandaże leżą na regale. Gdy nie wrócił nikt, wszyscy stają od razu na placu.
- **Oddanie rudy:** `DeliveryZone` przyjmuje `ICargo` tylko, gdy `IsCarried` jest false. Najpierw dolicza wartość, potem woła `ServerConsume()`, każdy obiekt tylko raz.

## Atrapy

- Najpierw sprawdź, czy prawdziwa wersja jest już na `main`.
- Brakuje obiektu: zaimplementuj interfejs w swoim folderze, w podfolderze `Fakes`, z nazwą `Fake...`, np. `UI/Fakes/FakeDayState.cs`.
- Brakuje `NetworkManager.prefab` od Kuby: zrób w `Fakes` własny prefab z NetworkManager, Unity Transport i prostymi przyciskami Host oraz Client (localhost).
- Nigdy nie twórz niczego w `Core` i nie kopiuj stamtąd typów. Dwie kopie `GameEvents` to dwa różne zdarzenia i nic się nie połączy.
- Atrapy używaj tylko w swojej scenie `Test_`, prawdziwy kod nie może od niej zależeć. Usuń ją, gdy pojawi się prawdziwa wersja.

## Przyjęte założenia (Kuba może zmienić)

- Kto nie zdąży na pociąg, ginie (`LeftBehind`) i budzi się w kwaterze, gdy ekipa wróci.
- Gdy wszyscy zginą, dzień kończy się od razu.
- Pociąg nie odjeżdża z kopalni przed czasem sam z siebie. Wcześniej wraca tylko wtedy, gdy cała żywa ekipa jest w środku i ktoś pociągnie dźwignię.
- Po wyrobieniu normy `Earned` wraca do 0, a nadwyżka wraca do ekipy jako gotówka z rury (sekcja „Kłota").

## Etap 1 integracji: gracz w świecie budowanym w kodzie

Lobby i kopalnia nie są już prefabami `Lobby` i `Mine_01` z sekcji wyżej. Świat buduje się w kodzie (`World/CaveTest`), u każdego gracza osobno, a miejsca startu podaje `IWorldService`.

Player i World dalej nie znają swoich klas. Spotykają się przez dwa nowe typy w `Core/Contracts`:

```csharp
// Ciało lokalnego gracza widziane przez świat. Implementuje Player, rejestruje je tylko właściciel.
public interface ILocalBody
{
    Transform Root { get; }
    Camera Eyes { get; }
    CharacterController Controller { get; }
    Vector3 Velocity { get; }
    bool InputLocked { get; set; }   // świat blokuje ruch, patrzenie i akcje (ekrany, wczytywanie)
    bool UseTaken { get; set; }      // świat ma w tej klatce własną akcję pod E, Player pomija swoje E
    bool ClickTaken { get; set; }    // to samo dla lewego przycisku myszy: w ręce jest rzecz ze świata
    bool HandsFull { get; }          // gracz niesie towar albo rudę, więc świat nie daje nic do podniesienia
    void Teleport(Vector3 position, float yaw);   // od razu, po stronie właściciela
    void LookAt(float yaw, float pitch);
}

// Świat widziany przez Core. Implementuje World, jest w scenie Main od startu sceny.
public interface IWorldService
{
    bool Ready { get; }   // lobby jest zbudowane na tym komputerze
    void GetLobbySpawn(int slot, out Vector3 position, out float yaw);   // slot 0-3, działa też przed zbudowaniem świata
}
```

Nowe pola w `GameServices`: `LocalBody` (ze zdarzeniem `LocalBodyChanged`, które odpala się przy każdej zmianie, także na `null`) i `World`.

| Typ | Implementuje | Używa |
|---|---|---|
| `ILocalBody` | `PlayerMovement` (Player). Wpisuje się do `GameServices.LocalBody`, gdy pojawia się lokalny gracz, i wypisuje, gdy ten znika. | `NetWorld` i `CaveTest.Player` (World): budują lobby wokół gracza, blokują mu sterowanie na czas swoich ekranów, przenoszą go. |
| `IWorldService` | `NetWorld` (World), obiekt `World` w scenie `Main`. | `ConnectionManager` (Core): host bierze stąd miejsce startu dla każdego z 4 graczy. |

Kolejność: host akceptuje gracza i stawia go w `GetLobbySpawn(slot)`. Gdy obiekt gracza pojawi się u właściciela, `PlayerMovement` ustawia `LocalBody`, a `NetWorld` od razu buduje lobby wokół niego. Po wyjściu albo utracie połączenia `LocalBody` wraca do `null` i lobby znika.

Panele w grze i ekrany terminali rysuje się wspólnym zestawem terminala z `Assets/_Game/Core/Terminal` (styl komputera windy). Opis i przykład są w `docs/UI_STYLE.md`.

## Etap 2 integracji: pociąg, dzień i winda w sieci

Lobby i jaskinia powstają w tych samych współrzędnych i na jednym komputerze istnieje tylko jedno z nich. Dlatego cała ekipa jeździ razem, także martwi (oglądają żywych), a host trzyma jeden wspólny rozkład jazdy.

`DayManager` (Core, prefab `Core/Prefabs/DayManager.prefab`) nie stoi w scenie. Host tworzy go zaraz po starcie z prefabu wpisanego w `ConnectionManager`. Wpisuje się do `GameServices.Day`, `GameServices.Train` i `GameServices.Lift`. Liczby dnia są w `Core/Data/DaySettings.asset`: zmiana 900 s, 3 dni na normę, 15 s czekania na pociąg, 10 s na wsiadanie, 30 s czekania na wolniejsze komputery, 6 s przerwy między przejazdami pociągu towarowego, ostrzeżenia 60 s i 10 s przed odjazdem, lista otwartych jaskiń. Do testów host może dostać krótszą zmianę z linii poleceń: `-shift 60`.

### Przebieg dnia w kodzie

1. **Lobby.** Ktoś zamawia pociąg na terminalu przy peronie (`ITrain.Order`, zamówienie idzie do hosta). Bilety są do jaskiń z listy `openCaves` w `DaySettings` (0 Rusty Vein, 1 Fungal Hollow, 2 Flooded Shaft), teraz są na niej wszystkie trzy. Otwierają się po kolei (decyzja Kuby z 31.12): pierwsza od dnia 1, druga od dnia 2, trzecia od dnia 3, i zostają otwarte do końca gry (`daysPerCave` w `DaySettings`, 0 = wszystkie od razu). Nowa gra po przegranej zaczyna znowu od pierwszej. **Bilet** (decyzja Kuby z 31.12): każdy przejazd do drugiej jaskini kosztuje 50 $, do trzeciej 150 $, pierwsza jest za darmo (`fares` w `DaySettings`, w kolejności `openCaves`). Płaci raz za całą ekipę ten, kto zamawia: najpierw gotówką z rąk, potem stosami leżącymi do 3,5 m od niego, reszta zostaje w stosie (`OreItem.ServerSpend`). Host pobiera pieniądze jako ostatni krok zamówienia, więc odrzucone zamówienie nic nie kosztuje. Opłata nie przechodzi na następny dzień. Zamkniętą jaskinię terminal pokazuje z dniem otwarcia, a host odrzuca zamówienie. Menu ekipy może zamówić każdą z listy, a testy poza `-sleep` mają `DayManager.AllCavesOpen`. `RunStarted` host zgłasza od razu po starcie gry, zanim ktoś coś kupi (nie przy pierwszym zamówieniu).
2. Pociąg przyjeżdża po 15 s, drzwi są otwarte 10 s. Kto nie wsiadł, tego jego własny komputer wciąga do wagonu (jak w grze solo). Od zamknięcia drzwi do powrotu nikt nie dołączy do gry: host odmawia z powodem „Shift in progress”, a menu to pokazuje.
3. W tunelu każdy komputer buduje tę samą jaskinię (typ i seed od hosta) i zgłasza gotowość z sumą kontrolną układu. Host czeka na wszystkich najwyżej 30 s. Komputer, który nie zdążył albo ma inną sumę, jest opisany w logu hosta i dostaje napis na ekranie, a gra jedzie dalej.
4. **Expedition.** Pociąg staje w jaskini, host zgłasza `DayStarted` i rusza zegar zmiany. Dźwignia w pociągu pokazuje czas do odjazdu i pozwala wrócić wcześniej (niżej). 60 s i 10 s przed odjazdem każdy dostaje napis i `LocalSounds.Play(TrainHorn)`, tak samo przy każdym zamknięciu drzwi.
   **Dźwignia** (`ITrain.PullLever`, prośba idzie do hosta): działa tylko, gdy ciągnie ją żywy gracz w pociągu i wszyscy żywi są w środku. Potem jest `leverSeconds` (10 s w `DaySettings`) odliczania. Ktoś wysiądzie albo dźwignia zostanie pociągnięta drugi raz: pociąg czeka dalej, a zegar zmiany leci jak wcześniej (`SecondsLeft` się przez dźwignię nie zmienia, liczą z niego potwory i zdarzenia). Dalej jest zwykły powrót. `leverSeconds` = 0 wyłącza wcześniejszy powrót.
5. Po czasie drzwi się zamykają. Kto nie stoi w wagonie, ginie (`ServerKill(DeathCause.LeftBehind)`). Gdy nikt nie żyje, zmiana kończy się od razu i pusty pociąg wraca.
   **Zawał po czasie** (decyzja Kuby z 1.01, `DayManager.CaveIn.cs`, obraz w `CaveTest/Scripts/CaveIn.cs`): przez ostatnie `caveInSeconds` (60 s w `DaySettings`, przy krótkich zmianach testowych najwyżej ćwierć zmiany) kopalnia drży i lecą małe kamienie, które nie ranią. Gdy zegar dojdzie do zera, wali się cała: kto jest poza pociągiem, ginie pod głazem w chwili zamknięcia drzwi (ta sama śmierć co wyżej, `LeftBehind`). Pociąg i tory są bezpieczne. Powrót dźwignią przed tą minutą zostawia kopalnię całą. Każdy komputer rysuje zawał sam z `ITrain.CaveInAge`, kamienie są tylko obrazem bez kolizji. `caveInSeconds` = 0 wyłącza zawał.
6. **Settlement.** Pociąg stoi w lobby. Martwi z wyprawy budzą się w kwaterach, jeśli ktoś wrócił żywy. Zamówienia są zamknięte. `DayEnded` i kolejny dzień przychodzą, gdy ekipa zaśnie. Jedna wyprawa to jeden dzień normy, po trzecim dniu licznik `DayInQuota` wraca do 1.
7. `RunFailed` (zgłasza Economy) przełącza fazę na `GameOver`. Po `lossSeconds` host zeruje dni, zgłasza `RunStarted` i zaczyna nową grę.

Jeżeli po powrocie do lobby nikt nie żyje, host wskrzesza wszystkich od razu na placu, bo inaczej nie miałby kto pójść spać.

### Nowe typy w `Core/Contracts`

```csharp
// Etapy jednego kursu pociągu, po kolei.
public enum TrainStage : byte { Away, Coming, Boarding, Closing, Leaving, Loading, Arriving, Waiting }

// Pociąg widziany przez każdy komputer. Implementuje DayManager, zmienia go tylko host.
public interface ITrain
{
    TrainStage Stage { get; }
    bool ToCave { get; }          // kierunek kursu: true = z lobby do jaskini
    double StageStart { get; }    // czas serwera, w którym zaczął się etap
    double Now { get; }           // czas serwera na tym komputerze
    int CaveType { get; }
    int Seed { get; }
    float WaitSeconds { get; }
    float BoardSeconds { get; }
    bool CanOrder(int caveType);      // czy jaskinia jest dziś otwarta
    int OpensOn(int caveType);        // od którego dnia gry jest otwarta, 0 = nigdy
    int FareTo(int caveType);         // cena jednego przejazdu w gotówce, 0 = za darmo
    int CashAtHand { get; }           // ile może zapłacić gracz tego komputera: gotówka w rękach i leżąca przy nim
    void Order(int caveType);         // z dowolnego komputera, decyduje host
    void WorldReady(int checksum);    // ten komputer zbudował miejsce, do którego jedzie pociąg
    double FreightStart { get; }  // czas serwera, w którym ruszył ostatni pociąg towarowy w lobby
    int FreightWay { get; }       // 1 = jedzie tak jak zwykły pociąg, -1 = w drugą stronę, 0 = jeszcze nie jechał
    void CallFreight(int way);    // z dowolnego komputera, gdy ktoś stoi na torach; decyduje host
    float LeverSeconds { get; }   // od pociągnięcia dźwigni do zamknięcia drzwi, 0 = wyłączone
    float LeverLeft { get; }      // ile zostało z tego odliczania, -1 = nikt nie pociągnął
    int Outside { get; }          // ilu żywych graczy nie ma w pociągu
    void PullLever();             // z dowolnego komputera; decyduje host. Drugie pociągnięcie cofa pierwsze
}

// Platforma windy widziana przez każdy komputer. Poziomy w metrach od placu: 0 = plac, ujemne = niżej.
public interface ILift
{
    float From { get; }
    float Goal { get; }
    double Start { get; }
    double Now { get; }
    void Send(float goal);        // prośba gracza, z dowolnego komputera; host bierze tylko poziomy z LiftStops
    void Force(float goal);       // tylko host: reguły świata, także zawraca jadącą platformę
}

// Ruchome podłogi (pociąg, platforma windy). Świat rejestruje tu swoje kopie i mówi, na której stoi lokalny gracz.
public static class Platforms
{
    public const int None = 0, Train = 1, Lift = 2;
    public static int Riding { get; set; }
    public static Transform Get(int id);
    public static void Set(int id, Transform floor);
    public static int Find(Transform floor);
}

// Wolne miejsce na podłodze jaskini, na rudę i inne rzeczy stawiane przez hosta.
public struct CaveSpot
{
    public Vector3 Position;
    public Vector3 Normal;
    public int Room;
    public float Distance;        // metry marszu od przystanku pociągu
}

public static class LobbyPlaces
{
    public const string Shop = "Shop";                  // 6,3 x 1,9 m, wysokość 2,9 m, wolna podłoga przed stroną -Z
    public const string StorageRack = "StorageRack";    // 3,46 x 0,45 m, wysokość 2,29 m
}
```

`IWorldService` urósł o:

```csharp
bool CaveReady { get; }                       // jaskinia stoi na tym komputerze i da się po niej chodzić
float TrainSeconds(TrainStage stage);         // ile trwa Closing, Leaving albo Arriving na torze, na którym stoi pociąg
float LiftLevel { get; }                      // poziom platformy windy na tym komputerze
IReadOnlyList<float> LiftStops { get; }       // poziomy, na których staje winda, plac (0) pierwszy
bool OnLift(Vector3 position);                // czy punkt leży na platformie windy
bool UnderLift(Vector3 position);             // czy punkt leży w szybie pod platformą windy
bool InTrain(Vector3 position);               // czy punkt leży w środku wagonów
bool InTrainDoor(Vector3 position, out Vector3 inside);   // czy punkt leży w progu drzwi pociągu; inside = miejsce obok, w wagonie
bool GetLobbyPlace(string name, out Vector3 position, out float yaw);   // środek podstawy i kierunek, nazwy z LobbyPlaces
IReadOnlyList<CaveSpot> CaveSpots { get; }    // wszystkie wolne miejsca jaskini, od najbliższego; pusta lista poza jaskinią
int PickCaveSpots(float nearest, float farthest, int count, float spacing, List<CaveSpot> into);
```

`ILocalBody` dostał `void Hurt(int amount, bool canKill)`: świat zranił lokalnego gracza (otchłań zabija, pociąg rani), właściciel prosi hosta o odjęcie zdrowia. Z `canKill = false` zawsze zostaje trochę zdrowia.

W `GameServices` doszły pola `Train` i `Lift`. Oba są `null`, dopóki `DayManager` nie pojawi się na danym komputerze.

| Typ | Implementuje | Używa |
|---|---|---|
| `ITrain`, `ILift` | `DayManager` (Core) | `CaveTest.Train`, `CaveTest.Lift`, `CaveTest.Game` (World): grają pociąg i windę z tego stanu, zamawiają kurs, zgłaszają gotowość. |
| `Platforms` | wpisuje World (pociąg, platforma windy) | `PlatformRider` i `CargoKeeper` (Core). |
| nowe metody `IWorldService` | `NetWorld` (World) | `DayManager`, `CargoKeeper`, `LobbyFixtures` (Core), a miejsca i punkty jaskini także Economy i Player. |

### Dla osób od rudy, sklepu i potworów

- **Gdzie stawiać rudę.** Host pyta w `DayStarted`: `GameServices.World.PickCaveSpots(od, do, ile, odstęp, lista)`. Punkty leżą w komorach, do których da się dojść pieszo od pociągu (bez lin, drabin, zamkniętych przejść i nurkowania), na płaskiej wolnej podłodze. Ten sam typ jaskini i seed dają tę samą listę. `Distance` to metry marszu od przystanku, więc „głębiej = cenniej” wystarczy oprzeć o ten pas odległości.
- **Sklep i regał.** `GetLobbyPlace(LobbyPlaces.Shop, ...)` i `GetLobbyPlace(LobbyPlaces.StorageRack, ...)` dają środek podstawy na podłodze i kierunek. Sklep stoi w sali Zed's Gear (północny wschód), pod tylną ścianą, przodem (strona -Z) do drzwi. Regał stoi tak samo w sali STORAGE (północny zachód). Listę w komponencie `LobbyFixtures` na prefabie `DayManager` wypełnia menu Mine Your Business > Build Main scene (tablica `Fixtures` w `MainSceneBuilder`): host stawia te prefaby przy starcie gry, a `ConnectionManager` rejestruje je u wszystkich.
- **Rzeczy zostawione.** `CargoKeeper` (Core) pilnuje każdego obiektu sieciowego, który nie jest graczem. Co leży w lobby, gdy ekipa jest w jaskini, jest zamrożone u hosta i schowane u wszystkich, a po powrocie leży tam, gdzie leżało. Co leży w wagonie przy zamknięciu drzwi, jedzie razem z pociągiem. Co zostało w jaskini, zostaje schowane na dobre (ta jaskinia już nie wróci), a usunięcie tych obiektów na `DayEnded` dalej należy do systemu, który je stworzył. Rudę, która tak jedzie, można w czasie jazdy podnieść i odłożyć (decyzja Kuby z 1.01, `IResting`), na windzie tak samo. Rzecz niesiona przez gracza nie jest ruszana: jest tam, gdzie jej tragarz.
- **Luźne rzeczy na windzie.** Co leży na platformie, gdy ta rusza, jedzie przypięte do niej tak samo jak rzeczy w wagonie i po zatrzymaniu znów jest zwykłą luźną rzeczą. Rzeczy niesionej przez gracza `CargoKeeper` nie rusza. To, co ktoś upuści albo rzuci na platformę już w czasie jazdy, od razu staje na jej podłodze i też jedzie przypięte. Co wpadnie do szybu pod platformę, wraca na nią. Krata platformy ma pod spodem niewidzialne, pełne dno (`Lift.Grate`), bo małe rudy przelatywały przez jej dziury.
- **Gracz na ruchomej podłodze.** Komponent `PlatformRider` na prefabie gracza wysyła „która podłoga i gdzie na niej”, a pozostałe komputery stawiają ciało na swojej kopii pociągu albo windy. Host z tego samego wie, kto jest w pociągu przy odjeździe. Wysokość upadku na ruchomej podłodze host mierzy względem niej, więc jazda windą nigdy nie jest spadaniem.
- **Przywołanie windy.** Kto stoi przy krawędzi szybu bez platformy i patrzy w jego stronę, woła ją E (`Lift.Call`), na placu i u szefa. Pusta platforma czeka potem 15 s, zanim sama pojedzie po kogoś z drugiej strony. Test na dwa okna: `-netsmoke host|client -shaft -nomonster`.
- **Czego jeszcze nie ma w sieci.** W jaskini wyłączone są wydarzenia (zawał, brak prądu, wózek), dynamit i klawisze testowe gry solo. Drabina przenosi gracza od razu na drugi koniec (bez wspinania szczebel po szczeblu), lina jest wyłączona i mówi, żeby szukać innej drogi, a pływanie nie działa: to etap 3. Zawory, bramy i skrzynie działają tylko u tego, kto ich użył. Upadek w otchłań zabija (decyzja Kuby z 31.12, `World.Falling`): gracz ginie przy dnie, a to, co niósł, zostaje na dole. Tylko ciało, które wypadło pod jaskinię poza przepaścią (błąd kolizji), wraca na ostatnie bezpieczne miejsce i traci 30 zdrowia.
- **Jak głęboko da się dojść pieszo.** W Rusty Vein bez lin i drabin dochodzi się do wszystkich komór poza schowkami za przeszkodą (skarbiec za barykadą, komora za drabiną, czasem komora za liną): w testach 31 z 33 i 32 z 34 komór, najdalsza ponad 320 m marszu od pociągu. Punkty z `CaveSpots` leżą tylko w komorach osiągalnych pieszo.

Panel zmiany w prawym górnym rogu (`ShiftPanel`, zestaw terminala) pokazuje zegar zmiany, dzień normy i co robi pociąg. Znika, gdy świat blokuje sterowanie albo gdy mysz jest wolna.

## Etap 3 integracji: potwór w jaskini (gra sieciowa)

Host wstawia do jaskini Vespera na każdą zmianę (inne potwory: sekcja „Wszystkie potwory na każdej wyprawie”). Potwora nie ma na początku: przychodzi po spokojnej części zmiany (`arriveAt` = 0,3 zmiany, czyli po 4,5 z 15 minut), daleko od żywych graczy i pociągu i poza ich wzrokiem. Gdy wszystkie dobre miejsca ktoś widzi, host czeka na ukryte najwyżej 20 s. W `DayStarted` i zaraz po nim `CaveMonster.Current` jest więc puste. Testy ustawiają `AtOnce`, żeby potwór stał od pierwszej sekundy. Robi to `CaveMonster` (Core, komponent na prefabie `DayManager`): tworzy `Monsters/Prefabs/Monster.prefab`, a zabiera go, gdy drzwi pociągu zamknęły się przed drogą powrotną (zaraz po tym, jak zginęli zostawieni), oraz gdy host kończy grę. Potwór nigdy nie jedzie do lobby: `CargoKeeper` dostaje go do pominięcia (`Ignore`), więc nie jest zamrażany, chowany ani wożony pociągiem. Core nie zna klas potwora, zna tylko jego prefab sieciowy. Odwołanie do prefabu wpisuje skrypt budujący scenę po identyfikatorze z pliku `.meta`, a `ConnectionManager` rejestruje go u wszystkich tak samo jak prefab `DayManager`. Nowy model potwora przyjdzie sam po połączeniu gałęzi, o ile prefab zachowa swój plik `.meta`.

Liczby są w `Core/Data/CaveMonsterSettings.asset`: co najmniej 60 m marszu od przystanku, co najmniej 30 m w linii prostej od pociągu i od każdego gracza, miejsce na ciało (promień 0,78 m, wysokość 2,3 m), środek ciała 0,46 m nad podłogą, 2 m wolnej drogi i podłogi przed nim. Host uruchomiony z `-nomonster` zostawia jaskinie puste (do testów).

Wybór miejsca siedzi w jednej metodzie `CaveMonster.ChoosePlace`, żeby dało się go podmienić, na przykład na `CaveLair.Choose` z gałęzi Antka. Kandydaci to `IWorldService.CaveSpots`, czyli sucha, wolna podłoga w komorach osiągalnych pieszo. Wśród miejsc, które spełniają odległości i mają miejsce na ciało, najwięcej znaczy inny numer komory niż poprzedniego dnia, potem brak linii wzroku z pociągu i od graczy, reszta jest losowa. W za małej jaskini zasady ustępują po kolei: najpierw pas marszu, potem połowa odległości w linii prostej. Gdy i to nic nie da, host pisze o tym w logu i próbuje dalej co 10 s.

Nowe w `IWorldService`:

```csharp
// Metry litej skały na prostej między dwoma punktami jaskini: od pierwszej stałej rzeczy widzianej z jednego końca
// do pierwszej widzianej z drugiego (albo do drugiego końca, gdy ten stoi na skale). 0, gdy droga jest wolna, i poza jaskinią.
float RockBetween(Vector3 from, Vector3 to);
```

Używa tego `AcousticWall.Clear` (Player): skała wygenerowanej jaskini nie jest zbudowana z paneli dźwiękowych, więc do tej pory nie tłumiła niczego. Teraz 3 m skały lub więcej na prostej działa na słuch potwora jak ściana z paneli. W `Test_Antek` i w scenie solo nie ma `IWorldService`, więc tam nic się nie zmienia. Dźwięku dla graczy to nie zmienia: `AcousticWall.Play` liczy drogę tylko wtedy, gdy w scenie są panele.

### Pomiary w wygenerowanej jaskini (dwa okna, Rusty Vein)

- Legowisko w 26 jaskiniach: 64 do 388 m marszu i 39 do 245 m w linii prostej od ekipy, zawsze poza linią wzroku.
- Dziesięć cichych sekund w pociągu na początku zmiany: potwór ani razu nie podszedł (najbliżej 58 m), złość 0.
- Chodzi po siatce jaskini: do huku 10 do 15 m dalej w otwartej komorze doszedł na 1,0 do 1,3 m w 18 s. Ani razu nie spadł pod jaskinię i nie stał w miejscu dłużej niż 0,1 s.
- Do huku w innej komorze (27 do 29 m w linii prostej, 20 m skały) przed zmianą słuchu raz doszedł tunelami (69 m drogi w 24 s, na 1,6 m od celu), a raz nie (55 m drogi, 24 m od celu). To granica szukania drogi w `CrawlRoute`, patrz niżej. Po zmianie słuchu taki huk za skałą słyszy tylko słabo i już tam nie biegnie.
- Ten sam potwór na obu komputerach: klient rysuje go najwyżej 0,16 m od miejsca u hosta, gdy potwór przechodzi 60 do 100 m.
- Kroki i kilof klienta (prawdziwa klawiatura i mysz) dochodzą do hosta jako hałas. Złapany klient ginie z przyczyną `Monster`, ogląda żywych i wraca następnego dnia. Następnego dnia jest nowy potwór w innym miejscu.
- Klatka u hosta z potworem: średnio 3,8 do 4,7 ms, najgorsza 18 do 36 ms (dwa okna gry naraz na jednym komputerze).
- Słuch przez skałę przed zmianą: wszystkie 68 z 68 punktów jaskini za skałą (do 146 m skały) liczyły się jako wolna droga. Po zmianie: 0 z 74. Krok 8 m dalej za 6,5 m skały, bieg 14,5 m dalej za 13 m skały i kilof 18,5 m dalej za 17 m skały potwór słyszy już tylko słabo: nasłuchuje i skrada się w tę stronę, złość zostaje na 0.

### Uwagi do kodu potwora (pliki w `Monsters`, których nie zmieniałem)

1. `MonsterHearing.cs`, `OnNoise`, wiersze `bool faint = noise.Radius < .4f || distance >= range;` i dalej `Hint(...)`: słaby dźwięk nie ma żadnej granicy odległości. Uderzenie kilofa 147 do 182 m dalej, za 130 do 176 m skały, i tak przełącza potwora na `Listen`, a potem `Stalk` w stronę dźwięku. W dużej jaskini potwór przez całą zmianę powoli schodzi się do ekipy, gdziekolwiek zaczął. Propozycja: w gałęzi `faint` wyjść, gdy `distance > range * 3` albo gdy droga nie jest wolna (`!direct`), ewentualnie skalować `clarity` metrami skały z `IWorldService.RockBetween`.
2. `CrawlRoute.cs`, `Plan`, `int limit = orbit ? ... : 2800;`: szukanie drogi kończy się po 2800 węzłach co 0,25 m, czyli po kilkunastu metrach korytarza. Gdy droga do dźwięku prowadzi dłuższym tunelem naokoło, potwór idzie do punktu najbliższego w linii prostej i tam zostaje. Propozycja: większy limit rozłożony na kilka klatek albo punkty pośrednie z grafu komór (świat zna tunele).
3. `CrawlRoute.cs`, `Surface`: wszystko, co ma `Rigidbody`, nie jest powierzchnią, a pociąg i platforma windy mają `Rigidbody` kinematyczne. Potwór nie wejdzie więc do wagonu. Na starcie zmiany to dobrze, ale stanie w pociągu przez całą zmianę jest bezpieczne poza zasięgiem jego łap i skoków. Do decyzji, czy tak ma zostać.

### Znalezione przy okazji (generator jaskini)

`World/CaveTest/Scripts/Bridges.cs`, metoda `Strip`, wiersz z `new Mesh { name = "plyta" }`: w jaskini Rusty Vein o seedzie 88677 siatka niewidzialnej płyty mostu nie ma ani jednego poprawnego trójkąta i Unity pisze błąd `"plyta" mesh must have at least one non-degenerate triangle to be a valid collision mesh`. Dzieje się to tak samo u hosta i u klienta (ta sama jaskinia), gra idzie dalej, ale ta płyta nie ma kolizji. Trafiło się raz na ponad 30 jaskiń. Propozycja: nie tworzyć `MeshCollider`, gdy lista trójkątów jest pusta, i sprawdzić w tym seedzie, czy to most urwany na całej długości, czy most bez poziomej długości.

## Jedna gra: potwór, sklep i nowe rudy razem

Branch `kuba/one-game`. Opis dla ekipy: `docs/ONE_GAME.md`. Co się zmieniło przez łączenie:

- **Sklep i regał w lobby.** Stawia je `LobbyFixtures`. Pole `middle` to środek podstawy liczony od pivotu prefabu. `MainSceneBuilder` liczy go z colliderów, bo pivot sklepu jest przy ladzie, a `GetLobbyPlace` podaje środek miejsca. Towar, który sklep tworzy sam, stoi na liście `spawnedLater`: jest tylko rejestrowany w sieci.
- **Towar a pociąg.** `CargoKeeper` zna teraz `IGoods`. Towar w rękach zostaje przy graczu. Towar na półce, ladzie i regale (`IsStored`) zawsze należy do lobby, także gdy trafi tam w czasie zmiany: po śmierci gracza albo przy dokładaniu na półkę. Do powrotu ekipy jest schowany u wszystkich.
- **Ruda w locie** (decyzja Kuby z 1.01): rudę i gotówkę można złapać w powietrzu prawym przyciskiem, np. gdy wypada ze ściany. Decyduje host i uznaje też chwyt spóźniony przez sieć (`OreItem.CaughtLate`). Dostaje ją pierwszy, kto sięgnął. Duży kryształ musi leżeć.
- **Rzecz odłożona w jadącym pociągu** (ruda, piwo) staje na podłodze wagonu i jedzie dalej. Rzecz podniesiona w czasie jazdy należy do gracza.
- **Początek gry.** `RunStarted` przychodzi zaraz po starcie hosta. Wcześniej pierwsze zamówienie pociągu kasowało zakupy zrobione przed wyjazdem.
- **E i lewy przycisk myszy.** Gdy świat ma swoją akcję pod E, `PlayerInteractor` nie pokazuje swojej podpowiedzi. Z rzeczą ze świata w ręce kilof nie macha, a z towarem albo rudą w ręce świat nie daje nic do podniesienia (`ClickTaken`, `HandsFull` w `ILocalBody`).
- **Napisy o pociągu.** W grze sieciowej mówi o nim tylko `ShiftPanel`. Mała linijka u góry została w scenie solo.
- **Szyldy sklepu i podpowiedź przy celowniku** są rysowane zestawem terminala: `PixelPlate` (Economy) na obiektach, `PromptPlate` (Player) na ekranie. Test sklepu czyta litery z obrazka na szyldzie, więc nowy szyld nie potrzebuje niczego dodatkowego.
- **Testy.** `-netsmoke host|client -shop -shift 40` to zakupy we dwóch i wyjazd z towarem (`NetSmokeShop.cs`). `-fps 60` ogranicza liczbę klatek w oknach, których nikt nie ogląda. `-gfx low|medium|high` ustawia jakość tylko na ten test. Przed wydaniem puść `-day` też na `medium`: tam dalekie modele są podmieniane na prostsze (`Detail.cs`), a na `high` nie.

## Wszystkie potwory na każdej wyprawie: Vesper, pająki, skrzaty i skamieniali górnicy

- **Przychodzi cała pula** (decyzja Kuby z 1.01.2027). `CaveMonster` (Core) tasuje na hoście wszystkie wpisy z puli typu jaskini (`MonsterPool.PrefabsFor`) i wpuszcza je po kolei. To, co otwierało poprzednią zmianę, nie otwiera następnej. Pulę trzyma `Player/Resources/CaveEncounterSettings.asset`, we wszystkich trzech jaskiniach te same cztery wpisy. Nowy potwór dopisany do puli przychodzi od razu na każdej wyprawie. Build Main scene wpisuje ją do prefabu `DayManager`, a `ConnectionManager` rejestruje wszystkie prefaby z puli u hosta i klientów.
- **Kolonia** to prefab z `ICaveColony` (nowy interfejs, implementuje `SpiderColony`). Pojawia się dopiero, gdy stoją rudy (`CaveOres.Placing`), bo pająki kopią nory przy złożach. Przed `Spawn` dostaje jaskinię i odstęp między norami (`ServerEnter`).
- **Kiedy przychodzą:** pierwszy po `arriveAt`, ostatni około `lastAt` zmiany (0,66, czyli 9,9 z 15 minut), reszta równo pomiędzy, każdy poza pierwszym do `spread` (0,04, czyli 36 s) wcześniej albo później. `CaveMonster.Current` to pierwszy, `Follower` drugi, `Arrived(i)` każdy z `Expected`. W testach `-second <nazwa>` dodaje drugiego w połowie zmiany do tego z `-encounter`.
- **Skamieniali górnicy** (`Petrified`, wpis we wszystkich jaskiniach): stoją, dopóki patrzy na nich ktokolwiek żywy, a niewidziani idą do najbliższego gracza poza okolicą pociągu. Host zna tylko obrót ciała gracza, więc kąt patrzenia jest szerszy niż ekran. Obrót w czasie zamachu zatrzymuje cios. Rozbija ich 8 uderzeń kilofa, każde to hałas `Mining`. Liczby: `Monsters/Data/PetrifiedSettings.asset`, prefab buduje menu Mine Your Business > Build petrified miners, test: `-netsmoke host|client -day -petrified -shift 600`.
- **Nikogo nie ma na początku.** Pierwszy przychodzi po spokojnej części zmiany (`CaveMonsterSettings.arriveAt`, 4,5 z 15 minut). Nory otwierają się po jednej, co `colonyStep` zmiany (63 s z 15 minut). Żadna nie otwiera się bliżej niż 9 m od żywego gracza ani na jego oczach (do 30 m). Testy ustawiają `CaveMonster.AtOnce`.
- **Znika razem z Vesperem**: po zamknięciu drzwi na drogę do domu, po odwołanej wyprawie i na końcu gry. Kto siedzi wtedy w norze, wraca na miejsce, z którego go porwała.
- **Jad kończy się razem z kolonią.** Kły należą do niej, więc po odjeździe pociągu nikt nie traci już zdrowia i nie musi nic wyjmować.
- **Gdzie nie ma nor** (`PitSites`): na przystanku, bliżej niż 6 m od torów pociągu i 2,6 m od torów wózków, oraz tam, gdzie gracz nie obejdzie nory poza zasięgiem łap.
- **Kto jest na pociągu** (`PlatformRider`), tego nora nie złapie.
- **Kły widać na prawdziwej siatce** (`MinerSkin.cs`): własne na lewym przedramieniu przed oczami, cudze na ubraniu górnika, w każdym stroju. `PlayerMiner.HoldForearm` podnosi rękę, gdy gracz patrzy w dół.
- **Klawisz X** („PULL OUT FANG") zmienisz w SETTINGS > CONTROLS. Napisy są po angielsku, na `PromptPlate`.
- **Rój** goni po ziemi od 2,85 m i łapie dopiero przy dotknięciu. Nie rusza nikogo na jadącej windzie i w pociągu, na linie, w wagoniku ani w głębokiej wodzie. Dopóki ofiara jest ciągnięta, kolega wyciąga ją, trzymając X (`rescueSeconds`).
- **Skrzaty** (`BriarRing`) też są `ICaveColony`. Schodzą się dopiero przy graczach, poza stacją. Uderzony albo nadepnięty skrzat zwołuje resztę i rosną w wilki za plecami winnego. Kto jest w pociągu (cały skład, `InTrain`), tego nie ścigają. Gdy ktoś żywy jest w pociągu, a poza stacją nie ma już nikogo, cały krąg znika (`leaveSeconds`) i zbiera się na nowo przy pierwszym, kto odejdzie od stacji. Wilki najpierw maleją.
- **Do testów**: `-encounter vesper|spiders|briars|petrified` u hosta wpuszcza tylko tego jednego, `-encounter random` wszystkie, jak w grze, a `-netsmoke frames -seed 7 -encounter random` wszystkie od pierwszej sekundy (najgorszy przypadek dla klatek). Testy `NetSmoke` dostają Vespera, o ile nie poproszą o coś innego.
- **Testy**: `-netsmoke host|client -day -allmonsters -shift 240` (cała pula w jednej zmianie), `-netsmoke host|client -day -spiders -shift 240` (dwa okna, dwa dni, z ratowaniem), `-netsmoke host|client -day -gnomes -cave 1 -shift 240` (skrzaty), `-netsmoke world -selftest pits -caves 10` (nory w wielu jaskiniach i dojście pieszo), `-netsmoke frames -seed 7 -encounter spiders` (klatki w jednym oknie).
- **Skinwalker** jest w repo, ale nie w puli i nie w scenie `Main`. Uruchamia go tylko `Test_Antek`.

## Rudy w jaskini

Host rozstawia rudy na każdą zmianę. Robi to `CaveOres` (Core, komponent na prefabie `DayManager`): po `DayStarted` szuka miejsc w ścianach (najpierw po jednym w każdej komorze, potem kolejne) i dzieli na nie pulę jaskini (`OreCatalog.PoolFor`: Rusty Vein 1800 $, Fungal Hollow 1890 $, Flooded Shaft 2000 $, nigdy więcej, najwyżej 2% mniej), i osadza je w ścianach (`Player/Prefabs/OreDeposit.prefab`) w miejscach z `IWorldService.WallSpots`. Osobnych głazów na podłodze już nie ma. Rud jest około 100-115 w każdej jaskini: większość po 6-15 $, około 10% po 30-100 $, kilka po 100-250 $ (`averageValue`, `cheapest`, `dearest`, `spread`, `rare` w `CaveOreSettings`). Droższe leżą raczej głębiej, a warta ponad 100 $ nigdy bliżej niż 90 m od pociągu (`dearNear`, `nearestDear`). Ta sama jaskinia (typ i seed) daje te same rudy.

- `IOreDeposit` (nowy, implementuje `OreDeposit` z Player): kamień z rudą widziany przez Core. `ServerSetup(typ, kg, seed)` między `Instantiate` a `Spawn`. Lokalna oś +Y patrzy ze ściany (albo z podłogi). Gdy patrzy w bok, ruda siedzi wprost w ścianie, bez osobnej skały wokół, a każde uderzenie wgniata ścianę przy niej. Na podłodze buduje głaz jak dawniej, a ruda wystaje wtedy po stronie +Z.
- `IWorldService.WallSpots`: miejsca na rudę w gołym kamieniu ścian, od najbliższego. `Position` leży na ścianie na wysokości rąk, `Normal` patrzy ze ściany, przed nią jest wolna, równa podłoga. Nigdy na mchu ani trawie. Są tu też ściany na dnie szybów z liną, za syfonami i za bramą. Liczy je `Cave.Seams` (`CaveSeams.cs`).
- `IWorldService.WallLook(punkt)`: materiał skały i kolor ściany w tym miejscu, żeby okruchy przy rudzie wyglądały jak ściana.
- **Kopanie gołej ściany:** każda skalna ściana daje się wgnieść najwyżej o około 40 cm, więc tunelu nie da się zrobić. Kilof woła na hoście `GameServices.Digger.ServerDig(punkt, normalna, promień, głębokość)` (`IWallDigger`, robi to `CaveOres`). Host pyta `IWorldService.CanDent`, zapisuje `WallDent` na liście sieciowej, a każdy komputer pokazuje go przez `DentWall`, zawsze w tej samej kolejności. Kolizje ściany się nie zmieniają. `WallFace(punkt, normalna)` daje widoczną powierzchnię skały razem z wgnieceniami. Wielkość jednego uderzenia: `dentRadius` i `dentDepth` w `MiningSettings`. Wyłącznik kopania gołych ścian: `digWalls` w `Player/Data/MiningSettings.asset`, liczy się wartość u hosta (do testów `-nodig` u obu). Rudy dalej wychodzą ze ścian.
- `IWorldService.CaveMultiplier`: ile płaci ta jaskinia (1 na Rusty Vein, 1,8 na Fungal Hollow, 2,2 na Flooded Shaft), 0 poza jaskinią. Decyduje o puli i o tym, jak daleko od pociągu leży najdalsza ruda (`farthestInWorst`, `farthestInBest` w `CaveOreSettings`, teraz oba 420 m). Wartości rudy nie mnoży się przez to drugi raz.
- `IWorldService.RockBetween` pomija głazy z rudą, żeby nie wygłuszały potworowi kroków.
- Sprzątanie: gdy pociąg jest już w tunelu, host usuwa wszystkie głazy i każdą rudę (`ICargo`), która została w jaskini (`CargoKeeper.LeftInCave`). Ruda w lobby, w wagonie i w rękach zostaje.
- Liczby są w `Core/Data/CaveOreSettings.asset`: odstęp głazów, najbliższy głaz od pociągu, jak mocno głębokość decyduje o wartości.
- Host uruchomiony z `-noores` zostawia jaskinie bez rud. Testy `NetSmoke` też ich nie stawiają, bo same używają wolnych punktów. Wyjątek to `-ores`.
- Testy: `-netsmoke host|client -day -ores` (dwa okna, dwa dni) i `-netsmoke world -selftest ores -caves 100` (wiele jaskiń każdego typu: suma i dojście pieszo do każdej rudy).
- **Wielki kryształ na 2 osoby** (`Player/Prefabs/HeavyCrystal.prefab`, ruda nr 25, Heart of the Mountain) stoi luzem na podłodze w mniej więcej co drugiej jaskini, 100-220 m od pociągu. Waży 20-35 kg, jest wart 280-490 $, a ta kwota mieści się w puli jaskini, więc zwykłe rudy są wtedy trochę tańsze. Liczby: `crystalChance`, `crystalNearest`, `crystalFarthest` w `CaveOreSettings`. Miejsce wybiera `CaveOres.PlanCrystal`, Core zna kryształ tylko jako `ICargo` i `ICrystal`. Zostawiony w jaskini przepada.
- Kryształ jedzie pociągiem i windą w rękach: na ruchomej podłodze każdy komputer sam kładzie go między swoimi kopiami graczy (`HeavyCrystal.Ride`). Gdy nosiciele zostaną przeniesieni w inne miejsce, kryształ przeskakuje za nimi, a para rozpada się dopiero po 0,75 s za dużej odległości.
- Test kryształu: `-netsmoke host|client -day -crystal -nomonster` (dwa okna). Samo `-crystal` u hosta stawia kryształ w każdej jaskini.
- Jest 100 rud (`OreCatalog.Defaults`). Nowe dopisuje się tylko na końcu listy, bo numer rudy to jej miejsce. Potem w Unity: Mine Your Business > Ores > Copy all ores from the code. Nowe kształty (`OreShape`) też tylko na końcu.

## Postać gracza: górnik z garderoby

Gracz wygląda jak górnik Gabulozy (`CaveTest.Miner`), w ubraniu z garderoby. Mechanika Antka (podnoszenie, kilof, picie, upadek) działa po staremu.

- **`Player/Scripts/PlayerMiner.cs`** siedzi na prefabie gracza. Dodaje go Mine Your Business > Build Main scene.
- **Klockowa postać „Miner" w `Player.prefab` zostaje, ale jest niewidoczna.** `Pickaxe`, `MinerStride` i kufel dalej ustawiają jej ręce. Górnik z garderoby kładzie dłonie tam, gdzie ona ma rękawice, a kilof przesuwa się do jego dłoni. Nie zmieniaj nazw `Shoulder_R`, `Glove`, `Head`, `Pickaxe`, `Leg`, `Boot`, `Sleeve`, `Helmet`, `Brim`.
- **Wygląd po sieci.** Właściciel wysyła tekst `MinerLook.Saved` (`NetworkVariable`, pisze właściciel). Zmiana w garderobie idzie do wszystkich od razu. Kto nic nie wybrał, jest Januszem (`MinerLook.Default`, czyli `Presets[0]`).
- **Własne ręce** (`MinerArms.cs`) to rękawy i dłonie tego samego górnika, ustawiane na punktach `Hand_*` i `Sleeve_*` z `FirstPersonRig.prefab`. Ruch rąk dalej liczy `FirstPersonRig.cs`. Patrząc w dół widać własny tułów i nogi, tak jak w scenie solo.
- **Dwa okna na jednym komputerze** mają wspólny zapis wyglądu. Do testów: `-look 0` do `-look 3`.
- **Testy.** `-netsmoke host|client -model` ustawia obu graczy do zdjęć: zamach, chód, schody, ruda, piwo, upadek, śmierć, winda, pociąg, jaskinia (`NetSmokeModel.cs`). `-model -ores -film <folder>` nagrywa jeden dzień pracy (`NetSmokeModelFilm.cs`).
- **Zmiany w plikach Gabulozy:** `Miner.cs` (`MinerLook.Changed`, `Default`, `Try`, parametr `cave` w `Create`, `MinerBody.Heads`), `MinerPose.cs` (tablica `arm`), `CrewLamps.cs` (lampa zaczyna się przed kaskiem). Scena solo wygląda jak przedtem.
- **Chodzenie.** `PlayerMiner` używa `MinerWalk` Gabulozy zamiast klipów Walk i Run, u właściciela i u innych, także na jadącym pociągu i windzie.
- **Lustra.** Własne ciało nie ma głowy, żeby nie zasłaniała oczu. Dlatego lustro rysuje drugiego górnika (`MinerReflection.cs`), którego nie widzi żadna inna kamera.

## Miny graczy

- **Miny** (`FaceMoods.cs`): Calm, Scared, Terror, Pain, Weak, Drunk, Tired, Strain, Happy, Sad, Drinking, Dazed, Dead. Kolejność idzie po sieci, nowe dopisuj na końcu.
- **Kto decyduje.** Minę wybiera komputer właściciela (`PlayerMinerFace.Reason`) i wysyła jej numer (`NetworkVariable` w `PlayerMiner`). Silniejszy powód wygrywa (`Rank`).
- **Usta przy mówieniu** nie idą po sieci: każdy komputer sam słyszy głosy (`VoiceChat.LoudnessOf`, u siebie `Level`).
- **Skąd się biorą.** `MinerCharacter.fbx` nie ma ruchów twarzy. `FaceShapes.cs` liczy je z wierzchołków, a `MinerFace.cs` dokłada jako blend shapes. Części twarzy poznaje po nazwach materiałów (`EyeWhite`, `Pupil`, `Skin`, `Hair`, `MouthDark`, `Teeth`, `GoldTooth`), więc nie zmieniaj ich w modelu.
- **Źrenice** chodzą po krzywiźnie oka w kilku krokach, a na boki każde oko ma własny ruch (`RightOfLeft` i trzy podobne). Zsumowane ruchy wciągały źrenicę w gałkę oczną.
- **Warstwy ubrań** (`Layers` w `HairCap.cs`): części, które w modelu leżą na tej samej powierzchni, migały. `Miner.Create` pogrubia każdą warstwę o kilka mm. Nowe ubranie: dopisz liczbę w `Layers.Out`, jeśli leży równo z innym.
- **Radość i smutek** może wywołać każdy system na każdym komputerze: `GameEvents.RaiseLuckTurned(miejsce, dobrze)`. Robi to ruletka.
- **Test:** `-netsmoke host|client -faces -shots <folder>` (klient z `-look 0`), zdjęcie każdej miny.

## Upadki i ragdoll w sieci

- Upadek liczy host (`Player/Scripts/PlayerFall.cs`). Liczby są w `PlayerSettings`: po ilu metrach w powietrzu ciało wiotczeje (`limpFall`), od ilu metrów przewraca lądowanie (`ragdollFall`), od ilu obrażenia (`harmlessFall`, `fallDamagePerMetre`).
- Host ogłasza rzut wszystkim. Każdy komputer sam liczy, jak leci ciało (`MinerTumble.cs`), więc ręce i nogi mogą się trochę różnić. Miejsce wstania jest jedno i to samo u wszystkich.
- **Każde zagrożenie** woła `Game.Hit(prędkość, obrażenia, czyMożeZabić, tekst)` na komputerze gracza, którego trafiło (na hoście `PlayerHealth.ServerHit`). Host odejmuje zdrowie i rzuca ciałem, także gdy to śmierć. Kto już leży, tego trafia tylko coś śmiertelnego. `Game.Struck` zostaje dla pociągów w lobby.
- **Ciało po śmierci** zostaje do ożywienia gracza albo zmiany jaskini. Miejsce podaje host (`Remains`), więc u wszystkich leży tam samo. Dotyczy to też śmierci od potwora.
- **Bezwładne ciało, które ma swoje miejsce** (`MinerLimp.cs`): zwisa za dłonie na linie do huśtania, płynie w silnym prądzie, leży pod potworem.
- **Wspinanie po linie w szybie** (`MinerClimb.cs`): ręka za ręką, dłoń stoi w miejscu na linie, a ciało ją mija, buty ściskają linę i są podciągane razem. Liczy się z ruchu ciała na każdym komputerze osobno, nic nie idzie przez sieć.
- **Łapanie liny w locie:** E w skoku albo w spadaniu łapie linę na dowolnej wysokości. E można trzymać wcześniej, dłonie zamkną się, gdy lina będzie blisko (`CaveRig.Reach`). Kto leci już bezwładnie (`limpFall`), ten nie złapie.
- **Po puszczeniu liny** gracz łapie równowagę klawiszami ruchu (`FlightDriver`, liczby w `BalanceSim.cs`). Przechył poniżej 40° to lądowanie na nogach, większy to ragdoll. Grzyb-sprężyna tylko kołysze.

## Menu główne i intro w scenie Main

- **`NetMenu`** (World) siedzi na obiekcie `Menu` w scenie `Main` i ma podpięte `ConnectionManager` oraz kamerę menu. Wstawia go Mine Your Business > Build Main scene. To jest to samo `MainMenu` co w scenie solo, część sieciowa jest w `MainMenuNet.cs`.
- **Przed połączeniem** nie ma gracza ani lobby, więc menu ma własną scenę (`MenuStage`): kamerę, światło, efekty obrazu i grafikę. Znika tuż przed budową lobby (`NetWorld.Opening`) i wraca po wyjściu.
- **PLAY** bez zapisów (sekcja „Zapisy gry”) woła `HostAsync` i od razu jest intro, potem gra. Bezpośrednie `HostAsync()` z testu pomija intro i poczekalnię.
- **HOST GAME otwiera poczekalnię** (`MainMenuRoom.cs`, stan w `DayManager.Room.cs`, dostęp przez `GameServices.Room`, `ICrewRoom`): kod gry, lista graczy z imionami, liczba graczy. O starcie decyduje host przyciskiem START GAME, wtedy intro rusza u wszystkich od początku. Menu ustawia przed `HostAsync` flagę `ConnectionManager.WaitForCrew`, która działa na jedną grę.
- **Kto dołączy po starcie:** gdy intro jeszcze trwa u hosta (około 70 s), ogląda je u siebie od początku. Później wchodzi prosto do lobby. Podczas wyprawy i w nocy dalej nie da się dołączyć.
- **Każdy ogląda intro u siebie.** Ma swoją kopię platformy windy (`Lift.Twin`), swoją kamerę i swoje miejsce aktora. Prawdziwa winda i ciało gracza stoją w tym czasie w lobby i film ich nie rusza. Gdy ekipa odjedzie pociągiem, film się kończy.
- **Pomijanie cutscenek** (`Cutscenes.cs`): przytrzymana spacja działa dopiero, gdy ten komputer obejrzał dany film raz do końca. Intro, przegrana i wygrana liczą się osobno, zapis jest w PlayerPrefs (`CaveTest.seen.*`), nic nie idzie przez sieć. Bez tego E nie przewija też kartek w intrze, a przy spacji jest napis `Cutscenes.Locked`. Nowy film: woła `Cutscenes.Done` na końcu i pyta `Cutscenes.Seen` przed pominięciem. `-netsmoke` zaczyna z pustym zapisem w pamięci (`Cutscenes.Trial`) i prawdziwego nie rusza.
- **Pauza jest jedna.** `Hud.EscMenu` mówi, że Esc należy do menu, a `ILocalBody.EscTaken`, że Esc zamyka teraz kartę zdrowia. `Hud.Hidden` chowa małe napisy innych systemów pod menu i filmem.
- **Ustawienia** (`Options`, `Binds`) działają na gracza sieciowego: czułość, odwrócenie myszy, pole widzenia, wstrząsy kamery i klawisze. Nowy klawisz w kodzie gracza czytaj przez `CaveTest.Binds.Of(Key.X)`.
- `ConnectMenu`, `ConnectPage` i `PausePage` zostają w repo, ale scena `Main` ich nie używa.
- **Test.** `-netsmoke host|client -menu` to menu, ustawienia, poczekalnia (`NetSmokeRoom.cs`: imię, wyjście i powrót, start, wyjście hosta), intro u obu, pauza, wyjście i błędy połączenia. Z `-whole` jest PLAY bez poczekalni i dołączenie w trakcie intra i po nim.

## Aktualizacja gry z menu

- **Przycisk UPDATE** (złoty, prawy dolny róg menu głównego, `MainMenuUpdate.cs`) pojawia się tylko wtedy, gdy na GitHubie jest nowsza wersja. Jedno kliknięcie pobiera, sprawdza, podmienia pliki i włącza grę od nowa. Bez kliknięcia nic się nie pobiera. Kto w trakcie pobierania zacznie grać, gra dalej, a po powrocie do menu widzi RESTART TO UPDATE.
- **Wydanie** musi mieć: tag `v` i numer (`v0.11`), oznaczenie Latest (nie pre-release) i plik `MineYourBusiness-win64.zip` z grą w środku (`MineYourBusiness.exe`, obok `MineYourBusiness_Data`). Numer w `bundleVersion` musi być ten sam co w tagu, inaczej gra będzie w kółko proponować tę samą wersję. Suma sha256 przychodzi z GitHuba (pole `digest`), osobnego pliku nie trzeba.
- **`Updater`** (`Core/Update`) pyta tylko repo `KubaCh7/Mine_Your_Business`. Działa wyłącznie w zbudowanej grze na Windows, nie w edytorze, nie w testach bez `-update` i nie w folderze Steam (`steamapps`).
- **`UpdateFiles`** robi wszystko w folderze `_update` obok gry. Podmianę robi `swap.cmd`, gdy gra się zamknie: stare pliki idą do `old`, nowe na ich miejsce. Gdy coś się nie da ruszyć przez pół minuty, wszystko wraca i włącza się stara gra. `_update` znika przy następnym starcie. Podmieniane jest tylko to, co jest na górze zipa. Zapisy i ustawienia leżą gdzie indziej i zostają.
- **Test** (jedno okno, bez internetu, na kopii builda): `-netsmoke host -update -updatezip <zip z tego samego kodu> -out <folder>`. Wynik w `host.txt`, a po podmianie nowa gra dopisuje `client.txt`. Z `-updatebad` suma się nie zgadza i gra ma zostać nietknięta.

## Wersja na macOS

- **Budowanie** na Windowsie z modułem Mac Build Support (Mono): `-executeMethod MineYourBusiness.Core.EditorTools.TestPlayerBuild.Build -buildMac -buildRelease -buildOut <folder>`. Wychodzi `Mine Your Business.app` na Apple silicon i Intela. Taki plik jeszcze się na Macu nie włączy, bo nie ma podpisu.
- **Podpis, paczki i próba** są w GitHub Actions na prawdziwym Macu (`.github/workflows/mac.yml`, skrypty w `mac/`). Folder `.app` spakowany jako `MineYourBusiness-mac-unsigned.zip` trafia do szkicu wydania `mac-build`, a wracają tam `MineYourBusiness-mac.dmg` (dla gracza) i `MineYourBusiness-mac.zip` (dla przycisku UPDATE).
- **Wydanie** z Makiem ma oba te pliki obok plików na Windows. Bez zipa na Maca gra na Macu po prostu nie proponuje aktualizacji. Nazwy plików na Windows się nie zmieniają.
- **UPDATE na Macu** (`MacUpdate.cs`) podmienia całe `.app`. Gra włączona prosto z pobranych plików albo o zmienionej nazwie otwiera stronę pobierania: najpierw trzeba ją przeciągnąć do Aplikacji.
- **Podpis jest bez konta Apple**, więc przy pierwszym uruchomieniu gracz musi zezwolić na grę w Ustawieniach systemowych > Prywatność i ochrona > Otwórz mimo to.
- **Czego na Macu nie ma:** status na Discordzie i test rozpoznawania mowy `PolishCallReader`, oba są tylko na Windows.

## Tutorial z lektorem

- **`Tutorial`** (World, na obiekcie `Game`, tylko gra sieciowa) mówi głosem z intro. Kwestie, napisy i czasy są w `TutorialPlan.cs`, nagrania w `Resources/CaveTest/Tutorial/*.mp3`. Bez nagrania zostaje sam napis.
- **Każdy ma swój.** Nic nie idzie przez sieć, nikt na nikogo nie czeka, potwór lektora nie słyszy.
- **Krok włącza się, gdy pasuje do chwili** (`When`), i kończy, gdy gracz zrobi swoje (`Did`), chwila minie albo skończy się cierpliwość (`Step.wait`). Kwestia raz powiedziana albo pominięta nie wraca w tej samej grze (`Options.Lessons`, jeden bit na krok, dlatego nowe kroki dopisuj na końcu). Ostatnie 4 minuty zmiany należą do powrotu do pociągu.
- **Urobek** (prośba Kuby z 2.01): pełny plecak to powrót do pociągu i wysypanie rud na podłogę (`Full`), w lobby rudy idą do starego wózka (`Trolley`), a z wózka na windę (`Lift`). Coś w lewej ręce: lektor raz mówi, jak to wyrzucić (`Left`).
- **W każdej nowej grze leci od początku** (decyzja Kuby z 2.01). Którą grę gra ekipa, mówi `IDayState.GameId`: wczytany zapis ma tę samą nazwę, gra po przegranej nową. Każdy komputer pamięta w PlayerPrefs kroki z ostatnich 40 gier, więc po wczytaniu zapisu tutorial idzie dalej, także u kolegi, który znów dołączy.
- **Pomijanie:** przytrzymane N pomija tylko krok z ekranu, następne dalej przychodzą. Jedno naciśnięcie to jeden krok. Cały tutorial wyłącza TUTORIAL w ustawieniach (GAME), a wyłączony i włączony zaczyna w tej grze od początku.
- **Klawiszy lektor nie nazywa**, bo gracz może je zmienić. Są w bursztynowej linijce na karcie (`Tutorial.Goal`, przez `Binds.Name`).
- **`ILocalHands`** (`LocalHands.Mine`, robi to `PlayerCarry`) mówi, co lokalny gracz ma przy sobie i gdzie jest najbliższa ruda.
- **Testy:** `-netsmoke` wyłącza tutorial, chyba że jest `-tutorial` (wtedy zaczyna od zera i nie zapisuje kroków). Kroki od plecaka do końca: `-netsmoke host -tutorial -lessons -nomonster -shift 380`. Sprawdzian nagrań, napisów i znaczników: `-netsmoke world -selftest tutorial -tutorial`.

## Ręka, rzut i sloty

- **Trzymanie.** Rzecz jest w ręce tak długo, jak gracz trzyma prawy przycisk (`Grab`). Po puszczeniu `PlayerInteractor` prosi hosta o upuszczenie i ponawia prośbę co 0,25 s, dopóki rzecz jest w ręce. Nad ladą i regałem puszczenie oddaje towar. Nieopłacony towar wraca na półkę.
- **Rzut.** Q (`Throw`) ładuje rzut do 1,2 s, siła 0-1 idzie do hosta. Ruda: 3-13 m/s podzielone przez √(1 + kg/9), więc 30 kg leci wolniej niż połowa prędkości lekkiej. Dużego kryształu nie da się rzucić.
- **Puste ręce** są poniżej kadru. Prawa podnosi się tylko z rzeczą albo z kilofem ze slotu, lewa tylko z tym, co włożył do niej klawisz F.
- **Sloty.** Trzy na gracza, trzyma je host w `PlayerCarry`. Na początku są puste. Rzecz w ręce i 1/2/3 przypisuje ją do slotu, bez niczego w ręce 1/2/3 wyjmuje narzędzie. Do slotu wchodzi kilof i opłacony towar. Rudy, zwykłe rzeczy i nieopłacony towar nie wchodzą. W slotach mieści się jeden kilof, drugi można tylko trzymać, rzucić albo komuś dać.
- **Kilof** to zwykła rzecz (`LooseItem`). Cztery wiszą w lobby na stojaku przed windą (`PickaxeRack`, miejsce `LobbyPlaces.PickaxeRack`, decyzja Kuby z 31.12). `LooseKeeper` wiesza je raz na początku gry. Zgubiony nie wraca, dopiero nowa gra zabiera stare kilofy (także ze slotów) i wiesza cztery nowe. Kilof ze sklepu to ta sama rzecz (`ItemId` 7, tylko kilof jest wśród `LooseItem` towarem `IGoods`). Rzecz od 12 kg albo dłuższa niż 60 cm gracz niesie oburącz, jeśli lewa ręka jest wolna, i nie da się jej przełożyć pod F (`HandItems.Big`). Ze slotu wyrzuca go przytrzymane Q (co najmniej 0,4 naładowania, krótkie naciśnięcie nic nie robi). Wbudowany kilof w slocie 1 (`PlayerCarry.BuiltInPickaxe`) mają tylko testy i sceny bez świata.
- **Lewa ręka.** F przekłada trzymaną rzecz do lewej ręki i nie trzeba już trzymać przycisku. Prawa wraca do kilofa i może kopać. F + Q rzuca z lewej ręki, samo Q z prawej. Duży kryształ potrzebuje obu rąk.
- **Rzeczy świata.** Kubki, stołki, beczki i graty z jaskini każdy komputer buduje sam jako `CaveTest.Loose`. Gdy ktoś jedną ruszy, host stawia w jej miejsce `LooseItem` i od tej chwili widzą ją wszyscy tak samo. Numerem rzeczy jest jej miejsce na liście, więc lista musi być na każdym komputerze w tej samej kolejności. Im cięższa rzecz, tym wolniej idzie gracz (od 6 kg, przy 30 kg 55% prędkości).
- **Lampa na kasku** jest pod T. Jej stan zna cała ekipa (`ILamp.LampOn` na graczu).
- **`IGoods.IsCarried` jest prawdą także dla rzeczy schowanej w slocie.** `PlayerCarry.Loose` = coś trzymane przyciskiem, `Occupied` = cokolwiek poza kilofem widać w ręce, `PickaxeOut` = kilof w ręce.
- **Klawisze.** Q, F, T i 1/2/3 zmienisz w SETTINGS > CONTROLS, podpowiedzi pokazują wybrany klawisz. Otwarta mapa bierze Q na zmianę piętra (`ILocalBody.ThrowTaken`), a rzecz świata w ręce blokuje trzymanie, rzut i sloty (`ClickTaken`). Ekrany lobby blokują wszystko (`InputLocked`).
- **Śmierć i wyjście z gry** opróżniają ręce i wszystkie sloty. Przewrócenie przez potwora otwiera tylko ręce.
- Testy na dwa okna: `-netsmoke host|client -hands` oraz `-lift` (kilof, rzeczy świata, lewa ręka, lampa). Testy bez myszy ustawiają `PlayerInteractor.GripLocked`.

## Wózek

- `Cart.cs` (prefab `Economy/Prefabs/Cart.prefab`, buduje go Build shop). To `ICargo`, więc jedzie pociągiem i windą, a zostawiony w jaskini znika razem z ładunkiem.
- **Pchanie:** prawy przycisk na uchwycie. Każdy komputer sam ustawia wózek przed swoją kopią pchającego gracza. Nie da się biec ani skakać.
- **Ładunek:** do 6 rud albo stosów. W wózku to tylko liczby (`CartLoad`), wyjęcie tworzy nowy `OreItem` o tej samej wadze i stanie. `Value` liczy się do ekranu kłoty, ale szuflada u szefa bierze tylko same rudy, więc trzeba je wyjąć.
- Test na dwa okna: `-netsmoke host|client -cart`.

### Stary wózek sklepowy

Prośba Kuby z 1.01: zniszczony wózek ze starej cywilizacji stoi w lobby i pozwala szybciej wozić rudy do sprzedaży.

- To ten sam `Cart.cs` i ten sam prefab, tylko z `Cart.Old` (`ServerMakeOld` przed `Spawn`). Wygląd robi kod: `CaveTest/Scripts/ShopTrolley.cs`.
- Jest zawsze jeden i za darmo. Pilnuje go `Core/Day/DayManager.Trolley.cs`, miejsce: `LobbyPlaces.Trolley` przy drodze z pociągu na plac. Nowa gra daje pusty.
- Mieści 25 rud albo stosów (kupny 6, decyzja Kuby z 2.01). Można z nim biec.
- **Plecak nad wózkiem:** kto stoi przed wózkiem (do 1,5 m) i wysypuje plecak, temu każda ruda trafia prosto do kosza (`Cart.Before`, `ServerPour`), nie przez fizykę. Pełny wózek nic nie bierze, reszta zostaje w plecaku. Tak samo działa wózek ze sklepu. Przy wózku na torach decyduje `CaveRig.IntoCart`.
- **Wysypywanie:** podczas pchania przytrzymany lewy przycisk przechyla go i rudy wypadają przodem jedna po drugiej (`ServerTip`). Przy szufladzie szefa wpadają prosto do niej.
- **Nie jedzie do kopalni.** Wepchnięty do pociągu albo zrzucony w przepaść wraca z ładunkiem na swoje miejsce. Do kopalni jest wózek ze sklepu.
- Zapis: `SavedKind.Trolley`, z ładunkiem.
- **Zagrody ORE BAY już nie ma** (decyzja Kuby z 2.01). Wolna podłoga po niej to `LobbyPlaces.LostOre`: tam ląduje ruda i wózek, które wypadły poza lobby (`DayManager.ServerRescue`), oraz rzeczy z pociągu po wczytaniu zapisu. Ruda, która w starym zapisie leżała w zagrodzie, leży dalej w tym samym miejscu na podłodze.
- Test na dwa okna: `-netsmoke host|client -trolley -nomonster -shift 60`.

## Plecak na rudy

- `Backpack.cs` (prefab `Player/Prefabs/Backpack.prefab`, buduje go Build main scene). To `ICargo`, więc jedzie pociągiem i windą, a zostawiony w jaskini przepada z zawartością. Wygląd i kształt robi kod (`BackpackModel`, `Awake`).
- **Skąd:** 4 wiszą w pociągu przy przednich drzwiach, E zdejmuje jeden, tylko w kopalni i jeden na gracza (`Backpacks`, `TrainInsidePlan.Hooks`). Zgubiony wraca na hak, nowa gra zabiera wszystkie.
- **Klawisze:** G z pustymi rękami bierze plecak z pleców albo z podłogi do rąk, drugie G zakłada go na plecy. Q stawia go otwartego na podłodze. Przytrzymany lewy przycisk wysypuje rudy po kolei, prawy przycisk wyjmuje jedną z plecaka na podłodze.
- **Ładunek:** `MiningSettings.packRoom` (10) rud, bez dużego kryształu i gotówki. Ruda musi wpaść przez otwór (trigger nad krawędzią) albo zostać nad nim puszczona. W środku to tylko liczby (`CartLoad`), jak w wózku. Dna nie widać.
- **Na plecach** to `PlayerCarry.Pack`, w rękach `PlayerCarry.HeldPack`. Waga liczy się do `LoadKg`, ale zwalnia osobno i lekko: do 20 kg wcale, przy 60 kg do 80% prędkości (`PlayerSettings.packSpeedMultiplier`, `PlayerMovement.Burden`). Rzecz w rękach zwalnia dodatkowo.
- **Śmierć:** plecak zostaje obok ciała z rudami i może go wziąć ktoś inny. Przewrócenie zabiera go tylko z rąk.
- Test na dwa okna: `-netsmoke host|client -pack -nomonster -shift 130`.

## Kłota (norma)

- **Zasady.** 1 dzień = 1 wyjazd, spłata po trzecim. Kolejne kwoty: 1000, 2000, 3000, 4000 $, potem stale 4500 $. Trzy wyjazdy dają najwyżej 4950 $ w Rusty Vein i 6000 $ we Flooded Shaft, więc żadna kłota nie może być wyższa niż 4950 $ (`Economy/Data/QuotaSettings.asset`).
- **`QuotaManager`** (Economy) siedzi na prefabie `DayManager`. Dodaje go Mine Your Business > Build Main scene. Liczy host, wszyscy czytają przez `GameServices.Quota` (`IQuotaState`).
- **`Stash`** to suma `ICargo.Value` rud w lobby (też niesionych). **`Earned`** to rudy już oddane. Ekran na placu (`QuotaBoard.cs`) pokazuje ich sumę.
- **Szuflada u szefa** (`IWorldService.Intake`, `InIntake`) bierze upuszczone rudy tylko po trzecim wyjeździe (`Open`). Każda wywołuje `OreDelivered`. E przy szufladzie woła `Settle()`, a host sprawdza kwotę i odległość gracza.
- **Reszta** wypada z rury (`GetCashPipe`) na windę, gdy platforma stoi na dole: stosy po 500 $ i jeden mniejszy.
- **Stos gotówki** to `OreItem` z `ICash.Amount` > 0. Nosi się go i rzuca jak rudę, ale `ICargo.Value` = 0 i nic go nie niszczy.
- **Sklep** przyjmuje te same stosy (`ICashReceiver`), zasady są w "Sklep i magazyn".
- **Koniec gry.** Sen bez spłaty po trzecim wyjeździe wywołuje `RunFailed`. Nowa gra usuwa z lobby rudy i gotówkę.
- Miejsce ekranu: `LobbyPlaces.QuotaBoard` w `Lobby.cs`. Ekran wisi nad balkonem baru, a punkt to środek jego dolnej krawędzi, nie podłoga.
- Test na dwa okna: `-netsmoke host|client -quota`. W innych testach spłata jest wyłączona (`QuotaManager.Off`, argument `-noquota`).

## Sen i noc

Decyzja Kuby z 30.12: jeden przejazd pociągiem dziennie, potem wszyscy śpią w kwaterach nad barem, a kto nie spłacił kwoty do końca 3. dnia, ginie w nocy z 3. na 4. dzień. Od 02.01 (decyzja Kuby): najpierw rozliczenie z pracodawcą, dopiero potem sen.

- Kod: `Core/Day/DayManager.Night.cs`, dostęp przez `GameServices.Night` (`INight`). O nocy decyduje host.
- **Łóżko:** E przy łóżku w kwaterze (`IWorldService.GetBed`), tylko w `Settlement`. Każde łóżko mieści jedną osobę. E jeszcze raz: wstajesz, dopóki noc nie zapadła. To, co było w rękach, spada na podłogę, sloty zostają. Gotówka (w prawej i lewej ręce) nie wypada: leży na brzuchu pod dłonią, a rano dalej jest w ręce, aż gracz pierwszy raz wciśnie i puści prawy przycisk (decyzja Kuby z 2.01).
- **Zdrowie:** po nocy każdy budzi się z pełnym HP (100, z ulepszeniem więcej) i bez ran, także położony przez zegar (decyzja Kuby z 31.12). Robi to `PlayerHealth` na `DayEnded`. Bandaże zostają w kieszeni.
- **Kiedy zapada noc:** gdy leżą wszyscy w grze. Gdy leży co najmniej połowa, reszta ma `DaySettings.sleepWaitSeconds` (90 s) i potem host sam kładzie ją do wolnych łóżek. Kto wyszedł z gry, nie liczy się.
- **Najpierw kwota:** dopóki jest do spłaty (`IQuotaState.Open`), żadne łóżko nikogo nie przyjmie, pilnuje tego host (`MustSettle`). Przy szufladzie E płaci (`Settle`) albo, gdy rudy jest za mało, rozlicza się z tym, co jest (`HandOver`), także z niczym, żeby gra nigdy nie utknęła. Za małe rozliczenie trzeba potwierdzić drugim E.
- **Za mało:** `HandOver` kończy dzień od razu (`ServerShort`: `DayEnded`, `RunFailed`, zapis zaczyna się od nowa) i włącza część `Short`: trwa `DaySettings.shortSeconds` (równe `ShortPlan.Seconds`), wszyscy stoją tam, gdzie byli, i widzą krótką scenę u pracodawcy (`ShortPlan.cs`, `ShortFilm.cs`). Potem host kładzie ekipę do łóżek za czarnym ekranem i od razu leci `Loss`. Test: `-netsmoke host -short -shots <folder>`, całość na dwa okna `-sleep -cutscene`.
- **Części nocy (`NightPart`):** `Falling` (oczy się zamykają, 4,5 s), potem `DayEnded`, potem `Rising` (pobudka, 3,2 s) albo `Win`, albo `Paid`. Przegrana idzie inną drogą: `Short`, potem `Loss`, potem `Rising`.
- **Przegrana:** `Loss` trwa `DaySettings.lossSeconds`, potem nowa gra i `Rising`. Cutscenkę wpina się w `Game.Loss`. Czas liczy się z `INight.LossAge`, żeby wszyscy widzieli to samo. Bez cutscenki jest czarny ekran z GAME OVER.
- **Cutscenka przegranej:** `CaveTest/Scripts/LossPlan.cs` (ujęcia, kwestie, dźwięki, same liczby) i `LossFilm.cs` (odtwarzanie). `LossPlan.Seconds` i `DaySettings.lossSeconds` muszą być równe. Lektor: `Resources/CaveTest/Loss/<clip>.mp3`, zmiana nagrania = nowa długość w `LossPlan.Voice`. Przytrzymana spacja pomija film tylko u tego gracza i tylko, gdy już raz go obejrzał. Test: `-netsmoke host -loss -shots <folder>`, na dwa okna `-sleep -cutscene`.
- **Wygrana:** po spłacie kwoty numer `QuotaSettings.winAfter` (5, 0 = nigdy) QuotaManager w odpowiedzi na `DayEnded` zgłasza `RunWon`. Noc ma wtedy część `Win`: trwa `DaySettings.winSeconds` (równe `LossPlan.Seconds` + `WinPlan.More`), ta sama cutscenka z innym końcem (`WinPlan.cs`, `WinDancer.cs`, odtwarza ją `LossFilm` z `Won`), a potem `Rising` i ta sama gra trwa dalej. Test: `-netsmoke host -win -shots <folder>`.
- **Filmy po normach 1-4:** po spłacie kwoty QuotaManager w odpowiedzi na `DayEnded` zgłasza `QuotaFilmDue(numer)` (czwarty film tylko przy `winAfter` = 5, bo mówi, że została jedna norma). Noc ma wtedy część `Paid`, a `INight.PaidFilm` mówi, który film leci. Trwa `DaySettings.paidSeconds[numer - 1]` (równe `PaidPlan.Seconds` tego filmu), potem `Rising` i ta sama gra trwa dalej. `PaidPlan.cs` to same liczby (ujęcia każdego filmu w `films`, kwestie w `lines`, efekty w `hits`), `PaidFilm.cs` odtwarza, uruchamia ją `LossFilm.Play`. 1: szef liczy pieniądze, a na końcu sklep i warsztat. 2: podwyżka. 3: napiwek. 4: telefon do trzech ludzi z filmu wygranej. Gra prawdziwy pracodawca z `BossRoom`, film oddaje mu na koniec twarz i ręce. Pominięcie liczy się osobno dla każdego filmu (`Cutscenes.PaidBy`). Test: `-netsmoke host -firstquota -shots <folder>`.
- W nocy nikt nie dołączy do gry („Crew is asleep”).
- Test na dwa okna: `-netsmoke host|client -sleep`. Inne testy mają włączone `DayManager.SleepOnOrder` (omija łóżka, więc niespłacona kwota przegrywa tam w nocy, bez `Short`): zamówienie po wyprawie robi krótką noc i dopiero potem woła pociąg. W prawdziwej grze jest zawsze wyłączone.

## Zapisy gry

Prośba Kuby z 31.12: gra zapisuje się sama, a pod PLAY są wszystkie zapisy.

- **Pliki:** `Core/Save/SaveGame.cs` (`SaveGame` = co zapisujemy, `SaveFiles` = pliki). Jeden zapis to jeden `.json` w `Application.persistentDataPath/Saves`, obok leży poprzednia wersja `.bak`. Zapis ma tylko host. Kto dołącza, gra w grze hosta.
- **Kiedy** (`Core/Day/DayManager.Save.cs`): gdy ekipa jest w lobby i nie śpi. Rano, po powrocie z wyprawy, tuż przed odjazdem, co `DaySettings.autosaveSeconds` i przy wyjściu hosta. Na wyprawie i w nocy nic się nie zapisuje: kto wtedy wyjdzie, wraca do lobby sprzed odjazdu. Nowa gra dostaje plik przy pierwszym zamówieniu pociągu.
- **Co wraca:** dzień, norma, ulepszenia, rudy, kryształ, wózek i plecak z ładunkiem, gotówka, pieniądze przy ladach, zapłacone towary i kilofy. Wszystko wraca tam, gdzie było: na podłogę, na windę (która po wczytaniu stoi na górze), na regał i stojak. Tylko rzecz z pociągu ląduje na podłodze obok starego wózka (`LobbyPlaces.LostOre`), bo pociągu wtedy nie ma, i gra o tym mówi.
- **Co gracz miał przy sobie** (obie ręce, trzy sloty, plecy, bandaże), wraca do niego: `SavedThing.owner` i `hold`, oddaje `HandOver`. Host to zawsze `host`, kolegę poznajemy po losowym kluczu jego komputera (`PlayerPrefs`, `KeyRpc`). Dopóki kolegi nie ma, jego rzeczy leżą na podłodze tam, gdzie stał. Gdy ktoś je weźmie, są jego. Rzecz w prawej ręce zostaje w niej, aż gracz pierwszy raz wciśnie prawy przycisk (`PlayerCarry.Given`). Dużego kryształu nikt nie dostaje do rąk, leży obok. Zapis z 0.11 (format 1) nie wie, kto co miał, więc rzeczy z rąk i z windy są wtedy obok starego wózka.
- **Bilet** na pociąg, który jeszcze nie odjechał, wraca jako gotówka z rury.
- **Przegrana:** `RunFailed` od razu zamienia zapis na nową grę od dnia 1. Wyjście w trakcie cutscenki nic nie cofa.
- **Menu:** `MainMenuSaves.cs`, strona `Page.Saves`. PLAY i HOST GAME pokazują tę samą listę i NEW GAME. Bez zapisów strony nie ma i gra rusza od razu. Wczytana gra nie puszcza intra. Usuwanie: Delete albo X, dwa razy.
- Menu ustawia `ConnectionManager.Save` tuż przed `HostAsync`. Bez tego gra się nie zapisuje, więc samo `HostAsync()` z testu niczego nie tworzy. `-netsmoke` ma `SaveFiles.Off` i nie widzi zapisów gracza.
- **Nowa rzecz, którą ekipa posiada:** dopisz ją do `ServerTake` i `ServerRestore` w `DayManager.Save.cs`. Nowe pole w `SaveGame` ze starego pliku ma wartość domyślną. Zmiana znaczenia starego pola: podnieś `SaveGame.Newest`. Numerów rud i `ItemId` nie przestawiaj.
- Test na jedno okno: `-netsmoke host -saves -nomonster -shift 60`.

## Liny, wózek i woda w jaskini

Kod: `Assets/_Game/World/CavePhysics`. Generator woła `CaveRig` podczas budowania, na każdym komputerze w tej samej kolejności, bo kolejność daje numer rzeczy w sieci.

- **Wywołania:** `Open(root, seed)` jako pierwsze, potem `Track`, `Cart`, `Descent`, `HangingRope`, `Railing`, `Water`. Nic nie trzeba dodawać do prefabów.
- **Kto decyduje:** host liczy wózek i to, co w nim leży. Własnym ciałem na linie, w wodzie i przy wózku steruje jego właściciel. Potknięcie zgłasza właściciel (`ILocalBody.Tumble`), a przewrócenie rozsyła host.
- **`IBodyDriver`** (`ILocalBody.Driver`): rzecz świata, która rusza lokalnym graczem zamiast nóg. **`IHolder.Holding`**: co gracz trzyma, widoczne na wszystkich komputerach.
- **`IWorldService.WaterAt(point)`**: wysokość wody w danym miejscu, z falą. `WaterLevel` to dalej jedno wspólne lustro.
- **Wózek:** to, co się w nim uleży, trzyma na sztywno, także na postoju (`IResting` pozwala wtedy podnosić). Rudy wychodzą z niego tylko w rękach albo po wysypaniu. Ruda puszczona przez gracza, który patrzy do wózka, trafia do środka (`CaveRig.IntoCart`). Puszczony na postoju stoi na hamulcu, puszczony w biegu toczy się dalej.
- **Wózek i ciało:** kto stoi na torach przed jadącym wózkiem (do `CartSim.Knock`, 3 m/s), zatrzymuje go sobą i wózek zostaje na hamulcu. Pełny cofa gracza dalej niż pusty. Nie da się też wepchnąć wózka w stojącego gracza. Szybszy wózek przewraca, ale na każdym traci część prędkości. Liczy to host (`OreCart.Bodies`), a `IHolder.Down` mówi mu, kto leży.
- **Wrak na torach** (`RailWreck.cs`): zostaje po rozpędzonym wózku z wydarzenia i zagradza tory. E obok niego zrzuca go na bok, dalej od pchającego, a przy ścianie na tę stronę, gdzie jest więcej miejsca. Miejsce wybiera host, potwór to słyszy. Kto stoi po drugiej stronie, przewraca się.
- **Woda:** pływa się od 1,2 m głębokości. Powietrza starcza na 24 s, potem host odejmuje zdrowie.
- **Test:** `-netsmoke host|client -rig`, działa też z `-batchmode` (bez `-nographics`, bo lobby potrzebuje karty graficznej). Arena jest w `RigArena.cs`.

## Dźwięki, które nikogo nie wołają

Kod: `Assets/_Game/Audio/Scripts`. `GameSounds` tworzy się sam przy starcie i tylko patrzy na grę (pociąg, winda, kilof, zdrowie, woda, sklep, kłota). Nic nie trzeba wstawiać do sceny ani do prefabów.

- **Potwór tego nie słyszy.** Potwór reaguje na `GameEvents.NoiseMade` i `LocalSounds`. Folder Audio nigdy nie woła `RaiseNoiseMade` ani `LocalSounds.Play`, więc hałas w grze zostaje taki, jaki ustawia kod kilofa, kroków i rzeczy.
- **Nowy dźwięk:** przepis w `SoundTones.All`, potem `At` (raz w miejscu), `Own` (raz w uszach gracza), `Keep` albo `KeepAround` (pętla, wołana w każdej klatce, w której ma grać).
- **Głośność:** EFFECTS i MUSIC z ustawień mnożą wszystko z tego folderu.
- **Test bez uszu:** `-soundlog plik.txt` zapisuje każdy dźwięk z czasem i miejscem, `-soundrec plik.wav` nagrywa to, co słychać na tym komputerze, i wycisza głośniki.
- Skąd są dźwięki: `Assets/_Game/Audio/CREDITS.md`.
- **Prawdziwe nagranie:** plik `Assets/_Game/Audio/Resources/GameSounds/<nazwa>_<numer od 1>.wav`, nazwa i liczba wersji w `SoundFiles.Takes`, autor i licencja w `CREDITS.md`. Nazwa musi też być w `SoundTones.All`: gdy pliku brakuje, gra dźwięk z kodu.

## Bar i kasyno

Kod: `Economy/Scripts/CashDesk.cs` (wspólna baza), `Bar.cs`, `DrinkCard.cs`, `RouletteTable.cs`, `RouletteLayout.cs`. Prefaby `Economy/Prefabs/Bar.prefab` i `Roulette.prefab` buduje menu Mine Your Business > Build bar and casino, przód to lokalne -Z. Stoją w dwóch halach lobby (`LobbyPlaces.Bar`, `LobbyPlaces.Casino`), wstawia je `LobbyFixtures`. Stoliki i stołki dla gości są częścią prefabów, `DeskFurniture` pilnuje, żeby nie proponowały rozmowy z barmanką ani krupierem.

- **Pieniądze:** tylko stosy gotówki (`ICash`). Oddany stos zamienia się w kredyt przy tym jednym stanowisku, wspólny dla ekipy. E u barmanki albo krupiera z pustymi rękami oddaje resztę w stosach do 500 $. Kredyt przepada na `RunStarted`. Wszystko liczy host.
- **Bar:** lada ma 12,6 m i dwa komplety kart, szklanka staje najbliżej karty, z której ją zamówiono. E na karcie z ceną zamawia drink z rachunku, z gotówką w ręce najpierw ją wpłaca. Szklanki to te same `NoiseLure` co w sklepie. Pełna wyniesiona dalej niż 16 m znika, a jej cena wraca na rachunek. Na `DayStarted` bar zabiera wszystko, co podał. Ceny: `Economy/Data/BarSettings.asset`.
- **Ruletka:** stół ma 4 x 2 m, czyli model razy `RouletteLayout.Scale` (tylko wszerz i w głąb). Krupier stoi dalej, niż sięga ręka, więc żetony wymienia się na gotówkę przy tacy CASH OUT albo na brzegu stołu. Jedno zero, wypłaty 36x numer, 3x tuzin i kolumna, 2x reszta (razem ze stawką). Pole pod celownikiem liczy sam stół i mówi je hostowi przed naciśnięciem E. Numer losuje host, każdy komputer pokazuje ten sam obrót według czasu serwera.
- **Bez limitu** (decyzja Kuby z 30.12): ekipa stawia, ile ma, i wygrywa dowolną kwotę. Przycisk żetonów przechodzi przez kwoty z `RouletteSettings.chips` i dalej do BET ALL (cały kredyt na jedno pole). Wygrana może iść na normę. Na tacy i na ladzie baru leżą naraz najwyżej 4 stosy (2000 $), reszta zostaje w kredycie.
- Kredyt i żetony na stole liczą się w `Shop.HelpOut` jako pieniądze ekipy.
- **Test:** `-netsmoke host|client -casino`, działa też z `-batchmode` (bez `-nographics`).

## Ulepszenia w warsztacie

Prefab `Economy/Prefabs/Upgrades.prefab` (tablica z kartami i mechanik), miejsce `LobbyPlaces.Upgrades`. Buduje go menu Mine Your Business > Build upgrades, potem Build Main scene. Ceny i siła są w `Economy/Data/UpgradeSettings.asset`.

- **Zakup:** gotówka z ręki na karcie albo u mechanika, potem E na karcie. Reszta zostaje na koncie ekipy, E u mechanika ją oddaje (jak w barze, `CashDesk`).
- **Dla kogo:** jeden zestaw dla całej ekipy, także dla kogoś, kto dołączy później. `RunStarted` zeruje poziomy i wpłatę.
- **Kod:** poziomy trzyma host w `UpgradeDesk`, każdy komputer wpisuje je do `CrewUpgrades` (Core). Kto ma coś poprawić, czyta `CrewUpgrades.Of(Upgrade.X)`: 0 = nie kupione, 0,35 = o 35% więcej, tylko `Health` jest w punktach.
- **Nowe ulepszenie:** dopisz na końcu `Upgrade`, `offers` i `UpgradeIcons`, podnieś `CrewUpgrades.Count`. Poziomy mieszczą się w 32 bitach, po 4 na ulepszenie, więc dziewiąte wymaga większej liczby. Tablica ma miejsce na 8 kart.
- **Test:** `-netsmoke host|client -upgrades`. Bieg `-day` sprawdza też, że ulepszenia przetrwają noc i znikają po przegranej.

## Gra przez internet i głos

- **Dwa rodzaje gry.** `ConnectionManager.OpenLineAsync()` bierze miejsce na serwerze Unity Relay, a następne `HostAsync()` startuje na nim i `JoinCode` jest krótkim kodem. Samo `HostAsync()` to gra bezpośrednia, a `JoinCode` jest adresem IP. `JoinAsync` przyjmuje jedno i drugie: adres ma kropki, kod nigdy.
- **Nowy kod za każdym razem.** Każdy start przez internet bierze nowe miejsce na Relay, więc kod jest nowy, a stary przestaje działać. Menu pamięta przy zapisie (PlayerPrefs `CaveTest.how.<id>`), jak ostatnio w niego grano: PLAY na zapisie granym przez internet od razu otwiera linię i poczekalnię z kodem. Przy zapisie bez tej informacji PLAY pyta: internet, sieć lokalna albo sam. W grze dla jednego menu pod Esc nie pokazuje adresu.
- **Usługi Unity** (`OnlineServices`): logowanie bez konta rusza dopiero przy grze przez internet albo przy głosie. Gra lokalna działa bez internetu. Dwa okna na jednym komputerze to dwóch różnych graczy (pliki `playerN.lock`).
- **Głos** (`Core/Voice/VoiceChat.cs`, Vivox) dokłada się sam do obiektu `NetworkManager`. Rusza od drugiego gracza, działa też w grze lokalnej, jeśli jest internet. Host losuje nazwę kanału i rozdaje ją tylko swojej ekipie.
- **Odległości** są w `Core/Resources/VoiceSettings.asset` (tworzy go Build Main scene, bez niego obowiązują te same wartości z kodu). Głos niesie się na 18 m i cichnie szybko (4 m: 1/3, 8 m: 1/9 głośności). Ściany, stropy i skała między graczami (`VoiceWalls`) przyciszają go dodatkowo, w lobby i w jaskini.
- **Martwi** słyszą żywych, ale mówią tylko do martwych. Żywi i potwór ich nie słyszą.
- **Potwór** słyszy głos przez `PlayerVoice.Report`: właściciel podaje głośność, host robi z niej hałas `NoiseKind.Voice`.
- **Mikrofon:** V wycisza (klawisz zmienisz w SETTINGS > CONTROLS), tryb i głośność są w SETTINGS > AUDIO.
- **Testy:** `ConnectionManager.DirectOnly` wyłącza usługi i głos, `-netsmoke` ustawia je zawsze poza `-online`. Test na dwa okna: `-netsmoke host|client -online`, działa z `-batchmode`. Nie otwiera prawdziwego mikrofonu i nic nie puszcza na głośniki.

## Kolizje między graczami

Kod: `Player/Scripts/PlayerContact.cs`, wartości w `PlayerSettings` (Other players).

- Gracze nie przechodzą przez siebie. Każdy właściciel zatrzymuje tylko własne ciało, nikt nie przesuwa innych, więc nie da się nikogo zepchnąć.
- Kopie innych graczy nadal nie mają collidera. Potwory, kilof i promienie z kamery widzą to samo co wcześniej.
- Kto przez sekundę idzie w drugiego gracza, powoli się obok niego przeciska. Tunel, drzwi, winda i miejsce startu nie dają się zablokować.
- Leżący, wiszący na linie, płynący, siedzący w wagoniku, złapani i martwi nie blokują. W skoku nad przepaścią też nikt nie zatrzymuje.
- Test na dwa okna: `-netsmoke host|client -contact`, działa z `-batchmode`.

## Menu ekipy (narzędzia do testów)

Kod: `Core/Team/TeamKey.cs` (kto jest w ekipie), `Core/Team/TeamMenu.cs` (ekran), `Core/Day/DayManager.Team.cs` (robi to host), `Core/Contracts/TeamPerks.cs`.

- **Wejście:** skopiuj kod ekipy i wciśnij F7 w grze. Komputer go zapamiętuje. Bez kodu F7 nic nie robi.
- **Kodu nie ma w repo i nie wolno go tu wpisać**, także w logach i commitach. Jest tylko jego skrót SHA-256. Po wycieku: nowy losowy kod (co najmniej 25 znaków, wielkie litery i cyfry) i jego skrót w `TeamKey`.
- **Sieć:** kod musi mieć też host. Klient nie wysyła kodu, tylko odpowiedź HMAC na losowe pytanie hosta. Host sprawdza przy każdym życzeniu, czy gracz jest w ekipie.
- **Tylko do własnych gier.** Kasa, ruda, norma, ulepszenia, zegar i potwory są wspólne, więc menu zmienia grę wszystkim. Pozostali gracze widzą skutki (np. nową rudę), ale nie dostają żadnej informacji, że ktoś użył menu. Nie używaj go w grze z obcymi.
- **Obsługa:** strzałki, Enter, Backspace, F7. Gracz może w tym czasie chodzić. Latanie: skok w górę, kucanie w dół, sprint szybciej.
- **Nowe narzędzie:** pozycja w `TeamAct`, obsługa w `DayManager.TeamDo`, wiersz w `TeamMenu.Fill`. Inny kod pyta o włączone ułatwienia przez `TeamPerks.Has`.
- Nieśmiertelność nie działa na `DeathCause.LeftBehind`: nikt nie może żyć w jaskini, z której odjechał pociąg. W przepaści nieśmiertelny gracz wraca na ostatnie bezpieczne miejsce, a latający nie spada.
- **Kod w testach** gra czyta tylko z pliku, nigdy z linii poleceń, i nie pisze go do logu.
- **Test na dwa okna:** `-netsmoke host|client -team -teamcodefile <plik z kodem>`, drugi raz klient bez kodu. Działa z `-batchmode`, klawisze menu sprawdza tylko z oknem.

### Strona ADMIN (jedna osoba z kluczem i kto dostanie od niej prawa)

Kod: `Core/Team/AdminKey.cs` (kto jest adminem), `Core/Day/DayManager.Admin.cs` (robi to host), strona `Admin` w `TeamMenu`.

- **Kto:** ten, kto ma klucz prywatny. W repo jest tylko klucz publiczny, który umie sprawdzić podpis, ale nie umie go zrobić. **Klucza prywatnego nie wolno wpisać do repo, commita, logu ani linii poleceń.** Zgubiony albo skradziony: nowa para, nowy `Modulus` w `AdminKey`, nowa wersja gry.
- **Wejście:** gra czyta plik `admin.key` z folderu z zapisami gry (`Application.persistentDataPath`). Bez pliku: skopiuj treść klucza i wciśnij F7 w grze, zapisze się sama, a schowek zostanie wyczyszczony. Inni nie widzą tej strony.
- **Sieć:** działa w każdej grze tej samej wersji, także gdy host nie ma ani klucza, ani kodu ekipy. Klient podpisuje losowe pytanie hosta razem ze swoim numerem i kodem gry. Host sprawdza przy każdym życzeniu, kto prosi. Kto przerobi swoją kopię gry, może admina zignorować.
- **Co umie:** kasa i ruda pod nogi wybranego gracza, wybrany potwór, zawał (z ostrzeżeniem albo od razu), ustawienie dnia 1-30, napis dla wszystkich (60 znaków, 12 s).
- **Gdzie potwór:** wiersz `MONSTER COMES`. `IN FRONT OF ME`: około 7 m przed adminem (4-9 m), `IN THE CAVE`: jak dotąd, daleko od ekipy. Przed adminem tylko w kopalni i poza pociągiem. Kolonia dostaje listę miejsc w `ICaveColony.ServerEnter(..., ahead)` i stawia tam pierwszego (skrzaty całą grupę, pająki pierwszą norę). Stary potwór tego rodzaju znika dopiero, gdy nowy ma miejsce.
- **Usuwanie potworów:** `REMOVE MONSTER`: wybrany rodzaj albo wszystkie. `ALL` odwołuje też te, które miały dopiero przyjść w tej zmianie. Nowego można potem znów postawić.
- **Podglądanie:** `WATCH THE PLAYER`. Kamera (`SpectatorCamera`) stoi za graczem, SPACJA przełącza na widok z jego oczu i z powrotem, strzałki zmieniają gracza, ESC kończy. Ciało admina stoi tam, gdzie było: nic go nie rani, nie przesuwa i nie łapie (`PlayerHealth.Watching`), a potwory je pomijają. Gdy pociąg odjeżdża (do kopalni albo do domu), ciało jest do niego przenoszone, a podglądanie trwa dalej. Noc i koniec gry kończą podglądanie. Kąt patrzenia góra-dół (`gaze`) jest wysyłany tylko wtedy, gdy ktoś podgląda.
- **Teleport:** `GO TO THE PLAYER` i `BRING THE PLAYER` dotyczą gracza z pierwszego wiersza, `TELEPORT TO` miejsc tam, gdzie jest ekipa (lobby: pociąg, plac, winda, kwatery, sklep, warsztat, bar, kasyno, szef; kopalnia: pociąg, koniec jaskini, duży kryształ). Między lobby a kopalnią się nie da, bo istnieje tylko jedno z nich. Robi to ten sam kod co menu ekipy (`GoPlace`).
- **Latanie i prędkość:** tylko dla admina, który prosi. `FLY THROUGH WALLS`: skok w górę, kucanie w dół. `MY SPEED`: x1 do x5, także w locie (najwyżej 40 m/s). Stan leży w `Admin` (host), każdy komputer czyta go przez `TeamPerks.Has` i `TeamPerks.Speed`. Kto traci prawa, traci też jedno i drugie.
- **Nadawanie praw:** wiersz `ADMIN RIGHTS` widzi tylko osoba z kluczem. Wybrany gracz (`TO PLAYER`) dostaje całą stronę ADMIN pod F7 oprócz tego wiersza, bez żadnego klucza. Prawa są na tę jedną grę: znikają po odebraniu, po wyjściu tego gracza albo osoby z kluczem.
- **Zawał** to zwykły koniec zmiany: pociąg odjeżdża, kto nie jest w środku, ginie. Skraca zmianę, więc potwory i zdarzenia, które miały dopiero przyjść, przychodzą od razu.
- **Dzień** zmienia się tylko w lobby. To poranek tego dnia z normą, która do niego należy, i nic z niej nie jest wpłacone. Rzeczy, gotówka i ulepszenia zostają. Autozapis zapisuje nowy dzień.
- **Pisanie:** `CaveTest.Inp.typing` blokuje klawisze gracza, gdy ktoś wpisuje tekst.
- **Test na dwa okna:** `-netsmoke host|client -admin -shift 240`, klient także z `-adminkeyfile <plik z kluczem>`.

## Status na Discordzie i ikona gry

- **`DiscordStatus`** (`Core/Discord`) pokazuje na Discordzie „Mine Your Business”, miejsce (menu, lobby, nazwa jaskini), dzień i liczbę graczy. Działa bez logowania i bez żadnej biblioteki: `DiscordPipe` pisze do programu Discord na tym samym komputerze, na osobnym wątku. Bez Discorda nic się nie dzieje, gra próbuje znowu co 15 s. Kod gry nigdy nie jest wysyłany.
- **`AppId`** w `DiscordStatus.cs` to Application ID z discord.com/developers. Jest jawny, to nie klucz. Pusty = status wyłączony. Nazwa i obrazek na Discordzie pochodzą z tamtej aplikacji, nie z gry.
- Tylko zbudowana gra na Windows, nie edytor. W testach wyłączony, chyba że jest `-discord`. W logu szukaj `Discord: status is on`.
- **Ikona:** `Core/Icon/GameIcon.png` (1024 x 1024), wpisana jako domyślna ikona w `ProjectSettings`. Unity wkłada ją do pliku exe. Ten sam plik wgraj do aplikacji na Discordzie.

## Zgłaszanie błędów i licznik graczy

- Kod: `Core/Hotline` (`Hotline` linia do serwera, `BugReport` zgłoszenie, `Headcount` licznik), strona `MainMenuReport.cs`, test `NetSmokeReport.cs`. Serwer leży w `server/`, ma swój README.
- Gra zna tylko adres serwera. Żadnego klucza, webhooka ani tokena w repo i w exe.
- Przycisk REPORT A BUG: prawy górny róg menu głównego i menu pod Esc. `BugReport.Prepare()` zbiera dane przy otwarciu strony, strona pokazuje je w całości i dokładnie to idzie na serwer. Nowe pole w zgłoszeniu: dopisz je w `Facts`, w `Paper` i w `server/lib/report.js`.
- Błędy gry przechodzą przez `BugReport.Clean`: bez ścieżek, nazw użytkownika i komputera, imienia z poczekalni, adresów, kodów gry i kluczy.
- Licznik: gra co 90 s mówi, że jest włączona, z losowym numerem nowym przy każdym starcie. Serwer oddaje liczbę i może poprosić o rzadsze pytanie (`next`). Zamknięta gra znika po 3,5 minuty. Liczba jest przybliżona, a bez odpowiedzi (`Headcount.Online` = -1) menu nic nie pokazuje.
- Edytor, gra pod inną nazwą niż „Mine Your Business" i `-netsmoke` mówią do serwera jako test: nic się nie zapisuje i nikt nie jest liczony. W `-netsmoke` bez `-report` linii i przycisku nie ma wcale.

## Znak „ALL ORE GOES ON THE TRAIN" w jaskini

Kuba, 1.01.2027: pudełko z napisem ORE przy torach w Rusty Vein znika, a znak mówi, że rudy niesie się do pociągu.

- **Jeden znak w każdej jaskini**, przy drodze z groty stacji w głąb, ze strzałką w stronę pociągu, czytelny z obu stron, z latarnią przy słupku. Liczy się tylko jako ozdoba: nic się z nim nie robi, kolizję ma sam słupek (warstwa 29).
- **Miejsce** liczy `OreSignPlan.cs` (`CavePlan.signs`) po całym planie i bez losowania. W Rusty Vein znak bierze dokładnie miejsce dawnego pudełka (`rv_bin`), więc ten sam seed daje te same rzeczy i te same rudy. Nie usuwaj modelu `rv_bin` z `cave.bytes`: plan używa jego rozmiaru.
- **Wygląd** rysuje kod w `OreSign.cs`, bez nowych plików modeli.
- **Podgląd:** `-tour` robi zdjęcie znaku jako drugie w każdej jaskini.

## Nowy wygląd (stylized low poly)

- Cała gra ma jeden styl: jeden odcień na ściankę, jaśniejsze krawędzie, fioletowe cienie, mocne kolory, bez ziarna i brudu. Złoto = firma i dług, zielony = ekrany, czerwień = zagrożenie, fiolet = głębia.
- Kod stylu: `CaveStyle.hlsl` i `CaveCommon.hlsl` (`CaveShadeNew`). Własny shader w tym świecie woła `CaveShade`, wtedy dostaje styl sam. Nie ma dodatkowego przejścia po całym ekranie: krawędzie liczą same obiekty z głębi i normalnych, które robi SSAO (bez SSAO, czyli na Low, krawędzi nie ma).
- Argument startowy `-oldlook` włącza stary wygląd (światło, shadery, kolory). Służy do porównań obrazu i FPS na jednym buildzie.
- `Look.MineLight` (0 do 1) mówi, o ile jaśniejsze są kopalnie niż w starym wyglądzie.
- Obrazki (bilbord, plakaty, numery grobów) to jeden plik `posters.bytes`, własny rysunek. Stawia je `StoryProps.cs`.
- Cmentarz górników 4801 do 4812 jest w każdej jaskini: miejsce liczy `GravesPlan.cs` z typu i seeda, z własnym losowaniem. Nie ma kolizji, rudy i złoża go omijają. Ile krzyży się zmieści, zależy od jaskini (w próbach od 7 do 12).
