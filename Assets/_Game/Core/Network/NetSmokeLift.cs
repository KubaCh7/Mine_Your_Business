using System.Collections;
using System.Collections.Generic;
using System.Linq;
using MineYourBusiness.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MineYourBusiness.Core
{
    // The lift test of NetSmoke: nobody has a pickaxe at the start, and everything loose can be picked up.
    //     -netsmoke host|client -lift [-port <n>] [-out <folder>] [-film <folder>] [-shots <folder>]
    // The client takes a pickaxe from the lobby and keeps it in slot 1. It picks up a small thing of the lobby, puts it
    // into the left hand with F, still digs, throws it with F and Q and the pickaxe with Q alone. Then it lifts
    // something heavy and walks slower, and switches its lamp off. The host has to see the same after every step.
    public sealed partial class NetSmoke
    {
        private bool liftRun;

        private static CaveTest.Game Lobby => FindFirstObjectByType<CaveTest.Game>();
        private static LooseItem[] Pickaxes => Spawned<LooseItem>().Where(i => i.IsPickaxe && i.IsPaid).ToArray();
        private static FirstPersonRig Rig => Part<FirstPersonRig>(Self.GetComponent<PlayerLook>(), "firstPerson");

        // ---------- the host ----------

        private IEnumerator LiftHost()
        {
            Devices();
            if (film != null) StartFilm();
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(() => InLobby() && Players == 2, 90f, "the host sees 2 players");
            yield return Until(() => Pickaxes.Length == 4, 15f, "lift: four pickaxes hang in the lobby");
            if (failed) yield break;
            yield return Wait(1.5f);
            foreach (var pick in Pickaxes)
            {
                Step("lift: pickaxe " + pick.NetworkObjectId + " at " + Text(pick.transform.position));
                Check(!GameServices.World.OnLift(pick.transform.position), "lift: the pickaxe is not on the lift platform");
                bool hooked = false;
                for (int i = 0; i < CaveTest.PickaxeRack.Hooks; i++)
                {
                    CaveTest.PickaxeRack.Hook(i, out var hook, out _);
                    hooked |= Flat(hook, pick.transform.position) < .15f;
                }
                Check(hooked && pick.IsStored && pick.transform.position.y > .8f && pick.transform.up.y > .99f, "lift: the pickaxe hangs on the rack in front of the lift, the head up");
            }
            Check(Pickaxes.Length == 4, "lift: there are still four, " + Pickaxes.Length);
            FindRange();
            var side = Vector3.Cross(Vector3.up, throwWay);
            Stand(throwFrom + side * 2.6f + throwWay * 2.2f, throwFrom);
            Mark("ready");
            Roll();
            System.Func<Vector3> client = () => Other() != null ? Other().Body.position + Vector3.up * 1.1f : throwFrom;
            for (int step = 0; !Marked("client", "liftdone") && !failed;)
            {
                yield return Gaze(client, () => Read("client", "HANDS " + step) != null || Marked("client", "liftdone"), 90f);
                string line = Read("client", "HANDS " + step);
                if (line == null) break;
                string theirs = line.Substring(line.IndexOf(' ') + 1), seen = null;
                for (float t = 0f; t < 1.5f && seen != theirs; t += .1f)
                {
                    seen = LiftOf(Other().Body);
                    if (seen != theirs) yield return Wait(.1f);
                }
                yield return Wait(.4f);
                yield return Snap("lift_host_" + step.ToString("00") + "_" + line.Substring(0, line.IndexOf(' ')));
                Write("SEEN " + step + " " + seen);
                step++;
            }
            Cut();
            Check(Marked("client", "liftdone"), "lift: the client is through");
            if (failed) yield break;

            // A rock like those of the cave, on the square.
            var kind = NetworkManager.Singleton.NetworkConfig.Prefabs.Prefabs.Select(p => p.Prefab).First(p => p && p.GetComponent<IOreDeposit>() != null);
            var stone = Instantiate(kind, Floor(throwFrom + throwWay * 1.8f), Quaternion.LookRotation(-throwWay));
            stone.GetComponent<IOreDeposit>().ServerSetup(1, 6f, 4321);
            stone.GetComponent<NetworkObject>().Spawn();
            Mark("rock");
            yield return Until(() => Marked("client", "dug"), 60f, "lift: the client dug the ore out");
            if (stone) stone.GetComponent<NetworkObject>().Despawn();

            // A pickaxe that dies with its miner far away comes back to the lobby.
            var lost = Hands(Other().Body).InSlot(0) as LooseItem;
            Check(lost && lost.IsPickaxe, "lift: the client has a pickaxe in slot 1 again");
            Other().ServerKill(DeathCause.Other);
            yield return Wait(1f);
            Check(lost && !lost.IsCarried, "lift: death drops the pickaxe");
            if (lost) lost.NetworkObject.Despawn();
            yield return Wait(4f);
            Check(Pickaxes.Length == 3, "lift: a lost pickaxe does not come back by itself (" + Pickaxes.Length + " left)");
            yield return Until(() => Other().IsAlive, 4f, "lift: whoever dies in the lobby before a shift comes back after a moment");
            Mark("killed");
            yield return Wait(2f);
        }

        // The hands, and whether the lamp is on.
        private static string LiftOf(Transform body) => HandsOf(Hands(body)) + (body.GetComponent<ILamp>().LampOn ? "" : " dark");

        private IEnumerator SameLift(string what)
        {
            yield return Wait(.3f);
            string mine = LiftOf(Self);
            string name = what.Replace(' ', '_');
            yield return Snap("lift_client_" + handSteps.ToString("00") + "_" + name);
            Write("HANDS " + handSteps + " " + name + " " + mine);
            int step = handSteps++;
            yield return Until(() => Read("host", "SEEN " + step) != null, 12f, "lift: the host looked too (" + what + ")");
            Check(Read("host", "SEEN " + step) == mine, "lift " + what + ": both machines see " + mine + " (host: " + Read("host", "SEEN " + step) + ")");
        }

        // ---------- the client ----------

        private IEnumerator LiftClient()
        {
            Devices();
            if (film != null) StartFilm();
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => Marked("host", "ready") && InLobby(), 60f, "lift: the host is ready");
            if (failed) yield break;
            FindRange();
            yield return Until(() => Pickaxes.Length == 4, 5f, "lift: the client sees four pickaxes");
            if (failed) yield break;
            var carry = Hands(Self);
            var hit = 0;
            void Count(Pickaxe.ContactKind kind, Vector3 at) => hit++;
            Pickaxe.SurfaceHit += Count;

            Stand(throwFrom, throwFrom + throwWay);
            yield return Wait(1f);
            Check(!carry.PickaxeOut && !carry.HasPickaxe && !carry.Occupied && carry.Left == null, "lift: the hands and the slots are empty at the start");
            Check(Rig.RightDown && Rig.LeftDown, "lift: empty hands are out of sight");
            yield return SameLift("empty hands");

            // ---------- the pickaxe ----------
            caption = "Hold the right button to pick up a pickaxe";
            var pick = Pickaxes.OrderBy(p => Flat(p.transform.position, throwFrom)).First().NetworkObject;
            yield return SeizeAny(() => pick.transform.position, "Take pickaxe");
            yield return Until(() => HasInHand(pick), 3f, "lift: the client holds the pickaxe");
            if (failed) { Pickaxe.SurfaceHit -= Count; yield break; }
            Stand(throwFrom, throwFrom + throwWay);
            yield return Wait(.6f);
            Check(!carry.PickaxeOut && !Rig.RightDown && Rig.LeftDown, "lift: it is held in the stretched right hand only");
            yield return SameLift("pickaxe held");
            caption = "Press 1, 2 or 3 to keep it";
            yield return Number(Key.Digit1, true);
            Buttons(false);
            yield return Wait(.6f);
            Check(carry.PickaxeOut && carry.SlotOf(carry.Right) == 0, "lift: the pickaxe is in slot 1 and stays without the button");
            yield return SameLift("pickaxe in slot 1");
            yield return Number(Key.Digit2);
            Check(!carry.PickaxeOut && Rig.RightDown, "lift: an empty slot means empty hands");
            yield return Number(Key.Digit1);
            Check(carry.PickaxeOut, "lift: 1 draws the pickaxe again");

            // ---------- a small thing of the lobby, and the left hand ----------
            caption = "Pick up anything loose";
            CaveTest.Loose small = null, big = null;
            yield return FindLoose(true, l => small = l);
            Check(small, "lift: there is something small to pick up");
            if (small)
            {
                int index = small.index;
                Step("lift: takes " + small.name + " (" + small.nice + ", " + small.rb.mass.ToString("0.0", Plain) + " kg)");
                Pressed("RMB");
                Buttons(true);
                yield return Until(() => carry.Prop && carry.Prop.Is(CaveTest.Loose.InLobby, index, 0), 3f, "lift: the client holds it");
                Check(small.taken, "lift: the original is out of sight");
                Stand(throwFrom, throwFrom + throwWay);
                yield return Wait(.6f);
                yield return SameLift("small thing held");
                caption = "F: left hand, the pickaxe comes back";
                Pressed("F");
                Buttons(true, false, Key.F);
                yield return Wait(.15f);
                Buttons(true);
                yield return Until(() => carry.Left != null, 2f, "lift: F puts it into the left hand");
                Buttons(false);
                yield return Wait(.9f);
                Check(carry.PickaxeOut && carry.Left is LooseItem left && left.Is(CaveTest.Loose.InLobby, index, 0), "lift: the pickaxe is back in the right hand, the left one holds on");
                Check(!Rig.LeftDown, "lift: the left arm is to be seen");
                yield return SameLift("left hand and pickaxe");
                caption = "Digging works with a full left hand";
                GameServices.LocalBody.LookAt(Quaternion.LookRotation(throwWay).eulerAngles.y, 70f);
                yield return Wait(.3f);
                hit = 0;
                Pressed("LMB");
                Buttons(false, true);
                yield return Wait(.4f);
                yield return Snap("lift_client_swing");
                yield return Wait(.8f);
                Buttons(false);
                yield return Wait(1f);
                Check(hit > 0, "lift: the pickaxe hits the floor, " + hit + " times");
                caption = "F + Q: throw it";
                GameServices.LocalBody.LookAt(Quaternion.LookRotation(throwWay).eulerAngles.y, -8f);
                yield return Wait(.3f);
                Pressed("F+Q");
                Buttons(false, false, Key.F);
                yield return Wait(.15f);
                Buttons(false, false, Key.F, Key.Q);
                yield return Wait(.7f);
                Buttons(false, false, Key.F);
                yield return Until(() => carry.Left == null, 2f, "lift: F and Q throw it");
                Buttons(false);
                yield return Wait(1.5f);
                Check(carry.PickaxeOut, "lift: the pickaxe stays");
                yield return SameLift("left hand empty");
            }

            // ---------- Q alone throws the pickaxe ----------
            caption = "Q throws the pickaxe";
            yield return ThrowTool(pick);
            Check(!carry.HasPickaxe && !carry.Occupied, "lift: the slot is empty again");
            yield return Wait(.6f);
            Check(Rig.RightDown, "lift: the hand goes down");
            Check(Flat(pick.transform.position, throwFrom) > 2f, "lift: it flew " + Flat(pick.transform.position, throwFrom).ToString("0.0", Plain) + " m");
            yield return SameLift("pickaxe thrown");

            // ---------- something heavy ----------
            caption = "Heavy things slow you down";
            float light = 0f, heavy = 0f;
            yield return Stroll(d => light = d);
            yield return FindLoose(false, l => big = l);
            Check(big, "lift: there is something heavy to pick up");
            if (big)
            {
                int index = big.index;
                Step("lift: takes " + big.name + " (" + big.nice + ", " + big.rb.mass.ToString("0.0", Plain) + " kg)");
                Buttons(true);
                yield return Until(() => carry.Prop && carry.Prop.Is(CaveTest.Loose.InLobby, index, 0), 3f, "lift: the client holds the heavy thing");
                yield return Stroll(d => heavy = d, true);
                Check(heavy < light * .92f && heavy > light * .3f, "lift: with " + carry.LoadKg.ToString("0", Plain) + " kg it walks " + heavy.ToString("0.0", Plain) + " m instead of " + light.ToString("0.0", Plain) + " m");
                Stand(throwFrom, throwFrom + throwWay);
                yield return Wait(.6f);
                Check(!Rig.LeftDown && !Rig.RightDown && carry.Left == null && !Prompt.Contains("Left hand"), "lift: something heavy takes both hands");
                yield return SameLift("heavy thing held");
                Buttons(false);
                yield return Until(() => !carry.Occupied, 2f, "lift: letting go drops it");
                yield return Wait(1f);
                yield return SameLift("heavy thing dropped");
            }

            // ---------- the lamp ----------
            caption = "T: helmet lamp";
            yield return Tap(Key.T);
            yield return Wait(.3f);
            Check(!Self.GetComponent<ILamp>().LampOn, "lift: T switches the lamp off");
            yield return SameLift("lamp off");
            yield return Tap(Key.F);
            yield return Wait(.3f);
            Check(!Self.GetComponent<ILamp>().LampOn, "lift: F does not touch the lamp");
            yield return Tap(Key.T);
            yield return SameLift("lamp on");

            yield return SeizeAny(() => pick.transform.position, "Pick up pickaxe");
            yield return Until(() => HasInHand(pick), 3f, "lift: the client picks its pickaxe up again");
            yield return Number(Key.Digit1, true);
            Buttons(false);
            yield return Wait(.5f);
            yield return SameLift("pickaxe back");
            Pickaxe.SurfaceHit -= Count;
            Mark("liftdone");

            // ---------- the picked up pickaxe digs like the old one ----------
            yield return Until(() => Marked("host", "rock") && Spawned<IOreDeposit>().Count == 1, 10f, "lift: the client sees the rock");
            if (failed) yield break;
            var deposit = Spawned<IOreDeposit>().First();
            var rock = ((Component)deposit).transform.position;
            Stand(rock - throwWay * 1.5f, rock);
            yield return Wait(.5f);
            yield return Grab();
            int swings = 0;
            for (; swings < 25 && !deposit.Released; swings++)
            {
                LookAtOre(deposit);
                yield return Click();
                yield return Wait(.8f);
                if (swings == 1) yield return Snap("lift_client_digs_ore");
            }
            Check(deposit.Released, "lift: the ore fell out after " + swings + " swings with the picked up pickaxe");
            yield return Wait(1f);
            Check(Spawned<ICargo>().Count > 0, "lift: the ore lies there");
            yield return Snap("lift_client_ore_out");
            Mark("dug");
            yield return Until(() => Marked("host", "killed"), 20f, "lift: the client died");
            Check(!carry.Occupied && !carry.HasPickaxe, "lift: nothing is left in the hands");
        }

        // Walks round a thing until the hint offers it, and presses the right button.
        private IEnumerator SeizeAny(System.Func<Vector3> thing, string offer)
        {
            yield return Aim(thing, offer);
            Check(Prompt == offer, "lift: the hint says \"" + Prompt + "\" (expected \"" + offer + "\")");
            Pressed("RMB");
            Buttons(true);
        }

        private IEnumerator Aim(System.Func<Vector3> thing, string offer)
        {
            for (int i = 0; i < 16; i++)
            {
                var stand = thing() + Quaternion.AngleAxis(i * 45f + (i > 7 ? 22f : 0f), Vector3.up) * Vector3.forward * (i > 7 ? .8f : 1.15f);
                var floor = Floor(stand);
                if (Mathf.Abs(floor.y - thing().y) > 1.7f || Physics.CheckCapsule(floor + Vector3.up * .5f, floor + Vector3.up * 1.5f, .28f, ~((1 << 27) | (1 << 26) | (1 << 2)), QueryTriggerInteraction.Ignore)) continue;
                Stand(stand, thing());
                yield return Wait(.15f);
                yield return Grab();
                LookAt(thing());
                yield return Wait(.2f);
                if (Prompt == offer) yield break;
            }
        }

        // Something of the lobby that nobody has touched, near the square: light and no glass, or as heavy as there is.
        private IEnumerator FindLoose(bool light, System.Action<CaveTest.Loose> found)
        {
            var all = Lobby.lobby.life.loose.Where(l => l && !l.taken && !l.Gone && l.gameObject.activeInHierarchy && !l.glass &&
                l.rb.worldCenterOfMass.y is > -.2f and < 1.6f && (light ? l.light && l.nice != "it" : l.rb.mass >= 9f));
            var order = (light ? all.OrderBy(l => Flat(l.transform.position, throwFrom)) : all.OrderByDescending(l => l.rb.mass)).Take(25).ToList();
            foreach (var thing in order)
            {
                string offer = "Pick up " + thing.nice;
                yield return Aim(() => thing ? thing.rb.worldCenterOfMass : throwFrom, offer);
                if (Prompt != offer || !thing || thing.taken) continue;
                found(thing);
                yield break;
            }
        }

        // One second straight ahead on the open floor.
        private IEnumerator Stroll(System.Action<float> far, bool hold = false)
        {
            Stand(throwFrom, throwFrom + throwWay);
            yield return Wait(.5f);
            var from = Self.position;
            Buttons(hold, false, Key.W);
            yield return Wait(1f);
            Buttons(hold);
            far(Flat(Self.position, from));
            yield return Wait(.3f);
        }
    }
}
