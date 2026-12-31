using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MineYourBusiness.Economy;
using MineYourBusiness.Player;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // The shop test of NetSmoke: two instances shop together with stacks of cash, travel and come back.
    //     -netsmoke host|client -shop -shift 40 [-port <n>] [-out <folder>]
    // Both reach for the same bottle, the client pays for a beer and a bandage with the first stack, the host pays too
    // little, takes the money back, buys a cart with three stacks and a new pickaxe, somebody walks off without paying. Then both ride out with their goods: the client puts its beer down in the moving train and
    // takes it again, the shop and the rack are gone from the cave, the client dies there. At home everything stands
    // again and the goods of both lie on the rack once.
    // At every stop the client compares what it sees with what the host wrote down: price tags, the till, the
    // cashier's bubble and every bottle in the lobby. The players aim and press like real ones: the test turns the
    // head and calls PlayerInteractor, which does its own aiming on both machines.
    public sealed partial class NetSmoke
    {
        private const BindingFlags Inside = BindingFlags.Instance | BindingFlags.NonPublic;
        private const int Beer = 2, Vodka = 3, Unknown = 4, Whisky = 5, Rattle = 1, Bandage = 6, ShelfGoods = 12;
        private const string ThiefLine = "Hey! Pay first!", NextLine = "Anything else?", ThanksLine = "Thanks. No refunds.", PoorLine = "That's $90.",
            MoreLine = "$40 more.", BackLine = "Here is your money.", CartLine = "Your cart is outside.";

        private bool shopRun;

        private static Shop TheShop => FindFirstObjectByType<Shop>();
        private static StorageRack TheRack => FindFirstObjectByType<StorageRack>();
        private static PlayerCarry Hands(Transform body) => body ? body.GetComponent<PlayerCarry>() : null;
        private static NoiseLure InHand => Hands(Self) ? Hands(Self).Lure : null;
        private static List<NoiseLure> AllGoods => FindObjectsByType<NoiseLure>(FindObjectsSortMode.None)
            .Where(g => g.IsSpawned).OrderBy(g => g.NetworkObjectId).ToList();
        // The pickaxes are things of the world, wherever they are: on the rack by the lift, on the hook of the shop, on its counter.
        private static List<LooseItem> AllPickaxes => FindObjectsByType<LooseItem>(FindObjectsSortMode.None)
            .Where(p => p.IsSpawned && p.IsPickaxe).OrderBy(p => p.NetworkObjectId).ToList();
        private static LooseItem ShopPickaxe(bool paid) => AllPickaxes.FirstOrDefault(p => p.IsPaid == paid && p.IsStored);
        private static T Part<T>(object of, string field) => (T)of.GetType().GetField(field, Inside).GetValue(of);
        // The signs of the shop are painted, so the test reads the letters off the picture that hangs in the world.
        private static string Till
        {
            get
            {
                var plate = Part<PixelPlate>(TheShop, "register");
                return "Total " + Amount(plate, TheShop.Total, 3, 2) + " / Paid in " + Amount(plate, TheShop.PaidIn, 1);
            }
        }
        private static string Bubble
        {
            get
            {
                if (!Part<GameObject>(TheShop, "speechBubble").activeInHierarchy) return "-";
                var plate = Part<PixelPlate>(TheShop, "speech");
                return new[] { ThiefLine, NextLine, ThanksLine, PoorLine, MoreLine, BackLine, CartLine, "Grab something off the shelf" }.FirstOrDefault(line => Shows(plate, line, 1)) ?? "(unreadable)";
            }
        }

        private static PixelPlate readPlate;
        private static int readFrame;
        private static Color32[] readPainting;

        // The picture on the sign as the player sees it, one colour for every pixel of the canvas.
        private static Color32[] Painting(PixelPlate plate, out int wide, out int high)
        {
            wide = plate.C.W;
            high = plate.C.H;
            if (readPlate == plate && readFrame == Time.frameCount && readPainting.Length == wide * high) return readPainting;
            var picture = plate.GetComponent<MeshRenderer>().sharedMaterial.mainTexture as Texture2D;
            if (!picture || picture.width % wide != 0) return new Color32[wide * high];
            int dot = picture.width / wide;
            var all = picture.GetPixels32();
            var painting = new Color32[wide * high];
            for (int y = 0; y < high; y++)
                for (int x = 0; x < wide; x++) painting[x + y * wide] = all[(x * dot + dot / 2) + (y * dot + dot / 2) * picture.width];
            readPlate = plate;
            readFrame = Time.frameCount;
            return readPainting = painting;
        }

        // Whether a text stands somewhere on the sign: all its pixels in one colour and nothing of that colour between
        // them.
        private static bool Shows(PixelPlate plate, string text, int size)
        {
            var painting = Painting(plate, out int wide, out int high);
            int w = TermCanvas.Wide(text, size) + 2, h = 7 * size;
            if (w > wide || h > high) return false;
            var stencil = new TermCanvas("NetSmoke stencil", w, h);
            var ink = new Color32(255, 255, 255, 255);
            stencil.Clear(new Color32(0, 0, 0, 255));
            stencil.Text(0, 0, text, ink, size);
            stencil.Send();
            var mask = stencil.tex.GetPixels32();
            stencil.Free();
            int first = System.Array.FindIndex(mask, p => p.r > 128);
            if (first < 0) return false;
            for (int y = 0; y <= high - h; y++)
                for (int x = 0; x <= wide - w; x++)
                {
                    var colour = painting[x + first % w + (y + first / w) * wide];
                    bool same = true;
                    for (int i = 0; i < mask.Length && same; i++)
                    {
                        var p = painting[x + i % w + (y + i / w) * wide];
                        same = mask[i].r > 128 == (p.r == colour.r && p.g == colour.g && p.b == colour.b);
                    }
                    if (same) return true;
                }
            return false;
        }

        // The amount this machine knows, if that is what the sign shows.
        private static string Amount(PixelPlate plate, int dollars, params int[] sizes) =>
            sizes.Any(size => Shows(plate, "$" + dollars, size)) ? "$" + dollars : "(unreadable)";

        // A number that differs as soon as one pixel of the picture differs.
        private static string Print(PixelPlate plate)
        {
            uint sum = 2166136261;
            foreach (var p in Painting(plate, out _, out _)) sum = ((((sum ^ p.r) * 16777619) ^ p.g) * 16777619 ^ p.b) * 16777619;
            return sum.ToString("x8");
        }
        private static int CounterCount => Part<NetworkVariable<int>>(TheShop, "onCounter").Value;
        private static int Rolls => Self ? Self.GetComponent<PlayerHealth>().Bandages : -1;

        // An unpaid item of that kind on its shelf, the same one on both machines. The counter is on the right.
        private static NoiseLure OnShelf(int kind) => AllGoods.FirstOrDefault(g => g.ItemId == kind && !g.IsPaid && !g.IsCarried &&
            TheShop.transform.InverseTransformPoint(g.transform.position).x < .6f);
        private static NoiseLure OnCounter(int kind, bool paid) => AllGoods.FirstOrDefault(g => g.ItemId == kind && g.IsPaid == paid && !g.IsCarried &&
            TheShop.transform.InverseTransformPoint(g.transform.position).x >= .6f && Vector3.Distance(g.transform.position, TheShop.transform.position) < 4f);
        private static bool AtRack(NoiseLure goods)
        {
            var at = TheRack.transform.InverseTransformPoint(goods.transform.position);
            return !goods.IsCarried && Mathf.Abs(at.x) < 1.9f && Mathf.Abs(at.z) < .4f && at.y > 0f && at.y < 2.3f;
        }
        private static List<NoiseLure> RackGoods => AllGoods.Where(AtRack).ToList();
        private static Vector3 Cashier => TheShop.GetComponentInChildren<CheckoutSpot>().transform.position + Vector3.up * .8f;

        // Everything of the lobby that came with the shop: the shop, the rack and the goods that lie there.
        private static List<NetworkObject> ShopThings()
        {
            var things = new List<NetworkObject> { TheShop.NetworkObject, TheRack.NetworkObject };
            foreach (var goods in AllGoods)
                if (!goods.IsCarried && !(TrainFloor && GameServices.World.InTrain(goods.transform.position))) things.Add(goods.NetworkObject);
            if (ShopPickaxe(false) is { } hung && hung) things.Add(hung.NetworkObject);
            return things;
        }

        private static bool Solid(NetworkObject thing) => thing.GetComponentsInChildren<Collider>().Any(c => c.enabled);

        // ---------- pieces both sides play ----------

        // Both have come to the same point of the script.
        private IEnumerator Meet(string point, float seconds = 60f)
        {
            Mark("at " + point);
            yield return Until(() => Marked(OtherRole, "at " + point), seconds, "shop: both are at \"" + point + "\"");
        }

        // What this machine shows right now. The client compares it with the host's line.
        private IEnumerator View(string point, string till = null, string bubble = null)
        {
            yield return Meet(point);
            if (failed) yield break;
            yield return Wait(.6f);
            // Not in the very moment in which the shop fills a shelf.
            if (Host) yield return Until(() => !Restocking(), 2f, "shop " + point + ": no shelf is being filled just now");
            string says = Bubble, sum = Till;
            if (till != null) Check(sum == till, "shop " + point + ": the till says \"" + sum + "\"");
            if (bubble != null) Check(says.StartsWith(bubble), "shop " + point + ": the cashier says \"" + says + "\"");
            string mine = Picture(sum, says);
            var places = AllGoods.Where(g => !g.IsCarried).Select(g => g.NetworkObjectId + " " + Numbers(g.transform.position))
                .Concat(AllPickaxes.Where(p => !p.IsCarried).Select(p => p.NetworkObjectId + " " + Numbers(p.transform.position))).ToList();
            if (Host)
            {
                Write("PLACES " + point.Replace(' ', '_') + " " + string.Join(";", places));
                Write("VIEW " + point.Replace(' ', '_') + " " + mine);
                yield break;
            }
            string key = point.Replace(' ', '_'), theirs = null;
            for (float t = 0f; t < 4f && theirs == null; t += .1f)
            {
                theirs = Read("host", "VIEW " + key);
                if (theirs == null) yield return Wait(.1f);
            }
            // The host's last change may still be on its way.
            for (float t = 0f; t < .5f && theirs != mine; t += .1f)
            {
                yield return Wait(.1f);
                mine = Picture(Till, says);
            }
            Check(theirs == mine, "shop " + point + ": the client sees the tags, the till, the bubble and " + AllGoods.Count + " goods like the host" +
                                  (theirs == mine ? "" : "\n  host:   " + theirs + "\n  client: " + mine));
            float worst = 0f;
            foreach (string line in (Read("host", "PLACES " + key) ?? "").Split(';'))
            {
                int gap = line.IndexOf(' ');
                if (gap < 0) continue;
                string id = line.Substring(0, gap);
                var goods = AllGoods.FirstOrDefault(g => g.NetworkObjectId.ToString() == id && !g.IsCarried)?.transform ??
                            AllPickaxes.FirstOrDefault(p => p.NetworkObjectId.ToString() == id && !p.IsCarried)?.transform;
                if (goods) worst = Mathf.Max(worst, Vector3.Distance(goods.position, Parse(line.Substring(gap + 1))));
            }
            Check(worst < .05f, "shop " + point + ": every one lies where the host has it (largest gap " + worst.ToString("0.000", Plain) + " m)");
        }

        private static string Picture(string till, string bubble) => till + " | " + bubble + " | " +
            "tags " + string.Join(" ", Part<PixelPlate[]>(TheShop, "priceTags").Select(Print)) + " till " + Print(Part<PixelPlate>(TheShop, "register")) +
            (bubble == "-" ? "" : " bubble " + Print(Part<PixelPlate>(TheShop, "speech"))) + " | " +
            string.Join(";", AllGoods.Select(g => g.NetworkObjectId + " " + g.ItemId + " " + g.IsPaid + " " + g.IsCarried)) + " | " +
            string.Join(";", AllPickaxes.Select(p => p.NetworkObjectId + " " + p.IsPaid + " " + p.IsStored + " " + p.IsCarried));

        // Host: a shelf spot is empty and gets a new bottle within a second.
        private static bool Restocking()
        {
            var stock = Part<IGoods[]>(TheShop, "stock");
            var due = Part<float[]>(TheShop, "restockAt");
            for (int i = 0; i < stock.Length; i++)
                if (stock[i] == null && due[i] - Time.time < 1f) return true;
            return false;
        }

        // Stands in front of a point of the shop or the rack and looks at it.
        private IEnumerator AimAt(Vector3 point, Transform front, float side = 0f)
        {
            var body = GameServices.LocalBody;
            var stand = point - front.forward * 1.25f + front.right * side;
            stand.y = front.position.y + .05f;
            body.Teleport(stand, front.eulerAngles.y);
            yield return Wait(.15f);
            LookTo(point);
            // The host has to know this player's new place and view.
            yield return Wait(.45f);
        }

        private static void LookTo(Vector3 point)
        {
            var body = GameServices.LocalBody;
            var d = point - body.Eyes.transform.position;
            body.LookAt(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg);
        }

        // One frame of the real interactor: what it offers, and E, the right button or the left button when asked.
        // The hand stays closed without a real button, so the two windows do not need the mouse.
        private string Press(bool use, bool click = false)
        {
            Check(!GameServices.LocalBody.UseTaken, "shop: the world does not want E here");
            var interactor = Self.GetComponent<PlayerInteractor>();
            interactor.GripLocked = true;
            interactor.TickOwner(true, new HandInput { Use = use, Grab = use, Grip = true, Click = click });
            return Part<string>(interactor, "prompt") ?? "-";
        }

        // The right button is let go for one frame.
        private static void Drop()
        {
            var interactor = Self.GetComponent<PlayerInteractor>();
            interactor.GripLocked = false;
            interactor.TickOwner(true, default);
            interactor.GripLocked = true;
        }

        private IEnumerator Take(NoiseLure goods, Transform front, string offer)
        {
            Check(goods, "shop: there is one to take (" + offer + ")");
            if (!goods) yield break;
            yield return AimAt(goods.transform.position, front);
            string says = Press(true);
            Check(says == offer, "shop: the hint says \"" + says + "\"");
            yield return Until(() => InHand == goods, 3f, "shop: this player holds it");
        }

        private IEnumerator Hand(string bill)
        {
            var goods = InHand;
            yield return AimAt(Cashier, TheShop.transform);
            string says = Press(true);
            Check(says == "Put on the counter", "shop: at the counter the hint says \"" + says + "\"");
            yield return Until(() => !InHand && goods && !goods.IsCarried && Till.StartsWith("Total " + bill + " "), 3f, "shop: it lies on the counter, the till says " + bill);
        }

        // Host: a stack out of nowhere, dropped over the counter.
        private void Fund(int dollars)
        {
            var spot = Part<Transform[]>(TheShop, "counterSpots")[1];
            var stack = Instantiate(OrePrefab(), spot.position + Vector3.up * .4f, spot.rotation).GetComponent<OreItem>();
            stack.ServerSetupCash(dollars);
            stack.NetworkObject.Spawn(true);
        }

        private static string CashText => string.Join(" ", Cash.Select(c => c.Amount));

        // Takes the smallest stack of cash in the shop into the hand and gives it to the cashier.
        private IEnumerator PayWithStack(string offer)
        {
            var stack = Cash.Last();
            int dollars = stack.Amount;
            yield return AimAt(stack.transform.position, TheShop.transform);
            string says = Press(true);
            Check(says == "Pick up cash", "shop: at the stack the hint says \"" + says + "\"");
            yield return Until(() => Hands(Self).Held == stack, 3f, "shop: this player holds $" + dollars);
            yield return AimAt(Cashier, TheShop.transform);
            says = Press(true);
            Check(says == offer, "shop: with the cash in hand the hint says \"" + says + "\"");
            yield return Until(() => !Hands(Self).Holding, 3f, "shop: the cashier took it");
        }

        private IEnumerator Pay(string offer)
        {
            yield return AimAt(Cashier, TheShop.transform);
            string says = Press(true);
            Check(says == offer, "shop: with empty hands the hint says \"" + says + "\"");
        }

        // What a cast meets first, the way the hands see it: no players, and of the triggers only goods.
        private static bool Closest(RaycastHit[] hits, out RaycastHit first)
        {
            first = hits.Where(h => h.collider is not CharacterController && !h.collider.transform.IsChildOf(Self) &&
                (!h.collider.isTrigger || h.collider.GetComponent<NoiseLure>())).OrderBy(h => h.distance).FirstOrDefault();
            return first.collider;
        }

        // Points at the counter just past a bottle on it, so close that the wide aim touches the bottle.
        private IEnumerator PastTheBottle(string offer)
        {
            var body = GameServices.LocalBody;
            var front = TheShop.transform;
            bool found = false;
            for (float side = -.8f; side <= .8f && !found; side += .08f)
            {
                yield return AimAt(Cashier, front, side);
                var eyes = body.Eyes.transform;
                for (float turn = -30f; turn <= 30f && !found; turn += .5f)
                {
                    var way = Quaternion.AngleAxis(turn, Vector3.up) * eyes.forward;
                    if (!Closest(Physics.RaycastAll(eyes.position, way, 3f), out var exact) || !Closest(Physics.SphereCastAll(eyes.position, .095f, way, 3f), out var wide) ||
                        exact.collider.GetComponentInParent<IInteractable>() is not ICashReceiver ||
                        wide.collider.GetComponentInParent<IInteractable>() is not IGoods) continue;
                    found = true;
                    LookTo(exact.point);
                    yield return Wait(.45f);
                    string says = Press(false);
                    Check(says == offer, "shop: past a bottle on the counter the hint says \"" + says + "\"");
                }
            }
            Check(found, "shop: there is a place where the wide aim touches a bottle on the counter");
        }

        // In the cave: nothing of the lobby is to be seen or touched, on either machine.
        private void CheckGone(string when)
        {
            var things = ShopThings();
            int shown = things.Count(Shown), solid = things.Count(Solid), lit = things.Sum(t => t.GetComponentsInChildren<Light>().Count(l => l.enabled));
            Check(shown == 0 && solid == 0 && lit == 0, "shop " + when + ": the shop, the rack and " + (things.Count - 2) + " goods are gone from the cave (shown " +
                                                       shown + ", solid " + solid + ", lamps " + lit + ")");
        }

        private void CheckBack(string when, int goods)
        {
            var things = ShopThings();
            Check(things.Count == goods + 2 && things.All(Shown) && things.All(Solid), "shop " + when + ": the shop, the rack and " + goods + " goods stand in the lobby (" +
                (things.Count - 2) + " goods, shown " + things.Count(Shown) + ", solid " + things.Count(Solid) + ")");
            Check(Keeper && Keeper.Stowed == 0 && Keeper.Hidden == 0, "shop " + when + ": the keeper holds nothing");
        }

        // The goods put down in the moving train stay where they were put.
        private IEnumerator WatchBeer()
        {
            yield return Until(() => Read("client", "PUTDOWN") != null, 20f, "ride: the client put its beer down in the moving train");
            if (failed) yield break;
            yield return Wait(.5f);
            var beer = AllGoods.FirstOrDefault(g => g.NetworkObjectId.ToString() == Read("client", "PUTDOWN"));
            Check(beer, "ride: this machine knows that beer");
            if (!beer) yield break;
            var train = TrainFloor;
            // At the end of a frame: before that the train has moved on already and the things in it have not.
            var end = new WaitForEndOfFrame();
            yield return end;
            var first = train.InverseTransformPoint(beer.transform.position);
            float moved = 0f, movedAt = 0f, start = Time.unscaledTime;
            string during = "-";
            int frames = 0;
            float stopped = 0f;
            // The ride and the first two seconds after it, when everybody lets go of it.
            while (Stage(TrainStage.Leaving, true) || Stage(TrainStage.Loading, true) || Stage(TrainStage.Arriving, true) || stopped < 2f)
            {
                yield return end;
                if (!beer || beer.IsCarried) break;
                if (Stage(TrainStage.Waiting, true)) stopped += Time.unscaledDeltaTime;
                float now = (train.InverseTransformPoint(beer.transform.position) - first).magnitude;
                if (now > moved)
                {
                    moved = now;
                    movedAt = Time.unscaledTime - start;
                    during = Line.Stage + (stopped > 0f ? " for " + stopped.ToString("0.00", Plain) + " s" : "");
                }
                frames++;
            }
            Step("measure ride: the beer moved at most " + moved.ToString("0.000", Plain) + " m in the car over " + frames + " frames (" + during + ", second " + movedAt.ToString("0.0", Plain) + "), it stands at " + Text(first));
            Check(frames > 20 && moved < .05f && beer && GameServices.World.InTrain(beer.transform.position) && Shown(beer.NetworkObject),
                "ride: the beer on the floor of the train rides along");
        }

        // Lamps and frame time in front of the shop, with it and without it. Only on this machine, only for a moment.
        private IEnumerator ShopCost()
        {
            var shop = TheShop.transform;
            var at = shop.TransformPoint(new Vector3(0f, .05f, -5f));
            GameServices.LocalBody.Teleport(at, shop.eulerAngles.y);
            yield return Wait(.2f);
            LookTo(shop.TransformPoint(new Vector3(0f, 1.2f, 1f)));
            int sync = QualitySettings.vSyncCount, rate = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            var things = ShopThings();
            var parts = things.SelectMany(t => t.GetComponentsInChildren<Renderer>()).Where(r => r.enabled).ToList();
            var lamps = things.SelectMany(t => t.GetComponentsInChildren<Light>()).Where(l => l.enabled).ToList();
            int all = FindObjectsByType<Light>(FindObjectsSortMode.None).Count(l => l.isActiveAndEnabled);
            Step("measure shop: " + parts.Count + " drawn parts and " + lamps.Count + " lamps of " + all + " lit in the lobby, window " + Screen.width + " x " + Screen.height);
            Check(lamps.Count == 2, "shop: one lamp in the shop and one at the rack");
            for (int round = 0; round < 2; round++)
            {
                yield return Wait(.4f);
                yield return Frames(2f, "shop: lobby with the shop, round " + (round + 1));
                foreach (var part in parts) part.enabled = false;
                foreach (var lamp in lamps) lamp.enabled = false;
                yield return Wait(.4f);
                yield return Frames(2f, "shop: lobby without the shop, round " + (round + 1));
                foreach (var part in parts) if (part) part.enabled = true;
                foreach (var lamp in lamps) if (lamp) lamp.enabled = true;
            }
            QualitySettings.vSyncCount = sync;
            Application.targetFrameRate = rate;
        }

        // Both reach for the same bottle at the same server time. One gets it, and both machines say who.
        private IEnumerator SameBottle()
        {
            var beer = OnShelf(Beer);
            var home = beer.transform.position;
            yield return AimAt(home, TheShop.transform, Host ? -.35f : .35f);
            string says = Press(false);
            Check(says == "Pick up beer", "same bottle: the hint says \"" + says + "\"");
            yield return Meet("grab");
            if (failed) yield break;
            if (Host) Write("GRABAT " + (Line.Now + 1.5d).ToString("0.000", Plain));
            yield return Until(() => Read("host", "GRABAT") != null, 5f, "same bottle: the moment is set");
            if (failed) yield break;
            double at = double.Parse(Read("host", "GRABAT"), Plain);
            yield return new WaitUntil(() => Line.Now >= at);
            Press(true);
            yield return Wait(1f);
            var holders = PlayerRegistry.All.Where(p => Hands(p.Body) && Hands(p.Body).Lure == beer).Select(p => p.ClientId).ToList();
            Check(holders.Count == 1 && beer.IsCarried, "same bottle: exactly one player holds it on this machine (" + holders.Count + ")");
            Write("HOLDER " + (holders.Count == 1 ? holders[0].ToString() : "none"));
            yield return Meet("grabbed");
            Check(Read("host", "HOLDER") == Read("client", "HOLDER"), "same bottle: both machines name the same one, player " + Read("host", "HOLDER"));
            bool mine = InHand == beer;
            Check(mine == (holders.Count == 1 && Self && PlayerRegistry.All.First(p => p.Body == Self).ClientId == holders[0]), "same bottle: this player " + (mine ? "has it" : "went away empty"));
            // The other one steps aside, the lucky one puts it back without going to the shelf.
            GameServices.LocalBody.Teleport(TheShop.transform.TransformPoint(new Vector3(mine ? 0f : 2f, .05f, -3f)), 180f);
            yield return Wait(.5f);
            if (mine)
            {
                says = Press(false, true);
                yield return Wait(.4f);
                Check(InHand == beer && !beer.Empty, "same bottle: the unpaid beer cannot be drunk");
                says = Press(true);
                Check(says.StartsWith("Put back"), "same bottle: away from the counter the hint says \"" + says + "\"");
            }
            yield return Until(() => !beer.IsCarried && Vector3.Distance(beer.transform.position, home) < .05f, 3f, "same bottle: it stands on its shelf again");
            yield return View("put back", "Total $0 / Paid in $0");
        }

        // ---------- the host ----------

        private IEnumerator ShopHost()
        {
            int runs = 0;
            GameEvents.RunStarted += () => runs++;
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(InLobby, 30f, "the host stands in the lobby");
            yield return Until(() => Players == 2 && Day != null && Line != null, 90f, "the host sees 2 players and the day manager");
            if (failed) yield break;
            Check(runs == 1, "shop: the game started once, before anything was bought (" + runs + ")");
            yield return ShopOpens();
            if (failed) yield break;
            yield return ShopCost();
            yield return SameBottle();
            if (failed) yield break;

            // The client shops. The host only looks.
            yield return View("beer on the counter", "Total $40 / Paid in $0", NextLine);
            yield return View("bandage too", "Total $140 / Paid in $0", NextLine);
            yield return View("client paid", "Total $0 / Paid in $0", ThanksLine);
            yield return Meet("client took its goods");
            if (failed) yield break;
            Check(Hands(Other().Body).Lure && Hands(Other().Body).Lure.IsPaid && Other().Body.GetComponent<PlayerHealth>().Bandages == 1,
                "shop: the host sees the client with a paid beer and one bandage");

            // The host is a thief first, then pays for a vodka and a beer, then is short of cash for a whisky.
            var strange = OnShelf(Unknown);
            var home = strange ? strange.transform.position : default;
            yield return Take(strange, TheShop.transform, "Pick up ???");
            GameServices.LocalBody.Teleport(TheShop.transform.TransformPoint(new Vector3(0f, .05f, -6.4f)), 0f);
            yield return Wait(.6f);
            Check(InHand == strange, "thief: six metres from the counter the host still holds it");
            GameServices.LocalBody.Teleport(TheShop.transform.TransformPoint(new Vector3(0f, .05f, -7.6f)), 0f);
            yield return Until(() => !InHand && Vector3.Distance(strange.transform.position, home) < .05f, 2f, "thief: past seven metres it is back on its shelf");
            yield return View("thief", "Total $0 / Paid in $0", ThiefLine);
            yield return Take(OnShelf(Vodka), TheShop.transform, "Pick up vodka");
            yield return Hand("$60");
            yield return Take(OnShelf(Beer), TheShop.transform, "Pick up beer");
            yield return Hand("$100");
            // The client's change is not enough. The money comes back, then a bigger stack pays for everything.
            yield return PayWithStack("Pay  ($100)");
            yield return View("too little", "Total $100 / Paid in $60", MoreLine);
            yield return Pay("Take $60 back");
            yield return Until(() => CashText == "60", 3f, "shop: the $60 are back");
            Fund(500);
            yield return Until(() => CashText == "400 60", 3f, "shop: $500 for $100, the change is $400");
            yield return View("host paid", "Total $0 / Paid in $0", ThanksLine);
            yield return BuyCart();
            yield return BuyPickaxe();
            if (failed) yield break;
            yield return Take(OnShelf(Whisky), TheShop.transform, "Pick up whisky");
            yield return Hand("$90");
            yield return PastTheBottle("Bring $90 in cash");
            yield return Pay("Bring $90 in cash");
            yield return View("short of cash", "Total $90 / Paid in $0", PoorLine);
            // The vodka comes along. The paid beer is forgotten on the counter, the whisky stays there unpaid.
            yield return Take(OnCounter(Vodka, true), TheShop.transform, "Pick up vodka");
            if (failed) yield break;

            // ---------- the trip ----------
            Line.Order(0);
            yield return Until(() => Stage(TrainStage.Coming, true), 3f, "trip: the train is ordered");
            yield return Wait(.5f);
            Check(runs == 1 && InHand && InHand.ItemId == Vodka && Till == "Total $90 / Paid in $0", "trip: the first order takes nothing away: the vodka, the cash, the counter");
            yield return Until(() => Stage(TrainStage.Boarding, true), Line.WaitSeconds + 8f, "trip: the train stands at the platform");
            if (failed) yield break;
            yield return Wait(1f);
            Check(Seat(HostSeat), "trip: the host stands in the first car");
            yield return Until(() => Stage(TrainStage.Leaving, true), 20f, "trip: the train leaves");
            yield return WatchBeer();
            yield return ShopInCave();
            if (failed) yield break;
            // A shelf runs empty while nobody is at home, and the shop fills it.
            var shelved = OnShelf(Rattle);
            Check(shelved, "cave: a rattle stands on the hidden shelf");
            int before = AllGoods.Count;
            if (shelved) shelved.ServerRemove();
            yield return Until(() => AllGoods.Count == before && OnShelf(Rattle), 8f, "cave: the shop filled the shelf behind the crew's back");
            Mark("shelffilled");
            yield return Wait(.5f);
            CheckGone("after a delivery");
            yield return Meet("client took its beer again");
            yield return Wait(.5f);
            var client = Other();
            if (client != null) client.ServerKill(DeathCause.Monster);
            Mark("clientdead");
            yield return Wait(1f);
            Check(RackGoods.Count == 2 && RackGoods.Count(g => g.ItemId == Beer) == 1 && RackGoods.Count(g => g.ItemId == Bandage) == 1 && RackGoods.All(g => g.IsPaid),
                "death: the dead client's beer and bandage lie on the rack at home (" + RackGoods.Count + ")");
            CheckGone("after the death");
            Check(InHand && InHand.ItemId == Vodka, "cave: the host still holds its vodka");
            yield return Until(() => Stage(TrainStage.Leaving, false), Day.SecondsLeft + 12f, "trip: the train goes home");
            yield return ShopAtHome();
            if (failed) yield break;
            Check(CounterCount == 1, "home: only the unpaid whisky takes a place on the counter (" + CounterCount + ")");
            yield return Meet("looked at home");

            // ---------- the next day ----------
            Line.Order(0);
            yield return Until(() => Stage(TrainStage.Boarding, true), NightOver, "next day: the crew has slept");
            yield return Until(() => Other() != null && Other().IsAlive, 4f, "next day: the client lives again");
            Check(runs == 1 && RackGoods.Count == 4 && Till == "Total $90 / Paid in $0", "next day: the rack and the cash are untouched");
            yield return Meet("rack used");
            yield return Wait(.5f);
            Check(RackGoods.Count == 3 && AllGoods.Count == ShelfGoods + 3, "next day: the bandage went into the pocket, the beer was put back by hand (" + RackGoods.Count + " on the rack)");
            yield return Meet("rack counted");

            // ---------- the client leaves with a bandage in its pocket ----------
            yield return Until(() => Players == 1, 20f, "leaving: the client left");
            yield return Until(() => RackGoods.Count == 4, 3f, "leaving: something new lies on the rack");
            yield return Wait(.5f);
            Check(RackGoods.Count == 4 && RackGoods.Count(g => g.ItemId == Bandage) == 1 && RackGoods.All(g => g.IsPaid) && AllGoods.Count == ShelfGoods + 4,
                "leaving: the client's bandage lies on the rack, once (" + RackGoods.Count + " on the rack, " + AllGoods.Count + " goods)");
            Step("the host quits now");
        }

        // Three stacks of $500 for the cart. The crew's rule of the plan: $130 come back.
        private IEnumerator BuyCart()
        {
            var offer = TheShop.GetComponentInChildren<CartOffer>();
            yield return AimAt(offer.transform.position + Vector3.up * .18f, TheShop.transform);
            string says = Press(true);
            Check(says == "Order a cart  $1370", "cart: at the small cart the hint says \"" + says + "\"");
            yield return Until(() => Till == "Total $1370 / Paid in $0", 3f, "cart: it is on the bill, the till says " + Till);
            yield return Wait(.3f);
            Check(Press(false) == "Take the cart off the bill", "cart: it can be taken off again");
            Fund(500);
            yield return Until(() => TheShop.PaidIn == 500, 3f, "cart: $500 are paid in");
            Fund(500);
            yield return Until(() => TheShop.PaidIn == 1000, 3f, "cart: $1000 are paid in");
            Fund(500);
            yield return Until(() => CashText == "400 130 60", 3f, "cart: three stacks pay for it and $130 come back (" + CashText + ")");
            var carts = Spawned<Cart>();
            Check(carts.Count == 1 && TheShop.transform.InverseTransformPoint(carts[0].transform.position).z < -1f, "cart: it stands in front of the shop");
            yield return View("cart paid", "Total $0 / Paid in $0", CartLine);
        }

        // The host buys the pickaxe that hangs on the wall, puts it into its slot and throws it away again.
        private IEnumerator BuyPickaxe()
        {
            var carry = Hands(Self);
            int before = AllPickaxes.Count;
            Check(!carry.HasPickaxe && !carry.PickaxeOut, "pickaxe: the slots of the host start empty");
            var hung = ShopPickaxe(false);
            Check(hung, "pickaxe: one hangs on the wall");
            if (!hung) yield break;
            yield return AimAt(hung.GetComponent<Rigidbody>().worldCenterOfMass, TheShop.transform);
            string says = Press(true);
            Check(says == "Take pickaxe", "pickaxe: on the wall the hint says \"" + says + "\"");
            yield return Until(() => carry.Prop == hung && carry.Loose, 3f, "pickaxe: the host holds it");
            carry.ServerSlot(0);
            carry.ServerPass(hung.NetworkObjectId);
            yield return Wait(.2f);
            Check(!carry.HasPickaxe && carry.Left == null && carry.Prop == hung, "pickaxe: unpaid it goes neither into a slot nor into the left hand");
            yield return AimAt(Cashier, TheShop.transform);
            says = Press(true);
            Check(says == "Put on the counter", "pickaxe: at the counter the hint says \"" + says + "\"");
            yield return Until(() => !hung.IsCarried && Till.StartsWith("Total $150 "), 3f, "pickaxe: it lies on the counter, the till says $150");
            Fund(150);
            yield return Until(() => hung.IsPaid, 3f, "pickaxe: paid with $150");
            yield return View("pickaxe paid", "Total $0 / Paid in $0", ThanksLine);
            yield return AimAt(hung.GetComponent<Rigidbody>().worldCenterOfMass, TheShop.transform);
            says = Press(true);
            Check(says == "Take pickaxe", "pickaxe: on the counter the hint says \"" + says + "\"");
            yield return Until(() => carry.Prop == hung, 3f, "pickaxe: the host holds the paid one");
            carry.ServerSlot(0);
            yield return Until(() => carry.HasPickaxe && carry.PickaxeOut, 3f, "pickaxe: it is in slot 1 and out");
            yield return Until(() => ShopPickaxe(false) && AllPickaxes.Count == before + 1, 8f, "pickaxe: the next one hangs on the wall");
        }

        // ---------- the client ----------

        private IEnumerator ShopClient()
        {
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && Line != null, 30f, "the client stands in the lobby and sees 2 players");
            if (failed) yield break;
            yield return ShopOpens();
            if (failed) yield break;
            // Out of the host's picture.
            GameServices.LocalBody.Teleport(Place(1), -90f);
            yield return SameBottle();
            if (failed) yield break;

            var beer = OnShelf(Beer);
            yield return Take(beer, TheShop.transform, "Pick up beer");
            yield return Hand("$40");
            yield return View("beer on the counter", "Total $40 / Paid in $0", NextLine);
            yield return Snap("shop_client_counter");
            yield return Take(OnShelf(Bandage), TheShop.transform, "Take bandage");
            yield return Hand("$140");
            yield return View("bandage too", "Total $140 / Paid in $0", NextLine);
            yield return Pay("Bring $140 in cash");
            yield return PayWithStack("Pay  ($140)");
            yield return Until(() => CashText == "60", 3f, "shop: $60 change lie on the counter");
            yield return View("client paid", "Total $0 / Paid in $0", ThanksLine);
            yield return Snap("shop_client_paid");
            if (failed) yield break;
            var roll = OnCounter(Bandage, true);
            Check(roll, "shop: the paid bandage lies on the counter");
            if (roll) yield return AimAt(roll.transform.position, TheShop.transform);
            string says = Press(true);
            Check(says.StartsWith("Bandage") && says.EndsWith("0/3"), "shop: the hint says \"" + says + "\"");
            yield return Until(() => Rolls == 1, 3f, "shop: the bandage is in the client's pocket");
            yield return Take(OnCounter(Beer, true), TheShop.transform, "Pick up beer");
            yield return Meet("client took its goods");
            GameServices.LocalBody.Teleport(Place(1), -90f);
            yield return View("thief", "Total $0 / Paid in $0", ThiefLine);
            yield return View("too little", "Total $100 / Paid in $60", MoreLine);
            yield return View("host paid", "Total $0 / Paid in $0", ThanksLine);
            yield return View("cart paid", "Total $0 / Paid in $0", CartLine);
            Check(Spawned<Cart>().Count == 1, "cart: the client sees it in front of the shop");
            GameServices.LocalBody.Teleport(TheShop.transform.TransformPoint(new Vector3(-3.6f, .05f, -4.4f)), 0f);
            yield return Wait(.3f);
            LookTo(Spawned<Cart>()[0].transform.position + Vector3.up * .8f);
            yield return Wait(.5f);
            yield return Snap("shop_client_cart");
            yield return View("pickaxe paid", "Total $0 / Paid in $0", ThanksLine);
            yield return View("short of cash", "Total $90 / Paid in $0", PoorLine);
            if (failed) yield break;

            // ---------- the trip ----------
            yield return Until(() => Stage(TrainStage.Boarding, true), 60f, "trip: the train stands at the platform");
            if (failed) yield break;
            Check(InHand == beer && Rolls == 1, "trip: the first order takes nothing away from the client");
            yield return Wait(1f);
            Check(Seat(ClientSeat), "trip: the client stands in the second car");
            yield return Until(() => Stage(TrainStage.Leaving, true) && Age > 1.5f, 20f, "trip: the train is moving");
            GameServices.LocalBody.LookAt(Self.eulerAngles.y, 20f);
            yield return Wait(.4f);
            says = Press(false);
            Drop();
            Check(says.StartsWith("Drink"), "ride: the hint says \"" + says + "\"");
            yield return Until(() => !InHand, 3f, "ride: the client let go of its beer");
            Write("PUTDOWN " + beer.NetworkObjectId);
            yield return WatchBeer();
            yield return ShopInCave();
            if (failed) yield break;
            yield return Until(() => beer.Available, 4f, "cave: the beer in the train can be picked up again");
            LookTo(beer.transform.position);
            yield return Wait(.5f);
            says = Press(true);
            Check(says.StartsWith("Pick up"), "cave: the hint says \"" + says + "\"");
            yield return Until(() => InHand == beer, 3f, "cave: the client holds its beer again");
            yield return Until(() => Marked("host", "shelffilled"), 20f, "cave: the host has emptied a shelf at home");
            yield return Wait(1f);
            CheckGone("after a delivery");
            yield return Meet("client took its beer again");
            yield return Until(() => Marked("host", "clientdead") && !SelfAlive, 10f, "death: the client died in the cave");
            yield return Wait(1f);
            Check(!InHand && Rolls == 0 && RackGoods.Count == 2, "death: the client's hands and pocket are empty, the rack at home holds " + RackGoods.Count);
            CheckGone("after the death");
            yield return ShopAtHome();
            yield return Meet("looked at home");
            if (failed) yield break;

            // ---------- the next day ----------
            yield return Until(() => Day.DayNumber == 2 && GameServices.Night.Part == NightPart.None, 10f, "next day: the crew has slept");
            yield return Until(() => SelfAlive, 10f, "next day: the client lives again");
            yield return Wait(.3f);
            roll = RackGoods.FirstOrDefault(g => g.ItemId == Bandage);
            Check(roll, "next day: the bandage lies on the rack");
            if (roll) yield return AimAt(roll.transform.position, TheRack.transform);
            says = Press(true);
            Check(says.StartsWith("Bandage"), "next day: at the rack the hint says \"" + says + "\"");
            yield return Until(() => Rolls == 1, 3f, "next day: the bandage is in the pocket again");
            yield return Take(RackGoods.FirstOrDefault(g => g.ItemId == Beer), TheRack.transform, "Pick up beer");
            says = Press(true);
            Check(says == "Put in storage", "next day: with a beer in hand the rack says \"" + says + "\"");
            yield return Until(() => !InHand && RackGoods.Count == 3, 3f, "next day: the beer is back on the rack");
            yield return Meet("rack used");
            yield return Meet("rack counted");
            if (failed) yield break;
            Check(Rolls == 1, "leaving: the client goes with a bandage in its pocket");
            connection.Leave();
            yield return Wait(1f);
        }

        // ---------- pictures, one instance alone ----------

        private IEnumerator ShopPhotos()
        {
            yield return Until(() => TheShop && AllGoods.Count == ShelfGoods && CashText == "200", 10f, "photo: the shop is open");
            if (failed) yield break;
            IEnumerator Look(string name, Vector3 from, Vector3 at)
            {
                Stand(TheShop.transform.TransformPoint(from), TheShop.transform.TransformPoint(at));
                yield return Wait(.3f);
                LookTo(TheShop.transform.TransformPoint(at));
                yield return Wait(.5f);
                yield return Snap(name);
            }
            Hands(Self).ServerSlot(1);   // the pickaxe would cover half of the pictures
            yield return Look("shop_front", new Vector3(0f, 0f, -4.2f), new Vector3(0f, 1.3f, 1f));
            yield return Look("shop_small_cart", new Vector3(-2.3f, 0f, -.4f), new Vector3(-2.3f, .6f, 1.2f));
            yield return Look("shop_pickaxe_wall", new Vector3(.33f, 0f, -.4f), new Vector3(.33f, 1.1f, 1.5f));
            var pickaxe = ShopPickaxe(false);
            TheShop.ServerHandover(pickaxe);
            Fund(500);
            yield return Until(() => CashText == "350 200", 3f, "photo: the pickaxe is paid, the change is $350");
            TheShop.GetComponentInChildren<CartOffer>().ServerInteract(0);
            for (int paid = 500; paid <= 1500; paid += 500)
            {
                Fund(500);
                yield return Until(() => paid > 1370 ? CashText == "350 200 130" : TheShop.PaidIn == paid, 3f, "photo: $" + paid + " for the cart");
            }
            yield return Look("shop_counter", new Vector3(1.9f, 0f, -1f), new Vector3(2f, 1.15f, .1f));
            Check(pickaxe && pickaxe.IsPaid && pickaxe.IsStored, "photo: the paid pickaxe lies on the counter");
            if (pickaxe)
            {
                TheRack.ServerHandover(0, pickaxe);
                yield return Wait(.3f);
                yield return AimAt(pickaxe.transform.position, TheRack.transform);
                yield return Snap("rack_pickaxe");
            }
            yield return Look("shop_cash", new Vector3(2.7f, 0f, -.9f), new Vector3(2.85f, 1.05f, .2f));
            yield return Look("shop_cart_delivered", new Vector3(1.2f, 0f, -4.2f), new Vector3(-1.2f, .5f, -1.7f));
            for (int i = 0; i < Clerk.Looks; i++)
            {
                Part<NetworkVariable<byte>>(TheShop, "look").Value = (byte)i;
                yield return Look("shop_clerk_" + (i + 1), new Vector3(1.9f, 0f, -.9f), new Vector3(1.9f, 1.45f, 1.05f));
            }
        }

        // ---------- the same stops on both sides ----------

        private IEnumerator ShopOpens()
        {
            yield return Until(() => TheShop && TheRack && AllGoods.Count == ShelfGoods && ShopPickaxe(false) && CashText == "200", 10f, "shop: the shop, the rack, 12 goods, a pickaxe and the first $200 have arrived");
            if (failed) yield break;
            var world = GameServices.World;
            world.GetLobbyPlace(LobbyPlaces.Shop, out var shopAt, out float yaw);
            world.GetLobbyPlace(LobbyPlaces.StorageRack, out var rackAt, out _);
            // Measured along the shop's own sides: it stands at an angle, and world boxes around turned parts are too big.
            var solid = new Bounds();
            bool any = false;
            foreach (var part in TheShop.GetComponentsInChildren<BoxCollider>())
            {
                if (part.isTrigger) continue;
                for (int i = 0; i < 8; i++)
                {
                    var corner = part.center + Vector3.Scale(part.size * .5f, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1));
                    var point = TheShop.transform.InverseTransformPoint(part.transform.TransformPoint(corner));
                    if (any) solid.Encapsulate(point);
                    else solid = new Bounds(point, Vector3.zero);
                    any = true;
                }
            }
            var middle = TheShop.transform.TransformPoint(solid.center);
            Check(any && Flat(middle, shopAt) < .05f && Mathf.Abs(Mathf.DeltaAngle(TheShop.transform.eulerAngles.y, yaw)) < .1f,
                "shop: the middle of the shop stands in the middle of its place, " + Text(middle) + " and " + Text(shopAt));
            Check(Flat(TheRack.transform.position, rackAt) < .05f, "shop: the rack stands at its place");
            // Free floor for customers and nothing of the lobby inside the shop.
            var front = TheShop.transform;
            int blocked = 0;
            for (float x = -2.6f; x <= 2.6f; x += .65f)
            {
                var foot = front.TransformPoint(new Vector3(x, .1f, -1f));
                if (Physics.CheckCapsule(foot + Vector3.up * .35f, foot + Vector3.up * 1.4f, .3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                    Physics.OverlapCapsule(foot + Vector3.up * .35f, foot + Vector3.up * 1.4f, .3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                        .Any(c => !c.GetComponentInParent<NetworkObject>())) blocked++;
            }
            Check(blocked == 0, "shop: customers have free floor in front of the whole shop (" + blocked + " of 9 places blocked)");
            Check(!RackGoods.Any(), "shop: the rack is empty");
            CheckBack("open", ShelfGoods + 1);
            var offers = new (string name, int price)[] { ("Beer", 40), ("Vodka", 60), ("Whisky", 90), ("???", 50), ("Rattle", 75), ("Bandage", 100) };
            // Twelve on the shelves, then the pickaxe and the cart.
            offers = offers.Concat(offers).Append(("Pickaxe", 150)).Append(("Cart", 1370)).ToArray();
            var tags = Part<PixelPlate[]>(TheShop, "priceTags");
            var wrong = Enumerable.Range(0, tags.Length).Where(i => !Shows(tags[i], offers[i].name, 1) || !Shows(tags[i], "$" + offers[i].price, 2)).ToList();
            Check(tags.Length == 14 && wrong.Count == 0, "shop: this machine shows fourteen price tags with the right names and prices (wrong: " + string.Join(" ", wrong) + ")");
            yield return View("open", "Total $0 / Paid in $0", "-");
        }

        private IEnumerator ShopInCave()
        {
            yield return Until(() => Stage(TrainStage.Waiting, true) && Day.Phase == DayPhase.Expedition && GameServices.World.CaveReady, 90f, "cave: the shift has begun");
            if (failed) yield break;
            yield return Wait(1f);
            CheckGone("cave");
            yield return Meet("cave");
        }

        // The rack holds the client's beer and bandage, the host's vodka and the beer it forgot on the counter.
        private IEnumerator ShopAtHome()
        {
            yield return Until(() => Stage(TrainStage.Waiting, false) && Day.Phase == DayPhase.Settlement && InLobby() && !GameServices.World.CaveReady, 90f, "home: settlement in the lobby");
            if (failed) yield break;
            yield return Wait(2f);
            CheckBack("home", ShelfGoods + 5);
            var kinds = RackGoods.Select(g => g.ItemId).OrderBy(k => k).ToList();
            Check(kinds.SequenceEqual(new[] { Beer, Beer, Vodka, Bandage }), "home: the rack holds two beers, a vodka and a bandage, each once (" + string.Join(" ", kinds) + ")");
            Check(AllGoods.Count(g => !g.IsPaid) == ShelfGoods && ShopPickaxe(false) && OnCounter(Whisky, false) && !InHand, "home: twelve unpaid goods and a pickaxe, one of them the whisky on the counter");
            float closest = float.MaxValue;
            var spots = RackGoods.Select(g => g.transform.position).ToList();
            for (int i = 0; i < spots.Count; i++)
                for (int k = 0; k < i; k++) closest = Mathf.Min(closest, Vector3.Distance(spots[i], spots[k]));
            Check(closest > .15f, "home: every one has its own place on the rack");
            yield return View("home", "Total $90 / Paid in $0");
        }
    }
}
