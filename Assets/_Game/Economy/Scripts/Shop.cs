using MineYourBusiness.Core;
using TMPro;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Economy
{
    // Take goods off a shelf, put them on the counter, pay the cashier, take them back.
    // The host owns the stock, the prices and the crew's cash. The front of the shop is local -Z.
    public sealed class Shop : NetworkBehaviour
    {
        private enum Line : byte { Next, Thanks, TooPoor, Thief, Empty }

        [SerializeField] private ShopSettings settings;
        [SerializeField] private Transform[] shelfSpots, counterSpots;
        [SerializeField] private TMP_Text[] priceTags;
        [SerializeField] private TMP_Text register, speech;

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
                priceTags[i].text = offer.name + "\n" + offer.price + " $";
            }
            speech.text = "";
            cash.OnValueChanged += Changed;
            total.OnValueChanged += Changed;
            if (IsServer)
            {
                stock = new IGoods[shelfSpots.Length];
                restockAt = new float[shelfSpots.Length];
                counter = new IGoods[counterSpots.Length];
                cash.Value = settings.startingCash;
                GameEvents.RunStarted += ResetCash;
                GameEvents.OreDelivered += Earn;
            }
            Changed(0, 0);
        }

        public override void OnNetworkDespawn()
        {
            cash.OnValueChanged -= Changed;
            total.OnValueChanged -= Changed;
            GameEvents.RunStarted -= ResetCash;
            GameEvents.OreDelivered -= Earn;
        }

        private ShopSettings.Offer OfferAt(int spot) => settings.offers[spot % settings.offers.Length];
        private void ResetCash() => cash.Value = settings.startingCash;
        // Delivered ore counts towards the quota and fills the crew's purse by the same amount.
        private void Earn(OreDeliveredInfo info) => cash.Value += Mathf.Max(0, info.Value);
        private void Changed(int before, int now) =>
            register.text = "Do zapłaty: " + total.Value + " $\nKasa ekipy: " + cash.Value + " $";

        private static bool Alive(IGoods goods) => goods is NetworkBehaviour item && item && item.IsSpawned;

        private void Update()
        {
            if (speechUntil > 0 && Time.time > speechUntil)
            {
                speechUntil = 0;
                speech.text = "";
            }
            if (!IsSpawned || !IsServer) return;
            TickShelves();
            TickCounter();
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
                // Picked up again or gone.
                if (counter[i] != null && (!Alive(counter[i]) || !counter[i].IsStored)) counter[i] = null;
                if (counter[i] == null) continue;
                count++;
                if (!counter[i].IsPaid) sum += settings.PriceOf(counter[i].ItemId);
            }
            if (total.Value != sum) total.Value = sum;
            if (onCounter.Value != count) onCounter.Value = count;
        }

        // ---------- called by CheckoutSpot ----------

        internal string PayPrompt => total.Value == 0 ? "Zagadaj do kasjera" :
            total.Value <= cash.Value ? "Kup za " + total.Value + " $" :
            "Brakuje " + (total.Value - cash.Value) + " $";

        internal string HandoverPrompt(IGoods goods) => goods.IsPaid ? null :
            onCounter.Value >= counterSpots.Length ? "Lada pełna" : "Połóż na ladzie";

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
            speech.text = line switch
            {
                Line.Next => "Coś jeszcze?",
                Line.Thanks => "Dzięki. Reklamacji nie przyjmuję.",
                Line.TooPoor => "Za mało kasy. Marsz do kopalni.",
                Line.Thief => "Ej! Najpierw się płaci!",
                _ => "Weź coś z półki i połóż na ladzie."
            };
            speechUntil = Time.time + 3.5f;
        }
    }
}
