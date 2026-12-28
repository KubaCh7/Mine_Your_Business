# Kontrakty: jak łączą się systemy

Foldery nie używają nawzajem swoich klas. Rozmawiają przez typy z `Assets/_Game/Core/Contracts` (namespace `MineYourBusiness.Core`).
Zmiana kontraktu wymaga zgody Kuby, bo psuje kod innym.

**Stan:** kod kontraktów jest w `Assets/_Game/Core/Contracts`. Gdyby różnił się od tego dokumentu, rację ma kod, a różnicę zgłoś Kubie. Systemy, które mają zgłaszać i słuchać zdarzeń, dopiero powstają.

## Trzy zasady

1. `GameEvents` działa **tylko na hoście**. Zgłaszasz i słuchasz tylko, gdy `IsServer`.
2. Klienci poznają stan przez `NetworkVariable` (udostępnione w `GameServices`) albo przez RPC od hosta.
3. Subskrybuj w `OnNetworkSpawn`, wypisz się w `OnNetworkDespawn`.

## Przebieg gry

`Lobby` → `Expedition` → `Settlement` → następny dzień albo `GameOver`

1. **Lobby:** ktoś używa `TrainLever` i pociąg rusza. DayManager zgłasza `DayStarted`, gracze trafiają do kopalni.
2. **Expedition:** 10 minut. Potem pociąg wraca z graczami i urobkiem, które są w `TrainZone`.
3. **Settlement:** gracze kładą urobek w strefie oddawania. Potem ktoś znów używa `TrainLever`, co kończy dzień.
4. DayManager zgłasza `DayEnded` i ożywia martwych przez `IPlayer.ServerRevive`. Kod Player usuwa na `DayEnded` urobek pozostawiony w kopalni, a na `DayStarted` odnawia złoża.
5. Po 3. dniu normy QuotaManager w odpowiedzi na `DayEnded` od razu zgłasza `QuotaMet` albo `RunFailed`.
6. `RunFailed` → `GameOver` → ktoś używa `TrainLever` → `RunStarted` i nowa gra od zera.

## Kto zgłasza, kto słucha (host)

| Zdarzenie | Zgłasza | Słucha | Kiedy |
|---|---|---|---|
| `RunStarted` | DayManager (Core) | QuotaManager | nowa gra, zerowanie kasy i normy |
| `DayStarted` | DayManager (Core) | Player (odnowienie złóż), Monsters | pociąg dojechał do kopalni |
| `NoiseMade` | Player: kroki, kopanie, kryształ. Core: głos | Monsters | każdy hałas |
| `PlayerDied` | Player | DayManager | HP spadło do 0 |
| `OreDelivered` | DeliveryZone (Economy) | QuotaManager | urobek przyjęty w strefie |
| `DayEnded` | DayManager (Core) | QuotaManager, Player (sprzątanie urobku), Monsters | koniec rozliczenia |
| `QuotaMet` | QuotaManager (Economy) | DayManager | norma wyrobiona |
| `RunFailed` | QuotaManager (Economy) | DayManager | norma niewyrobiona |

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

        public static void RaiseRunStarted() => RunStarted?.Invoke();
        public static void RaiseDayStarted(DayInfo info) => DayStarted?.Invoke(info);
        public static void RaiseDayEnded(DayInfo info) => DayEnded?.Invoke(info);
        public static void RaiseNoiseMade(NoiseInfo info) => NoiseMade?.Invoke(info);
        public static void RaisePlayerDied(PlayerDiedInfo info) => PlayerDied?.Invoke(info);
        public static void RaiseOreDelivered(OreDeliveredInfo info) => OreDelivered?.Invoke(info);
        public static void RaiseQuotaMet(QuotaResultInfo info) => QuotaMet?.Invoke(info);
        public static void RaiseRunFailed(QuotaResultInfo info) => RunFailed?.Invoke(info);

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

## Rudy

Player i World znają tylko numer `OreTypeId`. Nazwę i cenę zna Economy (ScriptableObject `OreType`).

| OreTypeId | Co to |
|---|---|
| 1 | tańsza ruda |
| 2 | droższa ruda |
| 3 | duży kryształ |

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
- **Oddanie rudy:** `DeliveryZone` przyjmuje `ICargo` tylko, gdy `IsCarried` jest false. Najpierw dolicza wartość, potem woła `ServerConsume()`, każdy obiekt tylko raz.

## Atrapy

- Najpierw sprawdź, czy prawdziwa wersja jest już na `main`.
- Brakuje obiektu: zaimplementuj interfejs w swoim folderze, w podfolderze `Fakes`, z nazwą `Fake...`, np. `UI/Fakes/FakeDayState.cs`.
- Brakuje `NetworkManager.prefab` od Kuby: zrób w `Fakes` własny prefab z NetworkManager, Unity Transport i prostymi przyciskami Host oraz Client (localhost).
- Nigdy nie twórz niczego w `Core` i nie kopiuj stamtąd typów. Dwie kopie `GameEvents` to dwa różne zdarzenia i nic się nie połączy.
- Atrapy używaj tylko w swojej scenie `Test_`, prawdziwy kod nie może od niej zależeć. Usuń ją, gdy pojawi się prawdziwa wersja.

