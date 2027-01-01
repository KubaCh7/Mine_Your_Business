using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MineYourBusiness.Core
{
    // The team menu on the screen: F7, for developers with the team code (TeamKey). What it can do is in
    // DayManager.Team.cs, this only shows the rows and asks the host.
    //
    // First time on a computer: copy the team code, press F7 in the game. For everybody else F7 does nothing at all.
    // The game goes on behind it and the player can still walk: the menu uses the arrows, Enter and Backspace only.
    // DayManager adds it to itself on every machine.
    [DisallowMultipleComponent]
    public sealed class TeamMenu : MonoBehaviour
    {
        public enum Page { Main, Player, Things, Places, Day, Monsters }

        private sealed class Row
        {
            public string Name;
            public Func<string> Value;
            public Func<Color> Paint;
            public Action<int> Step;
            public Action Go;
        }

        private const float Wide = 430f, High = 36f, Head = 58f, Foot = 78f, Gap = 14f;
        private const float FirstRepeat = .35f, Repeat = .07f, LineSeconds = 5f;
        private static readonly string[] Titles = { "TEAM MENU", "PLAYER", "MONEY AND THINGS", "GO TO", "DAY AND TRAIN", "MONSTERS" };
        private static readonly int[] Dollars = { 100, 200, 500, 1000, 2000, 5000 };
        private static readonly string[] Items = { "RATTLE", "BEER", "VODKA", "??? DRINK", "WHISKY", "BANDAGE", "PICKAXE" };   // by IGoods.ItemId
        internal static readonly string[] Caves = { "RUSTY VEIN", "FUNGAL HOLLOW", "FLOODED SHAFT" };
        private static readonly CaveMonster.Encounter[] Kinds =
        {
            CaveMonster.Encounter.Vesper, CaveMonster.Encounter.Spiders, CaveMonster.Encounter.Briars, CaveMonster.Encounter.Petrified
        };
        private static readonly string[] KindNames = { "VESPER", "SPIDERS", "MUSHROOM GNOMES", "PETRIFIED MINER" };
        private static readonly int[] Seconds = { 30, 60, 300 };

        private readonly List<Row> rows = new();
        private readonly Dictionary<Page, int> places = new();
        private DayManager day;
        private int cash = 2, ore, item, cave, kind, seconds = 1;
        private int crew;
        private bool inCave, member;
        private float nextRepeat, savedAt = -99f;

        public bool Open { get; private set; }
        public Page Current { get; private set; }
        public int Picked { get; private set; }
        // For tests.
        public string PickedName => rows.Count > 0 ? rows[Picked].Name : "";
        public int Count => rows.Count;

        private static bool Free => GameServices.LocalBody is { InputLocked: false } && !Hud.Hidden;

        private void Awake()
        {
            day = GetComponent<DayManager>();
            useGUILayout = false;
        }

        private void Update()
        {
            var keys = Keyboard.current;
            if (keys == null || !day.IsSpawned || !Free) return;
            if (keys.f7Key.wasPressedThisFrame) Toggle();
            if (!Open) return;
            // The rows depend on the place, on who is here, and on the host having let this player in.
            if (member != day.TeamMember || inCave != InCave || crew != PlayerRegistry.All.Count) Show(Current);
            if (keys.backspaceKey.wasPressedThisFrame)
            {
                if (Current == Page.Main) Open = false;
                else Show(Page.Main);
                return;
            }
            if (rows.Count == 0) return;
            if (keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame)
            {
                rows[Picked].Go?.Invoke();
                return;
            }
            int down = Held(keys.downArrowKey, keys.upArrowKey), right = Held(keys.rightArrowKey, keys.leftArrowKey);
            if (down == 0 && right == 0) nextRepeat = 0f;
            if (!Due(keys)) return;
            if (down != 0) places[Current] = Picked = (Picked + down + rows.Count) % rows.Count;
            else if (right != 0) rows[Picked].Step?.Invoke(right);
        }

        private static int Held(UnityEngine.InputSystem.Controls.KeyControl more, UnityEngine.InputSystem.Controls.KeyControl less) =>
            (more.isPressed ? 1 : 0) - (less.isPressed ? 1 : 0);

        // A press counts at once, a held key again and again.
        private bool Due(Keyboard keys)
        {
            float now = Time.unscaledTime;
            if (keys.downArrowKey.wasPressedThisFrame || keys.upArrowKey.wasPressedThisFrame || keys.rightArrowKey.wasPressedThisFrame ||
                keys.leftArrowKey.wasPressedThisFrame)
            {
                nextRepeat = now + FirstRepeat;
                return true;
            }
            if (nextRepeat <= 0f || now < nextRepeat) return false;
            nextRepeat = now + Repeat;
            return true;
        }

        private void Toggle()
        {
            if (Open)
            {
                Open = false;
                return;
            }
            if (!TeamKey.Have)
            {
                if (!TeamKey.Take(GUIUtility.systemCopyBuffer)) return;
                savedAt = Time.unscaledTime;
            }
            Open = true;
            Show(Page.Main);
        }

        private bool InCave => day.Stage == TrainStage.Waiting && day.ToCave;

        // ---------- the rows ----------

        private void Show(Page page)
        {
            Current = page;
            rows.Clear();
            member = day.TeamMember;
            inCave = InCave;
            crew = PlayerRegistry.All.Count;
            if (member) Fill(page);
            Picked = Mathf.Clamp(places.TryGetValue(page, out int at) ? at : 0, 0, Mathf.Max(0, rows.Count - 1));
        }

        private void Fill(Page page)
        {
            ulong me = day.NetworkManager.LocalClientId;
            switch (page)
            {
                case Page.Main:
                    for (var next = Page.Player; next <= Page.Monsters; next++)
                    {
                        var to = next;
                        rows.Add(new Row { Name = Titles[(int)to], Value = () => ">", Go = () => Show(to) });
                    }
                    break;
                case Page.Player:
                    Perk("GOD MODE", TeamPerk.God, me);
                    Perk("ENDLESS STAMINA", TeamPerk.Stamina, me);
                    Perk("DOUBLE SPEED", TeamPerk.Fast, me);
                    Perk("FLY THROUGH WALLS", TeamPerk.Fly, me);
                    Do("HEAL", TeamAct.Heal);
                    Do("REVIVE EVERYBODY", TeamAct.ReviveAll);
                    break;
                case Page.Things:
                    Choice("CASH", Dollars.Length, () => cash, i => cash = i, () => "$" + Dollars[cash], () => day.TeamAsk(TeamAct.Cash, Dollars[cash]));
                    var types = OreCatalog.Main.types;
                    Choice("ORE", types.Length + 1, () => ore, i => ore = i, () => ore == 0 ? "RANDOM" : types[ore - 1].name.ToUpperInvariant(),
                        () => day.TeamAsk(TeamAct.Ore, ore));
                    rows[rows.Count - 1].Paint = () => ore == 0 ? Stone.Cream : OreCatalog.ColorOf(types[ore - 1].rarity);
                    Do("BIG CRYSTAL", TeamAct.Crystal);
                    Choice("THING", Items.Length, () => item, i => item = i, () => Items[item], () => day.TeamAsk(TeamAct.Item, item + 1));
                    Do("CART", TeamAct.Cart);
                    Do("BACKPACK", TeamAct.Backpack);
                    Do("ALL UPGRADES", TeamAct.Upgrades);
                    break;
                case Page.Places:
                    Do("TRAIN", TeamAct.Go, (int)TeamPlace.Train);
                    if (inCave)
                    {
                        Do("DEEP END OF THE CAVE", TeamAct.Go, (int)TeamPlace.DeepEnd);
                        Do("BIG CRYSTAL", TeamAct.Go, (int)TeamPlace.Crystal);
                    }
                    else
                    {
                        Do("SQUARE", TeamAct.Go, (int)TeamPlace.Square);
                        Do("QUARTERS", TeamAct.Go, (int)TeamPlace.Quarters);
                        Do("SHOP", TeamAct.Go, (int)TeamPlace.Shop);
                        Do("WORKSHOP", TeamAct.Go, (int)TeamPlace.Workshop);
                        Do("BAR", TeamAct.Go, (int)TeamPlace.Bar);
                        Do("CASINO", TeamAct.Go, (int)TeamPlace.Casino);
                        Do("ORE BAY", TeamAct.Go, (int)TeamPlace.OreBay);
                        Do("BOSS", TeamAct.Go, (int)TeamPlace.Boss);
                    }
                    foreach (var player in PlayerRegistry.All)
                    {
                        ulong id = player.ClientId;
                        if (id != me) rows.Add(new Row { Name = "TO " + NameOf(id), Go = () => day.TeamAsk(TeamAct.GoTo, 0, id) });
                    }
                    if (crew > 1) Do("BRING EVERYBODY HERE", TeamAct.BringAll);
                    break;
                case Page.Day:
                    if (inCave)
                    {
                        Choice("MORE TIME", Seconds.Length, () => seconds, i => seconds = i, () => "+" + Seconds[seconds] + " S", () => day.TeamAsk(TeamAct.Time, Seconds[seconds]));
                        Choice("LESS TIME", Seconds.Length, () => seconds, i => seconds = i, () => "-" + Seconds[seconds] + " S", () => day.TeamAsk(TeamAct.Time, -Seconds[seconds]));
                    }
                    rows.Add(new Row { Name = "STOP THE SHIFT CLOCK", Value = () => OnOff(day.ShiftFrozen), Go = () => day.TeamAsk(TeamAct.Freeze) });
                    if (inCave) Do("ALL HOME NOW", TeamAct.TrainHome);
                    else
                    {
                        Choice("ORDER TRAIN", Caves.Length, () => cave, i => cave = i, () => Caves[cave], () => day.TeamAsk(TeamAct.Order, cave));
                        Do("SKIP THE WAITING", TeamAct.SkipWait);
                        Do("SLEEP NOW", TeamAct.Sleep);
                    }
                    Do("PAY THE QUOTA", TeamAct.PayQuota);
                    break;
                case Page.Monsters:
                    Choice("CALL", Kinds.Length, () => kind, i => kind = i, () => KindNames[kind], () => day.TeamAsk(TeamAct.Monster, (int)Kinds[kind]));
                    rows.Add(new Row { Name = "NO MONSTERS", Value = () => OnOff(day.MonstersOff), Go = () => day.TeamAsk(TeamAct.MonstersOff) });
                    break;
            }
        }

        private static string OnOff(bool on) => on ? "ON" : "OFF";

        private static string NameOf(ulong id)
        {
            for (int place = 0; GameServices.Room != null && place < ConnectionManager.MaxPlayers; place++)
                if (GameServices.Room.Seat(place, out ulong seated, out string name) && seated == id && !string.IsNullOrEmpty(name)) return name;
            return "PLAYER " + (id + 1);
        }

        private void Do(string name, TeamAct act, int number = 0) => rows.Add(new Row { Name = name, Go = () => day.TeamAsk(act, number) });

        private void Perk(string name, TeamPerk perk, ulong me) => rows.Add(new Row
        {
            Name = name, Value = () => OnOff(TeamPerks.Has(me, perk)), Go = () => day.TeamAsk(TeamAct.Perk, (int)perk)
        });

        private void Choice(string name, int count, Func<int> get, Action<int> set, Func<string> text, Action go) => rows.Add(new Row
        {
            Name = name, Value = text, Go = go, Step = by => set((get() + by + count) % count)
        });

        // ---------- the picture ----------

        private void OnGUI()
        {
            if (!Open || !Free || Event.current.type != EventType.Repaint) return;
            GUI.depth = -40;
            int lines = Mathf.Max(1, rows.Count);
            float unit = Stone.Unit, tall = Head + lines * High + Foot;
            // Below the shift clock, on the right edge.
            Stone.Begin(Screen.width - (Wide + 22f) * unit, 112f * unit, unit);
            Stone.Fill(new Rect(0f, Head * .5f, Wide, tall - Head * .5f), new Color(.07f, .065f, .08f, .88f));
            Stone.Slab(new Rect(-6f, 0f, Wide + 12f, Head - 6f), "slab");
            Stone.Text(new Rect(Gap + 12f, 0f, Wide - 2f * Gap, Head - 8f), Titles[(int)Current], 24, Stone.Cream, true);
            if (rows.Count == 0)
                Stone.Text(new Rect(Gap, Head, Wide - 2f * Gap, High), day.TeamHost ? "ASKING THE HOST..." : "THE HOST HAS NO TEAM CODE", 19, Stone.Soft);
            for (int i = 0; i < rows.Count; i++) Draw(rows[i], new Rect(6f, Head + i * High, Wide - 12f, High - 3f), i == Picked);

            float foot = Head + lines * High + 8f;
            bool fresh = Time.unscaledTime - day.TeamLineAt < LineSeconds, saved = Time.unscaledTime - savedAt < LineSeconds;
            if (fresh) Stone.Text(new Rect(Gap, foot, Wide - 2f * Gap, 28f), day.TeamLine, Fit(day.TeamLine, 18, Wide - 2f * Gap), Stone.Mood(day.TeamLineBad ? TermTone.Bad : TermTone.Warn, Stone.Cream));
            else if (saved) Stone.Text(new Rect(Gap, foot, Wide - 2f * Gap, 28f), "TEAM CODE SAVED ON THIS COMPUTER", 18, Stone.Amber);
            Stone.Text(new Rect(Gap, foot + 32f, Wide - 2f * Gap, 26f), "ARROWS   ENTER   BACKSPACE   F7", 16, Stone.Soft);
            Stone.End();
        }

        private static void Draw(Row row, Rect at, bool picked)
        {
            if (picked) Stone.Slab(at, "slab_gold");
            var inside = new Rect(at.x + 20f, at.y, at.width - 40f, at.height);
            Stone.Text(inside, row.Name, 20, picked ? Stone.Ink : Stone.Cream, edge: !picked);
            if (row.Value == null) return;
            string value = row.Value();
            if (picked && row.Step != null) value = "< " + value + " >";
            var colour = picked ? Stone.Ink : row.Paint?.Invoke() ?? (value == "ON" ? Stone.Amber : Stone.Soft);
            float room = inside.width - Stone.Wide(row.Name, 20) - 16f;
            Stone.Text(inside, value, Fit(value, 20, room), colour, anchor: TextAnchor.MiddleRight, edge: !picked);
        }

        private static int Fit(string text, int size, float room)
        {
            while (size > 11 && Stone.Wide(text, size) > room) size--;
            return size;
        }
    }
}
