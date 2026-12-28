using System.Collections.Generic;
using MineYourBusiness.Core;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Economy
{
    // Take goods off a shelf, put them on the counter, pay the cashier, take them back.
    // The host owns the stock, the prices and the crew's cash. The front of the shop is local -Z.
    public sealed class Shop : NetworkBehaviour
    {
        private enum Line : byte { Next, Thanks, TooPoor, Thief, Empty, Cash }

        [SerializeField] private ShopSettings settings;
        [SerializeField] private Transform[] shelfSpots, counterSpots;
        [SerializeField] private PixelPlate[] priceTags;
        [SerializeField] private PixelPlate register, speech;
        [SerializeField] private GameObject speechBubble;

        private readonly NetworkVariable<int> cash = new();
        private readonly NetworkVariable<int> total = new();       // unpaid goods on the counter
        private readonly NetworkVariable<int> onCounter = new();   // all goods on the counter
        private IGoods[] stock, counter;
        private float[] restockAt;
        private float speechUntil;

        public int Cash => cash.Value;
        public int Total => total.Value;

        public override void OnNetworkSpawn()
        {
            for (int i = 0; i < priceTags.Length; i++)
            {
                var offer = OfferAt(i);
                PaintPrice(priceTags[i], offer.name, offer.price);
            }
            speechBubble.SetActive(false);
            cash.OnValueChanged += Changed;
            total.OnValueChanged += Changed;
            if (IsServer)
            {
                stock = new IGoods[shelfSpots.Length];
                restockAt = new float[shelfSpots.Length];
                counter = new IGoods[counterSpots.Length];
                cash.Value = settings.startingCash;
                GameEvents.RunStarted += ResetCash;
            }
            Changed(0, 0);
        }

        public override void OnNetworkDespawn()
        {
            cash.OnValueChanged -= Changed;
            total.OnValueChanged -= Changed;
            GameEvents.RunStarted -= ResetCash;
        }

        private ShopSettings.Offer OfferAt(int spot) => settings.offers[spot % settings.offers.Length];
        private void ResetCash() => cash.Value = settings.startingCash;
        // Host only. Ore pays the quota (QuotaManager). The crew's purse grows by the stacks of cash put on the counter.
        public void ServerEarn(int amount) => cash.Value += Mathf.Max(0, amount);
        private void Changed(int before, int now) => PaintRegister();

        // ---------- signs, in the look of the game's terminals ----------

        private static void PaintPrice(PixelPlate plate, string goods, int price)
        {
            var c = plate.C;
            var ice = TermTheme.Ice;
            c.Clear(ice.Back);
            c.Frame(0, 0, c.W, c.H, ice.Mid);
            c.Mid(4, goods, ice.Ink);
            c.Mid(14, "$" + price, ice.Warn, 2);
            plate.Show();
        }

        private void PaintRegister()
        {
            var c = register.C;
            var amber = TermTheme.Amber;
            bool tooPoor = total.Value > cash.Value;
            string amount = "$" + total.Value;
            c.Clear(amber.Back);
            c.Box(0, 0, c.W, 12, amber.Deep);
            c.Text(5, 3, "CHECKOUT", amber.Pale);
            c.Text(5, 22, "TOTAL", tooPoor ? amber.Bad : amber.Ink);
            c.Right(c.W - 5, amount.Length > 4 ? 19 : 16, amount, tooPoor ? amber.Bad : amber.Pale, amount.Length > 4 ? 2 : 3);
            c.Box(5, 42, c.W - 10, 1, amber.Mid);
            c.Text(5, 48, "CREW CASH", amber.Ink);
            c.Right(c.W - 5, 48, "$" + cash.Value, amber.Pale);
            c.Frame(0, 0, c.W, c.H, amber.Mid);
            register.Show();
        }

        // The bubble is as large as the line. Its bottom edge stays on the tail.
        private void PaintSpeech(string line)
        {
            const float pixel = .0095f;
            var rows = Wrap(line, 28);
            int longest = 0;
            foreach (string row in rows) longest = Mathf.Max(longest, TermCanvas.Wide(row));
            speech.Resize(longest + 14, rows.Count * 10 + 9);
            var c = speech.C;
            var ice = TermTheme.Ice;
            c.Clear(ice.Back);
            c.Frame(0, 0, c.W, c.H, ice.Mid);
            for (int i = 0; i < rows.Count; i++) c.Mid(6 + i * 10, rows[i], ice.Pale);
            speech.Show();
            var place = speech.transform;
            place.localScale = new Vector3(c.W * pixel, c.H * pixel, 1);
            place.localPosition = new Vector3(0, c.H * pixel / 2, place.localPosition.z);
        }

        private static List<string> Wrap(string text, int letters)
        {
            var rows = new List<string>();
            foreach (string part in text.Split('\n'))
            {
                string row = "";
                foreach (string word in part.Split(' '))
                {
                    if (row != "" && row.Length + 1 + word.Length > letters)
                    {
                        rows.Add(row);
                        row = "";
                    }
                    row += row == "" ? word : " " + word;
                }
                rows.Add(row);
            }
            return rows;
        }

        private static bool Alive(IGoods goods) => goods is NetworkBehaviour item && item && item.IsSpawned;

        private void Update()
        {
            if (speechUntil > 0 && Time.time > speechUntil)
            {
                speechUntil = 0;
                speechBubble.SetActive(false);
            }
            if (!IsSpawned || !IsServer) return;
            TickShelves();
            TickCounter();
            if (Time.time < cashAt) return;
            cashAt = Time.time + .2f;
            TakeCash();
        }

        private float cashAt;
        private readonly List<ICash> stacks = new();

        // A stack of cash that somebody let go of over the counter goes into the purse.
        private void TakeCash()
        {
            stacks.Clear();
            foreach (var thing in NetworkManager.SpawnManager.SpawnedObjectsList)
                if (thing.TryGetComponent<ICash>(out var stack) && stack.Amount > 0 &&
                    !(thing.TryGetComponent<ICargo>(out var cargo) && cargo.IsCarried) && OnCounter(thing.transform.position)) stacks.Add(stack);
            foreach (var stack in stacks) ServerTakeCash(stack);
        }

        // From the counter, or straight out of somebody's hands.
        internal void ServerTakeCash(ICash stack)
        {
            if (!IsServer || !IsSpawned || stack.Amount <= 0) return;
            ServerEarn(stack.Amount);
            stack.ServerTake();
            SayRpc(Line.Cash);
        }

        private bool OnCounter(Vector3 point)
        {
            foreach (var spot in counterSpots)
            {
                var away = point - spot.position;
                if (away.y > -.15f && away.y < .6f && away.x * away.x + away.z * away.z < .45f * .45f) return true;
            }
            return false;
        }

        private void TickShelves()
        {
            for (int i = 0; i < stock.Length; i++)
            {
                if (Alive(stock[i]) && !stock[i].IsPaid)
                {
                    if (stock[i].IsCarried && Left(stock[i].LastCarrierId))
                    {
                        stock[i].ServerPutBack();
                        SayRpc(Line.Thief);
                    }
                    continue;
                }
                if (stock[i] != null)
                {
                    stock[i] = null;
                    restockAt[i] = Time.time + settings.restockSeconds;
                }
                if (Time.time < restockAt[i]) continue;
                var item = Instantiate(settings.goodsPrefab, shelfSpots[i].position, shelfSpots[i].rotation);
                stock[i] = item.GetComponent<IGoods>();
                stock[i].ServerSetup(OfferAt(i).itemId, false);
                item.GetComponent<NetworkObject>().Spawn(true);
                stock[i].ServerPlace(shelfSpots[i].position, shelfSpots[i].rotation);
            }
        }

        // A carried drink does not move its own transform, so check the player instead.
        private bool Left(ulong clientId)
        {
            foreach (var player in PlayerRegistry.All)
                if (player.ClientId == clientId && player.Body)
                    return Vector3.Distance(player.Body.position, transform.position) > settings.leaveDistance;
            return true;
        }

        private void TickCounter()
        {
            int sum = 0, count = 0;
            for (int i = 0; i < counter.Length; i++)
            {
                // Picked up again, gone, or put away by the storage rack, which takes forgotten goods after a raid.
                if (counter[i] != null && (!Alive(counter[i]) || !counter[i].IsStored || Moved(counter[i], counterSpots[i]))) counter[i] = null;
                if (counter[i] == null) continue;
                count++;
                if (!counter[i].IsPaid) sum += settings.PriceOf(counter[i].ItemId);
            }
            if (total.Value != sum) total.Value = sum;
            if (onCounter.Value != count) onCounter.Value = count;
        }

        private static bool Moved(IGoods goods, Transform spot) =>
            Vector3.Distance(((NetworkBehaviour)goods).transform.position, spot.position) > 1f;

        // ---------- called by CheckoutSpot ----------

        internal string PayPrompt => total.Value == 0 ? "Talk to the cashier" :
            total.Value <= cash.Value ? "Buy for $" + total.Value :
            "$" + (total.Value - cash.Value) + " short";

        internal string HandoverPrompt(IGoods goods) => goods.IsPaid ? null :
            onCounter.Value >= counterSpots.Length ? "Counter is full" : "Put on the counter";

        internal void ServerHandover(IGoods goods)
        {
            if (!IsServer || !IsSpawned || goods.IsPaid) return;
            TickCounter();
            int free = System.Array.IndexOf(counter, null);
            if (free < 0) return;
            goods.ServerPlace(counterSpots[free].position, counterSpots[free].rotation);
            counter[free] = goods;
            TickCounter();
            SayRpc(Line.Next);
        }

        internal void ServerPay()
        {
            if (!IsServer || !IsSpawned) return;
            TickCounter();
            if (total.Value == 0)
            {
                SayRpc(Line.Empty);
                return;
            }
            if (total.Value > cash.Value)
            {
                SayRpc(Line.TooPoor);
                return;
            }
            cash.Value -= total.Value;
            foreach (var goods in counter) goods?.ServerMarkPaid();
            TickCounter();
            SayRpc(Line.Thanks);
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void SayRpc(Line line)
        {
            speechBubble.SetActive(true);
            PaintSpeech(line switch
            {
                Line.Next => "Anything else?",
                Line.Thanks => "Thanks. No refunds.",
                Line.TooPoor => "Not enough cash.\nBack to the mine.",
                Line.Thief => "Hey! Pay first!",
                Line.Cash => "Real money. Nice.",
                _ => "Grab something off the shelf\nand put it on the counter."
            });
            speechUntil = Time.time + 3.5f;
        }
    }
}
