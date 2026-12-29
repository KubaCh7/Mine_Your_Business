using System.Collections;
using System.Collections.Generic;
using System.Linq;
using MineYourBusiness.Economy;
using MineYourBusiness.Player;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // The cart test of NetSmoke.
    //     -netsmoke host|client -cart [-shift <seconds>] [-shots <folder>]     (host with -nomonster)
    // The client pushes a cart over the square with W and against a wall, and both machines watch where they draw it.
    // Two ores fall into it, the client puts a third one in by hand and takes one out again, and the board keeps the
    // same sum. The cart rides out with its load. In the cave everybody dies while the client pushes it, and it comes
    // home. On the second trip it stays in the cave, and at home it is gone together with what lay in it.
    public sealed partial class NetSmoke
    {
        private bool cartRun;
        private int cartSteps;

        private static Cart TheCart => Spawned<Cart>().FirstOrDefault();
        private static Vector3 HandleOf(Cart cart) => (cart.Grip(-1f) + cart.Grip(1f)) * .5f - Vector3.up * .08f;
        private static Vector3 BasinOf(Cart cart) => cart.transform.position + cart.transform.up * .45f;

        // Both machines name the load and the place of the cart.
        private IEnumerator SameCart(string what, string load)
        {
            int step = cartSteps++;
            string Says(Cart cart) => cart.Load + " $" + cart.Value + " " + cart.IsCarried;
            if (Host)
            {
                yield return Until(() => TheCart && TheCart.Load == load, 5f, "cart " + what + ": it holds " + load);
                yield return Wait(.6f);
                if (!TheCart) yield break;
                Write("CARTAT " + step + " " + Numbers(TheCart.transform.position));
                Write("CART " + step + " " + Says(TheCart));
                yield return Until(() => Marked("client", "cart" + step), 30f, "cart " + what + ": the client has compared");
                yield break;
            }
            yield return Until(() => Read("host", "CART " + step) != null, 200f, "cart " + what + ": the host has looked at it");
            if (failed) yield break;
            string theirs = Read("host", "CART " + step);
            var place = Parse(Read("host", "CARTAT " + step));
            yield return Until(() => TheCart && Says(TheCart) == theirs && Vector3.Distance(TheCart.transform.position, place) < .12f, 4f,
                "cart " + what + ": the client sees " + theirs + " at " + Text(place));
            if (failed && TheCart) Step("  it sees " + Says(TheCart) + " at " + Text(TheCart.transform.position));
            Mark("cart" + step);
        }

        // Frame by frame: the cart is where the arms of its pusher end, on this machine.
        private IEnumerator WatchCart(Transform pusher, System.Func<bool> until, float seconds)
        {
            var end = new WaitForEndOfFrame();
            float off = 0f, turned = 0f, way = 0f, stop = Time.realtimeSinceStartup + seconds;
            int frames = 0;
            var before = TheCart.transform.position;
            while (!until() && Time.realtimeSinceStartup < stop && TheCart && pusher)
            {
                yield return end;
                var cart = TheCart.transform;
                off = Mathf.Max(off, Mathf.Abs(Flat(cart.position, pusher.position) - Cart.Ahead));
                turned = Mathf.Max(turned, Mathf.Abs(Mathf.DeltaAngle(cart.eulerAngles.y, pusher.eulerAngles.y)));
                way += Flat(cart.position, before);
                before = cart.position;
                frames++;
            }
            Check(frames > 20 && off < .06f && turned < 2f && way > 3f, "push: over " + way.ToString("0.0", Plain) + " m and " + frames +
                " frames the cart stays in front of the hands (off by at most " + off.ToString("0.000", Plain) + " m and " + turned.ToString("0.0", Plain) + " degrees)");
        }

        private IEnumerator Seize(Cart cart)
        {
            yield return AimAt(HandleOf(cart), cart.transform);
            string says = Press(true);
            Check(says == "Push cart  " + cart.Load, "cart: at the handle the hint says \"" + says + "\"");
            yield return Until(() => Hands(Self).Cart == cart, 3f, "cart: this player has it in the hands");
            yield return Wait(.5f);
        }

        // Out at once, with everybody and what stands in the train.
        private IEnumerator CartTripOut(int trip)
        {
            yield return Until(() => Stage(TrainStage.Waiting, true) && Day.Phase == DayPhase.Expedition && GameServices.World.CaveReady, 180f, "trip " + trip + ": in the cave");
            yield return Wait(1f);
        }

        private IEnumerator CartTripHome(int trip)
        {
            yield return Until(() => Stage(TrainStage.Waiting, false) && Day.Phase == DayPhase.Settlement && InLobby(), 150f, "trip " + trip + ": home");
            yield return Wait(1.5f);
        }

        // ---------- the host ----------

        private IEnumerator CartHost()
        {
            Devices();
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(() => InLobby() && Players == 2 && Bill != null && TheShop, 90f, "the host sees 2 players and the shop");
            if (failed) yield break;
            FindRange();
            var side = Vector3.Cross(Vector3.up, throwWay);
            var prefab = Part<ShopSettings>(TheShop, "settings").cartPrefab;
            Check(prefab, "cart: the shop has the prefab of the cart");
            if (!prefab) yield break;
            var cart = Instantiate(prefab, throwFrom + throwWay * 1.5f, Quaternion.LookRotation(throwWay));
            cart.NetworkObject.Spawn(true);
            Stand(throwFrom + side * 3.5f + throwWay * 3f, throwFrom + throwWay * 2f);
            Hands(Self).ServerSlot(1);   // the pickaxe would cover half of the pictures
            yield return Wait(1.5f);
            Check(Mathf.Abs(cart.transform.position.y - Floor(cart.transform.position).y) < .12f, "cart: it stands on the floor at " + Text(cart.transform.position));
            yield return SameCart("new", "0/6");

            // ---------- the way ----------
            Mark("push");
            yield return Until(() => Marked("client", "pushing"), 30f, "push: the client has the cart");
            if (failed) yield break;
            yield return WatchCart(Other().Body, () => Marked("client", "pushed"), 8f);
            LookAt(BasinOf(cart));
            yield return Wait(.4f);
            yield return Snap("cart_pushed");
            var miner = Other().Body;
            Stand(miner.position + miner.right * 1.9f + miner.forward * .8f, miner.position + miner.forward * .8f);
            LookAt(miner.position + miner.forward * .8f + Vector3.up * 1.1f);
            yield return Wait(.4f);
            yield return Snap("cart_miner");
            yield return SameCart("pushed", "0/6");
            yield return Until(() => Marked("client", "parked"), 40f, "wall: the client is through");

            // ---------- the load ----------
            int stash = Bill.Stash;
            PutOre(GoldType, 10f, BasinOf(cart) + Vector3.up * .7f);
            yield return Until(() => cart.Count == 1, 4f, "load: an ore that falls into the basin stays in it");
            PutOre(DiamondType, 2f, BasinOf(cart) + Vector3.up * .7f);
            yield return Until(() => cart.Count == 2, 4f, "load: and a second one");
            var third = PutOre(GoldType, 4f, cart.transform.position - cart.transform.forward * 2.6f + Vector3.up * .4f);
            yield return Wait(1.5f);
            int worth = cart.Value + third.GetComponent<OreItem>().Value;
            yield return Until(() => Bill.Stash == stash + worth, 3f, "load: the board counts what lies in the cart and beside it ($" + (stash + worth) + ")");
            Write("THIRD " + third.NetworkObjectId);
            yield return SameCart("two ores", "2/6");
            yield return Until(() => Marked("client", "filled"), 30f, "load: the client put the third one in");
            yield return SameCart("three ores", "3/6");
            Check(!third || !third.IsSpawned, "load: the ore itself is gone from the floor");
            yield return Until(() => Bill.Stash == stash + worth, 3f, "load: the board shows the same sum, $" + Bill.Stash);
            // The client stands on the other side.
            Stand(cart.transform.position - cart.transform.right * 2.2f - cart.transform.forward * .8f, cart.transform.position);
            LookAt(BasinOf(cart));
            yield return Wait(.4f);
            yield return Snap("cart_loaded");
            yield return SameCart("after taking one out", "2/6");
            yield return Until(() => Bill.Stash == stash + worth, 3f, "load: also with one ore in a hand");
            yield return Until(() => Marked("client", "refilled"), 20f, "load: the client put it back");
            yield return SameCart("full again", "3/6");
            Check(cart.Value == worth, "load: nothing lost its worth on the way ($" + cart.Value + ")");
            if (failed) yield break;

            // ---------- trip 1: along and back ----------
            // A pickaxe left in the boss's room, which lies deeper than the bottom of many caves.
            var deep = LooseKeeper.Current.ServerSpawnPickaxe(GameServices.World.Intake + Vector3.up * .6f, Quaternion.identity);
            yield return Wait(1f);
            Check(deep && deep.transform.position.y < -40f, "trip 1: a pickaxe lies in the boss's room");
            Line.Order(0);
            yield return Until(() => Stage(TrainStage.Boarding, true), Line.WaitSeconds + 10f, "trip 1: the train stands at the platform");
            if (failed) yield break;
            yield return Wait(1f);
            Seat(HostSeat);
            Mark("board");
            yield return Until(() => Marked("client", "boarded"), 25f, "trip 1: the client brought the cart into the train");
            Check(GameServices.World.InTrain(cart.transform.position) && !cart.IsCarried, "trip 1: the cart stands in the train at " + Text(cart.transform.position));
            yield return CartTripOut(1);
            if (failed) yield break;
            Check(cart && cart.Count == 3 && GameServices.World.InTrain(cart.transform.position), "trip 1: it came along with its load");
            yield return SameCart("in the cave", "3/6");
            Mark("cavepush");
            yield return Until(() => Marked("client", "cavepushing"), 20f, "trip 1: the client pushes it in the cave");
            foreach (var player in PlayerRegistry.All.ToArray()) player.ServerKill(DeathCause.Other);
            yield return Wait(.3f);
            Check(cart && !cart.IsCarried && cart.Count == 3, "trip 1: a dead player lets go of the cart");
            yield return CartTripHome(1);
            if (failed) yield break;
            Check(cart && cart.Count == 3 && Shown(cart.NetworkObject) && Solid(cart.NetworkObject), "trip 1: the cart is home with its load");
            Check(deep && deep.IsSpawned && deep.transform.position.y < -40f, "trip 1: the pickaxe still lies in the boss's room");
            yield return Until(() => Bill.Stash == stash + worth, 3f, "trip 1: the board counts it again ($" + Bill.Stash + ")");
            yield return SameCart("home again", "3/6");

            // ---------- trip 2: left in the cave ----------
            Line.Order(0);
            yield return Until(() => Stage(TrainStage.Boarding, true), Line.WaitSeconds + 10f, "trip 2: the train stands at the platform");
            if (failed) yield break;
            cart.ServerTeleport(Aisle(0f));
            yield return CartTripOut(2);
            if (failed) yield break;
            var train = TrainFloor.position;
            var spots = GameServices.World.CaveSpots.Where(s => !GameServices.World.InTrain(s.Position)).OrderBy(s => Vector3.Distance(s.Position, train)).ToList();
            var spot = spots.FirstOrDefault(s => Vector3.Distance(s.Position, train) > 8f);
            cart.ServerTeleport(spot.Position + Vector3.up * .5f);
            yield return Wait(1.5f);
            Check(Mathf.Abs(cart.transform.position.y - spot.Position.y) < .8f, "trip 2: the cart stands on the floor of the cave (" + Text(cart.transform.position) + ", the spot is " + Text(spot.Position) + ")");
            yield return SameCart("left behind", "3/6");
            foreach (var player in PlayerRegistry.All.ToArray()) player.ServerKill(DeathCause.Other);
            yield return CartTripHome(2);
            Check(Spawned<Cart>().Count == 0, "trip 2: the cart that stayed in the cave is gone");
            yield return Until(() => Bill.Stash == stash, 3f, "trip 2: and so is what lay in it ($" + Bill.Stash + ")");
            Mark("gone");
            yield return Until(() => Marked("client", "nocart"), 10f, "trip 2: the client looked");
            Step("the host quits now");
        }

        // ---------- pictures, one instance alone ----------

        private IEnumerator CartPhotos()
        {
            Devices();
            FindRange();
            var side = Vector3.Cross(Vector3.up, throwWay);
            var cart = Instantiate(Part<ShopSettings>(TheShop, "settings").cartPrefab, throwFrom + throwWay * 1.5f, Quaternion.LookRotation(throwWay));
            cart.NetworkObject.Spawn(true);
            Hands(Self).ServerSlot(1);
            yield return Wait(.5f);
            IEnumerator Load(int type, float kg, int dollars)
            {
                int before = cart.Count;
                var at = BasinOf(cart) + Vector3.up * .7f;
                if (dollars == 0) PutOre(type, kg, at);
                else
                {
                    var stack = Instantiate(OrePrefab(), at, Quaternion.identity).GetComponent<OreItem>();
                    stack.ServerSetupCash(dollars);
                    stack.NetworkObject.Spawn(true);
                }
                yield return Until(() => cart.Count == before + 1, 4f, "photo: it lies in the cart");
            }
            // Two metres away, seen from the height of the eyes.
            IEnumerator Look(string name, Vector3 way)
            {
                Stand(cart.transform.position + way * 2f, cart.transform.position);
                yield return Wait(.3f);
                LookTo(BasinOf(cart) + Vector3.up * .2f);
                yield return Wait(.5f);
                yield return Snap(name);
            }
            IEnumerator Push(string name)
            {
                yield return Grab();
                yield return Seize(cart);
                foreach (var (pitch, view) in new[] { (0f, "_level"), (25f, "_down") })
                {
                    GameServices.LocalBody.LookAt(Self.eulerAngles.y, pitch);
                    yield return Wait(.4f);
                    yield return Snap(name + view);
                }
                Drop();
                yield return Until(() => !cart.IsCarried, 3f, "photo: the cart is let go");
            }
            yield return Push("photo_cart_empty");
            yield return Load(GoldType, 10f, 0);
            yield return Load(DiamondType, 2f, 0);
            yield return Load(GoldType, 4f, 0);
            yield return Look("photo_cart_three_side", side);
            yield return Look("photo_cart_three_front", (throwWay + side * .5f).normalized);
            yield return Load(1, 14f, 0);
            yield return Load(0, 0f, 500);
            yield return Load(0, 0f, 230);
            yield return Look("photo_cart_full_side", side);
            yield return Look("photo_cart_full_other_side", -side);
            yield return Push("photo_cart_full");
        }

        // ---------- the client ----------

        private IEnumerator CartClient()
        {
            Devices();
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2 && Bill != null && TheShop && TheCart, 30f, "cart: the client stands in the lobby and sees the cart");
            if (failed) yield break;
            FindRange();
            yield return SameCart("new", "0/6");

            // ---------- the way ----------
            yield return Until(() => Marked("host", "push"), 10f, "push: the host is ready");
            yield return Grab();
            var cart = TheCart;
            yield return Seize(cart);
            if (failed) yield break;
            yield return Snap("cart_first_person");
            GameServices.LocalBody.LookAt(Self.eulerAngles.y, 0f);
            yield return Wait(.3f);
            yield return Snap("cart_level_view");
            Mark("pushing");
            var from = Self.position;
            Walk(true);
            yield return WatchCart(Self, () => Flat(Self.position, from) > 5f, 6f);
            Walk(false);
            Mark("pushed");
            Check(Flat(Self.position, from) > 3f, "push: with W this player pushed it " + Flat(Self.position, from).ToString("0.0", Plain) + " m");
            yield return Wait(.5f);
            yield return SameCart("pushed", "0/6");
            yield return PushAgainstWall(cart);
            var back = throwFrom + throwWay * 1.2f;
            Stand(back, back + throwWay);
            GameServices.LocalBody.LookAt(Mathf.Atan2(throwWay.x, throwWay.z) * Mathf.Rad2Deg, 0f);
            yield return Wait(.6f);
            Drop();
            yield return Until(() => !Hands(Self).Cart && !cart.IsCarried, 3f, "cart: it stands when the button is let go");
            yield return Wait(.4f);
            Mark("parked");

            // ---------- the load ----------
            yield return SameCart("two ores", "2/6");
            var third = Thing(Read("host", "THIRD"));
            Check(third, "load: the client sees the third ore");
            if (!third) yield break;
            Stand(third.transform.position + throwWay * 1.1f, third.transform.position);
            yield return Wait(.2f);
            LookTo(third.transform.position);
            yield return Wait(.45f);
            string says = Press(true);
            Check(says == "Pick up ore", "load: the hint says \"" + says + "\"");
            yield return Until(() => HasInHand(third), 3f, "load: the client holds it");
            yield return FillFromHand(cart);
            Mark("filled");
            yield return SameCart("three ores", "3/6");
            // Past the bar of the handle, from the side.
            yield return BesideCart(cart);
            says = Press(true);
            Check(says == "Take out  3/6", "load: over the basin the hint says \"" + says + "\"");
            yield return Until(() => Hands(Self).Holding && cart.Count == 2, 3f, "load: one ore is in the hand again");
            yield return SameCart("after taking one out", "2/6");
            yield return FillFromHand(cart);
            Mark("refilled");
            yield return SameCart("full again", "3/6");
            if (failed) yield break;

            // ---------- trip 1 ----------
            yield return Until(() => Marked("host", "board"), 90f, "trip 1: the train is here");
            if (failed) yield break;
            yield return Seize(cart);
            Check(Seat(ClientSeat), "trip 1: the client is in the train with the cart");
            yield return Wait(.8f);
            yield return Snap("cart_in_train");
            Drop();
            yield return Until(() => !cart.IsCarried, 3f, "trip 1: the cart is let go in the train");
            yield return Wait(.5f);
            Mark("boarded");
            yield return CartTripOut(1);
            if (failed) yield break;
            Check(cart && GameServices.World.InTrain(cart.transform.position) && Shown(cart.NetworkObject), "trip 1: the client sees the cart in the train in the cave");
            yield return SameCart("in the cave", "3/6");
            yield return Until(() => Marked("host", "cavepush"), 10f, "trip 1: the host has looked");
            yield return Seize(cart);
            Mark("cavepushing");
            yield return CartTripHome(1);
            if (failed) yield break;
            Self.GetComponent<PlayerInteractor>().GripLocked = false;
            Check(!Hands(Self).Cart, "trip 1: the client's hands are empty");
            yield return SameCart("home again", "3/6");

            // ---------- trip 2 ----------
            yield return CartTripOut(2);
            if (failed) yield break;
            yield return SameCart("left behind", "3/6");
            yield return Until(() => Marked("host", "gone"), 170f, "trip 2: the host is home");
            yield return Wait(.5f);
            Check(Spawned<Cart>().Count == 0, "trip 2: the client sees no cart any more");
            Mark("nocart");
        }

        private IEnumerator BesideCart(Cart cart)
        {
            var beside = cart.transform.position + cart.transform.right * 1.2f;
            Stand(beside, cart.transform.position);
            yield return Wait(.15f);
            LookTo(BasinOf(cart));
            yield return Wait(.45f);
        }

        // Lets go of the ore over the basin.
        private IEnumerator FillFromHand(Cart cart)
        {
            int before = cart.Count;
            yield return BesideCart(cart);
            string says = Press(false);
            Check(says == "Let go to load  " + cart.Load, "load: with ore in the hand the hint says \"" + says + "\"");
            Drop();
            yield return Until(() => cart.Count == before + 1 && !Hands(Self).Holding, 3f, "load: letting go over the cart puts it in");
        }

        // The nearest wall of the lobby that a cart can reach straight on, and three seconds of W against it.
        private IEnumerator PushAgainstWall(Cart cart)
        {
            var hits = new List<RaycastHit>();
            var chest = throwFrom + Vector3.up * .7f;
            for (int i = 0; i < 24; i++)
                if (Physics.BoxCast(chest, new Vector3(.45f, .3f, .1f), Quaternion.AngleAxis(i * 15f, Vector3.up) * Vector3.forward, out var hit,
                        Quaternion.AngleAxis(i * 15f, Vector3.up), 30f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                    hit.distance > 4f && Mathf.Abs(hit.normal.y) < .2f && !hit.collider.attachedRigidbody && !(hit.collider is CharacterController)) hits.Add(hit);
            Check(hits.Count > 0, "wall: there is one to push against");
            if (hits.Count == 0) yield break;
            var wall = hits.OrderBy(h => h.distance).First();
            var way = Vector3.ProjectOnPlane(wall.point - throwFrom, Vector3.up).normalized;
            Stand(wall.point - way * 3.6f, wall.point);
            GameServices.LocalBody.LookAt(Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg, 0f);
            yield return Wait(.6f);
            Walk(true);
            yield return Wait(3f);
            Walk(false);
            yield return Wait(.3f);
            var box = new Vector3(.36f, .15f, .56f);
            var inside = Physics.OverlapBox(cart.transform.position + Vector3.up * .6f, box, cart.transform.rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                .Where(c => c is not CharacterController && !c.transform.IsChildOf(cart.transform)).Select(c => c.name).ToList();
            float gap = Vector3.Dot(wall.point - Self.position, way);
            Check(inside.Count == 0, "wall: \"" + wall.collider.name + "\" stops the cart, nothing sticks in it (" + string.Join(", ", inside) + ")");
            Check(gap > .9f && gap < 3f, "wall: the pusher stands " + gap.ToString("0.00", Plain) + " m from it, the cart between them");
            yield return Snap("cart_wall");
        }
    }
}
