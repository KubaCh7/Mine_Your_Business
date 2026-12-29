using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using CaveTest;
using MineYourBusiness.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace MineYourBusiness.Core
{
    // The look of the players: the miner from the wardrobe instead of the block figure.
    //     -netsmoke host|client -model -shots <folder> [-port <n>] [-out <folder>]     (host with -look 1, client with -look 2)
    // The host is the director and the camera: it writes one cue after another into its result file, the client acts
    // them out with its own keyboard and mouse, and the host measures the miner it sees and takes pictures of it.
    // The client takes pictures of its own hands and body. First the lobby, then the train and the cave.
    public sealed partial class NetSmoke
    {
        private const ulong NoMonster = 999999;
        private static readonly Vector3 StairFoot = new Vector3(-29.2f, .3f, 10.75f);
        // They go up along the wall to the landing at (-22.7, 4.24, 8.05).
        private const float StairYaw = 112.5f;
        private bool modelRun;
        private int cue;
        private Vector3 stage;

        private static PlayerMiner MinerOf(Transform body) => body ? body.GetComponent<PlayerMiner>() : null;
        private static PlayerMiner OtherMiner => Other() != null ? MinerOf(Other().Body) : null;

        // ---------- the host directs ----------

        private IEnumerator Cue(string action, float timeout = 20f)
        {
            Write("CUE " + ++cue + " " + action);
            int number = cue;
            yield return Until(() => Read("client", "DID") == number.ToString(Plain), timeout, "model: the client did \"" + action + "\"");
        }

        // A picture of the other player: angle 0 is from the front, 90 from its right hand side.
        private IEnumerator Shot(string name, float angle, float away = 2.3f, float height = 1.05f)
        {
            Aim(angle, away, height);
            yield return Wait(.45f);
            Aim(angle, away, height);
            yield return Wait(.15f);
            yield return Snap("model_" + name);
        }

        private static void Aim(float angle, float away, float height)
        {
            var actor = Other().Body;
            var from = actor.position + Quaternion.AngleAxis(angle, Vector3.up) * actor.forward * away;
            if (Flat(Self.position, from) > .06f) GameServices.LocalBody.Teleport(from + Vector3.up * .06f, 0f);
            LookAt(actor.position + Vector3.up * height);
        }

        private IEnumerator ModelHost()
        {
            Devices();
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && Line != null && TheShop && OtherMiner && OtherMiner.Body, 90f, "the host sees 2 players");
            if (failed) yield break;
            stage = AtShop(-1.2f, -5.4f);
            stage.y = .06f;
            yield return RestPose();
            yield return Cue("stand " + Numbers(stage) + " 180");
            GameServices.LocalBody.Teleport(stage + new Vector3(-.5f, 0f, -2.4f), 0f);
            yield return Wait(1.5f);

            // ---------- a: the look ----------
            yield return Until(() => Read("client", "CODE") != null, 10f, "model: the client wrote its look down");
            if (failed) yield break;
            Check(OtherMiner.Code == Read("client", "CODE"), "model: the other player wears what it picked (" + OtherMiner.Code + ")");
            Check(OtherMiner.Code != MinerOf(Self).Code, "model: the two players look different");
            HiddenBlocks();
            yield return Frames(4f, "model: lobby, two players, host");
            yield return Shot("01_front", 0f);
            yield return Shot("02_right", 80f);
            yield return Shot("03_back", 180f);
            yield return Shot("04_hand", 60f, 1.15f, 1f);

            // ---------- b: the swing ----------
            Aim(75f, 2.1f, 1.2f);
            float[] stops = { .12f, .25f, .34f, .42f, .60f, .85f };
            for (int i = 0; i < stops.Length; i++) yield return SwingShot("05_swing_side_" + i, stops[i]);
            Aim(20f, 2.1f, 1.3f);
            for (int i = 0; i < 4; i++) yield return SwingShot("06_swing_front_" + i, stops[i]);
            yield return SwingMeasure();

            // ---------- d: the ways of walking ----------
            yield return Move("07_walk", "W", 1.2f, 90f, .25f);
            yield return Move("08_back", "S", 1f, 90f, .25f);
            yield return Move("09_side", "D", 1f, 0f, .25f);
            yield return Move("10_run", "W LeftShift", 1f, 90f, .25f);
            yield return Move("11_crouch", "LeftCtrl", 1.2f, 60f, -1f);
            yield return Move("12_crouch_walk", "W LeftCtrl", 1.2f, 90f, .1f);
            yield return Cue("stand " + Numbers(stage) + " 180");
            for (int i = 0; i < 3; i++)
            {
                Aim(70f, 2.8f, 1.2f);
                yield return Wait(.6f);
                yield return Cue("jump");
                yield return Wait(new[] { .12f, .3f, .5f }[i]);
                Step("jump " + i + ": height " + (Other().Body.position.y - stage.y).ToString("0.00", Plain));
                yield return Snap("model_13_jump_" + i);
            }
            yield return Wait(.6f);
            // The stairs along the wall, up to the gallery.
            yield return Cue("stand " + Numbers(StairFoot) + " " + StairYaw.ToString(Plain));
            GameServices.LocalBody.Teleport(StairFoot + Quaternion.Euler(0f, StairYaw, 0f) * new Vector3(3.4f, 0f, 2f), StairYaw - 90f);
            yield return Wait(.5f);
            yield return Cue("hold W");
            for (float end = Time.realtimeSinceStartup + .75f; Time.realtimeSinceStartup < end;)
            {
                LookAt(Other().Body.position + Vector3.up);
                yield return null;
            }
            if (shots != null) ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(shots, "model_12b_stairs.png"));
            yield return Wait(.3f);
            yield return Cue("hold");
            Step("measure model stairs: the client climbed to " + Other().Body.position.y.ToString("0.00", Plain) + " m");
            Check(Other().Body.position.y > .5f, "model: the client walks up the stairs");
            yield return Cue("stand " + Numbers(stage) + " 180");
            // The step it was in the middle of on the stairs may end first: this measures standing, not stopping.
            yield return Wait(.8f);
            float idle = 0f;
            yield return FootTravel(1.5f, v => idle = v);
            Check(idle < .12f, "model: the feet rest while the other player stands (" + idle.ToString("0.000", Plain) + " m)");

            // ---------- c: ore and beer ----------
            yield return Cue("stand " + Numbers(stage) + " 180");
            yield return SpawnOre("model", stage + new Vector3(0f, .5f, -1.1f));
            yield return Wait(1.2f);
            yield return Cue("take");
            if (Hands(Other().Body).Holding)
            {
                yield return Wait(.8f);
                yield return Shot("14_ore_front", 15f, 1.9f);
                yield return Shot("15_ore_side", 80f, 1.9f);
                yield return Shot("16_ore_left", -70f, 1.9f);
                PalmsOnOre();
                yield return Cue("own 17_own_ore 12");
                yield return Cue("own 18_own_ore_down 55");
                yield return Move("19_ore_walk", "W", 1f, 60f, .2f);
                yield return Cue("stand " + Numbers(stage) + " 180");
                yield return Cue("use");
                yield return Wait(.6f);
            }
            else Fail("model: the client holds the ore");
            var beer = OnShelf(Beer);
            // The host gives it only to somebody who could reach it.
            yield return Cue("stand " + Numbers(Vector3.ProjectOnPlane(beer.transform.position, Vector3.up) + new Vector3(0f, .06f, -1.1f)) + " 0");
            yield return Cue("grip");
            beer.ServerMarkPaid();
            beer.ServerInteract(Other().ClientId);
            yield return Wait(.6f);
            yield return Cue("stand " + Numbers(stage) + " 180");
            yield return Wait(.4f);
            Check(Hands(Other().Body).HasDrink, "model: the client holds a beer");
            yield return Shot("20_beer_front", 20f, 1.9f);
            yield return Shot("21_beer_side", 80f, 1.9f);
            yield return Cue("own 22_own_beer 5");
            Aim(60f, 1.6f, 1.35f);
            yield return Wait(.5f);
            yield return Cue("sip");
            var health = Other().Body.GetComponent<PlayerHealth>();
            yield return Until(() => health.Drinking && health.SipProgress > .45f, 4f, "model: the client drinks");
            yield return Snap("model_23_sip");
            yield return Until(() => !health.Drinking, 4f, "model: the client drank up");
            yield return Cue("drop");
            yield return Wait(1f);

            // ---------- a: another look during the game ----------
            yield return Cue("look 3");
            yield return Wait(1f);
            Check(OtherMiner.Code == Read("client", "CODE"), "model: a look changed during the game reached the host");
            yield return Shot("24_new_look", 15f);
            yield return Cue("look 2");
            yield return Wait(.6f);

            // ---------- e: on the back, in the claws, dead and back ----------
            yield return Cue("stand " + Numbers(stage) + " 180");
            Check(health.KnockDown(NoMonster, stage + Vector3.back * 3f), "model: the client was knocked over");
            yield return Wait(.9f);
            yield return Shot("25_on_back", 70f, 2.4f, .3f);
            yield return Cue("own 26_own_back 20");
            health.Stand(NoMonster);
            yield return Wait(1.6f);
            health.ServerGrab(NoMonster, stage + Vector3.up * 3.6f, .6f, 5f);
            yield return Wait(1.6f);
            yield return Shot("27_grabbed", 60f, 3f, 1.2f);
            health.ReleaseGrip(NoMonster);
            yield return Wait(1.4f);
            // A death the monster has no part in: the body drops and lies there until the player comes back.
            yield return Cue("stand " + Numbers(stage) + " 180");
            Aim(60f, 3f, .8f);
            yield return Wait(.5f);
            health.ServerKill(DeathCause.Other);
            yield return Wait(.6f);
            Check(OtherMiner.Tumble != null && Drawn(OtherMiner), "model: the dead body falls and is seen");
            yield return Snap("model_28_dead");
            yield return Wait(1.6f);
            LookAt(OtherMiner.Tumble != null ? OtherMiner.Tumble.Hips : stage);
            yield return Wait(.1f);
            Check(OtherMiner.Tumble != null && OtherMiner.Tumble.Hips.y < stage.y + .55f, "model: the dead body lies on the floor");
            yield return Snap("model_28b_dead_lying");
            health.ServerRevive(stage);
            yield return Wait(1.2f);
            Check(OtherMiner.Tumble == null, "model: physics let go of the body after the player came back");
            yield return Falls(health);
            yield return Freight(health);
            Check(Drawn(OtherMiner), "model: the player is drawn again after it came back");
            yield return Move("29_walk_again", "W", 1.2f, 90f, .25f);
            HiddenBlocks();
            yield return Cue("mirror 40_mirror");
            yield return HostMirror();
            yield return Cue("own 30_own_rest 8");
            yield return Cue("own 31_own_down 75");
            yield return Cue("ownswing 32_own_swing");

            // ---------- the lift, the train and the cave ----------
            yield return Cue("deck");
            Check(Deck(2.2f, -.6f), "model: the host stands on the lift");
            yield return Wait(1f);
            GameServices.Lift.Send(LiftBottom);
            yield return Until(() => GameServices.World.LiftLevel < -4f, 12f, "model: the lift goes down");
            float down = 0f;
            yield return FootTravel(1.5f, v => down = v);
            Check(down < .15f, "model: the legs rest on the moving lift (" + down.ToString("0.000", Plain) + " m)");
            LookAt(Other().Body.position + Vector3.up);
            yield return Wait(.2f);
            yield return Snap("model_32b_lift");
            yield return Until(() => Mathf.Abs(GameServices.World.LiftLevel - LiftBottom) < .01f, 25f, "model: the lift is at the bottom");
            yield return Wait(.5f);
            GameServices.Lift.Send(0f);
            yield return Until(() => Mathf.Abs(GameServices.World.LiftLevel) < .01f, 25f, "model: the lift is back at the square");
            Line.Order(0);
            yield return Until(() => Stage(TrainStage.Boarding, true), Line.WaitSeconds + 8f, "model: the train stands at the platform");
            if (failed) yield break;
            yield return Wait(1f);
            yield return Cue("seat");
            Check(Seat(new Vector3(ClientSeat.x + 2.2f, ClientSeat.y, 0f)), "model: the host stands beside the client in the car");
            yield return Until(() => Stage(TrainStage.Leaving, true) && Age > 1.5f, 25f, "model: the train is moving");
            if (failed) yield break;
            float ride = 0f;
            yield return FootTravel(2f, v => ride = v);
            Check(ride < .15f, "model: the legs rest in the moving train (" + ride.ToString("0.000", Plain) + " m)");
            LookAt(Other().Body.position + Vector3.up);
            yield return Wait(.2f);
            yield return Snap("model_33_train");
            yield return Until(() => Stage(TrainStage.Waiting, true) && Day.Phase == DayPhase.Expedition && GameServices.World.CaveReady, 150f, "model: the shift has begun");
            if (failed) yield break;
            yield return Wait(1.5f);
            var spot = GameServices.World.CaveSpots.OrderBy(s => s.Distance).First(s => s.Distance > 12f).Position;
            yield return Cue("stand " + Numbers(spot + Vector3.up * .06f) + " 0");
            yield return Wait(1f);
            float open = Open(spot);
            yield return Cue("stand " + Numbers(spot + Vector3.up * .06f) + " " + open.ToString("0", Plain));
            yield return Wait(.5f);
            yield return Shot("34_cave_front", 0f, 2.2f, 1.2f);
            yield return Shot("35_cave_face", 25f, 1.2f, 1.5f);
            yield return Shot("36_cave_side", 60f, 2.2f, 1.1f);
            yield return Cue("own 37_own_cave 8");
            yield return Cue("own 38_own_cave_down 70");
            yield return Cue("ownswing 39_own_cave_swing");
            yield return Frames(4f, "model: cave, two players, host");
            yield return Cue("quit");
            yield return Wait(1f);
            Step("the host quits now");
        }

        // The client drops from high up: first a fall that only knocks it over, then one that hurts.
        private IEnumerator Falls(PlayerHealth health)
        {
            float free = Physics.Raycast(stage + Vector3.up * 2f, Vector3.up, out var roof, 30f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? roof.distance : 30f;
            Step("model: " + free.ToString("0.0", Plain) + " m of free height above the stage");
            foreach (float height in new[] { 6.5f, 11f })
            {
                if (height > free - .5f) { Step("model: no room for a fall of " + height + " m here"); continue; }
                int before = health.Health;
                yield return Cue("stand " + Numbers(stage) + " 180");
                Aim(70f, 3.2f, .8f);
                yield return Wait(.5f);
                Write("CUE " + ++cue + " fall " + height.ToString("0.0", Plain));
                int number = cue;
                yield return Until(() => OtherMiner.Tumbling, 8f, "model: a fall of " + height + " m throws the client over on the host's screen");
                if (failed) yield break;
                yield return Wait(.35f);
                yield return Snap("model_41_fall_" + height.ToString("0", Plain) + "_a");
                yield return Wait(.6f);
                if (OtherMiner.Tumble != null)
                {
                    LookAt(OtherMiner.Tumble.Hips);
                    float apart = Flat(OtherMiner.Tumble.Hips, Other().Body.position);
                    Check(apart < .8f, "model: the body lies where its owner says (" + apart.ToString("0.00", Plain) + " m apart)");
                }
                yield return Snap("model_41_fall_" + height.ToString("0", Plain) + "_b");
                yield return Until(() => health.Rising || !OtherMiner.Tumbling, 10f, "model: the client gets up");
                yield return Wait(.7f);
                yield return Snap("model_41_fall_" + height.ToString("0", Plain) + "_c");
                yield return Until(() => Read("client", "DID") == number.ToString(Plain), 15f, "model: the client stands again");
                yield return Wait(.6f);
                var stood = Parse(Read("client", "STOOD"));
                var seen = OtherMiner.Body.transform.position;
                Check(Vector3.Distance(stood, Other().Body.position) < .12f && Flat(seen, stood) < .12f,
                    "model: both screens show the client in the same place after the fall (" + Text(stood) + ", " + Text(seen) + ")");
                Check(!health.Tumbling && OtherMiner.Tumble == null, "model: the fall is over on the host");
                int lost = before - health.Health;
                Check(height < 8f ? lost == 0 : lost > 8 && lost < 40, "model: the fall of " + height + " m cost " + lost + " health");
                yield return Snap("model_41_fall_" + height.ToString("0", Plain) + "_d");
            }
        }

        // The client steps on the rails with no train ordered: the freight train hits, everybody sees the body fly, and
        // the crew brings the player back alive, a little hurt.
        private IEnumerator Freight(PlayerHealth health)
        {
            if (!Stage(TrainStage.Away, false)) { Step("model: a train is ordered, no freight train to test"); yield break; }
            int before = health.Health;
            Stand(CaveTest.Lobby.Track + new Vector3(6.5f, .8f, -5f), CaveTest.Lobby.Track + Vector3.up);
            Write("CUE " + ++cue + " rails");
            int number = cue;
            yield return Until(() => Line.FreightWay != 0, 8f, "model: a player on the rails calls the freight train");
            if (failed) yield break;
            yield return Gaze(() => OtherMiner.Tumble != null ? OtherMiner.Tumble.Hips : Other().Body.position + Vector3.up, () => OtherMiner.Tumbling, 8f);
            Check(OtherMiner.Tumbling, "model: the freight train throws the client over on the host's screen");
            yield return Snap("model_43_freight_a");
            yield return Gaze(() => OtherMiner.Tumble != null ? OtherMiner.Tumble.Hips : Other().Body.position + Vector3.up, () => false, .5f);
            yield return Snap("model_43_freight_b");
            yield return Until(() => Read("client", "DID") == number.ToString(Plain), 20f, "model: the client is back after the freight train");
            yield return Wait(.6f);
            Check(health.IsAlive && !health.Tumbling && OtherMiner.Tumble == null, "model: the client is alive and on its feet, health " + health.Health);
            Check(health.Health < before && health.Health >= before - 40, "model: the freight train cost " + (before - health.Health) + " health");
            Check(Flat(Other().Body.position, CaveTest.Lobby.Spawn) < 4f, "model: the crew put the client back in the lobby, at " + Text(Other().Body.position));
        }

        // The mirrors hang in the crew quarters above the square.
        private bool AtMirror(float away, float aside)
        {
            var mirrors = FindFirstObjectByType<Mirrors>();
            if (!mirrors || mirrors.all.Count == 0) return false;
            var glass = mirrors.all[0];
            var spot = glass.position + glass.forward * away + glass.right * aside;
            if (!Physics.Raycast(spot, Vector3.down, out var ground, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
            GameServices.LocalBody.Teleport(ground.point + Vector3.up * .06f, 0f);
            LookAt(glass.position + glass.right * aside + Vector3.up * .1f);
            return true;
        }

        private IEnumerator MirrorShots(string name)
        {
            Check(AtMirror(1.7f, 0f), "model: there is a mirror to stand at");
            yield return Wait(.6f);
            int before = FindFirstObjectByType<Mirrors>().drawn;
            yield return Wait(.3f);
            Check(FindFirstObjectByType<Mirrors>().drawn > before, "model: the mirror draws the network player");
            yield return Snap("model_" + name);
            var axe = Self.GetComponent<Pickaxe>();
            foreach (float at in new[] { .24f, .42f })
            {
                yield return Click();
                float end = Time.realtimeSinceStartup + 2f;
                while (Part<float>(axe, "phase") < at && Time.realtimeSinceStartup < end) yield return null;
                if (shots != null) ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(shots, "model_" + name + "_swing_" + at.ToString("0.00", Plain).Substring(2) + ".png"));
                yield return Wait(1.1f);
            }
        }

        private IEnumerator HostMirror()
        {
            // The client leaves the mirror first: both used the same spot and the host stood inside its head.
            yield return Cue("stand " + Numbers(stage) + " 180");
            yield return Grab();
            yield return MirrorShots("40_mirror_host");
            GameServices.LocalBody.Teleport(stage + new Vector3(-.5f, 0f, -2.4f), 0f);
            yield return Wait(.5f);
        }

        // The direction with the most free space around a point, so the camera has a place to stand.
        private static float Open(Vector3 spot)
        {
            float best = 0f, far = 0f;
            for (int yaw = 0; yaw < 360; yaw += 15)
            {
                float free = Physics.SphereCast(spot + Vector3.up * 1.2f, .3f, Quaternion.Euler(0f, yaw, 0f) * Vector3.forward, out var hit, 6f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? hit.distance : 6f;
                if (free <= far) continue;
                far = free;
                best = yaw;
            }
            return best;
        }

        // All hand rotations come from the pose the meshes were bound in, with the arms out to the sides.
        private IEnumerator RestPose()
        {
            var miner = Miner.Create("Rest pose", null, false);
            Check(miner, "model: the miner of the wardrobe can be made");
            if (!miner) yield break;
            // In the frame of a bone that MinerPose measured, forward leads to the next joint. That holds in every pose.
            for (int side = 0; side < 2; side++)
            {
                var pose = miner.pose;
                var arm = pose.arm[side, 0] * (Quaternion.Inverse(pose.ua[side].rotation) * (pose.la[side].position - pose.ua[side].position)).normalized;
                var fore = pose.arm[side, 1] * (Quaternion.Inverse(pose.la[side].rotation) * (pose.ha[side].position - pose.la[side].position)).normalized;
                Check(arm.z > .97f && fore.z > .97f, "model: the rest pose of the " + (side == 0 ? "right" : "left") + " arm points along the arm (" + Text(arm) + ", " + Text(fore) + ")");
                var item = pose.ha[side].GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name.StartsWith("Item"));
                if (item) Step("model: the bone " + item.name + " lies at " + Text(pose.arm[side, 2] * (Quaternion.Inverse(pose.ha[side].rotation) * (item.position - pose.ha[side].position))) + " in the hand, the palm is taken at " + Text(MinerReach.Palm));
            }
            Destroy(miner.gameObject);
            yield return null;
        }

        // Nothing of the block figure is drawn, except the pickaxe.
        private void HiddenBlocks()
        {
            var blocks = Other().Body.Find("Miner").GetComponentsInChildren<MeshRenderer>(true)
                .Where(r => r.name is "Leg" or "Boot" or "Sleeve" or "Glove" or "Helmet" or "Brim" or "Head" or "Goggles" or "Stripe" or "Body" or "Torso").ToList();
            Check(blocks.Count > 0 && blocks.All(r => r.forceRenderingOff), "model: the block figure is not drawn (" + blocks.Count(r => !r.forceRenderingOff) + " of " + blocks.Count + " pieces)");
        }

        private static bool Drawn(PlayerMiner miner) => miner && miner.Body && miner.Body.gameObject.activeInHierarchy && miner.Body.parts.Any(p => p.enabled && !p.forceRenderingOff);

        // How far the feet move against the body in some seconds: nothing when standing, a lot when walking.
        private IEnumerator FootTravel(float seconds, Action<float> result)
        {
            var body = OtherMiner.Body;
            var end = new WaitForEndOfFrame();
            float until = Time.realtimeSinceStartup + seconds, sum = 0f;
            yield return end;
            var last = body.transform.InverseTransformPoint(body.pose.ft[0].position);
            while (Time.realtimeSinceStartup < until)
            {
                yield return end;
                var now = body.transform.InverseTransformPoint(body.pose.ft[0].position);
                sum += (now - last).magnitude;
                last = now;
            }
            result(sum);
        }

        // The client walks with some keys held, the host watches from the side and takes a picture on the way.
        private IEnumerator Move(string name, string held, float seconds, float angle, float least)
        {
            var from = held.StartsWith("W") ? stage + Vector3.forward * 1.2f : held.StartsWith("S") ? stage + Vector3.back * 1.2f : held.StartsWith("D") ? stage + Vector3.right * 1.2f : stage;
            yield return Cue("stand " + Numbers(from) + " 180");
            var view = Quaternion.AngleAxis(180f + angle, Vector3.up) * Vector3.forward * 3f;
            GameServices.LocalBody.Teleport(stage + view, 0f);
            yield return Wait(.6f);
            float feet = 0f;
            var began = Other().Body.position;
            yield return Cue("hold " + held);
            StartCoroutine(FootTravel(seconds, v => feet = v));
            for (float end = Time.realtimeSinceStartup + seconds * .55f; Time.realtimeSinceStartup < end;)
            {
                LookAt(Other().Body.position + Vector3.up);
                yield return null;
            }
            if (shots != null) ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(shots, "model_" + name + ".png"));
            yield return Wait(seconds * .5f + .1f);
            float went = Flat(Other().Body.position, began);
            yield return Cue("hold");
            Step("measure model " + name + ": went " + went.ToString("0.00", Plain) + " m, the right foot moved " + feet.ToString("0.00", Plain) + " m against the body");
            if (least > 0f) Check(went > .4f && feet > least, "model: the legs walk with the keys " + held);
            else if (least < 0f) Check(feet < .8f, "model: the legs rest while it only crouches");
        }

        private IEnumerator SwingShot(string name, float at)
        {
            var axe = Other().Body.GetComponent<Pickaxe>();
            yield return Wait(.5f);
            Write("CUE " + ++cue + " swing");
            float end = Time.realtimeSinceStartup + 3f;
            while (Part<float>(axe, "phase") > .1f && Time.realtimeSinceStartup < end) yield return null;
            while (Part<float>(axe, "phase") < at && Time.realtimeSinceStartup < end) yield return null;
            if (shots != null) ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(shots, "model_" + name + ".png"));
            Check(Time.realtimeSinceStartup < end, "model: the swing of the client shows, picture at phase " + Part<float>(axe, "phase").ToString("0.00", Plain));
            yield return Wait(.9f);
        }

        // One whole swing: how near the pickaxe comes to the middle of the head, and how far the arm falls short of it.
        private IEnumerator SwingMeasure()
        {
            var player = Other().Body;
            var axe = player.GetComponent<Pickaxe>();
            var tool = player.Find("Miner").Find("Shoulder_R").Find("Pickaxe");
            var meshes = tool.GetComponentsInChildren<MeshFilter>(true);
            var end = new WaitForEndOfFrame();
            float near = 99f, nearAt = 0f, off = 0f, offAt = 0f, bent = 1f, bentAt = 0f;
            Write("CUE " + ++cue + " swing");
            float until = Time.realtimeSinceStartup + 1.6f;
            while (Time.realtimeSinceStartup < until)
            {
                yield return end;
                float phase = Part<float>(axe, "phase");
                var pose = OtherMiner.Body.pose;
                var head = pose.head.position + pose.head.up * .14f;
                foreach (var mesh in meshes)
                {
                    // The box of each piece, sampled: the meshes themselves cannot be read in a build.
                    var box = mesh.sharedMesh.bounds;
                    for (int i = 0; i < 125; i++)
                    {
                        var t = new Vector3(i % 5, i / 5 % 5, i / 25) * .5f - Vector3.one;
                        float d = Vector3.Distance(mesh.transform.TransformPoint(box.center + Vector3.Scale(box.extents, t)), head);
                        if (d < near) (near, nearAt) = (d, phase);
                    }
                }
                if (OtherMiner.ToolOffset > off) (off, offAt) = (OtherMiner.ToolOffset, phase);
                var hand = pose.ha[0].rotation * Quaternion.Inverse(pose.arm[0, 2]) * Vector3.forward;
                float straight = Vector3.Dot(hand, (pose.ha[0].position - pose.la[0].position).normalized);
                if (straight < bent) (bent, bentAt) = (straight, phase);
            }
            Step("measure model swing: the pickaxe comes to " + near.ToString("0.00", Plain) + " m of the middle of the head at phase " + nearAt.ToString("0.00", Plain) +
                 ", it is moved at most " + off.ToString("0.00", Plain) + " m into the hand at phase " + offAt.ToString("0.00", Plain) +
                 ", the hand is bent at most " + (Mathf.Acos(Mathf.Clamp(bent, -1f, 1f)) * Mathf.Rad2Deg).ToString("0", Plain) + " degrees against the forearm at phase " + bentAt.ToString("0.00", Plain));
            Check(bent > .3f, "model: the wrist is never wrung in the swing");
            Check(near > .25f, "model: the pickaxe stays out of the head");
        }

        private void PalmsOnOre()
        {
            var pose = OtherMiner.Body.pose;
            var carry = Hands(Other().Body);
            var ore = carry.Held.Visual.position;
            for (int side = 0; side < 2; side++)
            {
                var palm = pose.ha[side].position + pose.ha[side].rotation * Quaternion.Inverse(pose.arm[side, 2]) * MinerReach.Palm;
                float away = Vector3.Distance(palm, ore);
                // The left hand helps only with something wide.
                if (side == 1 && !carry.BothHands) Check(away > .4f, "model: the left hand stays free (" + away.ToString("0.00", Plain) + " m from the ore)");
                else Check(away < .4f, "model: the " + (side == 0 ? "right" : "left") + " hand is at the ore (" + away.ToString("0.00", Plain) + " m from its middle)");
            }
        }

        // ---------- the client acts ----------

        private IEnumerator ModelClient()
        {
            Devices();
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && Line != null && MinerOf(Self) && MinerOf(Self).Body, 30f, "the client stands in the lobby");
            if (failed) yield break;
            yield return Wait(1f);
            Write("CODE " + MinerOf(Self).Code);
            Check(OtherMiner && OtherMiner.Code.Length > 0 && OtherMiner.Code != MinerOf(Self).Code, "model: the client sees the host in its own clothes");
            yield return Frames(4f, "model: lobby, two players, client");
            string done = "0";
            float idleSince = Time.realtimeSinceStartup;
            while (!failed && !InMenu() && Time.realtimeSinceStartup - idleSince < 200f)
            {
                string line = Read("host", "CUE");
                string number = line?.Split(' ')[0];
                if (line == null || number == done)
                {
                    yield return null;
                    continue;
                }
                done = number;
                idleSince = Time.realtimeSinceStartup;
                string[] part = line.Split(' ');
                if (part[1] == "quit")
                {
                    Write("DID " + number);
                    break;
                }
                yield return Act(part);
                Write("DID " + number);
            }
        }

        private IEnumerator Act(string[] part)
        {
            var body = GameServices.LocalBody;
            if (Cursor.lockState != CursorLockMode.Locked) yield return Grab();
            switch (part[1])
            {
                case "stand":
                    InputSystem.QueueStateEvent(keys, new KeyboardState());
                    float yaw = float.Parse(part[5], Plain);
                    body.Teleport(Parse(string.Join(" ", part.Skip(2).Take(3))), yaw);
                    yield return Wait(.25f);
                    body.LookAt(yaw, 0f);
                    yield return Wait(.25f);
                    break;
                case "deck":
                    Check(Deck(-1.4f, 1.6f), "model: the client stands on the lift");
                    yield return Wait(.3f);
                    break;
                case "seat":
                    Seat(ClientSeat);
                    yield return Wait(.3f);
                    break;
                case "mirror":
                    yield return MirrorShots(part[2]);
                    break;
                case "fall":
                    var self = MinerOf(Self);
                    float high = float.Parse(part[2], Plain);
                    body.Teleport(Self.position + Vector3.up * high, Self.eulerAngles.y);
                    yield return Until(() => self.Tumbling, 8f, "model: the client falls and lies down");
                    yield return Wait(.5f);
                    yield return Snap("model_42_own_fall_" + part[2] + "_a");
                    yield return Wait(1.2f);
                    yield return Snap("model_42_own_fall_" + part[2] + "_b");
                    yield return Until(() => !self.Tumbling, 12f, "model: the client stands up");
                    yield return Wait(.8f);
                    Check(body.Controller.enabled && body.Controller.isGrounded, "model: the client stands on the ground after the fall");
                    Write("STOOD " + Numbers(Self.position));
                    yield return Snap("model_42_own_fall_" + part[2] + "_c");
                    break;
                case "rails":
                    var hit = MinerOf(Self);
                    body.Teleport(CaveTest.Lobby.Track + new Vector3(0f, .1f, 1f), 90f);
                    yield return Until(() => hit.Tumbling, 12f, "model: the freight train hits the client");
                    yield return Wait(.3f);
                    yield return Snap("model_44_own_freight");
                    yield return Until(() => !hit.Tumbling, 14f, "model: the client wakes up after the freight train");
                    yield return Wait(.8f);
                    break;
                case "hold":
                    InputSystem.QueueStateEvent(keys, new KeyboardState(part.Skip(2).Select(k => (Key)Enum.Parse(typeof(Key), k)).ToArray()));
                    break;
                case "jump":
                    StartCoroutine(Tap(Key.Space));
                    break;
                case "swing":
                case "sip":
                case "drop":
                    if (part[1] == "drop") yield return LetGo(.2f);
                    else yield return Click();
                    break;
                case "grip":
                    // As if the right button were held, so the hand keeps what the host gives.
                    Self.GetComponent<PlayerInteractor>().GripLocked = true;
                    break;
                case "use":
                    yield return LetGo(.2f);
                    break;
                case "take":
                    var hands = Hands(Self);
                    Self.GetComponent<PlayerInteractor>().GripLocked = true;
                    for (int i = 0; i < 6 && !hands.Occupied; i++)
                    {
                        var ore = Spawned<ICargo>().Select(c => ((Component)c).transform.position).OrderBy(p => Vector3.Distance(p, Self.position)).First();
                        LookAt(ore);
                        yield return Wait(.3f);
                        yield return RightClick();
                        yield return Wait(.5f);
                    }
                    body.LookAt(180f, 0f);
                    break;
                case "look":
                    MinerLook.Try(MinerLook.Preset(int.Parse(part[2], Plain)));
                    yield return null;
                    Write("CODE " + MinerOf(Self).Code);
                    break;
                case "own":
                    float turn = Self.eulerAngles.y;
                    body.LookAt(turn, float.Parse(part[3], Plain));
                    yield return Wait(.7f);
                    yield return Snap("model_" + part[2]);
                    body.LookAt(turn, 0f);
                    break;
                case "ownswing":
                    var axe = Self.GetComponent<Pickaxe>();
                    foreach (float at in new[] { .24f, .36f, .45f, .65f })
                    {
                        yield return Click();
                        float end = Time.realtimeSinceStartup + 2f;
                        while (Part<float>(axe, "phase") < at && Time.realtimeSinceStartup < end) yield return null;
                        if (shots != null) ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(shots, "model_" + part[2] + "_" + at.ToString("0.00", Plain).Substring(2) + ".png"));
                        yield return Wait(1.1f);
                    }
                    break;
                default:
                    Fail("model: no such cue " + part[1]);
                    break;
            }
        }
    }
}
