using System.Collections.Generic;
using MineYourBusiness.Core;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Economy
{
    // Give the barmaid cash and it goes on the crew's tab. E on one of the cards on the counter pours that drink and
    // takes its price off the tab. The rest of the money comes back from the barmaid. The glasses are the same things
    // the shop sells (NoiseLure), but they stay in the bar: a full one that is carried off goes back, money too.
    public sealed class Bar : CashDesk
    {
        private enum Line : byte { Tab, Poured, TooPoor, Full, Back, Stays, Hello, Tray }

        private sealed class Glass
        {
            public IGoods Goods;
            public int Spot, Price;
            public float EmptySince = -1f;
        }

        [SerializeField] private BarSettings settings;
        [SerializeField] private Transform[] serveSpots;
        [SerializeField] private PixelPlate[] cards;            // one set of all drinks after the other along the counter
        [SerializeField] private PixelPlate till;

        private readonly List<Glass> glasses = new();           // host: what was poured and is still around
        private readonly List<(int drink, Vector3 card, float at)> orders = new();
        private float lookAt;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            for (int i = 0; i < cards.Length; i++)
            {
                var drink = settings.drinks[i % settings.drinks.Length];
                PaintCard(cards[i], drink.name, drink.price);
            }
            Repaint();
        }

        private static void PaintCard(PixelPlate plate, string drink, int price)
        {
            var c = plate.C;
            var amber = TermTheme.Amber;
            c.Clear(amber.Back);
            c.Frame(0, 0, c.W, c.H, amber.Mid);
            c.Mid(6, drink, amber.Pale);
            c.Mid(19, "$" + price, amber.Ink, 2);
            plate.Show();
        }

        protected override void Repaint()
        {
            var c = till.C;
            var amber = TermTheme.Amber;
            string amount = "$" + Credit;
            c.Clear(amber.Back);
            c.Box(0, 0, c.W, 12, amber.Deep);
            c.Text(5, 3, "CREW TAB", amber.Pale);
            c.Mid(23, amount, amber.Ink, amount.Length > 5 ? 2 : 3);
            c.Mid(50, Credit > 0 ? "PICK A CARD" : "CASH ONLY", amber.Mid);
            c.Frame(0, 0, c.W, c.H, amber.Mid);
            till.Show();
        }

        protected override string Words(byte line, int number) => (Line)line switch
        {
            Line.Tab => "$" + number + " on the tab.\nWhat will it be?",
            Line.Poured => "Cheers!",
            Line.TooPoor => "That's $" + number + ".\nCash only.",
            Line.Full => "Drink up first.\nThe counter is full.",
            Line.Back => number > 0 ? "Here you go.\n$" + number + " is still on the tab." : "Here is your money.",
            Line.Tray => "Take your money\noff the counter first.",
            Line.Stays => "Hey! The glasses stay here!",
            _ => "Dry throat, miner?\nPut some cash on the counter."
        };

        // ---------- the barmaid and the counter ----------

        public override string InteractPrompt => Credit > 0 ? "Take $" + Credit + " back" : "Talk to the barmaid";
        public override string CashPrompt => "Put it on the tab";

        public override void ServerInteract(ulong clientId)
        {
            if (!IsServer || !IsSpawned) return;
            bool paid = ServerGiveBack() > 0;
            Say((byte)(paid ? Line.Back : Credit > 0 ? Line.Tray : Line.Hello), Credit);
        }

        protected override void ServerPaidIn(int dollars) => Say((byte)Line.Tab, Credit);

        // ---------- called by DrinkCard ----------

        internal bool Sells(int price)
        {
            foreach (var drink in settings.drinks) if (drink.price == price) return true;
            return false;
        }

        internal string OrderPrompt(int drink)
        {
            var wanted = settings.drinks[drink];
            return Credit >= wanted.price ? "Order " + wanted.name.ToLowerInvariant() + "  $" + wanted.price :
                wanted.name + " is $" + wanted.price + "  (put cash on the counter)";
        }

        internal string PayPrompt(int drink) => "Pay and order " + settings.drinks[drink].name.ToLowerInvariant() + "  $" + settings.drinks[drink].price;

        // The glass is put down as near to the card as there is room.
        internal void ServerOrder(int drink, Vector3 card)
        {
            if (!IsServer || !IsSpawned || drink < 0 || drink >= settings.drinks.Length) return;
            int price = settings.drinks[drink].price;
            if (Credit < price)
            {
                Say((byte)Line.TooPoor, price);
                return;
            }
            Tidy();
            if (FreeSpot(card) < 0 || CountTaken() + orders.Count >= serveSpots.Length)
            {
                Say((byte)Line.Full);
                return;
            }
            Credit -= price;
            orders.Add((drink, card, Time.time + settings.pourSeconds));
        }

        // ---------- glasses, host only ----------

        protected override void Update()
        {
            base.Update();
            if (!IsSpawned || !IsServer) return;
            for (int i = 0; i < orders.Count; i++)
            {
                if (Time.time < orders[i].at) continue;
                var (drink, card, _) = orders[i];
                orders.RemoveAt(i--);
                Pour(drink, card);
            }
            if (Time.time < lookAt) return;
            lookAt = Time.time + .25f;
            Tidy();
        }

        // The drinks that are paid and not drunk yet: the crew gets that money back when the bar is cleared.
        internal int Owes
        {
            get
            {
                int sum = Credit;
                foreach (var order in orders) sum += settings.drinks[order.drink].price;
                foreach (var glass in glasses)
                    if (Alive(glass.Goods) && !glass.Goods.IsUsedUp) sum += glass.Price;
                return sum;
            }
        }

        internal bool Serves(IGoods goods)
        {
            foreach (var glass in glasses)
                if (ReferenceEquals(glass.Goods, goods)) return true;
            return false;
        }

        private static bool Alive(IGoods goods) => goods is NetworkBehaviour item && item && item.IsSpawned;
        private static Vector3 At(IGoods goods) => ((NetworkBehaviour)goods).transform.position;

        private void Pour(int drink, Vector3 card)
        {
            int spot = FreeSpot(card);
            var wanted = settings.drinks[drink];
            if (spot < 0)
            {
                // Somebody put a glass back there meanwhile.
                Credit += wanted.price;
                Say((byte)Line.Full);
                return;
            }
            var place = serveSpots[spot];
            var item = Instantiate(settings.goodsPrefab, place.position, place.rotation);
            var goods = item.GetComponent<IGoods>();
            goods.ServerSetup(wanted.itemId, true);
            item.GetComponent<NetworkObject>().Spawn(true);
            goods.ServerPlace(place.position, place.rotation);
            glasses.Add(new Glass { Goods = goods, Spot = spot, Price = wanted.price });
            Say((byte)Line.Poured);
        }

        private bool Taken(int spot)
        {
            foreach (var glass in glasses)
                if (Alive(glass.Goods) && !glass.Goods.IsCarried && Vector3.Distance(At(glass.Goods), serveSpots[spot].position) < .3f) return true;
            return false;
        }

        private int FreeSpot(Vector3 near)
        {
            int best = -1;
            float closest = float.MaxValue;
            for (int i = 0; i < serveSpots.Length; i++)
            {
                float far = (serveSpots[i].position - near).sqrMagnitude;
                if (far >= closest || Taken(i)) continue;
                best = i;
                closest = far;
            }
            return best;
        }

        private int CountTaken()
        {
            int count = 0;
            for (int i = 0; i < serveSpots.Length; i++) if (Taken(i)) count++;
            return count;
        }

        private void Tidy()
        {
            for (int i = glasses.Count - 1; i >= 0; i--)
            {
                var glass = glasses[i];
                if (!Alive(glass.Goods))
                {
                    glasses.RemoveAt(i);
                    continue;
                }
                if (glass.Goods.IsUsedUp)
                {
                    if (glass.Goods.IsCarried) glass.EmptySince = -1f;
                    else if (glass.EmptySince < 0f) glass.EmptySince = Time.time;
                    else if (Time.time - glass.EmptySince > settings.clearSeconds) Remove(i);
                    continue;
                }
                if (!Left(glass.Goods)) continue;
                Remove(i);
                Credit += glass.Price;
                Say((byte)Line.Stays);
            }
        }

        private void Remove(int i)
        {
            if (Alive(glasses[i].Goods)) glasses[i].Goods.ServerRemove();
            glasses.RemoveAt(i);
        }

        // A carried drink does not move its own transform, so its carrier counts.
        private bool Left(IGoods goods)
        {
            var place = At(goods);
            if (goods.IsCarried)
                foreach (var player in PlayerRegistry.All)
                    if (player.ClientId == goods.LastCarrierId && player.Body) place = player.Body.position;
            return Vector3.Distance(place, transform.position) > settings.leaveDistance;
        }

        // The cave uses the same coordinates as the lobby, so nothing from here may be around when a trip starts.
        protected override void ServerNewDay(DayInfo info) => Clear();

        protected override void ServerNewRun()
        {
            base.ServerNewRun();
            orders.Clear();
            Clear();
        }

        private void Clear()
        {
            for (int i = glasses.Count - 1; i >= 0; i--) Remove(i);
        }
    }
}
