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
    // One person more gets a page here, the admin (AdminKey, DayManager.Admin.cs), in every game: copy the key, press F7.
    // DayManager adds it to itself on every machine.
    [DisallowMultipleComponent]
    public sealed class TeamMenu : MonoBehaviour
    {
        public enum Page { Main, Player, Things, Places, Day, Monsters, Admin }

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
        private static readonly string[] Titles = { "TEAM MENU", "PLAYER", "MONEY AND THINGS", "GO TO", "DAY AND TRAIN", "MONSTERS", "ADMIN" };
        private static readonly int[] Dollars = { 100, 200, 500, 1000, 2000, 5000 };
        private static readonly string[] Items = { "RATTLE", "BEER", "VODKA", "??? DRINK", "WHISKY", "BANDAGE", "PICKAXE" };   // by IGoods.ItemId
        internal static readonly string[] Caves = { "RUSTY VEIN", "FUNGAL HOLLOW", "FLOODED SHAFT" };
        private static readonly CaveMonster.Encounter[] Kinds =
        {
            CaveMonster.Encounter.Vesper, CaveMonster.Encounter.Spiders, CaveMonster.Encounter.Briars, CaveMonster.Encounter.Petrified
        };
        private static readonly string[] KindNames = { "VESPER", "SPIDERS", "MUSHROOM GNOMES", "PETRIFIED MINER" };
        private static readonly int[] Tenths = { 10, 15, 20, 30, 50 };   // of the normal speed
        private static readonly string[] SpeedNames = { "NORMAL", "X1.5", "X2", "X3", "X5" };
        private static readonly (string name, TeamPlace place)[] InLobby =
        {
            ("TRAIN", TeamPlace.Train), ("SQUARE", TeamPlace.Square), ("LIFT", TeamPlace.Lift), ("QUARTERS", TeamPlace.Quarters), ("SHOP", TeamPlace.Shop),
            ("WORKSHOP", TeamPlace.Workshop), ("BAR", TeamPlace.Bar), ("CASINO", TeamPlace.Casino), ("ORE BAY", TeamPlace.OreBay), ("BOSS", TeamPlace.Boss)
        };
        private static readonly (string name, TeamPlace place)[] InMine =
        {
            ("TRAIN", TeamPlace.Train), ("DEEP END", TeamPlace.DeepEnd), ("BIG CRYSTAL", TeamPlace.Crystal)
        };
        private static readonly int[] Seconds = { 30, 60, 300 };

        private readonly List<Row> rows = new();
        private readonly Dictionary<Page, int> places = new();
        private DayManager day;
        private int cash = 2, ore, item, cave, kind, seconds = 1;
        private int crew;
        private bool inCave, member, admin;
        private float nextRepeat, savedAt = -99f;
        private string saved = "";
        private int target, date = -1;
        private int speed, spot, gone;
        private bool downNow, inMine;
        // The message to everybody. The keyboard belongs to it while it is written.
        private Keyboard board;
        private bool release;
        private string message = "";
        private float eraseAt;

        public bool Open { get; private set; }
        public Page Current { get; private set; }
        public int Picked { get; private set; }
        // For tests.
        public string PickedName => rows.Count > 0 ? rows[Picked].Name : "";
        public int Count => rows.Count;

        public bool Writing => board != null;

        // The player's keys are locked while a message is written, and that is no reason to go away.
        private static bool Free => GameServices.LocalBody is { } body && (!body.InputLocked || CaveTest.Inp.typing) && !Hud.Hidden;

        private void Awake()
        {
            day = GetComponent<DayManager>();
            useGUILayout = false;
        }

        private void Update()
        {
            var keys = Keyboard.current;
            // One frame later than the key that ended it, so that Esc does not open the pause menu too.
            if (release)
            {
                release = false;
                CaveTest.Inp.typing = false;
            }
            if (Writing)
            {
                if (keys != board || !day.IsSpawned || !Free || !day.IsAdmin) Write(false);
                else Edit(keys);
                return;
            }
            if (keys == null || !day.IsSpawned || !Free) return;
            if (keys.f7Key.wasPressedThisFrame) Toggle();
            if (Open && !Allowed) Open = false;
            if (!Open) return;
            // The rows depend on the place, on who is here, and on the host having let this player in.
            if (member != day.TeamMember || admin != day.IsAdmin || inCave != InCave || crew != PlayerRegistry.All.Count) Show(Current);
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
            if (!AdminKey.Have && AdminKey.Take(GUIUtility.systemCopyBuffer))
            {
                savedAt = Time.unscaledTime;
                saved = "ADMIN KEY SAVED ON THIS COMPUTER";
                // It must not be pasted into a chat by accident.
                GUIUtility.systemCopyBuffer = "";
            }
            else if (!TeamKey.Have && TeamKey.Take(GUIUtility.systemCopyBuffer))
            {
                savedAt = Time.unscaledTime;
                saved = "TEAM CODE SAVED ON THIS COMPUTER";
            }
            if (!Allowed) return;
            Open = true;
            Show(Page.Main);
        }

        // A code, a key, or the rights lent by the admin.
        private bool Allowed => TeamKey.Have || AdminKey.Have || day.IsAdmin;

        private bool InCave => day.Stage == TrainStage.Waiting && day.ToCave;

        // ---------- the rows ----------

        private void Show(Page page)
        {
            member = day.TeamMember;
            admin = day.IsAdmin;
            if (page == Page.Admin ? !admin : !member) page = Page.Main;
            Current = page;
            rows.Clear();
            inCave = InCave;
            crew = PlayerRegistry.All.Count;
            if (member || admin) Fill(page);
            Picked = Mathf.Clamp(places.TryGetValue(page, out int at) ? at : 0, 0, Mathf.Max(0, rows.Count - 1));
        }

        private void Fill(Page page)
        {
            ulong me = day.NetworkManager.LocalClientId;
            switch (page)
            {
                case Page.Main:
                    for (var next = Page.Player; next <= Page.Admin; next++)
                    {
                        if (next == Page.Admin ? !admin : !member) continue;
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
                case Page.Admin:
                    if (date < 0) date = Mathf.Clamp(day.DayNumber, 1, DayManager.MostDay) - 1;
                    Choice("TO PLAYER", Mathf.Max(1, crew), () => target, i => target = i, () => NameOf(Target), null);
                    Choice("GIVE CASH", Dollars.Length, () => cash, i => cash = i, () => "$" + Dollars[cash], () => day.AdminAsk(AdminAct.Cash, Dollars[cash], Target));
                    var all = OreCatalog.Main.types;
                    Choice("GIVE ORE", all.Length + 1, () => ore, i => ore = i, () => ore == 0 ? "RANDOM" : all[ore - 1].name.ToUpperInvariant(), () => day.AdminAsk(AdminAct.Ore, ore, Target));
                    rows[rows.Count - 1].Paint = () => ore == 0 ? Stone.Cream : OreCatalog.ColorOf(all[ore - 1].rarity);
                    rows.Add(new Row { Name = "GO TO THE PLAYER", Value = () => Target == me ? "" : NameOf(Target), Go = () => day.AdminAsk(AdminAct.GoTo, 0, Target) });
                    rows.Add(new Row { Name = "BRING THE PLAYER", Value = () => Target == me ? "" : NameOf(Target), Go = () => day.AdminAsk(AdminAct.Bring, 0, Target) });
                    rows.Add(new Row
                    {
                        Name = "WATCH THE PLAYER", Value = () => Target == me ? "" : NameOf(Target),
                        Go = () =>
                        {
                            TeamPerks.WatchFirst = Target;
                            day.AdminAsk(AdminAct.Watch, 1, Target);
                        }
                    });
                    var goals = inCave ? InMine : InLobby;
                    Choice("TELEPORT TO", goals.Length, () => spot % goals.Length, i => spot = i, () => goals[spot % goals.Length].name, () => day.AdminAsk(AdminAct.Go, (int)goals[spot % goals.Length].place));
                    rows.Add(new Row { Name = "FLY THROUGH WALLS", Value = () => OnOff(TeamPerks.Has(me, TeamPerk.Fly)), Go = () => day.AdminAsk(AdminAct.Fly, TeamPerks.Has(me, TeamPerk.Fly) ? 0 : 1) });
                    speed = Mathf.Max(0, Array.IndexOf(Tenths, Mathf.RoundToInt(TeamPerks.Speed(me) * 10f)));
                    // It counts at once, without Enter.
                    Choice("MY SPEED", Tenths.Length, () => speed, i => day.AdminAsk(AdminAct.Speed, Tenths[speed = i]), () => SpeedNames[speed], null);
                    Choice("CALL MONSTER", Kinds.Length, () => kind, i => kind = i, () => KindNames[kind], () => day.AdminAsk(inMine ? AdminAct.Monster : AdminAct.MonsterHere, (int)Kinds[kind]));
                    Choice("MONSTER COMES", 2, () => inMine ? 1 : 0, i => inMine = i == 1, () => inMine ? "IN THE CAVE" : "IN FRONT OF ME", null);
                    Choice("REMOVE MONSTER", Kinds.Length + 1, () => gone, i => gone = i, () => gone == 0 ? "ALL" : KindNames[gone - 1],
                        () => day.AdminAsk(AdminAct.Dismiss, (int)(gone == 0 ? CaveMonster.Encounter.Random : Kinds[gone - 1])));
                    Choice("CAVE THE MINE IN", 2, () => downNow ? 1 : 0, i => downNow = i == 1, () => downNow ? "AT ONCE" : "WITH WARNING", () => day.AdminAsk(AdminAct.CaveIn, downNow ? 1 : 0));
                    Choice("SET THE DAY", DayManager.MostDay, () => date, i => date = i, () => "DAY " + (date + 1), () => day.AdminAsk(AdminAct.Day, date + 1));
                    if (day.IsKeyAdmin)
                        rows.Add(new Row
                        {
                            Name = "ADMIN RIGHTS", Value = () => Target == me ? "YOU" : NameOf(Target) + ": " + OnOff(day.AdminLent(Target)),
                            Go = () => day.AdminAsk(AdminAct.Rights, day.AdminLent(Target) ? 0 : 1, Target)
                        });
                    rows.Add(new Row { Name = "MESSAGE TO ALL", Value = () => Writing ? "" : ">", Go = () => Write(true) });
                    break;
            }
        }

        // Whoever is picked on the admin page. Somebody may have left since.
        private ulong Target
        {
            get
            {
                var players = PlayerRegistry.All;
                return players.Count == 0 ? day.NetworkManager.LocalClientId : players[target % players.Count].ClientId;
            }
        }

        private static string OnOff(bool on) => on ? "ON" : "OFF";

        internal static string NameOf(ulong id)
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

        // ---------- the message ----------

        private void Write(bool on)
        {
            if (on == Writing) return;
            if (on)
            {
                message = "";
                board = Keyboard.current;
                if (board == null) return;
                board.onTextInput += Typed;
                release = false;
                CaveTest.Inp.typing = true;
                return;
            }
            board.onTextInput -= Typed;
            board = null;
            release = true;
        }

        private void Typed(char c)
        {
            if (DayManager.Fits(c) && message.Length < DayManager.LongestMessage) message += char.ToUpperInvariant(c);
        }

        private void Edit(Keyboard keys)
        {
            float now = Time.unscaledTime;
            if (keys.escapeKey.wasPressedThisFrame) Write(false);
            else if (keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame)
            {
                day.AdminSay(message);
                Write(false);
            }
            else if (keys.backspaceKey.wasPressedThisFrame || keys.backspaceKey.isPressed && now >= eraseAt)
            {
                eraseAt = now + (keys.backspaceKey.wasPressedThisFrame ? FirstRepeat : Repeat);
                if (message.Length > 0) message = message.Substring(0, message.Length - 1);
            }
        }

        private void OnDisable()
        {
            Write(false);
            if (release) CaveTest.Inp.typing = false;
            release = false;
        }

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
                Stone.Text(new Rect(Gap, Head, Wide - 2f * Gap, High), day.TeamHost || AdminKey.Have ? "ASKING THE HOST..." : "THE HOST HAS NO TEAM CODE", 19, Stone.Soft);
            for (int i = 0; i < rows.Count; i++) Draw(rows[i], new Rect(6f, Head + i * High, Wide - 12f, High - 3f), i == Picked);

            float foot = Head + lines * High + 8f, now = Time.unscaledTime;
            bool fresh = Time.unscaledTime - day.TeamLineAt < LineSeconds, told = Time.unscaledTime - savedAt < LineSeconds;
            if (Writing)
            {
                Stone.Fill(new Rect(Gap - 6f, foot, Wide - 2f * Gap + 12f, 30f), Stone.Dark);
                // The bar keeps its width, so the letters do not jump about.
                string shown = message + "|";
                Stone.Text(new Rect(Gap, foot, Wide - 2f * Gap, 30f), now % 1f < .6f ? shown : message, Fit(shown, 18, Wide - 2f * Gap), Stone.Cream);
            }
            else if (fresh) Stone.Text(new Rect(Gap, foot, Wide - 2f * Gap, 28f), day.TeamLine, Fit(day.TeamLine, 18, Wide - 2f * Gap), Stone.Mood(day.TeamLineBad ? TermTone.Bad : TermTone.Warn, Stone.Cream));
            else if (told) Stone.Text(new Rect(Gap, foot, Wide - 2f * Gap, 28f), saved, 18, Stone.Amber);
            Stone.Text(new Rect(Gap, foot + 32f, Wide - 2f * Gap, 26f), Writing ? "ENTER SENDS   ESC CANCELS   " + message.Length + "/" + DayManager.LongestMessage : "ARROWS   ENTER   BACKSPACE   F7", 16, Stone.Soft);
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
