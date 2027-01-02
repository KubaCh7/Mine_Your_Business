using System.Collections;
using System.Linq;
using MineYourBusiness.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace MineYourBusiness.Core
{
    // The test of the old shopping trolley:
    //     -netsmoke host|client -trolley -nomonster -shift 60 [-shots <folder>]
    // It stands empty in a new lobby. A backpack poured out beside it goes into it from everywhere within reach. It takes
    // twenty-five ores, one more stays outside and in the backpack. The client runs with it and tips it
    // out over the square. It does not go on the train, stays at home with its load during three trips, rides the
    // lift, and the client tips everything into the intake of the boss. After a lost game an empty one stands there again.
    public sealed partial class NetSmoke
    {
        private const int TrolleyRoom = 25;
        private const float TrolleyKg = 1f;
        private bool trolleyRun;

        private static Cart Trolley => Spawned<Cart>().FirstOrDefault(c => c.Old);
        private static int TrolleyCount => Spawned<Cart>().Count(c => c.Old);

        private static float FromHome(Cart cart)
        {
            GameServices.World.GetLobbyPlace(LobbyPlaces.Trolley, out var place, out _);
            return Vector3.Distance(cart.transform.position, place);
        }

        // Both machines see the same load, the same worth and the same place.
        private IEnumerator SameTrolley(string what, int pieces)
        {
            yield return Meet("trolley " + what, 400f);
            if (failed) yield break;
            string Says() => Trolley ? Trolley.Load + " $" + Trolley.Value : "none";
            if (Host)
            {
                yield return Until(() => Trolley && TrolleyCount == 1 && Trolley.Count == pieces, 6f, "trolley " + what + ": there is one and it holds " + pieces);
                if (failed) yield break;
                yield return Wait(.5f);
                Write("TROLLEYAT " + what + " " + Numbers(Trolley.transform.position));
                Write("TROLLEY " + what + " " + Says());
            }
            else
            {
                yield return Until(() => Read("host", "TROLLEY " + what) != null, 30f, "trolley " + what + ": the host has looked at it");
                if (failed) yield break;
                string theirs = Read("host", "TROLLEY " + what);
                var place = Parse(Read("host", "TROLLEYAT " + what));
                yield return Until(() => Says() == theirs && Shown(Trolley.NetworkObject) && Vector3.Distance(Trolley.transform.position, place) < .15f, 5f,
                    "trolley " + what + ": the client sees the same, " + theirs + " at " + Text(place));
                if (failed) Step("  it sees " + Says() + (Trolley ? " at " + Text(Trolley.transform.position) : ""));
            }
            yield return Meet("trolley " + what + " done");
        }

        private void HoldLeft(bool on)
        {
            var state = new MouseState { position = pointer };
            InputSystem.QueueStateEvent(mouse, on ? state.WithButton(MouseButton.Left) : state);
        }

        private IEnumerator FillTrolley(int pieces)
        {
            for (int i = 0; i < pieces; i++)
            {
                int want = Trolley.Count + 1;
                // The first ones fall in from above, the rest is put in.
                var ore = PutOre(GoldType, TrolleyKg, Trolley.transform.TransformPoint(0f, 1.6f, 0f)).GetComponent<OreItem>();
                if (i >= 3) Trolley.ServerLoad(ore);
                yield return Until(() => Trolley.Count == want, 4f, "fill: ore " + want + (i < 3 ? " fell into it" : " is in it"));
                if (failed) yield break;
            }
        }

        // In the hands of this player.
        private Backpack FullPack(int pieces)
        {
            Backpack prefab = null;
            foreach (var entry in Unity.Netcode.NetworkManager.Singleton.NetworkConfig.Prefabs.Prefabs)
                if (entry.Prefab && entry.Prefab.TryGetComponent<Backpack>(out var found)) prefab = found;
            var pack = Instantiate(prefab, Self.position + Vector3.up, Quaternion.identity);
            pack.NetworkObject.Spawn(true);
            pack.ServerFill(Enumerable.Range(1, pieces).Select(i => new SavedLoad { kind = GoldType, seed = i, kg = TrolleyKg, condition = 1f }).ToList());
            pack.ServerGive(Hands(Self), false);
            return pack;
        }

        // From both sides and from the handle, close to it and a step away. From too far away it falls on the floor.
        private IEnumerator PourBeside()
        {
            var home = Trolley.transform;
            var spots = new[] { new Vector3(.8f, 0f, 0f), new Vector3(1.1f, 0f, .2f), new Vector3(1.45f, 0f, 0f), new Vector3(-.95f, 0f, -.2f), new Vector3(0f, 0f, -1.6f), new Vector3(2.7f, 0f, 0f) };
            var pack = FullPack(spots.Length + 1);
            foreach (var spot in spots)
            {
                bool far = spot.x > 2f;
                int inside = Trolley.Count, left = pack.Count, want = far ? inside : inside + 1;
                Stand(home.TransformPoint(spot), home.position);
                yield return Wait(.5f);
                pack.ServerPour(true);
                yield return Until(() => pack.Count < left, 3f, "pour: an ore leaves the backpack at " + Text(spot));
                pack.ServerPour(false);
                yield return Wait(.8f);
                Check(Trolley.Count == want && OresOnNetwork == (far ? 1 : 0), "pour: from " + Text(spot) + (far ? " it falls on the floor" : " it is in the trolley") + " (" + Trolley.Load + ")");
                if (failed) yield break;
            }
            yield return Snap("trolley_poured");
            pack.NetworkObject.Despawn();
            foreach (var ore in Spawned<OreItem>().Where(o => o.Amount == 0).ToList()) ore.NetworkObject.Despawn();
            yield return Wait(.3f);
        }

        // ---------- the host ----------

        private IEnumerator TrolleyHost()
        {
            Devices();
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(() => InLobby() && Players == 2 && Bill != null && Trolley, 90f, "the host sees 2 players and the trolley");
            if (failed) yield break;
            yield return Wait(1f);
            Check(FromHome(Trolley) < .2f, "new: it stands at its place, " + Text(Trolley.transform.position));
            yield return SameTrolley("new", 0);
            var home = Trolley.transform;
            Stand(home.TransformPoint(1.5f, 0f, -1.9f), home.position);
            LookAt(home.TransformPoint(0f, .7f, 0f));
            yield return Wait(.6f);
            yield return Snap("trolley_new");

            // ---------- out of the backpack ----------
            int stash = Bill.Stash;
            yield return PourBeside();
            if (failed) yield break;

            // ---------- full ----------
            yield return FillTrolley(TrolleyRoom - Trolley.Count);
            if (failed) yield break;
            int worth = Trolley.Value;
            yield return Until(() => Bill.Stash == stash + worth, 3f, "full: the board counts what lies in it ($" + worth + ")");
            var extra = PutOre(GoldType, TrolleyKg, Trolley.transform.TransformPoint(0f, 1.7f, 0f));
            yield return Wait(1.5f);
            Check(extra && extra.IsSpawned && Trolley.Count == TrolleyRoom, "full: one more stays outside");
            if (extra) extra.Despawn();
            var spare = FullPack(1);
            Stand(home.TransformPoint(.95f, 0f, 0f), home.position);
            yield return Wait(.4f);
            spare.ServerPour(true);
            yield return Wait(1.5f);
            Check(spare.Count == 1 && Trolley.Count == TrolleyRoom && OresOnNetwork == 0, "full: what is poured over it stays in the backpack");
            spare.NetworkObject.Despawn();
            yield return Wait(.3f);
            yield return Snap("trolley_full");
            yield return SameTrolley("full", TrolleyRoom);

            // ---------- the client runs with it and tips it out ----------
            yield return SameTrolley("tipped", 0);
            var out_ = Spawned<OreItem>().Where(o => o.Amount == 0 && !o.Broken).ToList();
            Check(out_.Count == TrolleyRoom, "tipped: all ores lie on the floor again (" + out_.Count + ")");
            Check(out_.Sum(o => o.Value) == worth, "tipped: none of them lost its worth ($" + out_.Sum(o => o.Value) + " of $" + worth + ")");
            yield return Snap("trolley_tipped");
            foreach (var ore in out_) Trolley.ServerLoad(ore);

            // ---------- not on the train ----------
            Line.Order(0);
            yield return Until(() => Stage(TrainStage.Boarding, true), Line.WaitSeconds + 10f, "train: it stands at the platform");
            if (failed) yield break;
            Trolley.ServerTeleport(Aisle(0f));
            yield return Until(() => FromHome(Trolley) < .3f, 2f, "train: pushed into the train it is back at its place");
            foreach (var step in new[] { 1, 2, 3 })
            {
                if (step > 1) yield return QuickTrip(step);
                else
                {
                    yield return CartTripOut(1);
                    foreach (var player in PlayerRegistry.All.ToArray()) player.ServerKill(DeathCause.Other);
                    yield return CartTripHome(1);
                }
                if (failed) yield break;
                Check(Trolley && TrolleyCount == 1 && Trolley.Count == TrolleyRoom && FromHome(Trolley) < .3f, "trip " + step + ": it waited at home with its load");
            }
            yield return SameTrolley("home", TrolleyRoom);

            // ---------- down the lift and into the intake ----------
            Check(Bill.Open, "boss: the intake is open");
            Trolley.ServerTeleport(new Vector3(0f, GameServices.World.LiftLevel + .2f, 0f));
            // Somebody rides along: an empty platform turns back when everybody is upstairs.
            GameServices.LocalBody.Teleport(new Vector3(-2f, GameServices.World.LiftLevel + .2f, 0f), 90f);
            yield return Wait(.6f);
            GameServices.Lift.Send(LiftBottom);
            yield return Wait(1f);
            yield return Until(() => Mathf.Abs(GameServices.World.LiftLevel - LiftBottom) < .02f, 40f, "lift: the platform is at the bottom");
            yield return Wait(1f);
            Check(GameServices.World.OnLift(Trolley.transform.position) && Mathf.Abs(Trolley.transform.position.y - LiftBottom) < .4f && Trolley.Count == TrolleyRoom, "lift: it came down with its load, " + Text(Trolley.transform.position));
            Trolley.transform.rotation = Quaternion.identity;
            Trolley.ServerTeleport(Room + new Vector3(0f, .1f, 24f));
            Below(new Vector3(-2.8f, 0f, 25.6f), new Vector3(0f, .9f, 28f));
            yield return Wait(.8f);
            int earned = Bill.Earned;
            Mark("atboss");
            yield return Until(() => Trolley.Tipping && Trolley.Count < TrolleyRoom - 4, 60f, "boss: the client tips it out");
            yield return Snap("trolley_boss");
            yield return Until(() => Bill.Earned == earned + worth, 12f, "boss: the intake took everything, $" + worth);
            if (failed) Step("  it took $" + (Bill.Earned - earned) + ", left are " + string.Join(", ", Spawned<OreItem>().Where(o => o.Value > 0).Select(o => Text(o.transform.position - Room))));
            yield return SameTrolley("empty", 0);

            // ---------- a lost game ----------
            yield return FillTrolley(4);
            Check(Bill.Earned < Bill.Target, "lost: the quota is not met");
            Line.Order(0);
            yield return Until(() => Day.Phase == DayPhase.GameOver, NightOver, "lost: the crew slept without paying");
            yield return Until(() => Day.Phase == DayPhase.Lobby && GameServices.Night.Part == NightPart.None, 90f, "lost: a new game runs");
            yield return Wait(2f);
            Check(Trolley && FromHome(Trolley) < .2f, "lost: it stands at its place");
            yield return SameTrolley("again", 0);
        }

        // ---------- the client ----------

        private IEnumerator TrolleyClient()
        {
            Devices();
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2 && Bill != null && Trolley, 30f, "the client stands in the lobby and sees the trolley");
            if (failed) yield break;
            yield return SameTrolley("new", 0);
            yield return SameTrolley("full", TrolleyRoom);
            if (failed) yield break;

            // ---------- running ----------
            yield return Grab();
            var cart = Trolley;
            yield return Seize(cart);
            if (failed) yield break;
            // From its place over the open floor towards the lift.
            GameServices.LocalBody.LookAt(150f, 0f);
            yield return Wait(.5f);
            yield return Snap("trolley_first_person");
            GameServices.LocalBody.LookAt(150f, 25f);
            yield return Wait(.3f);
            yield return Snap("trolley_first_person_down");
            GameServices.LocalBody.LookAt(150f, 0f);
            var from = Self.position;
            InputSystem.QueueStateEvent(keys, new KeyboardState(Key.W, Key.LeftShift));
            yield return Wait(1f);
            float fast = Flat(Self.position, from);
            InputSystem.QueueStateEvent(keys, new KeyboardState());
            yield return Wait(.5f);
            Check(fast > 3.2f, "run: one second with W and Shift brought it " + fast.ToString("0.0", Plain) + " m");
            Check(Mathf.Abs(Flat(cart.transform.position, Self.position) - Cart.Ahead) < .1f, "run: it is still in front of the hands");

            // ---------- tipping ----------
            HoldLeft(true);
            yield return Until(() => cart.Count == TrolleyRoom - 3, 4f, "tip: with the left button held down ore falls out");
            yield return Snap("trolley_tipping");
            yield return Until(() => cart.Count == 0, 9f, "tip: it is empty");
            HoldLeft(false);
            yield return Until(() => !cart.Tipping, 3f, "tip: let go, it stands on its wheels");
            Check(Hands(Self).Cart == cart, "tip: the trolley stays in the hands");
            yield return Wait(1.2f);
            Drop();
            yield return Until(() => !cart.IsCarried, 3f, "tip: the client lets go of it");
            yield return SameTrolley("tipped", 0);
            Self.GetComponent<PlayerInteractor>().GripLocked = false;
            yield return SameTrolley("home", TrolleyRoom);

            // ---------- the boss ----------
            yield return Until(() => Marked("host", "atboss"), 90f, "boss: the trolley is down there");
            if (failed) yield break;
            yield return Grab();
            yield return Seize(cart);
            if (failed) yield break;
            GameServices.LocalBody.LookAt(0f, 0f);
            Walk(true);
            yield return Wait(2.5f);
            Walk(false);
            yield return Wait(.3f);
            Step("boss: it stands at " + Text(cart.transform.position - Room));
            HoldLeft(true);
            yield return Until(() => cart.Count == 0, 9f, "boss: it is empty");
            HoldLeft(false);
            yield return Wait(.6f);
            Drop();
            yield return SameTrolley("empty", 0);
            Self.GetComponent<PlayerInteractor>().GripLocked = false;
            yield return SameTrolley("again", 0);
        }
    }
}
