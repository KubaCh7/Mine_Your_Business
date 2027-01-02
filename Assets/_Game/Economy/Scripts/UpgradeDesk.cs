using MineYourBusiness.Core;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Economy
{
    // The board with the crew's upgrades and the mechanic beside it. Cash goes to the mechanic or straight to a card,
    // what is left stays the crew's credit and comes back from the mechanic (CashDesk). The host owns the levels,
    // every machine puts them into CrewUpgrades. A new game starts without any.
    public sealed class UpgradeDesk : CashDesk
    {
        private enum Line : byte { Credit, Done, TooPoor, Complete, Back, Tray, Hello }

        [SerializeField] private UpgradeSettings settings;
        [SerializeField] private PixelPlate[] cards;   // in the order of Upgrade
        [SerializeField] private PixelPlate till;

        private const int Bits = 4;                    // of each upgrade in the number below, so 15 levels at most
        private readonly NetworkVariable<uint> levels = new();

        public UpgradeSettings Settings => settings;
        public int LevelOf(Upgrade kind) => (int)(levels.Value >> (int)kind * Bits & 15u);
        private int Top(Upgrade kind) => settings.Of(kind).prices.Length;
        // 0 = nothing left to buy
        public int PriceOf(Upgrade kind) => LevelOf(kind) < Top(kind) ? settings.Of(kind).prices[LevelOf(kind)] : 0;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            levels.OnValueChanged += LevelsChanged;
            Apply();
            Repaint();
        }

        public override void OnNetworkDespawn()
        {
            levels.OnValueChanged -= LevelsChanged;
            CrewUpgrades.Clear();
            base.OnNetworkDespawn();
        }

        private void LevelsChanged(uint before, uint now)
        {
            Apply();
            Repaint();
        }

        private void Apply()
        {
            for (int i = 0; i < CrewUpgrades.Count; i++)
                CrewUpgrades.Set((Upgrade)i, LevelOf((Upgrade)i) * settings.offers[i].step);
        }

        // ---------- pictures ----------

        protected override void Repaint()
        {
            for (int i = 0; i < cards.Length; i++) PaintCard(cards[i], (Upgrade)i);
            var c = till.C;
            var amber = TermTheme.Amber;
            string amount = "$" + Credit;
            c.Clear(amber.Back);
            c.Box(0, 0, c.W, 12, amber.Deep);
            c.Mid(3, "PAID IN", amber.Pale);
            c.Mid(20, amount, amber.Ink, 2);
            c.Mid(41, Credit > 0 ? "PICK A CARD" : "CASH ONLY", amber.Mid);
            c.Frame(0, 0, c.W, c.H, amber.Mid);
            till.Show();
        }

        private void PaintCard(PixelPlate plate, Upgrade kind)
        {
            var c = plate.C;
            var ice = TermTheme.Ice;
            var offer = settings.Of(kind);
            int level = LevelOf(kind), top = Top(kind), price = PriceOf(kind);
            bool affordable = price > 0 && Credit >= price;
            c.Clear(ice.Back);
            c.Box(0, 0, c.W, 13, level > 0 ? ice.Dark : ice.Deep);
            c.Mid(3, offer.name, ice.Pale);
            // The picture stands on a darker field, so that its colours are seen from across the hall.
            c.Box(2, 15, UpgradeIcons.Side + 4, UpgradeIcons.Side + 1, ice.Dark);
            UpgradeIcons.Draw(c, 4, 16, kind);
            c.Text(40, 20, "LEVEL " + level + "/" + top, ice.Ink);
            for (int i = 0; i < top; i++)
            {
                c.Frame(40 + i * 18, 33, 16, 8, ice.Mid);
                if (i < level) c.Box(42 + i * 18, 35, 12, 4, ice.Pale);
            }
            c.Mid(51, offer.effect, ice.Mid);
            if (price > 0) c.Mid(60, "$" + price, affordable ? ice.Pale : ice.Warn, 2);
            else c.Mid(60, "MAX", ice.Mid, 2);
            c.Frame(0, 0, c.W, c.H, affordable ? ice.Pale : ice.Mid);
            plate.Show();
        }

        protected override string Words(byte line, int number) => (Line)line switch
        {
            Line.Credit => "$" + number + " in the drawer.\nWhat do we fix?",
            Line.Done => settings.offers[number].name + "?\nDone. The whole crew has it.",
            Line.TooPoor => "That's $" + number + ".\nCash only.",
            Line.Complete => "Can't make that any better.",
            Line.Back => number > 0 ? "Here you go.\n$" + number + " is still in the drawer." : "Here is your money.",
            Line.Tray => "Take your money\noff the counter first.",
            _ => "Pay me, then pick a card.\nIt works for the whole crew."
        };

        // ---------- the mechanic ----------

        public override string InteractPrompt => Credit > 0 ? "Take $" + Credit + " back" : "Talk to the mechanic";
        public override string CashPrompt => "Pay the mechanic";

        public override void ServerInteract(ulong clientId)
        {
            if (!IsServer || !IsSpawned) return;
            bool paid = ServerGiveBack() > 0;
            Say((byte)(paid ? Line.Back : Credit > 0 ? Line.Tray : Line.Hello), Credit);
        }

        protected override void ServerPaidIn(int dollars) => Say((byte)Line.Credit, Credit);
        protected override void ServerNewDay(DayInfo info) { }

        protected override void ServerNewRun()
        {
            base.ServerNewRun();
            levels.Value = 0;
        }

        // Host: all levels as one number, for the saved game. None goes over its last level.
        internal uint Levels
        {
            get => levels.Value;
            set
            {
                uint all = 0;
                for (int i = 0; i < CrewUpgrades.Count; i++)
                    all |= (uint)Mathf.Min((int)(value >> i * Bits & 15u), Top((Upgrade)i)) << i * Bits;
                levels.Value = all;
            }
        }

        // For the team menu, host only: every upgrade to its last level, for nothing.
        public void ServerFill()
        {
            if (!IsServer || !IsSpawned) return;
            uint all = 0;
            for (int i = 0; i < CrewUpgrades.Count; i++) all |= (uint)Mathf.Min(15, Top((Upgrade)i)) << i * Bits;
            levels.Value = all;
        }

        // ---------- called by UpgradeCard ----------

        internal string BuyPrompt(Upgrade kind)
        {
            string name = settings.Of(kind).name;
            int price = PriceOf(kind);
            return price == 0 ? name + " is complete" :
                Credit >= price ? "Buy " + name + " " + (LevelOf(kind) + 1) + "  $" + price :
                name + " " + (LevelOf(kind) + 1) + " is $" + price + "  (pay with cash)";
        }

        // Null = no money is taken here.
        internal string PayPrompt(Upgrade kind)
        {
            int price = PriceOf(kind);
            return price == 0 ? null : "Pay for " + settings.Of(kind).name + " " + (LevelOf(kind) + 1) + "  $" + price;
        }

        internal void ServerBuy(Upgrade kind)
        {
            if (!IsServer || !IsSpawned) return;
            int price = PriceOf(kind);
            if (price == 0) Say((byte)Line.Complete);
            else if (Credit < price) Say((byte)Line.TooPoor, price);
            else
            {
                Credit -= price;
                levels.Value += 1u << (int)kind * Bits;
                Say((byte)Line.Done, (int)kind);
            }
        }
    }
}
