using System.Collections.Generic;
using System.Security.Cryptography;
using MineYourBusiness.Core;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Economy
{
    // Roulette on the crew's cash. A stack handed over becomes chips (Credit), E on a field of the felt puts one chip
    // there, E on SPIN lets the ball run, E anywhere else on the table gives the rest back as cash.
    // The host draws the number and owns all sums. Every machine shows the same spin from the same start time.
    // The house has a bank for the day (RouletteSettings), so a day of luck cannot replace a day of work.
    public sealed class RouletteTable : CashDesk
    {
        private enum Line : byte { Chips, NoChips, NoBets, Bank, Rolling, Won, Lost, Back, Hello }

        [SerializeField] private RouletteSettings settings;
        [SerializeField] private Transform wheel, ball;
        [SerializeField] private Transform marker;           // four thin bars: left, right, front, back
        [SerializeField] private GameObject[] chipModels;    // one for each chip in the settings, switched off
        [SerializeField] private Transform chipHolder;
        [SerializeField] private PixelPlate screen, chipPlate, backPlate, spinPlate;

        private const float Landing = .78f, AtRest = .94f;   // parts of the spin
        private const float RimRadius = .362f, PocketRadius = .236f, RimHeight = .928f, PocketHeight = .8945f;
        private const float Reach = 2.4f;
        private const int Highest = 5;                       // chips drawn on one field

        private NetworkList<int> bets;                       // dollars on each field
        private readonly NetworkVariable<int> bank = new(), lastWin = new();
        private readonly NetworkVariable<byte> chip = new();
        private readonly NetworkVariable<double> startedAt = new();   // server time, 0 = the wheel stands still
        private readonly NetworkVariable<int> number = new(0);        // where the ball lies or will land
        private readonly NetworkVariable<ulong> history = new();      // the last eight numbers plus one, a byte each
        private readonly Dictionary<ulong, int> aimed = new();        // host: the field each player looks at
        private readonly List<GameObject> drawn = new();
        private AudioSource sound;
        private AudioClip tick, knock;
        private int aim = RouletteLayout.Nothing, toldAim = RouletteLayout.Nothing;
        private float tickAngle;
        private bool dirty, landed = true;

        internal static int Forced = -1;                     // the next number, for tests

        public bool Spinning => startedAt.Value > 0d;
        public int Bank => bank.Value;
        public int Number => number.Value;
        public int LastWin => lastWin.Value;
        public override int Holds => Credit + OnTable;
        internal int BetOn(int field) => bets != null && field < bets.Count ? bets[field] : 0;
        internal int ChipSize => settings.chips[chip.Value % settings.chips.Length];

        internal int OnTable
        {
            get
            {
                int sum = 0;
                for (int i = 0; bets != null && i < bets.Count; i++) sum += bets[i];
                return sum;
            }
        }

        private void Awake() => bets = new NetworkList<int>();

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                for (int i = 0; i < RouletteLayout.Fields; i++) bets.Add(0);
                bank.Value = settings.bank;
            }
            base.OnNetworkSpawn();
            bets.OnListChanged += BetsChanged;
            bank.OnValueChanged += SumChanged;
            lastWin.OnValueChanged += SumChanged;
            chip.OnValueChanged += ChipChanged;
            startedAt.OnValueChanged += SpinChanged;
            history.OnValueChanged += HistoryChanged;
            if (!sound)
            {
                sound = CaveTest.Synth.Source(ball, 1.5f, 14f);
                tick = CaveTest.Synth.Knock("Roulette tick", 1900f, .012f, .5f);
                knock = CaveTest.Synth.Knock("Roulette ball lands", 900f, .05f, .4f);
            }
            marker.gameObject.SetActive(false);
            landed = !Spinning;
            dirty = true;
        }

        public override void OnNetworkDespawn()
        {
            base.OnNetworkDespawn();
            bets.OnListChanged -= BetsChanged;
            bank.OnValueChanged -= SumChanged;
            lastWin.OnValueChanged -= SumChanged;
            chip.OnValueChanged -= ChipChanged;
            startedAt.OnValueChanged -= SpinChanged;
            history.OnValueChanged -= HistoryChanged;
        }

        private void BetsChanged(NetworkListEvent<int> change) => dirty = true;
        private void SumChanged(int before, int now) => dirty = true;
        private void ChipChanged(byte before, byte now) => dirty = true;
        private void SpinChanged(double before, double now)
        {
            dirty = true;
            if (now > 0d) landed = false;
        }
        private void HistoryChanged(ulong before, ulong now) => dirty = true;
        protected override void Repaint() => dirty = true;

        // ---------- the player's side ----------

        public override string CashPrompt => "Buy chips";

        public override string InteractPrompt
        {
            get
            {
                if (Spinning) return "The wheel is spinning";
                if (aim == RouletteLayout.Chip) return "Chips of $" + ChipSize + "  (change)";
                if (aim == RouletteLayout.Back) return OnTable > 0 ? "Take the bets back  $" + OnTable : "No bets on the table";
                if (aim == RouletteLayout.Spin) return OnTable > 0 ? "Spin the wheel" : "Place a bet first";
                if (aim >= 0) return Credit < ChipSize ? "Hand over cash for chips first" : "$" + ChipSize + " on " + RouletteLayout.Name(aim) + "  (pays x" + RouletteLayout.Pays(aim) + ")";
                return Credit > 0 ? "Cash out  $" + Credit : "Talk to the croupier";
            }
        }

        protected override void Update()
        {
            base.Update();
            if (!IsSpawned) return;
            Look();
            Turn();
            if (dirty)
            {
                dirty = false;
                Paint();
                DrawChips();
            }
            if (IsServer && Spinning && NetworkManager.ServerTime.Time - startedAt.Value >= settings.spinSeconds) Settle();
        }

        // The field under the crosshair. The table finds it by itself, because all of the felt is one thing to the player.
        private void Look()
        {
            aim = RouletteLayout.Nothing;
            var eyes = GameServices.LocalBody?.Eyes;
            if (eyes && !Spinning)
            {
                var from = transform.InverseTransformPoint(eyes.transform.position);
                var along = transform.InverseTransformDirection(eyes.transform.forward);
                float far = along.y < -.01f ? (RouletteLayout.Felt - from.y) / along.y : -1f;
                if (far > 0f && far < Reach) aim = RouletteLayout.At(from.x + along.x * far, from.z + along.z * far);
            }
            if (aim == toldAim) return;
            toldAim = aim;
            AimRpc(aim);
            marker.gameObject.SetActive(aim >= 0);
            if (aim < 0) return;
            var place = RouletteLayout.Place(aim);
            const float bar = .008f;
            Bar(0, place.xMin, place.center.y, bar, place.height);
            Bar(1, place.xMax, place.center.y, bar, place.height);
            Bar(2, place.center.x, place.yMin, place.width, bar);
            Bar(3, place.center.x, place.yMax, place.width, bar);
        }

        private void Bar(int i, float x, float z, float wide, float deep)
        {
            var bar = marker.GetChild(i);
            bar.localPosition = new Vector3(x, 0f, z);
            bar.localScale = new Vector3(wide, .004f, deep);
        }

        // It travels ahead of the press of E on the same ordered channel.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void AimRpc(int field, RpcParams rpc = default) => aimed[rpc.Receive.SenderClientId] = field;

        // ---------- the host decides ----------

        public override void ServerInteract(ulong clientId)
        {
            if (!IsServer || !IsSpawned) return;
            if (Spinning)
            {
                Say((byte)Line.Rolling);
                return;
            }
            int field = aimed.TryGetValue(clientId, out int seen) ? seen : RouletteLayout.Nothing;
            if (field == RouletteLayout.Chip) chip.Value = (byte)((chip.Value + 1) % settings.chips.Length);
            else if (field == RouletteLayout.Back) TakeBack();
            else if (field == RouletteLayout.Spin) Spin();
            else if (field >= 0 && field < RouletteLayout.Fields) Bet(field);
            else Say((byte)(ServerGiveBack() > 0 ? Line.Back : Line.Hello));
        }

        protected override void ServerPaidIn(int dollars) => Say((byte)Line.Chips, dollars);

        private void Bet(int field)
        {
            int dollars = ChipSize;
            if (Credit < dollars)
            {
                Say((byte)Line.NoChips);
                return;
            }
            if (WorstCase(field, dollars) > bank.Value)
            {
                Say((byte)Line.Bank, bank.Value);
                return;
            }
            Credit -= dollars;
            bets[field] += dollars;
        }

        // What the house loses at most with that chip on the felt too.
        private int WorstCase(int field, int dollars)
        {
            int worst = 0, all = OnTable + dollars;
            for (int n = 0; n < 37; n++)
                worst = Mathf.Max(worst, Payout(n) + (RouletteLayout.Covers(field, n) ? dollars * RouletteLayout.Pays(field) : 0) - all);
            return worst;
        }

        private int Payout(int n)
        {
            int sum = 0;
            for (int i = 0; i < bets.Count; i++)
                if (bets[i] > 0 && RouletteLayout.Covers(i, n)) sum += bets[i] * RouletteLayout.Pays(i);
            return sum;
        }

        private void TakeBack()
        {
            Credit += OnTable;
            ClearBets();
        }

        private void ClearBets()
        {
            for (int i = 0; i < bets.Count; i++)
                if (bets[i] != 0) bets[i] = 0;
        }

        private void Spin()
        {
            if (OnTable == 0)
            {
                Say((byte)Line.NoBets);
                return;
            }
            number.Value = Forced >= 0 ? Forced : RandomNumberGenerator.GetInt32(37);
            startedAt.Value = NetworkManager.ServerTime.Time;
            Say((byte)Line.Rolling);
        }

        private void Settle()
        {
            int won = Payout(number.Value);
            bank.Value += OnTable - won;
            Credit += won;
            lastWin.Value = won;
            history.Value = history.Value << 8 | (byte)(number.Value + 1);
            startedAt.Value = 0d;
            ClearBets();
            Say((byte)(won > 0 ? Line.Won : Line.Lost), number.Value | won << 8);
        }

        // A new day, a new bank. A spin that still runs is paid first, chips on the felt go back to the crew.
        protected override void ServerNewDay(DayInfo info)
        {
            if (Spinning) Settle();
            TakeBack();
            bank.Value = settings.bank;
        }

        protected override void ServerNewRun()
        {
            base.ServerNewRun();
            startedAt.Value = 0d;
            ClearBets();
            bank.Value = settings.bank;
            lastWin.Value = 0;
            history.Value = 0;
        }

        // ---------- what everybody sees ----------

        protected override string Words(byte line, int number) => (Line)line switch
        {
            Line.Chips => "$" + number + " in chips.\nPlace your bets.",
            Line.NoChips => "No chips left.\nCash first.",
            Line.NoBets => "Place your bets first.",
            Line.Bank => number > 0 ? "Too much for the house.\nI can lose $" + number + " today." : "You cleaned us out.\nCome back tomorrow.",
            Line.Rolling => "No more bets!",
            Line.Won => Result(number & 255) + "\nThe crew gets $" + (number >> 8) + ".",
            Line.Lost => Result(number & 255) + "\nThe house wins.",
            Line.Back => "Here is your money.",
            _ => "Feeling lucky, miner?\nCash buys chips."
        };

        private static string Result(int n) => n == 0 ? "Zero." : n + (RouletteLayout.IsRed(n) ? " red." : " black.");

        // The wheel turns clockwise and ends where it began, the ball runs against it and drops into its pocket.
        private void Turn()
        {
            float t = 1f;
            if (Spinning) t = Mathf.Clamp01((float)(NetworkManager.ServerTime.Time - startedAt.Value) / settings.spinSeconds / AtRest);
            float turned = WheelAngle(t);
            wheel.localRotation = Quaternion.Euler(0f, turned, 0f);
            const float landing = Landing / AtRest;
            float pocket = RouletteLayout.PocketAngle(number.Value), angle = pocket - turned, radius = PocketRadius, height = PocketHeight;
            if (t < landing)
            {
                float u = t / landing, left = (1f - u) * (1f - u);
                angle = pocket - WheelAngle(landing) - left * 6f * 360f;
                float fall = Mathf.InverseLerp(.8f, 1f, u);
                radius = Mathf.Lerp(RimRadius, PocketRadius, fall * fall);
                height = Mathf.Lerp(RimHeight, PocketHeight, fall) + Mathf.Abs(Mathf.Sin(fall * Mathf.PI * 3f)) * .025f * (1f - fall);
            }
            ball.localPosition = new Vector3(RouletteLayout.Wheel.x + Mathf.Cos(angle * Mathf.Deg2Rad) * radius, height,
                RouletteLayout.Wheel.y + Mathf.Sin(angle * Mathf.Deg2Rad) * radius);
            if (!Spinning || !sound) return;
            if (t >= landing)
            {
                if (!landed) sound.PlayOneShot(knock, .8f);
                landed = true;
            }
            else if (Mathf.Abs(angle + turned - tickAngle) > 45f)
            {
                tickAngle = angle + turned;
                sound.PlayOneShot(tick, .35f);
            }
        }

        private static float WheelAngle(float t) => 720f * (1f - (1f - t) * (1f - t));

        private void DrawChips()
        {
            foreach (var old in drawn) if (old) Destroy(old);
            drawn.Clear();
            for (int field = 0; field < bets.Count; field++)
            {
                int left = bets[field], count = 0;
                var middle = RouletteLayout.Place(field).center;
                for (int kind = settings.chips.Length - 1; kind >= 0; kind--)
                    for (; left >= settings.chips[kind] && count < Highest; left -= settings.chips[kind], count++)
                    {
                        var one = Instantiate(chipModels[Mathf.Min(kind, chipModels.Length - 1)], chipHolder);
                        // Beside the middle, so the number stays readable.
                        one.transform.localPosition = new Vector3(middle.x + .02f, .006f + .0105f * count, middle.y - .025f);
                        one.SetActive(true);
                        drawn.Add(one);
                    }
            }
        }

        private void Paint()
        {
            var amber = TermTheme.Amber;
            var c = screen.C;
            c.Clear(amber.Back);
            c.Box(0, 0, c.W, 13, amber.Deep);
            c.Text(5, 3, "ROULETTE", amber.Pale);
            c.Right(c.W - 5, 3, Spinning ? "NO MORE BETS" : "PLACE YOUR BETS", Spinning ? amber.Warn : amber.Ink);
            Row(c, 19, "CREW CHIPS", "$" + Credit, amber.Pale);
            Row(c, 31, "ON THE TABLE", "$" + OnTable, amber.Pale);
            Row(c, 43, "LAST WIN", "$" + lastWin.Value, amber.Pale);
            Row(c, 55, "HOUSE CAN LOSE", "$" + bank.Value, bank.Value > 0 ? amber.Ink : amber.Bad);
            c.Box(5, 66, c.W - 10, 1, amber.Mid);
            int x = 5;
            for (int i = 0; i < 8; i++)
            {
                int past = (int)(history.Value >> 8 * i & 255) - 1;
                if (past < 0) break;
                // The newest number is framed. Red numbers are red, black ones pale, zero is green.
                string text = past.ToString();
                if (i == 0) c.Frame(x - 2, 69, TermCanvas.Wide(text) + 5, 13, amber.Ink);
                c.Text(x + 1, 72, text, past == 0 ? TermTheme.Mint.Ink : RouletteLayout.IsRed(past) ? amber.Bad : amber.Pale);
                x += 19;
            }
            c.Frame(0, 0, c.W, c.H, amber.Mid);
            screen.Show();
            Button(chipPlate, "CHIP $" + ChipSize, !Spinning);
            Button(backPlate, "TAKE BACK", !Spinning && OnTable > 0);
            Button(spinPlate, "SPIN", !Spinning && OnTable > 0);
        }

        private static void Row(TermCanvas c, int y, string name, string value, Color32 ink)
        {
            c.Text(5, y, name, TermTheme.Amber.Mid);
            c.Right(c.W - 5, y, value, ink);
        }

        private static void Button(PixelPlate plate, string text, bool on)
        {
            var amber = TermTheme.Amber;
            var c = plate.C;
            c.Clear(on ? amber.Deep : amber.Back);
            c.Frame(0, 0, c.W, c.H, on ? amber.Ink : amber.Dark);
            c.Mid((c.H - 7) / 2, text, on ? amber.Pale : amber.Mid);
            plate.Show();
        }
    }
}
