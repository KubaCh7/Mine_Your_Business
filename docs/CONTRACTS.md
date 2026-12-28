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
