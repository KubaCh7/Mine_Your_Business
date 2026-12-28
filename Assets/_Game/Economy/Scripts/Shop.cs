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
        [SerializeField] private GameObject speechBubble;
        [SerializeField] private Transform speechPanel, speechFrame;
        [SerializeField] private Color amountColor, alarmColor;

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
                priceTags[i].text = offer.name + "\n" + Money(offer.price, amountColor);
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
            register.text = "Total " + Money(total.Value, total.Value > cash.Value ? alarmColor : amountColor) +
                "\nCrew cash " + Money(cash.Value, amountColor);
        private static string Money(int amount, Color color) =>
            "<color=#" + ColorUtility.ToHtmlStringRGB(color) + ">$" + amount + "</color>";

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
            speech.text = line switch
            {
                Line.Next => "Anything else?",
                Line.Thanks => "Thanks. No refunds.",
                Line.TooPoor => "Not enough cash.\nBack to the mine.",
                Line.Thief => "Hey! Pay first!",
                _ => "Grab something off the shelf and put it on the counter."
            };
            speechBubble.SetActive(true);
            // Fit the panel to the line. Its bottom edge stays on the tail.
            var size = speech.GetPreferredValues(speech.text, speech.rectTransform.rect.width, 0);
            speechPanel.localScale = new Vector3(size.x + .14f, size.y + .09f, speechPanel.localScale.z);
            speechFrame.localScale = speechPanel.localScale + new Vector3(.02f, .02f, 0);
            foreach (var part in new[] { speechPanel, speechFrame, speech.transform })
                part.localPosition = new Vector3(0, speechPanel.localScale.y / 2, part.localPosition.z);
            speechUntil = Time.time + 3.5f;
        }
    }
}
