using System.Collections;
using System.Linq;
using MineYourBusiness.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace MineYourBusiness.Core
{
    // The hands test of NetSmoke: holding, throwing and the tool slots, with the buttons of a simulated mouse and keyboard.
    //     -netsmoke host|client -hands [-port <n>] [-out <folder>] [-film <folder>]
    // The client picks ore up with the right button and lets go, throws a light and a heavy piece with a short and a
    // long Q, puts a beer and a rattle into its slots and draws them again, drinks, throws both away and dies with a
    // full slot. After every step the host has to see the same things in the client's hands and slots.
    // Then the same hands meet the rest of the game: other keys chosen in the settings, a seat at the piano, and a
    // hard hit that throws the player over with a thing in the hand.
    public sealed partial class NetSmoke
    {
        private const float LightKg = 2f, HeavyKg = 30f;
        private bool handsRun;
        private int handSteps;

        private static PlayerInteractor Fingers => Self.GetComponent<PlayerInteractor>();
        private static string Prompt => Part<string>(Fingers, "prompt") ?? "-";

        // What a player has in the hands and in the slots, the same line on both machines.
        private static string HandsOf(PlayerCarry carry)
        {
            string line = "slot " + (carry.ActiveSlot + 1) + " held " + (carry.Holding ? carry.Held.NetworkObjectId.ToString() :
                              carry.Prop && !carry.PickaxeOut ? carry.Prop.NetworkObjectId.ToString() : "-") +
                          " tool " + (carry.Lure ? carry.Lure.NetworkObjectId.ToString() : carry.PickaxeOut ? "pickaxe" : "-") + " slots";
            for (int i = 0; i < PlayerCarry.SlotCount; i++)
                line += carry.IsBuiltIn(i) ? " pickaxe" : carry.InSlot(i) is { } item ? " " + item.NetworkObject.NetworkObjectId : " -";
            if (carry.Left != null) line += " left " + carry.Left.NetworkObject.NetworkObjectId;
            return line;
        }

        // The buttons that are down from now on.
        private void Buttons(bool right, bool left = false, params Key[] down)
        {
            var state = new MouseState { position = pointer };
            if (right) state = state.WithButton(MouseButton.Right);
            if (left) state = state.WithButton(MouseButton.Left);
            InputSystem.QueueStateEvent(mouse, state);
            InputSystem.QueueStateEvent(keys, new KeyboardState(down));
        }

        private IEnumerator Number(Key key, bool right = false)
        {
            Pressed(key.ToString().Replace("Digit", ""));
            Buttons(right, false, key);
            yield return Wait(.1f);
            Buttons(right);
            yield return Wait(.6f);
        }

        // Presses the right button on a thing in front of the player and keeps it down.
        private IEnumerator Seize(NetworkObject thing, string offer)
        {
            // Not from the side the thing was thrown to, so the way ahead stays free.
            var to = Vector3.ProjectOnPlane(thing.transform.position - throwFrom, Vector3.up);
            var stand = thing.transform.position - (to.sqrMagnitude > .5f ? to.normalized : throwWay) * 1.15f;
            Stand(stand, thing.transform.position);
            yield return Wait(.3f);
            yield return Grab();
            LookAt(thing.transform.position);
            yield return Wait(.5f);
            Check(Prompt == offer && Part<string>(Fingers, "key") == "RMB", "hands: the hint says \"" + Prompt + "\" (expected \"" + offer + "\")");
            Pressed("RMB");
            Buttons(true);
            yield return Until(() => HasInHand(thing), 3f, "hands: the client holds it");
            yield return Wait(.7f);
            Check(HasInHand(thing), "hands: it stays in the hand while the button is down");
        }

        // A thing with a body to be seen. The shards it breaks into are always there, but draw nothing until then.
        private static bool Visible(NetworkObject thing) =>
            thing && thing.GetComponentsInChildren<Renderer>().Any(r => r.enabled && r is not ParticleSystemRenderer);

        private static bool HasInHand(NetworkObject thing)
        {
            var carry = Hands(Self);
            return thing && carry.Right != null && carry.Right.NetworkObject == thing;
        }

        // Back at the start with a level view, Q for so long, and how far the thing lies then.
        private IEnumerator Toss(NetworkObject thing, float seconds, System.Action<float> far)
        {
            Stand(throwFrom, throwFrom + throwWay);
            yield return Wait(.4f);
            GameServices.LocalBody.LookAt(Quaternion.LookRotation(throwWay).eulerAngles.y, -8f);
            yield return Wait(.3f);
            Pressed("Q");
            Buttons(true, false, Key.Q);
            yield return Wait(seconds);
            Buttons(true);
            // A window that loses the focus lets the mouse go, and then the hands do nothing until a click: not a fault of the throw.
            if (!Application.isBatchMode && Cursor.lockState != CursorLockMode.Locked) Step("throw: this window lost the mouse, in front " + Application.isFocused);
            yield return Until(() => !HasInHand(thing), 2f, "throw: it left the hand");
            Buttons(false);
            var ore = thing.GetComponent<OreItem>();
            yield return Until(() => ore.CanPickUp || ore.Broken, 6f, "throw: it lies on the floor");
            yield return Wait(.6f);
            far(Flat(thing.transform.position, throwFrom));
        }

        // The host looks at the same hands.
        private IEnumerator SameHands(string what)
        {
            yield return Wait(.3f);
            string mine = HandsOf(Hands(Self));
            Write("HANDS " + handSteps + " " + what.Replace(' ', '_') + " " + mine);
            int step = handSteps++;
            yield return Until(() => Read("host", "SEEN " + step) != null, 8f, "hands: the host looked too (" + what + ")");
            Check(Read("host", "SEEN " + step) == mine, "hands " + what + ": both machines see " + mine + " (host: " + Read("host", "SEEN " + step) + ")");
        }

        private Vector3 throwFrom, throwWay;

        // Open floor of the lobby around the square: the longest free way at the height of the chest.
        private void FindRange()
        {
            float best = 0f;
            throwFrom = Floor(OreOnSquare);
            for (int i = 0; i < 24; i++)
            {
                var way = Quaternion.AngleAxis(i * 15f, Vector3.up) * Vector3.forward;
                float free = Physics.SphereCast(throwFrom + Vector3.up * 1.2f, .5f, way, out var hit, 30f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? hit.distance : 30f;
                if (free <= best) continue;
                best = free;
                throwWay = way;
            }
            Step("hands: throwing range of " + best.ToString("0.0", Plain) + " m from " + Text(throwFrom));
        }

        // ---------- the host ----------

        private IEnumerator HandsHost()
        {
            Devices();
            if (film != null) StartFilm();
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && TheShop && AllGoods.Count == ShelfGoods, 90f, "the host sees 2 players and the shop");
            if (failed) yield break;
            FindRange();
            var side = Vector3.Cross(Vector3.up, throwWay);
            LayOre("light", "Iron", LightKg, throwFrom - throwWay * 1.5f + side * 1.2f);
            LayOre("heavy", "Iron", HeavyKg, throwFrom - throwWay * 1.5f - side * 1.2f);
            LayGoods("beer", Beer, throwFrom - throwWay * 3f + side);
            LayGoods("rattle", Rattle, throwFrom - throwWay * 3f - side);
            LayGoods("second", Beer, throwFrom - throwWay * 3f);
            // Beside the range, where the film sees the client and the thrown things.
            Stand(throwFrom + side * 4.5f + throwWay * 2f, throwFrom);
            yield return Wait(1.5f);
            Mark("laid");
            caption = "The other player";
            Roll();
            System.Func<Vector3> client = () => Other() != null ? Other().Body.position + Vector3.up * 1.1f + throwWay : throwFrom;
            for (int step = 0; !Marked("client", "handsdone") && !failed;)
            {
                yield return Gaze(client, () => Read("client", "HANDS " + step) != null || Marked("client", "handsdone"), 60f);
                string line = Read("client", "HANDS " + step);
                if (line == null) break;
                // Give the last change the time to arrive, but no more.
                string theirs = line.Substring(line.IndexOf(' ') + 1), seen = null;
                for (float t = 0f; t < 1.5f && seen != theirs; t += .1f)
                {
                    seen = HandsOf(Hands(Other().Body));
                    if (seen != theirs) yield return Wait(.1f);
                }
                Write("SEEN " + step + " " + seen);
                step++;
            }
            Cut();
            Check(Marked("client", "handsdone"), "hands: the client is through");
            if (failed) yield break;
            Other().ServerKill(DeathCause.Other);
            yield return Wait(.8f);
            var hands = Hands(Other().Body);
            var beer = Ore("second");
            Check(HandsOf(hands) == "slot 2 held - tool - slots pickaxe - -" && beer && !beer.GetComponent<NoiseLure>().IsCarried,
                "death: the slots are empty except for the pickaxe, the beer fell down (" + HandsOf(hands) + ")");
            Mark("killed");
            yield return Wait(2f);
        }

        private void LayOre(string label, string name, float kg, Vector3 at)
        {
            var catalog = OreCatalog.Main;
            var ore = Instantiate(OrePrefab(), Floor(at) + Vector3.up * .4f, Quaternion.identity).GetComponent<OreItem>();
            ore.ServerSetup(Enumerable.Range(1, 25).First(i => catalog.Get(i).name == name), kg, 7);
            ore.NetworkObject.Spawn();
            Write("ORE " + label + " " + ore.NetworkObjectId);
        }

        private void LayGoods(string label, int kind, Vector3 at)
        {
            var prefab = NetworkManager.Singleton.NetworkConfig.Prefabs.Prefabs.First(p => p.Prefab && p.Prefab.GetComponent<NoiseLure>()).Prefab;
            var goods = Instantiate(prefab, at, Quaternion.identity).GetComponent<NoiseLure>();
            goods.ServerSetup(kind, true);
            goods.NetworkObject.Spawn();
            goods.ServerPlace(Floor(at) - Vector3.up * .05f, Quaternion.identity);
            Write("ORE " + label + " " + goods.NetworkObjectId);
        }

        // ---------- the client ----------

        private IEnumerator HandsClient()
        {
            Devices();
            if (film != null) StartFilm();
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => Marked("host", "laid") && InLobby(), 60f, "hands: the host has laid everything out");
            if (failed) yield break;
            FindRange();
            NetworkObject light = Ore("light"), heavy = Ore("heavy"), beer = Ore("beer"), rattle = Ore("rattle"), second = Ore("second");
            Check(light && heavy && beer && rattle && second, "hands: the client knows all five things");
            if (!light || !heavy || !beer || !rattle || !second) yield break;
            var carry = Hands(Self);
            yield return SameHands("at the start");
            Check(carry.PickaxeOut, "hands: the pickaxe is out at the start");

            // ---------- hold and let go ----------
            caption = "Hold the right button to carry, let go to drop";
            var cargo = light.GetComponent<ICargo>();
            int worth = cargo.Value;
            yield return Seize(light, "Pick up ore");
            yield return SameHands("ore in the hand");
            yield return Number(Key.Digit2, true);
            Check(HasInHand(light) && carry.HasFreeSlot && carry.ActiveSlot == 0, "hands: ore does not go into a slot");
            Buttons(false);
            yield return Until(() => !cargo.IsCarried, 1f, "hands: letting go drops it");
            yield return Until(() => light.GetComponent<OreItem>().CanPickUp, 3f, "hands: it lies on the floor");
            Check(cargo.Value == worth, "hands: the drop costs nothing ($" + worth + ", now $" + cargo.Value + ")");
            Check(Flat(light.transform.position, Self.position) < 2f, "hands: it lies at the feet, " + Flat(light.transform.position, Self.position).ToString("0.00", Plain) + " m away");
            yield return SameHands("dropped");

            // ---------- throw ----------
            caption = "Hold Q to wind up a throw";
            float near = 0f, far = 0f, slow = 0f;
            yield return Seize(light, "Pick up ore");
            yield return Toss(light, .1f, d => near = d);
            yield return Seize(light, "Pick up ore");
            yield return Toss(light, 1.35f, d => far = d);
            caption = "Heavy ore does not fly far";
            yield return Seize(heavy, "Pick up ore");
            yield return Toss(heavy, 1.35f, d => slow = d);
            Check(far > near + 2f, "throw: a long Q throws farther, " + far.ToString("0.0", Plain) + " m against " + near.ToString("0.0", Plain) + " m");
            Check(slow < far - 1.5f, "throw: " + HeavyKg + " kg fly less far than " + LightKg + " kg, " + slow.ToString("0.0", Plain) + " m");
            yield return SameHands("after the throws");
            if (failed) yield break;

            // ---------- slots ----------
            caption = "Take a tool and press 1, 2 or 3 to keep it";
            var drink = beer.GetComponent<NoiseLure>();
            yield return Seize(beer, "Pick up beer");
            yield return Number(Key.Digit2, true);
            Buttons(false);
            yield return Wait(.8f);
            Check(HasInHand(beer) && carry.SlotOf(drink) == 1 && carry.ActiveSlot == 1, "slots: the beer is in slot 2 and stays out without the button");
            yield return SameHands("beer in slot 2");
            yield return Number(Key.Digit1);
            Check(carry.PickaxeOut && drink.IsCarried && !Visible(beer), "slots: 1 draws the pickaxe, the beer is put away and out of sight");
            yield return SameHands("pickaxe drawn");
            yield return Seize(rattle, "Take rattle");
            yield return Number(Key.Digit3, true);
            Buttons(false);
            yield return Wait(.6f);
            yield return SameHands("rattle in slot 3");
            Check(!carry.HasFreeSlot, "slots: all three are full");
            Check(Visible(rattle), "slots: the rattle in the hand is to be seen");
            yield return Number(Key.Digit2);
            Check(HasInHand(beer), "slots: 2 draws the beer again");
            Check(!Visible(rattle), "slots: the rattle is put away and out of sight");
            yield return SameHands("beer drawn again");
            caption = "The slot tool makes room for what the hand picks up";
            yield return Seize(light, "Pick up ore");
            Check(!carry.Lure, "slots: the beer makes room for the ore");
            yield return SameHands("ore while a tool is drawn");
            Buttons(false);
            yield return Until(() => HasInHand(beer), 2f, "slots: after the ore the beer is back in the hand");
            yield return SameHands("beer back");

            caption = "Left button drinks";
            Pressed("LMB");
            Buttons(false, true);
            yield return Wait(.1f);
            Buttons(false);
            yield return Until(() => drink.Empty, 3f, "slots: the left button drinks");
            yield return Until(() => !Self.GetComponent<PlayerHealth>().Drinking, 8f, "slots: the beer is finished");
            caption = "Thrown tools leave their slot";
            yield return ThrowTool(beer);
            yield return SameHands("glass thrown");
            yield return Number(Key.Digit3);
            yield return ThrowTool(rattle);
            Check(carry.HasFreeSlot, "slots: the thrown things left their slots");
            yield return SameHands("rattle thrown");
            Check(!carry.PickaxeOut && !carry.Occupied, "slots: an empty slot means empty hands");
            yield return Seize(second, "Pick up beer");
            yield return Number(Key.Digit2, true);
            Buttons(false);
            yield return Wait(.6f);
            yield return SameHands("second beer");
            caption = "";
            yield return OtherKeys(second);
            yield return AtThePiano();
            yield return KnockedOver(light, second);
            Mark("handsdone");
            yield return Until(() => Marked("host", "killed"), 15f, "death: the client died");
            Check(!carry.Occupied && carry.HasFreeSlot, "death: nothing is left in the hand");
        }

        // Keys chosen in the settings work for the slots and the throw, the old ones do not. Nothing is saved.
        private IEnumerator OtherKeys(NetworkObject tool)
        {
            var carry = Hands(Self);
            var actions = new[] { Key.Digit1, Key.Digit2, Key.Q };
            var back = actions.Select(CaveTest.Binds.Of).ToArray();
            CaveTest.Binds.Set(Key.Digit1, Key.J);
            CaveTest.Binds.Set(Key.Digit2, Key.K);
            CaveTest.Binds.Set(Key.Q, Key.L);
            yield return Wait(.3f);
            yield return Number(Key.Digit1);
            Check(carry.ActiveSlot == 1, "keys: the old slot key does nothing any more");
            yield return Number(Key.J);
            Check(carry.PickaxeOut, "keys: the chosen key draws slot 1");
            yield return Number(Key.K);
            Check(HasInHand(tool), "keys: the chosen key draws slot 2");
            Buttons(false, false, Key.Q);
            yield return Wait(.7f);
            Buttons(false);
            yield return Wait(.6f);
            Check(HasInHand(tool), "keys: the old throw key does nothing any more");

            // What RESET THIS PAGE does to the keys, without saving it.
            CaveTest.Binds.Reset();
            yield return Wait(.3f);
            yield return Number(Key.Digit1);
            Check(carry.PickaxeOut, "keys: after the reset 1 draws slot 1 again");
            yield return Number(Key.Digit2);
            Check(HasInHand(tool), "keys: after the reset 2 draws slot 2 again");
            for (int i = 0; i < actions.Length; i++) CaveTest.Binds.Set(actions[i], back[i]);
            yield return Wait(.3f);
            yield return SameHands("other keys");
        }

        // At the piano the keys belong to the piano: nothing is thrown, dropped or drawn, also not on standing up.
        private IEnumerator AtThePiano()
        {
            if (!CaveTest.Parlor.Placed)
            {
                Step("piano: the bar is empty for now, nothing to test");
                yield break;
            }
            var parlor = FindFirstObjectByType<CaveTest.Parlor>();
            Check(parlor && parlor.piano, "piano: it stands in the lobby");
            if (!parlor || !parlor.piano) yield break;
            string before = HandsOf(Hands(Self));
            GameServices.LocalBody.Teleport(new Vector3(29.9f, .1f, 2.95f), 0f);
            yield return Wait(.4f);
            LookAt(new Vector3(31.2f, .9f, 3.4f));
            yield return Wait(.4f);
            yield return Tap(Key.E);
            yield return Until(() => parlor.Busy, 2f, "piano: E sits the player down");
            yield return Wait(.8f);
            yield return Number(Key.Digit1);
            Buttons(true, false, Key.Q);
            yield return Wait(.6f);
            Buttons(false);
            yield return Wait(.5f);
            Check(HandsOf(Hands(Self)) == before, "piano: the hands hold the same things (" + HandsOf(Hands(Self)) + ")");
            Buttons(false, false, Key.Q);
            yield return Wait(.2f);
            parlor.Leave();
            yield return Until(() => !parlor.Busy, 3f, "piano: the player stands up");
            yield return Wait(.4f);
            Buttons(false);
            yield return Wait(.6f);
            Check(HandsOf(Hands(Self)) == before, "piano: a key still held on standing up throws nothing");
            yield return SameHands("after the piano");
        }

        // A drink in the hand is drawn by the arms before the eyes, and the thing itself is hidden.
        private static bool MugInView()
        {
            var arms = Part<Transform>(Part<FirstPersonRig>(Self.GetComponent<PlayerLook>(), "firstPerson"), "handSpace");
            var mug = arms ? arms.Find("Beer mug") : null;
            return mug && mug.gameObject.activeInHierarchy && mug.GetComponentsInChildren<Renderer>().Any(r => r.enabled);
        }

        // A hard hit: the ore falls out of the hand, the tool stays in its slot, and the player gets up again.
        private IEnumerator KnockedOver(NetworkObject ore, NetworkObject tool)
        {
            var carry = Hands(Self);
            var cargo = ore.GetComponent<ICargo>();
            Check(HasInHand(tool) && MugInView(), "fall: before the hit the beer is in the hand and to be seen");
            yield return Seize(ore, "Pick up ore");
            Check(!MugInView(), "fall: the beer is out of sight while the hand carries");
            GameServices.LocalBody.Struck(throwWay * 4f + Vector3.up * 3f, null);
            yield return Until(() => GameServices.LocalBody.Down, 2f, "fall: the hit throws the client over");
            yield return Wait(.5f);
            Check(!cargo.IsCarried && !carry.Holding, "fall: the ore fell out of the hand");
            yield return Until(() => !GameServices.LocalBody.Down, 15f, "fall: the client stands up again");
            Check(SelfAlive, "fall: the client is alive");
            Check(!cargo.IsCarried, "fall: a button still held does not take the ore back");
            Buttons(false);
            yield return Wait(1f);
            Check(carry.SlotOf(tool.GetComponent<NoiseLure>()) == 1, "fall: the tool is still in slot 2");
            yield return SameHands("after the fall");
            yield return Number(Key.Digit1);
            yield return Number(Key.Digit2);
            Check(HasInHand(tool) && MugInView(), "fall: 2 draws the beer again and it is to be seen");
            yield return SameHands("tool after the fall");
        }

        private IEnumerator ThrowTool(NetworkObject thing)
        {
            Stand(throwFrom, throwFrom + throwWay);
            yield return Wait(.4f);
            Pressed("Q");
            Buttons(false, false, Key.Q);
            yield return Wait(.7f);
            Buttons(false);
            yield return Until(() => !HasInHand(thing), 2f, "slots: Q throws the tool");
            yield return Wait(1f);
        }
    }
}
