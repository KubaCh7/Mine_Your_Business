using System.Collections;
using System.Linq;
using MineYourBusiness.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MineYourBusiness.Core
{
    // The ore backpack test of NetSmoke.
    //     -netsmoke host|client -pack -nomonster -shift 130 [-shots <folder>]
    // Nobody gets a backpack in the lobby. In the mine both take one from the hooks in the train, the client with E.
    // The client takes it off with G, sets it down with Q and drops an ore into it by hand, the host throws nine more at
    // it, and an eleventh stays outside. One comes out by hand, G puts it on, and the host dies in the moving train with
    // another backpack. At home the client pours everything out with the left button, and dies with ore on its back.
    public sealed partial class NetSmoke
    {
        private bool packRun;
        private const float PackKg = 3f;

        private static string PackSays(Backpack pack) => pack ? pack.Load + " " + pack.WeightKg.ToString("0.0", Plain) + " $" + pack.Value + " " + (!pack.IsCarried ? "floor" : pack.Worn ? "back" : "hands") : "none";
        // Without cash, e.g. the stack on the counter of the shop.
        private static int OresOnNetwork => Spawned<OreItem>().Count(o => !o.Broken && o.Amount == 0);
        private static int OreWorth => Spawned<OreItem>().Sum(o => o.Value) + Spawned<Backpack>().Sum(p => p.Value);

        // One frame of the real interactor with these keys.
        private static string HandDoes(HandInput keys)
        {
            var interactor = Self.GetComponent<PlayerInteractor>();
            interactor.TickOwner(true, keys);
            return Part<string>(interactor, "prompt") ?? "-";
        }

        // Both machines name the same backpack.
        private IEnumerator SamePack(string what, Backpack pack)
        {
            if (Host)
            {
                yield return Until(() => Read("client", "PACK " + what) != null, 90f, "pack " + what + ": the client has looked at it");
                if (failed) yield break;
                string theirs = Read("client", "PACK " + what);
                yield return Until(() => PackSays(pack) == theirs, 3f, "pack " + what + ": both machines say " + theirs);
                Mark("same " + what);
                yield break;
            }
            Write("PACK " + what + " " + PackSays(pack));
            yield return Until(() => Marked("host", "same " + what), 60f, "pack " + what + ": the host sees the same, " + PackSays(pack));
        }

        // ---------- the host ----------

        private IEnumerator PackHost()
        {
            Devices();
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(() => InLobby() && Players == 2 && Bill != null, 90f, "the host sees 2 players");
            if (failed) yield break;
            yield return Until(() => Marked("client", "refused"), 60f, "pack: the client asked for one in the lobby");
            Check(Backpacks.Hanging == Backpacks.Hooks && Spawned<Backpack>().Count == 0, "pack: nobody gets one in the lobby");

            Line.Order(0);
            yield return Until(() => Stage(TrainStage.Boarding, true), Line.WaitSeconds + 10f, "the train stands at the platform");
            if (failed) yield break;
            yield return Wait(1f);
            Seat(HostSeat);
            Mark("board");
            yield return CartTripOut(1);
            if (failed) yield break;

            // ---------- in the mine ----------
            Backpacks.Mine.TakeBackpack();
            yield return Until(() => Hands(Self).Pack, 3f, "pack: the host has one on the back");
            Hands(Self).ServerSwapPack(null);
            yield return Wait(.6f);
            Check(Hands(Self).HeldPack && !Hands(Self).Pack, "pack: and now in the hands");
            Hands(Self).ServerSwapPack(null);
            Mark("mine");
            yield return Until(() => Hands(Other().Body).Pack, 60f, "pack: the client has one");
            if (failed) yield break;
            var pack = Hands(Other().Body).Pack;
            Check(Backpacks.Hanging == Backpacks.Hooks - 2, "pack: " + Backpacks.Hanging + " still hang on the hooks");
            yield return SamePack("new", pack);
            LookTo(Other().Body.position + Vector3.up * 1.2f);
            yield return Wait(.4f);
            yield return Snap("pack_worn");
            yield return SamePack("down", pack);
            Check(Mathf.Abs(TrainFloor.InverseTransformPoint(pack.transform.position).y - 1.07f) < .1f, "down: it stands on the floor of the train at " + Text(TrainFloor.InverseTransformPoint(pack.transform.position)));

            var first = PutOre(GoldType, PackKg, pack.transform.position + TrainFloor.right * 1.1f + Vector3.up * .4f);
            yield return Wait(1.2f);
            Write("FIRST " + first.NetworkObjectId);
            yield return SamePack("one", pack);
            // Nine fall in from above, a little beside the middle, the biggest wider than the hole.
            int worth = pack.Value;
            for (int i = 0; i < 9; i++)
            {
                var ore = PutOre(GoldType, i == 0 ? 20f : PackKg, pack.transform.position + Vector3.up * 1.15f + new Vector3(i % 3 - 1, 0f, i / 3 - 1) * .07f).GetComponent<OreItem>();
                worth += ore.Value;
                int want = i + 2;
                yield return Until(() => pack.Count == want, 3f, "in: ore " + want + " fell into it");
            }
            Check(pack.Value == worth && OresOnNetwork == 0, "in: all are inside and nothing lost its worth ($" + pack.Value + ")");
            yield return Until(() => Marked("client", "ten_seen"), 20f, "in: the client has read the hint");
            var eleventh = PutOre(GoldType, 1f, pack.transform.position + Vector3.up * 1.1f).GetComponent<OreItem>();
            worth += eleventh.Value;
            yield return Wait(2f);
            Check(pack.Count == pack.Room && eleventh && eleventh.IsSpawned, "in: the eleventh stays outside");
            yield return Snap("pack_full");
            // It lies on top, and the right button of the client would take it instead of one from the inside.
            eleventh.ServerTeleport(pack.transform.position + TrainFloor.right * 1.1f + Vector3.up * .3f);
            yield return Wait(.6f);
            yield return SamePack("full", pack);
            yield return SamePack("back", pack);
            Check(Mathf.Abs(Hands(Other().Body).LoadKg - pack.WeightKg) < .01f && pack.WeightKg > 40f, "back: it weighs on the client, " + pack.WeightKg.ToString("0", Plain) + " kg");
            // The small one goes along in the backpack of the host.
            Hands(Self).ServerSwapPack(null);
            yield return Wait(.3f);
            var own = Hands(Self).HeldPack;
            Hands(Self).ServerSetPackDown();
            yield return Wait(.8f);
            Check(own && !own.IsCarried && own.ServerLoad(eleventh), "back: the host has the small one in its own backpack");
            Hands(Self).ServerSwapPack(own);
            Hands(Self).ServerSwapPack(null);
            yield return Wait(.3f);
            Check(Hands(Self).Pack == own && own.Count == 1, "back: and wears it");
            Mark("ride");

            // ---------- the way home ----------
            yield return Until(() => Stage(TrainStage.Leaving, false), 200f, "the train leaves for home");
            if (failed) yield break;
            yield return Wait(1f);
            Self.GetComponent<PlayerHealth>().ServerKill(DeathCause.Other);
            yield return Wait(.5f);
            Check(own && !own.IsCarried && !Hands(Self).Pack, "ride: the dead host has lost its backpack in the moving train");
            yield return CartTripHome(1);
            if (failed) yield break;
            Check(own && own.IsSpawned && own.Count == 1 && GameServices.World.InTrain(own.transform.position) && Shown(own.NetworkObject), "home: it came along in the train with its ore");
            Check(pack && pack.Count == 10 && pack.Worn, "home: the client still wears the full one");
            Check(OreWorth == worth, "home: everything is worth the same ($" + OreWorth + ")");
            yield return Until(() => Bill.Stash == worth, 3f, "home: the board counts what is in the backpacks ($" + Bill.Stash + ")");
            FindRange();
            Stand(throwFrom + throwWay * 4f, throwFrom);
            LookTo(throwFrom + Vector3.up);
            Mark("home");

            // ---------- poured out ----------
            yield return Until(() => pack.Pouring, 40f, "pour: the client tips it over");
            yield return Wait(1.6f);
            yield return Snap("pack_pouring");
            yield return Until(() => Marked("client", "poured"), 30f, "pour: the client is through");
            Check(pack.Count == 0 && OresOnNetwork == 10, "pour: all ten ores are back in the world");
            Check(OreWorth == worth, "pour: nothing broke on the way out ($" + OreWorth + ")");
            yield return SamePack("empty", pack);
            foreach (var ore in Spawned<OreItem>().Where(o => o.Amount == 0).Take(3).ToList())
            {
                ore.ServerTeleport(pack.transform.position + Vector3.up * 1.1f);
                yield return Wait(.8f);
            }
            Check(pack.Count == 3, "death: three ores are in it again");
            Hands(Other().Body).ServerSwapPack(pack);
            Hands(Other().Body).ServerSwapPack(null);
            yield return Wait(.5f);
            Check(pack.Worn && pack.IsCarried, "death: the client wears it");
            Other().ServerKill(DeathCause.Other);
            yield return Wait(2f);
            Check(pack && !pack.IsCarried && pack.Count == 3 && Flat(pack.transform.position, Other().Body.position) < 3f, "death: it stands beside the body with its ore");
            yield return Snap("pack_left_behind");
            GameEvents.RaiseRunStarted();
            yield return Wait(.5f);
            Check(Spawned<Backpack>().Count == 0 && Backpacks.Hanging == Backpacks.Hooks, "a new run takes the backpacks away");
            Mark("newrun");
            yield return Until(() => Marked("client", "gone"), 10f, "the client looked");
            Step("the host quits now");
        }

        // ---------- the client ----------

        private IEnumerator PackClient()
        {
            Devices();
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2 && Bill != null && Backpacks.Mine != null, 30f, "the client stands in the lobby");
            if (failed) yield break;
            Backpacks.Mine.TakeBackpack();
            yield return Wait(1f);
            Check(!Hands(Self).Pack, "pack: the host gives none in the lobby");
            Mark("refused");
            yield return Until(() => Marked("host", "board"), 90f, "the train is here");
            if (failed) yield break;
            Check(Seat(ClientSeat), "the client is in the train");
            yield return CartTripOut(1);
            if (failed) yield break;
            yield return Until(() => Marked("host", "mine"), 20f, "pack: the host has its own");

            // ---------- the hooks ----------
            var train = FindFirstObjectByType<CaveTest.Train>();
            var seat = TrainFloor.InverseTransformPoint(train.PackHooks);
            Seat(new Vector3(seat.x, 1.13f, -.3f));
            yield return Wait(.3f);
            LookTo(train.PackHooks);
            yield return Wait(.5f);
            yield return Snap("pack_hooks");
            Check(GameServices.LocalBody.UseTaken, "hooks: the train offers a backpack");
            yield return Grab();
            yield return Tap(Key.E);
            yield return Until(() => Hands(Self).Pack, 3f, "hooks: E took one, it is on the back");
            if (failed) yield break;
            var pack = Hands(Self).Pack;
            yield return Wait(.5f);
            Check(!GameServices.LocalBody.UseTaken, "hooks: there is no second one for the same player");
            yield return SamePack("new", pack);

            // ---------- hands and floor, with the real keys ----------
            Seat(ClientSeat);
            GameServices.LocalBody.LookAt(TrainFloor.eulerAngles.y + 90f, 10f);
            yield return Wait(.5f);
            yield return Tap(Key.G);
            yield return Until(() => Hands(Self).HeldPack == pack, 3f, "down: G takes it into the hands");
            yield return Wait(1f);
            Check(Hands(Self).HeldPack == pack, "down: it stays there without a button");
            string says = HandDoes(default);
            Check(says == "Put down  /  G: Put on", "down: the hint says \"" + says + "\"");
            yield return Snap("pack_in_hands");
            yield return Tap(Key.Q);
            yield return Until(() => !pack.IsCarried, 3f, "down: Q sets it down");
            yield return Wait(1f);
            LookTo(pack.transform.position + Vector3.up * .45f);
            yield return Wait(.4f);
            yield return Snap("pack_on_floor");
            yield return SamePack("down", pack);

            // ---------- by hand ----------
            yield return Until(() => Read("host", "FIRST") != null, 20f, "in: the host laid out an ore");
            var ore = Thing(Read("host", "FIRST"));
            Check(ore, "in: the client sees it");
            if (!ore) yield break;
            LookTo(ore.transform.position);
            yield return Wait(.5f);
            Self.GetComponent<PlayerInteractor>().GripLocked = true;
            HandDoes(new HandInput { Grab = true, Grip = true });
            yield return Until(() => HasInHand(ore), 3f, "in: the client holds the ore");
            LookTo(pack.transform.position + Vector3.up * .45f);
            yield return Wait(.5f);
            says = HandDoes(new HandInput { Grip = true });
            Check(says == "Let go to drop it in  0/10", "in: over the backpack the hint says \"" + says + "\"");
            Self.GetComponent<PlayerInteractor>().GripLocked = false;
            yield return Until(() => pack.Count == 1 && !Hands(Self).Holding, 3f, "in: it fell into the backpack");
            yield return Wait(.5f);
            yield return SamePack("one", pack);
            yield return Until(() => pack.Count == 10, 40f, "in: the client sees all ten");
            yield return Wait(.5f);
            says = HandDoes(default);
            Check(says == "Pick up backpack  /  RMB: Take ore out  10/10", "in: the hint says \"" + says + "\"");
            yield return Snap("pack_full_client");
            Mark("ten_seen");
            yield return Wait(3f);
            yield return SamePack("full", pack);

            // One out by hand and back in, then onto the back.
            Self.GetComponent<PlayerInteractor>().GripLocked = true;
            HandDoes(new HandInput { Grab = true, Grip = true });
            yield return Until(() => Hands(Self).Holding && pack.Count == 9, 3f, "out: the right button takes one out");
            yield return Wait(.5f);
            Self.GetComponent<PlayerInteractor>().GripLocked = false;
            yield return Until(() => !Hands(Self).Holding && pack.Count == 10, 3f, "out: and it falls in again");
            yield return Wait(.5f);
            yield return Tap(Key.G);
            yield return Until(() => Hands(Self).HeldPack == pack, 3f, "back: G picks it up");
            yield return Wait(.4f);
            yield return Tap(Key.G);
            yield return Until(() => Hands(Self).Pack == pack, 3f, "back: G puts it on");
            yield return SamePack("back", pack);
            float burden = Self.GetComponent<PlayerMovement>().Burden;
            Check(burden >= .8f && burden < .95f, "back: with " + pack.WeightKg.ToString("0", Plain) + " kg on the back it keeps " + (burden * 100f).ToString("0", Plain) + "% of its speed");
            yield return CartTripHome(1);
            if (failed) yield break;
            Check(Hands(Self).Pack == pack && pack.Count == 10, "home: the full backpack is still on the back");
            yield return Until(() => Marked("host", "home"), 20f, "home: the host has counted");

            // ---------- poured out ----------
            FindRange();
            Stand(throwFrom, throwFrom + throwWay);
            GameServices.LocalBody.LookAt(Mathf.Atan2(throwWay.x, throwWay.z) * Mathf.Rad2Deg, 20f);
            yield return Wait(.6f);
            yield return Grab();
            yield return Tap(Key.G);
            yield return Until(() => Hands(Self).HeldPack == pack, 3f, "pour: G takes it into the hands");
            yield return Wait(.5f);
            InputSystem.QueueStateEvent(mouse, new UnityEngine.InputSystem.LowLevel.MouseState { position = pointer }.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left));
            yield return Wait(1.6f);
            yield return Snap("pack_pouring_client");
            yield return Until(() => pack.Count == 0, 8f, "pour: with the left button held down it is empty");
            InputSystem.QueueStateEvent(mouse, new UnityEngine.InputSystem.LowLevel.MouseState { position = pointer });
            yield return Wait(1f);
            Check(Hands(Self).HeldPack == pack && !pack.Pouring, "pour: the backpack itself stays in the hands");
            // Aside, away from the heap.
            Stand(throwFrom - throwWay * 1.5f, throwFrom - throwWay * 4f);
            yield return Wait(.5f);
            yield return Tap(Key.Q);
            yield return Until(() => !pack.IsCarried, 3f, "pour: Q sets it down");
            yield return Wait(1f);
            Mark("poured");
            yield return SamePack("empty", pack);
            yield return Until(() => Marked("host", "newrun"), 40f, "the host has started a new run");
            yield return Wait(.5f);
            Check(Spawned<Backpack>().Count == 0 && !Hands(Self).Pack, "the backpacks are gone here too");
            Mark("gone");
        }
    }
}