## Przyjęte założenia (Kuba może zmienić)

- Kto nie zdąży na pociąg, ginie (`LeftBehind`) i wraca następnego dnia.
- Gdy wszyscy zginą, dzień kończy się od razu.
- Pociąg nie odjeżdża wcześniej niż po 10 minutach.
- Po wyrobieniu normy `Earned` wraca do 0, nadwyżka przepada.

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

Wygląd menu i ekranów: nowe menu i panele rysuje się wspólnym zestawem terminala z `Assets/_Game/Core/Terminal` (styl komputera windy). Opis i przykład są w `docs/UI_STYLE.md`.

## Etap 2 integracji: pociąg, dzień i winda w sieci

Lobby i jaskinia powstają w tych samych współrzędnych i na jednym komputerze istnieje tylko jedno z nich. Dlatego cała ekipa jeździ razem, także martwi (oglądają żywych), a host trzyma jeden wspólny rozkład jazdy.

`DayManager` (Core, prefab `Core/Prefabs/DayManager.prefab`) nie stoi w scenie. Host tworzy go zaraz po starcie z prefabu wpisanego w `ConnectionManager`. Wpisuje się do `GameServices.Day`, `GameServices.Train` i `GameServices.Lift`. Liczby dnia są w `Core/Data/DaySettings.asset`: zmiana 600 s, 3 dni na normę, 15 s czekania na pociąg, 10 s na wsiadanie, 30 s czekania na wolniejsze komputery, ostrzeżenia 60 s i 10 s przed odjazdem, lista otwartych jaskiń. Do testów host może dostać krótszą zmianę z linii poleceń: `-shift 60`.

### Przebieg dnia w kodzie

1. **Lobby.** Ktoś zamawia pociąg na terminalu przy peronie (`ITrain.Order`, zamówienie idzie do hosta). Sprzedaje się tylko Rusty Vein, pozostałe dwie jaskinie terminal pokazuje jako zamknięte. Pierwsze zamówienie gry zgłasza `RunStarted`.
2. Pociąg przyjeżdża po 15 s, drzwi są otwarte 10 s. Kto nie wsiadł, tego jego własny komputer wciąga do wagonu (jak w grze solo). Od zamknięcia drzwi do powrotu nikt nie dołączy do gry: host odmawia z powodem „Shift in progress”, a menu to pokazuje.
3. W tunelu każdy komputer buduje tę samą jaskinię (typ i seed od hosta) i zgłasza gotowość z sumą kontrolną układu. Host czeka na wszystkich najwyżej 30 s. Komputer, który nie zdążył albo ma inną sumę, jest opisany w logu hosta i dostaje napis na ekranie, a gra jedzie dalej.
4. **Expedition.** Pociąg staje w jaskini, host zgłasza `DayStarted` i rusza zegar zmiany. Dźwignia w pociągu nie działa w grze sieciowej, tylko mówi, kiedy odjazd. 60 s i 10 s przed odjazdem każdy dostaje napis i `LocalSounds.Play(TrainHorn)`, tak samo przy każdym zamknięciu drzwi.
5. Po czasie drzwi się zamykają. Kto nie stoi w wagonie, ginie (`ServerKill(DeathCause.LeftBehind)`). Gdy nikt nie żyje, zmiana kończy się od razu i pusty pociąg wraca.
6. **Settlement.** Pociąg stoi w lobby. Następne zamówienie zgłasza `DayEnded`, wskrzesza martwych na ich miejscach w lobby (`ServerRevive`) i zaczyna kolejny dzień. Jedna wyprawa to jeden dzień normy, po trzecim dniu licznik `DayInQuota` wraca do 1.
7. `RunFailed` (zgłasza Economy, na razie nikt) przełącza fazę na `GameOver`. Następne zamówienie zeruje dni, zgłasza `RunStarted` i zaczyna nową grę.

