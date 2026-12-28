using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MineYourBusiness.Economy;
using MineYourBusiness.Player;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MineYourBusiness.Core.Fakes
{
    // Test_Kuba only. Localhost host/client, a stand-in day cycle and a scripted check of the
    // shop and the storage. Remove it once DayManager and the real lobby exist.
    [RequireComponent(typeof(NetworkManager), typeof(UnityTransport))]
    public sealed class ShopTestBootstrap : MonoBehaviour, IDayState
    {
        private static readonly Vector3 Lobby = new(0, .05f, -2.5f), Mine = new(0, .05f, -40f);

        [SerializeField] private Camera previewCamera;
        [SerializeField] private GameObject shopPrefab, rackPrefab, goodsPrefab;
        [SerializeField] private Transform shopPoint, rackPoint;
        private NetworkManager manager;
        private Shop shop;
        private int day = 1;

        public DayPhase Phase { get; private set; } = DayPhase.Lobby;
        public int DayNumber => day;
        public int DayInQuota => (day - 1) % 3 + 1;
        public float SecondsLeft => 0;

        private void Start()
        {
            manager = GetComponent<NetworkManager>();
            foreach (var prefab in new[] { shopPrefab, rackPrefab, goodsPrefab })
                if (!manager.NetworkConfig.Prefabs.Contains(prefab)) manager.AddNetworkPrefab(prefab);
            GetComponent<UnityTransport>().SetConnectionData("127.0.0.1", 7777, "127.0.0.1");
            manager.ConnectionApprovalCallback = (request, response) =>
            {
                response.Approved = manager.ConnectedClientsIds.Count < 4;
                response.CreatePlayerObject = true;
                response.Position = Lobby + Vector3.right * (1.2f * manager.ConnectedClientsIds.Count);
                response.Rotation = Quaternion.identity;
            };
            manager.OnServerStarted += SpawnLobby;
            GameServices.Day = this;
        }

        private void OnDestroy()
        {
            if (manager) manager.OnServerStarted -= SpawnLobby;
            if (ReferenceEquals(GameServices.Day, this)) GameServices.Day = null;
        }

        private void SpawnLobby()
        {
            var counter = Instantiate(shopPrefab, shopPoint.position, shopPoint.rotation);
            counter.GetComponent<NetworkObject>().Spawn(true);
            shop = counter.GetComponent<Shop>();
            Instantiate(rackPrefab, rackPoint.position, rackPoint.rotation).GetComponent<NetworkObject>().Spawn(true);
        }

        public void Begin(bool host)
        {
            if (manager.IsListening || manager.ShutdownInProgress) return;
            if (host) manager.StartHost();
            else manager.StartClient();
        }

        private void Update()
        {
            bool playing = manager.IsListening && manager.LocalClient?.PlayerObject;
            if (previewCamera && previewCamera.gameObject.activeSelf == playing) previewCamera.gameObject.SetActive(!playing);
            var keys = Keyboard.current;
            if (keys == null) return;
            if (!manager.IsListening)
            {
                if (keys.hKey.wasPressedThisFrame) Begin(true);
                else if (keys.cKey.wasPressedThisFrame) Begin(false);
                return;
            }
            if (!manager.IsServer || !playing) return;
            if (keys.digit7Key.wasPressedThisFrame) StartRaid();
            if (keys.digit8Key.wasPressedThisFrame) EndRaid();
            if (keys.digit9Key.wasPressedThisFrame) Local.ServerKill(DeathCause.Other);
            if (keys.digit0Key.wasPressedThisFrame) Deliver(20);
        }

        private IPlayer Local => manager.LocalClient.PlayerObject.GetComponent<IPlayer>();
        private DayInfo Info => new() { DayNumber = day, DayInQuota = DayInQuota, IsQuotaDay = DayInQuota == 3 };
        private static void Deliver(int value) => GameEvents.RaiseOreDelivered(new OreDeliveredInfo { OreTypeId = 1, Value = value });

        private void StartRaid()
        {
            if (Phase == DayPhase.Expedition) return;
            Phase = DayPhase.Expedition;
            Move(Mine);
            GameEvents.RaiseDayStarted(Info);
        }

        private void EndRaid()
        {
            if (Phase != DayPhase.Expedition) return;
            Phase = DayPhase.Settlement;
            Move(Lobby);
            GameEvents.RaiseDayEnded(Info);
            day++;
        }

        // Dead players come back with the train, so one key press is enough to test again.
        private static void Move(Vector3 point)
        {
            int index = 0;
            foreach (var player in PlayerRegistry.All)
            {
                var place = point + Vector3.right * (1.2f * index++);
                if (player.IsAlive) player.ServerTeleport(place, Quaternion.identity);
                else player.ServerRevive(place);
            }
        }

        private void OnGUI()
        {
            string text = !manager || !manager.IsListening
                ? "SHOP AND STORAGE   (test)\n[H] Host      [C] Client, second window"
                : "Phase: " + (Phase == DayPhase.Expedition ? "raid" : "lobby") + (manager.IsServer
                    ? "\n[7] Start raid   [8] Return from raid\n[9] Die (press 8 or 7 to come back)   [0] +$20" : "");
            GUI.Box(new Rect(Screen.width - 352, 14, 338, 66), text);
        }

        // ---------- scripted check, started by SmokeTest ----------

        private void SmokeScenario() => StartCoroutine(Scenario());

        private IEnumerator Scenario()
        {
            var wait = new WaitForSeconds(.6f);
            yield return new WaitForSeconds(1.5f);
            var player = manager.LocalClient.PlayerObject;
            var carry = player.GetComponent<PlayerCarry>();
            var health = player.GetComponent<PlayerHealth>();
            var rack = FindFirstObjectByType<StorageRack>();
            var checkout = shop.GetComponentInChildren<CheckoutSpot>();
            int cash = shop.Cash;
            player.GetComponent<PlayerInteractor>().GripLocked = true;   // no mouse button is held in this test

            // Unpaid goods cannot be used and return to the shelf when their thief walks away.
            var beer = Unpaid(2);
            yield return Use(player, beer.transform.position);
            yield return wait;
            Check(((IGoods)beer).IsCarried, "beer taken from the shelf by aiming at it");
            beer.Drink(carry);
            Check(!beer.Empty, "unpaid beer cannot be drunk");
            health.ServerTeleport(Mine, Quaternion.identity);
            yield return wait;
            Check(!((IGoods)beer).IsCarried && beer.IsStored, "stolen beer went back to the shelf");

            // Shelf, counter, cashier, counter again.
            yield return Use(player, beer.transform.position);
            yield return wait;
            yield return Aim(player, checkout.transform.position + Vector3.up * .8f, "HandoverRpc", beer);
            yield return wait;
            Check(beer.IsStored && !beer.IsPaid && shop.Total > 0, "beer lies unpaid on the counter, total " + shop.Total);
            int price = shop.Total;
            yield return Aim(player, checkout.transform.position + Vector3.up * .8f, "InteractRpc", shop);
            yield return wait;
            Check(beer.IsPaid && shop.Cash == cash - price && shop.Total == 0, "beer paid, cash " + shop.Cash);

            // Two whiskies and a bandage cost more than the crew has left. After a delivery they do not.
            var bandage = Unpaid(6);
            foreach (var goods in new[] { Unpaid(5), bandage }) shop.ServerHandover(goods);
            shop.ServerHandover(Unpaid(5));
            int bill = shop.Total, left = shop.Cash;
            Check(bill > left, "the bill is too high: " + bill + " of " + left);
            checkout.ServerInteract(manager.LocalClientId);
            Check(shop.Total == bill && shop.Cash == left, "no money, no goods");
            Deliver(bill - left);
            checkout.ServerInteract(manager.LocalClientId);
            Check(shop.Total == 0 && shop.Cash == 0, "bought after a delivery");

            // Full hands cannot reach the pocket, so the bandage goes first.
            yield return Use(player, bandage.transform.position);
            yield return wait;
            Check(health.Bandages == 1, "paid bandage taken from the counter into the pocket");
            yield return Use(player, beer.transform.position);
            yield return wait;
            Check(((IGoods)beer).IsCarried, "paid beer taken from the counter");

            // Death on a raid: the beer and a pocketed bandage land on the rack.
            StartRaid();
            yield return wait;
            Check(((IGoods)beer).IsCarried && health.Bandages == 1, "raid starts with a beer and a bandage");
            health.ServerKill(DeathCause.Monster);
            yield return wait;
            Check(Near(rack, beer.transform.position) && OnRack(rack) == 2, "after death on the rack: " + OnRack(rack));

            // Return from a raid alive: carried goods are put away too.
            EndRaid();
            yield return wait;
            Check(health.IsAlive, "player revived");
            bandage = FindObjectsByType<NoiseLure>(FindObjectsSortMode.None)
                .FirstOrDefault(item => item.IsBandage && item.IsPaid && Near(rack, item.transform.position));
            Check(bandage, "the bandage lies on the rack");
            if (bandage) yield return Use(player, bandage.transform.position);
            yield return wait;
            Check(health.Bandages == 1, "bandage taken back from the rack");
            yield return Use(player, beer.transform.position);
            yield return wait;
            Check(((IGoods)beer).IsCarried, "beer taken back from the rack");
            Check(OnRack(rack) == 0, "the rack is empty again");
            StartRaid();
            yield return wait;
            EndRaid();
            yield return wait;
            Check(!((IGoods)beer).IsCarried && health.Bandages == 0 && OnRack(rack) == 2, "after the raid on the rack: " + OnRack(rack));
            Check(true, "scenario finished");
        }

        // The farthest one from the counter, so goods already lying there are not chosen again.
        private NoiseLure Unpaid(int itemId) => FindObjectsByType<NoiseLure>(FindObjectsSortMode.None)
            .Where(item => item.ItemId == itemId && !item.IsPaid && item.IsStored)
            .OrderBy(item => item.transform.position.x).First();

        private static bool Near(StorageRack rack, Vector3 point) => Vector3.Distance(rack.transform.position, point) < 3f;
        private static int OnRack(StorageRack rack) => FindObjectsByType<NoiseLure>(FindObjectsSortMode.None)
            .Count(item => item.IsStored && item.IsPaid && Near(rack, item.transform.position));

        private IEnumerator Use(NetworkObject player, Vector3 point)
        {
            var item = FindObjectsByType<NoiseLure>(FindObjectsSortMode.None)
                .OrderBy(other => (other.transform.position - point).sqrMagnitude).First();
            yield return Aim(player, point, "InteractRpc", item);
        }

        // Stands in front of the point (local -Z side) and sends the same request as the key would.
        private IEnumerator Aim(NetworkObject player, Vector3 point, string rpc, NetworkBehaviour target)
        {
            var stand = new Vector3(point.x, .05f, point.z - 1.25f);
            player.GetComponent<IPlayer>().ServerTeleport(stand, Quaternion.identity);
            yield return new WaitForSeconds(.4f);
            var interactor = player.GetComponent<PlayerInteractor>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var eyes = (Transform)typeof(PlayerInteractor).GetField("eyes", flags).GetValue(interactor);
            typeof(PlayerInteractor).GetMethod(rpc, flags)
                .Invoke(interactor, new object[] { target.NetworkObjectId, (point - eyes.position).normalized });
        }

        private static void Check(bool passed, string what)
        {
            if (passed) Debug.LogWarning("OK " + what);   // warnings are listed in the smoke test result
            else Debug.LogError("SHOP SCENARIO failed: " + what);
        }
    }
}
