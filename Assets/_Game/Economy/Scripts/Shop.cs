using System.Collections.Generic;
using MineYourBusiness.Core;
using MineYourBusiness.Player;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Economy
{
    // Take goods off a shelf, put them on the counter, pay the cashier, take them back.
    // The host owns the stock, the prices and the bill. The front of the shop is local -Z.
    //
    // Money is only the stacks of cash the crew carries around. While something on the counter waits to be paid, the
    // cashier takes every stack that is handed over or let go of there. As soon as it is enough the goods are paid and
    // the change lies on the counter. Money that was not enough is given back when somebody asks for it (E) or takes
    // the goods away again. The cart is too big for the counter: the small one on the shelf puts it on the bill, and
    // the real one is delivered in front of the shop.
    public sealed class Shop : NetworkBehaviour
    {
        private enum Line : byte { Next, Thanks, TooPoor, Thief, Empty, More, Back, Cart, FreePickaxe }

        [SerializeField] private ShopSettings settings;
        [SerializeField] private Transform[] shelfSpots, counterSpots;
        [SerializeField] private PixelPlate[] priceTags;
        [SerializeField] private PixelPlate register, speech;
        [SerializeField] private GameObject speechBubble;
        [SerializeField] private Clerk clerk;
        [SerializeField] private Transform changeSpot, cartSpot;

        private readonly NetworkVariable<int> total = new();       // unpaid goods on the counter and the cart
        private readonly NetworkVariable<int> paidIn = new();      // money the cashier holds for them
        private readonly NetworkVariable<bool> cartOrdered = new();
        private readonly NetworkVariable<byte> look = new();       // which of the clerks works today
        private readonly NetworkVariable<int> onCounter = new();   // all goods on the counter
        private IGoods[] stock, counter;
        private float[] restockAt;
        private float speechUntil;

        public int Total => total.Value;
        public int PaidIn => paidIn.Value;
        public bool CartOrdered => cartOrdered.Value;

        public override void OnNetworkSpawn()
        {
            for (int i = 0; i < shelfSpots.Length; i++)
            {
                var offer = OfferAt(i);
                PaintPrice(priceTags[i], offer.name, offer.price);
            }
            // The last tag has no shelf spot: the cart.
            PaintPrice(priceTags[shelfSpots.Length], "Cart", settings.cartPrice);
            speechBubble.SetActive(false);
            paidIn.OnValueChanged += Changed;
            total.OnValueChanged += Changed;
            look.OnValueChanged += Dress;
            if (IsServer)
            {
                stock = new IGoods[shelfSpots.Length];
                restockAt = new float[shelfSpots.Length];
                counter = new IGoods[counterSpots.Length];
                paidIn.Value = 0;
                cartOrdered.Value = false;
                startAt = Time.time + StartDelay;
                GameEvents.RunStarted += NewRun;
                GameEvents.DayEnded += NextClerk;
            }
            Changed(0, 0);
            Dress(0, look.Value);
        }

        public override void OnNetworkDespawn()
        {
            paidIn.OnValueChanged -= Changed;
            total.OnValueChanged -= Changed;
            look.OnValueChanged -= Dress;
            GameEvents.RunStarted -= NewRun;
            GameEvents.DayEnded -= NextClerk;
        }

        // The shelves repeat the offers. The last spot is the hook on the wall for the pickaxe.
        private ShopSettings.Offer OfferAt(int spot) => spot < shelfSpots.Length - 1 ? settings.offers[spot % settings.offers.Length] :
            new ShopSettings.Offer { name = "Pickaxe", itemId = Goods.Pickaxe, price = settings.pickaxePrice };
        private void Dress(byte before, byte now) { if (clerk) clerk.Wear(now); }
        private void NextClerk(DayInfo info) => look.Value = (byte)((look.Value + 1) % Clerk.Looks);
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
            bool tooLittle = paidIn.Value > 0 && total.Value > paidIn.Value;
            string amount = "$" + total.Value;
            c.Clear(amber.Back);
            c.Box(0, 0, c.W, 12, amber.Deep);
            c.Text(5, 3, "CHECKOUT", amber.Pale);
            c.Text(5, 22, "TOTAL", tooLittle ? amber.Bad : amber.Ink);
            c.Right(c.W - 5, amount.Length > 4 ? 19 : 16, amount, tooLittle ? amber.Bad : amber.Pale, amount.Length > 4 ? 2 : 3);
            c.Box(5, 42, c.W - 10, 1, amber.Mid);
            c.Text(5, 48, "PAID IN", amber.Ink);
            c.Right(c.W - 5, 48, "$" + paidIn.Value, amber.Pale);
            c.Frame(0, 0, c.W, c.H, amber.Mid);
            register.Show();
        }

        // The bubble is as large as the line. Its bottom edge stays on the tail.
        internal static void PaintSpeech(PixelPlate speech, string line)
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
            if (startAt > 0f && Time.time >= startAt) GiveStart();
            if (Time.time < cashAt) return;
            cashAt = Time.time + .2f;
            TakeCash();
            Settle();
            if (Time.time < helpAt) return;
            helpAt = Time.time + 3f;
            HelpOut();
        }

        // ---------- money ----------

        // The quota manager clears the lobby when a game starts, so the first stack comes a moment later.
        private const float StartDelay = .5f;
        private float cashAt, helpAt, startAt;
        private OreItem startStack;
        private readonly List<OreItem> stacks = new();
        // Stacks the cashier put on the counter. They stay there until somebody has picked them up.
        // The stacks themselves and not their ids: the network gives the id of a stack that is gone to a new thing.
        private readonly HashSet<OreItem> given = new();

        private void NewRun()
        {
            paidIn.Value = 0;
            cartOrdered.Value = false;
            given.Clear();
            if (startStack && startStack.IsSpawned) startStack.ServerConsume();
            startAt = Time.time + StartDelay;
        }

        private void GiveStart()
        {
            startAt = 0f;
            startStack = settings.startingCash > 0 ? Give(settings.startingCash, 0) : null;
        }

        // Host: a saved game goes on. No money to start with, only what the cashier still held.
        internal void ServerRestore(int dollars)
        {
            startAt = 0f;
            GiveBack(dollars);
        }

        private OreItem Give(int dollars, int place)
        {
            var stack = Instantiate(settings.cashPrefab, changeSpot.position + changeSpot.up * (.12f + .22f * place), changeSpot.rotation);
            stack.ServerSetupCash(dollars);
            stack.NetworkObject.Spawn(true);
            given.Add(stack);
            return stack;
        }

        // Full stacks first, the rest on top of them.
        private void GiveBack(int dollars)
        {
            for (int i = 0; dollars > 0; i++, dollars -= settings.stack) Give(Mathf.Min(dollars, settings.stack), i);
        }

        // Stacks that somebody let go of over the counter, but only while there is something to pay.
        private void TakeCash()
        {
            // The cave has the same coordinates as the lobby: cash that lies there is not on this counter.
            if (GameServices.World is { CaveReady: true }) return;
            stacks.Clear();
            given.RemoveWhere(s => !s || !s.IsSpawned);
            foreach (var thing in NetworkManager.SpawnManager.SpawnedObjectsList)
            {
                if (!thing.TryGetComponent<OreItem>(out var stack) || stack.Amount <= 0) continue;
                if (stack.IsCarried) given.Remove(stack);
                else if (!given.Contains(stack) && OnCounter(thing.transform.position)) stacks.Add(stack);
            }
            foreach (var stack in stacks) ServerTakeCash(stack);
        }

        // From the counter, or straight out of somebody's hands.
        internal void ServerTakeCash(ICash stack)
        {
            if (!IsServer || !IsSpawned || stack.Amount <= 0) return;
            TickCounter();
            if (total.Value <= paidIn.Value) return;
            paidIn.Value += stack.Amount;
            stack.ServerTake();
            if (paidIn.Value < total.Value) SayRpc(Line.More, total.Value - paidIn.Value);
            Settle();
        }

        // Enough money: the goods belong to the crew and the change is theirs. Nothing left to pay: all of it goes back.
        private void Settle()
        {
            if (paidIn.Value == 0 || paidIn.Value < total.Value) return;
            int change = paidIn.Value - total.Value;
            bool sold = total.Value > 0, cart = cartOrdered.Value;
            paidIn.Value = 0;
            if (sold)
            {
                foreach (var goods in counter) goods?.ServerMarkPaid();
                cartOrdered.Value = false;
                if (cart) Deliver();
                TickCounter();
            }
            GiveBack(change);
            SayRpc(!sold ? Line.Back : cart ? Line.Cart : Line.Thanks, change);
        }

        // In front of the shop, beside a cart that still stands there.
        private void Deliver()
        {
            var place = cartSpot.position;
            for (int i = 0; i < 4 && Taken(place); i++) place += cartSpot.right * 1.1f;
            Instantiate(settings.cartPrefab, place, cartSpot.rotation).NetworkObject.Spawn(true);
        }

        private bool Taken(Vector3 place)
        {
            foreach (var thing in NetworkManager.SpawnManager.SpawnedObjectsList)
                if (thing.TryGetComponent<Player.Cart>(out _) && Vector3.Distance(thing.transform.position, place) < 1f) return true;
            return false;
        }

        // No pickaxe anywhere and no money for one: the boss pays for a new one, so the crew can go on.
        private void HelpOut()
        {
            var phase = GameServices.Day?.Phase;
            if (startAt > 0f || phase is not (DayPhase.Lobby or DayPhase.Settlement) || paidIn.Value > 0) return;
            int players = 0;
            foreach (var client in NetworkManager.ConnectedClientsList)
            {
                if (!client.PlayerObject || !client.PlayerObject.TryGetComponent<PlayerCarry>(out var carry)) continue;
                players++;
                if (carry.HasPickaxe) return;
            }
            if (players == 0) return;
            int money = 0;
            foreach (var thing in NetworkManager.SpawnManager.SpawnedObjectsList)
            {
                if (thing.TryGetComponent<IGoods>(out var goods) && goods.ItemId == Goods.Pickaxe && goods.IsPaid) return;
                if (thing.TryGetComponent<OreItem>(out var stack)) money += stack.Amount;
                else if (thing.TryGetComponent<Player.Cart>(out var cart)) money += cart.Dollars;
                // Money that lies in the bar or at the roulette table is not lost.
                else if (thing.TryGetComponent<CashDesk>(out var desk)) money += desk.Holds;
            }
            TickCounter();
            int free = System.Array.IndexOf(counter, null);
            if (money >= settings.pickaxePrice || free < 0) return;
            var item = Instantiate(settings.PrefabOf(Goods.Pickaxe), counterSpots[free].position, counterSpots[free].rotation);
            counter[free] = item.GetComponent<IGoods>();
            counter[free].ServerSetup(Goods.Pickaxe, true);
            item.GetComponent<NetworkObject>().Spawn(true);
            counter[free].ServerPlace(counterSpots[free].position, counterSpots[free].rotation);
            TickCounter();
            SayRpc(Line.FreePickaxe);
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
                var item = Instantiate(settings.PrefabOf(OfferAt(i).itemId), shelfSpots[i].position, shelfSpots[i].rotation);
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
            if (cartOrdered.Value) sum += settings.cartPrice;
            if (total.Value != sum) total.Value = sum;
            if (onCounter.Value != count) onCounter.Value = count;
        }

        private static bool Moved(IGoods goods, Transform spot) =>
            Vector3.Distance(((NetworkBehaviour)goods).transform.position, spot.position) > 1f;

        // ---------- called by CheckoutSpot ----------

        internal string PayPrompt => paidIn.Value > 0 ? "Take $" + paidIn.Value + " back" :
            total.Value > 0 ? "Bring $" + total.Value + " in cash" : "Talk to the cashier";

        // Money is only taken for something. Otherwise the stack just lies on the counter.
        internal string CashPrompt => total.Value > paidIn.Value ? "Pay  ($" + (total.Value - paidIn.Value) + ")" : null;

        internal string HandoverPrompt(IGoods goods) => goods.IsPaid ? null :
            onCounter.Value >= counterSpots.Length ? "Counter is full" : "Put on the counter";

        internal void ServerHandover(IGoods goods)
        {
            if (!IsServer || !IsSpawned || goods.IsPaid) return;
            TickCounter();
            int free = System.Array.IndexOf(counter, null);
            if (free < 0) return;
            // A pickaxe is as long as the counter is deep, so it lies in the middle of it.
            var spot = counterSpots[free];
            goods.ServerPlace(goods.ItemId == Goods.Pickaxe ? spot.position + spot.forward * .12f : spot.position, spot.rotation);
            counter[free] = goods;
            TickCounter();
            SayRpc(Line.Next);
        }

        // E with empty hands: the money back, or a word about the price.
        internal void ServerPay()
        {
            if (!IsServer || !IsSpawned) return;
            TickCounter();
            if (paidIn.Value > 0)
            {
                int back = paidIn.Value;
                paidIn.Value = 0;
                GiveBack(back);
                SayRpc(Line.Back, back);
            }
            else SayRpc(total.Value > 0 ? Line.TooPoor : Line.Empty, total.Value);
        }

        // ---------- called by CartOffer ----------

        internal string CartPrompt => cartOrdered.Value ? "Take the cart off the bill" : "Order a cart  $" + settings.cartPrice;

        internal void ServerOrderCart()
        {
            if (!IsServer || !IsSpawned) return;
            cartOrdered.Value = !cartOrdered.Value;
            TickCounter();
            if (cartOrdered.Value) SayRpc(Line.Next);
            Settle();
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void SayRpc(Line line, int dollars = 0)
        {
            speechBubble.SetActive(true);
            PaintSpeech(speech, line switch
            {
                Line.Next => "Anything else?",
                Line.Thanks => "Thanks. No refunds." + (dollars > 0 ? "\n$" + dollars + " change." : ""),
                Line.Cart => "Your cart is outside." + (dollars > 0 ? "\n$" + dollars + " change." : ""),
                Line.TooPoor => "That's $" + dollars + ".\nCash only.",
                Line.More => "$" + dollars + " more.",
                Line.Back => "Here is your money.",
                Line.FreePickaxe => "No pickaxe, no money?\nThe boss pays for this one.",
                Line.Thief => "Hey! Pay first!",
                _ => "Grab something off the shelf\nand put it on the counter."
            });
            speechUntil = Time.time + 3.5f;
        }
    }
}