Odstępstwo od „martwi wracają następnego dnia”: jeżeli po powrocie do lobby nikt nie żyje, host wskrzesza wszystkich od razu, bo inaczej nie miałby kto zamówić następnego pociągu.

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
    bool CanOrder(int caveType);
    void Order(int caveType);         // z dowolnego komputera, decyduje host
    void WorldReady(int checksum);    // ten komputer zbudował miejsce, do którego jedzie pociąg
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
bool InTrain(Vector3 position);               // czy punkt leży w środku wagonów
bool GetLobbyPlace(string name, out Vector3 position, out float yaw);   // środek podstawy i kierunek, nazwy z LobbyPlaces
IReadOnlyList<CaveSpot> CaveSpots { get; }    // wszystkie wolne miejsca jaskini, od najbliższego; pusta lista poza jaskinią
int PickCaveSpots(float nearest, float farthest, int count, float spacing, List<CaveSpot> into);
```

`ILocalBody` dostał `void Hurt(int amount, bool canKill)`: świat zranił lokalnego gracza (otchłań, pociąg), właściciel prosi hosta o odjęcie zdrowia. Z `canKill = false` zawsze zostaje trochę zdrowia.

W `GameServices` doszły pola `Train` i `Lift`. Oba są `null`, dopóki `DayManager` nie pojawi się na danym komputerze.

| Typ | Implementuje | Używa |
|---|---|---|
| `ITrain`, `ILift` | `DayManager` (Core) | `CaveTest.Train`, `CaveTest.Lift`, `CaveTest.Game` (World): grają pociąg i windę z tego stanu, zamawiają kurs, zgłaszają gotowość. |
| `Platforms` | wpisuje World (pociąg, platforma windy) | `PlatformRider` i `CargoKeeper` (Core). |
| nowe metody `IWorldService` | `NetWorld` (World) | `DayManager`, `CargoKeeper`, `LobbyFixtures` (Core), a miejsca i punkty jaskini także Economy i Player. |

### Dla osób od rudy, sklepu i potworów

- **Gdzie stawiać rudę.** Host pyta w `DayStarted`: `GameServices.World.PickCaveSpots(od, do, ile, odstęp, lista)`. Punkty leżą w komorach, do których da się dojść pieszo od pociągu (bez lin, drabin, zamkniętych przejść i nurkowania), na płaskiej wolnej podłodze. Ten sam typ jaskini i seed dają tę samą listę. `Distance` to metry marszu od przystanku, więc „głębiej = cenniej” wystarczy oprzeć o ten pas odległości.
- **Sklep i regał.** `GetLobbyPlace(LobbyPlaces.Shop, ...)` i `GetLobbyPlace(LobbyPlaces.StorageRack, ...)` dają środek podstawy na podłodze i kierunek. Oba stoją po północnej stronie placu, przodem (strona -Z) do windy. Prefab z `NetworkObject` wystarczy dopisać do listy w komponencie `LobbyFixtures` na prefabie `DayManager`: host postawi go przy starcie gry, a `ConnectionManager` sam zarejestruje go u wszystkich.
- **Rzeczy zostawione.** `CargoKeeper` (Core) pilnuje każdego obiektu sieciowego, który nie jest graczem. Co leży w lobby, gdy ekipa jest w jaskini, jest zamrożone u hosta i schowane u wszystkich, a po powrocie leży tam, gdzie leżało. Co leży w wagonie przy zamknięciu drzwi, jedzie razem z pociągiem. Co zostało w jaskini, zostaje schowane na dobre (ta jaskinia już nie wróci), a usunięcie tych obiektów na `DayEnded` dalej należy do systemu, który je stworzył. Skrypty rudy nie musiały się zmieniać. Rzecz niesiona przez gracza nie jest ruszana: jest tam, gdzie jej tragarz.
- **Luźne rzeczy na windzie.** Co leży na platformie, gdy ta rusza, jedzie przypięte do niej tak samo jak rzeczy w wagonie i po zatrzymaniu znów jest zwykłą luźną rzeczą. Rzeczy niesionej przez gracza `CargoKeeper` nie rusza. To, co spadnie na platformę już w czasie jazdy, nie jest przypinane.
- **Gracz na ruchomej podłodze.** Komponent `PlatformRider` na prefabie gracza wysyła „która podłoga i gdzie na niej”, a pozostałe komputery stawiają ciało na swojej kopii pociągu albo windy. Host z tego samego wie, kto jest w pociągu przy odjeździe.
- **Czego jeszcze nie ma w sieci.** W jaskini wyłączone są wydarzenia (zawał, brak prądu, wózek), dynamit i klawisze testowe gry solo. Drabina przenosi gracza od razu na drugi koniec (bez wspinania szczebel po szczeblu), lina jest wyłączona i mówi, żeby szukać innej drogi, a pływanie nie działa: to etap 3. Zawory, bramy i skrzynie działają tylko u tego, kto ich użył. Upadek w otchłań odstawia gracza na ostatnie bezpieczne miejsce i zabiera 30 zdrowia przez hosta, ale nie zabija.
- **Jak głęboko da się dojść pieszo.** W Rusty Vein bez lin i drabin dochodzi się do wszystkich komór poza schowkami za przeszkodą (skarbiec za barykadą, komora za drabiną, czasem komora za liną): w testach 31 z 33 i 32 z 34 komór, najdalsza ponad 320 m marszu od pociągu. Punkty z `CaveSpots` leżą tylko w komorach osiągalnych pieszo.

Panel zmiany w prawym górnym rogu (`ShiftPanel`, zestaw terminala) pokazuje zegar zmiany, dzień normy i co robi pociąg. Znika, gdy świat blokuje sterowanie albo gdy mysz jest wolna.
