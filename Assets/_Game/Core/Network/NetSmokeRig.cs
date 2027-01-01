using System;
using System.Collections;
using System.Linq;
using CaveTest;
using MineYourBusiness.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace MineYourBusiness.Core
{
    // The test of what moves in a cave (CaveRig), in an arena with one of each. The client plays with the keys, the
    // host watches the same things on its own machine, and both push and ride the cart.
    //     -netsmoke host|client -rig [-port <n>] [-out <folder>] [-shots <folder>]
    public sealed partial class NetSmoke
    {
        private bool rigRun;

        private static PlayerMovement Mine => Self.GetComponent<PlayerMovement>();
        private static PlayerHealth MyHealth => Self.GetComponent<PlayerHealth>();
        private static Hold OtherHolds => Other() != null ? Other().Body.GetComponent<IHolder>().Holding : default;
        private static float OtherMiss => Other() != null ? Other().Body.GetComponent<PlayerMiner>().GripMiss : 9f;
        private static float MyMiss => Self.GetComponent<PlayerMiner>().GripMiss;
        private static Vector3 Spot(float x, float y, float z) => RigArena.O + new Vector3(x, y, z);

        private void Keep(params Key[] down) => InputSystem.QueueStateEvent(keys, new KeyboardState(down));

        private IEnumerator To(Vector3 at, float yaw)
        {
            Keep();
            GameServices.LocalBody.Teleport(at + Vector3.up * .08f, yaw);
            yield return Wait(.7f);
        }

        private IEnumerator TapE()
        {
            yield return Tap(Key.E);
        }

        private static PlayerMiner MinerFigure(bool other) =>
            other ? (Other() != null ? Other().Body.GetComponent<PlayerMiner>() : null) : Self.GetComponent<PlayerMiner>();

        // The movement keys that lean the body back over its feet, as a player who watches the horizon would press them.
        private IEnumerator Balancing()
        {
            var last = Vector2.zero;
            for (float end = Time.time + 4f; Time.time < end && Mine.Holding.Kind == HoldKind.Fly;)
            {
                var lean = Mine.Holding.Lean;
                var turn = Self.rotation;
                var way = -(lean + (lean - last) / .1f * .3f);
                last = lean;
                var local = Quaternion.Inverse(turn) * new Vector3(way.x, 0f, way.y);
                var down = new System.Collections.Generic.List<Key>();
                if (Mathf.Abs(local.z) > .08f) down.Add(local.z > 0f ? Key.W : Key.S);
                if (Mathf.Abs(local.x) > .08f) down.Add(local.x > 0f ? Key.D : Key.A);
                Keep(down.ToArray());
                yield return Wait(.1f);
            }
            Keep();
        }

        // From the edge of the gap onto the rope and off again over the far side.
        private IEnumerator SwingAcross()
        {
            yield return To(Spot(-2.75f, 0f, 0f), 90f);
            yield return TapE();
            Keep(Key.W);
            for (float end = Time.time + 9f; Time.time < end && GameServices.LocalBody.Driver != null &&
                !(Self.position.x > RigArena.O.x + 2.7f && GameServices.LocalBody.Velocity.x > .5f);) yield return null;
        }

        // How far the other one's dead body is from where the host says it lies.
        private static float BodyOff(PlayerMiner miner) => miner && miner.Tumble != null
            ? (miner.Tumble.Hips - miner.GetComponent<PlayerHealth>().Remains).magnitude : 99f;

        // ---------- every danger ends in the ragdoll ----------
        private IEnumerator RigDangers()
        {
            var body = GameServices.LocalBody;
            // over the far side without touching a key: the body tips over
            yield return SwingAcross();
            Keep(Key.Space);
            yield return Wait(.12f);
            Keep();
            Check(Mine.Holding.Kind == HoldKind.Fly, "balance: off the rope it flies");
            float lean = 0f;
            for (float end = Time.time + 3f; Time.time < end && Mine.Holding.Kind == HoldKind.Fly;)
            {
                lean = Mathf.Max(lean, Mine.Holding.Lean.magnitude);
                yield return null;
            }
            yield return Wait(.4f);
            Step("balance: hands off the keys it leaned " + lean.ToString("0.00", Plain) + " and " + (MyHealth.Tumbling ? "fell over" : "stood"));
            yield return Fresh("balance");

            // a long fall: limp in the air, hurt on the ground
            int before = MyHealth.Health;
            yield return To(Spot(-6f, 14f, 78f), 90f);
            yield return Until(() => MyHealth.Tumbling, 3f, "fall: the body goes limp");
            float high = Self.position.y - RigArena.O.y;
            Check(high > 2.5f, "fall: limp " + high.ToString("0.0", Plain) + " m above the ground, not on it");
            yield return RigSnap("rig_10_fall");
            yield return Until(() => MyHealth.Health < before, 4f, "fall: the ground costs health");
            Check(MyHealth.IsAlive && before - MyHealth.Health is > 15 and < 60, "fall: " + (before - MyHealth.Health) + " health for 14 m");
            yield return Fresh("fall");

            // a plain jump and a small drop stay what they were
            yield return To(Spot(-6f, 3f, 78f), 90f);
            yield return Wait(1.2f);
            Check(Upright, "fall: three metres do not knock anybody over");

            // hit by something of the cave
            before = MyHealth.Health;
            Check(body.Hit(new Vector3(5f, 4f, 0f), 6, false), "hit: it takes the player");
            yield return Until(() => MyHealth.Tumbling, 2f, "hit: the body flies");
            Check(before - MyHealth.Health == 6, "hit: it costs " + (before - MyHealth.Health));
            Check(!body.Hit(new Vector3(5f, 4f, 0f), 6, true), "hit: nobody is hit again while lying there");
            yield return Fresh("hit");

            // deadly: the body flies, and it stays
            yield return To(Spot(-6f, 0f, 78f), 90f);
            Mark("dying");
            yield return Wait(.5f);
            body.Hit(new Vector3(6f, 5f, 0f), 999, true);
            yield return Until(() => !MyHealth.IsAlive, 2f, "death: the hit is deadly");
            yield return Wait(8f);
            Check(BodyOff(MinerFigure(false)) < .5f, "death: the own copy lies where the host says, off by " + BodyOff(MinerFigure(false)).ToString("0.00", Plain));
            Check(Flat(MinerFigure(false).Tumble.Hips, Spot(-6f, 0f, 78f)) > 1f, "death: it was thrown, " + Place3(MinerFigure(false).Tumble.Hips));
            Write("BODY " + Text3(MinerFigure(false).Tumble.Hips));
            Mark("dead");
            yield return Until(() => MyHealth.IsAlive, 70f, "death: the host brings the client back");
            yield return Wait(1f);
            Check(MinerFigure(false).Tumble == null && Upright, "death: it walks again and has its body back");
        }

        private static string Text3(Vector3 p) => p.x.ToString("0.00", Plain) + " " + p.y.ToString("0.00", Plain) + " " + p.z.ToString("0.00", Plain);

        private IEnumerator RigWatchDeath()
        {
            yield return Until(() => Marked("client", "dying"), 180f, "death: the client is ready");
            if (failed) yield break;
            // Before a shift the day brings back whoever dies in the lobby (-lift checks that). Here the body has to lie longer.
            var clock = (MonoBehaviour)Day;
            clock.enabled = false;
            yield return To(Spot(-7f, 0f, 75.5f), 45f);
            yield return Until(() => Marked("client", "dead"), 30f, "death: the client lies dead");
            if (failed) yield break;
            var miner = MinerFigure(true);
            Check(miner && miner.Tumble != null && !miner.Tumble.Gone, "death: the host sees the body");
            var parts = Read("client", "BODY").Trim().Split(' ');
            var theirs = new Vector3(float.Parse(parts[0], Plain), float.Parse(parts[1], Plain), float.Parse(parts[2], Plain));
            float apart = (miner.Tumble.Hips - theirs).magnitude;
            Check(apart < .5f, "death: both see the body in one place, " + apart.ToString("0.00", Plain) + " m apart");
            var was = miner.Tumble.Hips;
            yield return Wait(36f);
            Check(miner.Tumble != null && !miner.Tumble.Gone && (miner.Tumble.Hips - was).magnitude < .4f, "death: 44 s later the body still lies there");
            Draw("rig_host_6_body", miner.Tumble.Hips + new Vector3(-1.6f, 1.5f, -1.6f), Quaternion.LookRotation(new Vector3(1.6f, -1.4f, 1.6f)));
            miner.GetComponent<PlayerHealth>().ServerRevive(Spot(-6f, .1f, 78f));
            yield return Wait(1f);
            Check(miner.Tumble == null, "death: whoever comes back takes the body along");
            clock.enabled = true;
        }

        private bool Upright => !MyHealth.Tumbling && MyHealth.IsAlive;

        private IEnumerator Fresh(string what)
        {
            yield return Until(() => Upright, 14f, what + ": the player stands again");
        }

        // Pictures work without a window too: in batch mode the camera draws into a texture of its own.
        private IEnumerator RigSnap(string name)
        {
            if (!Application.isBatchMode) { yield return Snap(name); yield break; }
            if (Camera.main != null) Draw(name, Camera.main.transform.position, Camera.main.transform.rotation);
        }

        // The other player from outside, to see how they hold on. The offset is in the axes of the world.
        private IEnumerator ViewOther(string name, Vector3 offset)
        {
            if (Other() == null || Camera.main == null) yield break;
            Vector3 at = Other().Body.position + Vector3.up * 1.1f, from = at + offset;
            Draw(name, from, Quaternion.LookRotation(at - from));
            yield return null;
        }

        private void Draw(string name, Vector3 at, Quaternion turn)
        {
            if (shots == null) return;
            System.IO.Directory.CreateDirectory(shots);
            var eye = new GameObject("Rig photo").AddComponent<Camera>();
            eye.CopyFrom(Camera.main);
            eye.enabled = false;
            eye.transform.SetPositionAndRotation(at, turn);
            var target = RenderTexture.GetTemporary(1280, 720, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            eye.targetTexture = target;
            eye.aspect = 1280f / 720f;
            eye.Render();
            var before = RenderTexture.active;
            RenderTexture.active = target;
            var picture = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            RenderTexture.active = before;
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(shots, name + ".png"), picture.EncodeToPNG());
            eye.targetTexture = null;
            RenderTexture.ReleaseTemporary(target);
            Destroy(picture);
            Destroy(eye.gameObject);
            Step("picture " + name);
        }

        private static string Place3(Vector3 p) => (p - RigArena.O).ToString("0.00");

        private IEnumerator RigStart()
        {
            Devices();
            PlayerLook.Unattended = true;
            yield return Until(() => InLobby() && Players == 2, 90f, "rig: both are in the lobby");
            if (failed) yield break;
            yield return Wait(1f);
            RigArena.Build();
            GameServices.LocalBody.Teleport(Host ? Spot(-10f, .1f, 2f) : Spot(-6f, .1f, 0f), 90f);
            yield return Wait(1f);
            Check(Mathf.Abs(Self.position.y - RigArena.O.y) < .3f, "rig: stands in the arena at " + Place3(Self.position));
            Mark("arena");
            yield return Until(() => Marked(Host ? "client" : "host", "arena"), 30f, "rig: the other one is there too");
        }

        // ---------- the host ----------

        private IEnumerator RigHost()
        {
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return RigStart();
            if (failed) yield break;

            // ---------- the rope, as somebody who watches ----------
            yield return Until(() => OtherHolds.Kind == HoldKind.Rope || Marked("client", "swung"), 30f, "swing: the client had its turn");
            Check(OtherHolds.Kind == HoldKind.Rope, "swing: the host sees who holds the rope");
            float widest = 0f, off = 0f, lowest = 0f;
            bool limpSeen = false;
            FrameWatch.Now(() =>
            {
                if (OtherHolds.Kind != HoldKind.Rope) return;
                limpSeen |= MinerFigure(true).IsLimp;
                var at = Other().Body.position;
                widest = Mathf.Max(widest, at.x - RigArena.O.x);
                lowest = Mathf.Min(lowest, at.y - RigArena.O.y);
                off = Mathf.Max(off, OtherMiss);
            });
            yield return Wait(1f);
            Check(MinerFigure(true).HangsUp, "swing: it hangs with the head up");
            yield return ViewOther("rig_host_1_swing", new Vector3(0f, .6f, -3.6f));
            for (float end = Time.time + 12f; OtherHolds.Kind == HoldKind.Rope && Time.time < end;) yield return null;
            FrameWatch.Now(null);
            Step("swing: seen as far as x " + widest.ToString("0.0", Plain) + ", hands off the rope by " + off.ToString("0.00", Plain));
            Check(off < .12f, "swing: the hands are on the rope as the host sees it");
            Check(limpSeen, "swing: the body hangs limp on the host's screen");
            Check(widest > 1.5f, "swing: the host sees the swing over the gap");

            // ---------- the shaft ----------
            yield return Until(() => OtherHolds.Kind == HoldKind.Descent && Other().Body.position.y < RigArena.O.y - 2.5f || Marked("client", "bottom"), 60f, "descent: the client is on its way");
            Check(OtherHolds.Kind == HoldKind.Descent, "descent: the host sees the client on the rope");
            Check(OtherMiss < .12f, "descent: its hands are on the rope, off by " + OtherMiss.ToString("0.00", Plain));
            Check(MinerFigure(true).Climbs && !MinerFigure(true).IsLimp, "descent: it climbs, it does not hang limp");
            yield return ViewOther("rig_host_2_descent", new Vector3(-.9f, 1.6f, -1.6f));
            yield return Until(() => Marked("client", "bottom"), 60f, "descent: the client is down");
            if (failed) yield break;
            yield return Wait(.4f);
            Check(Mathf.Abs(Other().Body.position.y - (RigArena.O.y - 10f)) < .4f, "descent: the host sees the client at the bottom, " + Place3(Other().Body.position));

            // ---------- the cart ----------
            yield return Until(() => Marked("client", "cartready"), 90f, "cart: the client is ready");
            if (failed) yield break;
            var cart = RigArena.TheCart;
            yield return To(RigArena.Rail(14f) + new Vector3(0f, .1f, -3.5f), 0f);
            var prefab = NetworkManager.Singleton.NetworkConfig.Prefabs.Prefabs.Select(p => p.Prefab).First(p => p && p.GetComponent<OreItem>() && !p.GetComponent<HeavyCrystal>());
            var ores = new OreItem[4];
            for (int i = 0; i < ores.Length; i++)
            {
                var o = Instantiate(prefab, cart.transform.TransformPoint(new Vector3(i % 2 * .3f - .15f, .95f, i / 2 * .5f - .25f)), Quaternion.identity);
                o.GetComponent<OreItem>().ServerSetup(0, 6f, 100 + i);
                o.GetComponent<NetworkObject>().Spawn();
                ores[i] = o.GetComponent<OreItem>();
                yield return Wait(.3f);
            }
            yield return Wait(1.5f);
            foreach (var o in ores) Check(cart.Inside(o.transform.position) && o.CanPickUp, "cart: ore lies in the cart and can be picked up, " + cart.transform.InverseTransformPoint(o.transform.position).ToString("0.00"));
            Write("ORES " + string.Join(" ", ores.Select(o => o.NetworkObjectId)));
            Mark("loaded");
            yield return Until(() => OtherHolds.Kind == HoldKind.CartPush && cart.Sim.V > 1f || Marked("client", "pushed"), 20f, "cart: the client pushes");
            Check(OtherHolds.Kind == HoldKind.CartPush && OtherMiss < .12f, "cart: the host sees its hands on the handle, off by " + OtherMiss.ToString("0.00", Plain));
            yield return ViewOther("rig_host_3_push", new Vector3(.8f, .9f, -3.4f));
            yield return Until(() => Marked("client", "pushed"), 40f, "cart: the client has pushed");
            yield return Wait(1f);
            Write("CART " + cart.Sim.S.ToString("0.000", Plain));
            foreach (var o in ores) Check(o && cart.Inside(o.transform.position), "cart: the ore came along");
            yield return Until(() => Marked("client", "tipped"), 30f, "cart: the client has tipped it");
            yield return Wait(2.5f);
            foreach (var o in ores)
                Check(o && !cart.Inside(o.transform.position) && o.CanPickUp && o.transform.position.y > RigArena.Rail(cart.Sim.S).y - .1f && Flat(o.transform.position, cart.transform.position) < 2.4f,
                    "cart: the ore lies whole beside it, " + (o ? cart.transform.InverseTransformPoint(o.transform.position).ToString("0.00") : "gone"));

            // The client sits in the cart, the host shoves it downhill.
            yield return Until(() => Marked("client", "inside"), 40f, "ride: the client sits in the cart");
            if (failed) yield break;
            yield return To(cart.StandAt(false, 0f, cart.transform.position.y), 90f);
            yield return TapE();
            yield return Wait(.3f);
            Check(Mine.Holding.Kind == HoldKind.CartPush, "ride: the host holds the cart");
            Keep(Key.W, Key.LeftShift);
            yield return Wait(2.2f);
            Keep(Key.W);
            yield return TapE();
            Keep();
            yield return ViewOther("rig_host_4_ride", new Vector3(1.6f, .8f, -2.8f));
            Check(OtherMiss < .12f, "ride: the hands of the rider are on the rim, off by " + OtherMiss.ToString("0.00", Plain));
            Step("ride: let go at " + cart.Sim.V.ToString("0.0", Plain) + " m/s");
            float fastest = 0f, gap = 0f;
            FrameWatch.Now(() =>
            {
                fastest = Mathf.Max(fastest, cart.Sim.V);
                if (OtherHolds.Kind == HoldKind.CartRide) gap = Mathf.Max(gap, (Other().Body.position - cart.SeatAt).magnitude);
            });
            for (float end = Time.time + 20f; cart.Sim.Blows == 0 && Time.time < end;) yield return null;
            FrameWatch.Now(null);
            Step("ride: fastest " + fastest.ToString("0.0", Plain) + " m/s, rider off its seat by " + gap.ToString("0.00", Plain));
            Check(cart.Sim.Blows > 0 && fastest > 3.5f, "ride: the cart runs to the end of the rails");
            Check(gap < .1f, "ride: the rider stays on the seat as the host sees it");
            Mark("rode");
            yield return Until(() => Other() != null && Other().Body.GetComponent<PlayerHealth>().Tumbling, 3f, "ride: the client is thrown out");

            yield return RigWatchDeath();
            if (failed) yield break;
            yield return Until(() => Marked("client", "wet"), 90f, "water: the client swims");
            Check(OtherHolds.Kind == HoldKind.Swim, "water: the host sees it swim");
            yield return ViewOther("rig_host_5_swim", new Vector3(2.4f, 1.4f, -2.6f));
            yield return Until(() => Marked("client", "shoved"), 90f, "wreck: the client has shoved it");
            if (failed) yield break;
            Check(RigArena.Wreck.Off && RigArena.Wreck.Free && Vector3.Distance(RigArena.Wreck.transform.position, Parse(Read("client", "WRECK"))) < .02f, "wreck: both see it at " + Place3(RigArena.Wreck.transform.position));
            // With a wall behind it, it goes to the other side.
            RigArena.Walled.AskShove(Spot(7f, 0f, 124f));
            yield return Wait(1.3f);
            Check(RigArena.Walled.Free && RigArena.Walled.transform.position.z < RigArena.O.z + 124.5f, "wreck: the wall turns it round, it lies at " + Place3(RigArena.Walled.transform.position));
            Write("WALLED " + Numbers(RigArena.Walled.transform.position));
            Mark("walled");
            yield return Until(() => Marked("client", "rigdone"), 90f, "rig: the client is through");
            yield return StoppedByBodies(cart);
            if (failed) yield break;
            // Hit by another cart: it stands at the end of the rails and is shoved back up a little.
            cart.Sim.S = RigArena.TrackLength - 2f;
            yield return Wait(.5f);
            float stood = cart.Sim.S;
            cart.Struck(-cart.transform.forward * 5f);
            yield return Wait(2f);
            Check(stood - cart.Sim.S is > .4f and < 2f && cart.Sim.V == 0f, "cart: struck, it is shoved a little and stands, " + (stood - cart.Sim.S).ToString("0.0", Plain) + " m");
            // The same downhill, where nothing but the brake can hold it.
            cart.Sim.S = stood = 14f;
            yield return Wait(.5f);
            cart.Struck(cart.transform.forward * 9f);
            yield return Wait(2.5f);
            Check(cart.Sim.S - stood is > .4f and < 2f && cart.Sim.V == 0f, "cart: struck hard downhill it stands again after " + (cart.Sim.S - stood).ToString("0.0", Plain) + " m");
            foreach (var o in ores) if (o) o.GetComponent<NetworkObject>().Despawn();
            yield return HeapedCart(cart, prefab);
            Mark("end");
            yield return Wait(1.5f);
        }

        private static void Roll(OreCart cart, float s, float v)
        {
            cart.Sim.S = s;
            cart.Sim.V = v;
            cart.Sim.Braked = v == 0f;
        }

        // Host: the cart rolls at somebody. Slowly a body stops it for good, fast it bowls the body over and loses speed.
        private IEnumerator StoppedByBodies(OreCart cart)
        {
            Roll(cart, 9f, 0f);
            yield return To(RigArena.Rail(9f) + new Vector3(0f, 0f, 3f), 180f);
            Mark("rollready");
            yield return Until(() => Marked("client", "inway"), 30f, "body: the client stands on the rails");
            if (failed) yield break;
            Roll(cart, 9f, 2f);
            yield return Wait(3f);
            var other = Other().Body.GetComponent<PlayerHealth>();
            Check(cart.Sim.V == 0f && cart.Sim.Braked && cart.Sim.S is > 11.5f and < 14.2f, "body: the client stopped it, it stands at " + cart.Sim.S.ToString("0.00", Plain));
            Check(!other.Tumbling, "body: the client is still on its feet");
            yield return ViewOther("rig_host_8_body", new Vector3(-1.2f, .8f, -3.4f));
            float stood = cart.Sim.S;
            Mark("stopped");
            yield return Until(() => Marked("client", "aside"), 20f, "body: the client steps aside");
            if (failed) yield break;
            yield return Wait(1.5f);
            Check(cart.Sim.S == stood, "body: it stays where it was stopped");

            // Uphill, against the host at the end with the handle.
            Roll(cart, 14f, 0f);
            yield return Wait(.4f);
            yield return To(cart.transform.TransformPoint(new Vector3(0f, 0f, -2.2f)), 90f);
            Roll(cart, 14f, -2.6f);
            yield return Wait(2f);
            Check(cart.Sim.V == 0f && Upright && 14f - cart.Sim.S is > .5f and < 1.9f, "body: the host stopped it with its own, after " + (14f - cart.Sim.S).ToString("0.00", Plain) + " m");

            yield return To(RigArena.Rail(9f) + new Vector3(0f, 0f, 3f), 180f);
            Roll(cart, 9f, 0f);
            Mark("fast");
            yield return Until(() => Marked("client", "inway2"), 20f, "body: the client stands there again");
            if (failed) yield break;
            Roll(cart, 9f, 5f);
            float before = 0f;
            for (float end = Time.time + 4f; !other.Tumbling && Time.time < end;)
            {
                before = cart.Sim.V;
                yield return null;
            }
            yield return Wait(.15f);
            Check(other.Tumbling && cart.Sim.V < before * .7f, "body: fast it knocks the client over and slows from " + before.ToString("0.0", Plain) + " to " + cart.Sim.V.ToString("0.0", Plain) + " m/s");
            Roll(cart, cart.Sim.S, 0f);
            Mark("bowled");
            yield return Until(() => Marked("client", "clear"), 25f, "body: the client is off the rails");
        }

        private IEnumerator StandInTheWay()
        {
            yield return Until(() => Marked("host", "rollready"), 30f, "body: the cart is ready");
            if (failed) yield break;
            yield return To(RigArena.Rail(14f), -90f);
            Mark("inway");
            yield return Until(() => Marked("host", "stopped"), 20f, "body: it has been stopped");
            if (failed) yield break;
            Check(Upright, "body: it did not knock the client over");
            yield return To(RigArena.Rail(14f) + new Vector3(0f, 0f, -3f), 0f);
            Mark("aside");
            yield return Until(() => Marked("host", "fast"), 30f, "body: now a fast one");
            if (failed) yield break;
            yield return To(RigArena.Rail(14f), -90f);
            Mark("inway2");
            yield return Until(() => Marked("host", "bowled"), 20f, "body: it was fast");
            yield return Fresh("body");
            yield return To(RigArena.Rail(14f) + new Vector3(0f, 0f, -3f), 0f);
            Mark("clear");
        }

        // A cart heaped over its rim starts, stops and changes direction again and again, and nothing may fall out of it.
        private IEnumerator HeapedCart(OreCart cart, GameObject prefab)
        {
            cart.Sim.V = 0f;
            cart.Sim.Braked = true;
            cart.Sim.S = 14f;
            yield return Wait(1f);
            var all = new System.Collections.Generic.List<OreItem>();
            OreItem Drop(Vector3 at, float kg, int seed)
            {
                var o = Instantiate(prefab, cart.transform.TransformPoint(at), Quaternion.Euler(seed * 40f, seed * 70f, 0f)).GetComponent<OreItem>();
                o.ServerSetup(1 + seed % 25, kg, 200 + seed);
                o.GetComponent<NetworkObject>().Spawn();
                all.Add(o);
                return o;
            }
            for (int i = 0; i < 22; i++)
            {
                Drop(new Vector3(i % 2 * .34f - .17f, 1.35f, i / 2 % 3 * .4f - .4f), 3f + i % 4 * 2.5f, i);
                yield return Wait(.3f);
            }
            yield return Wait(2f);
            // What rolled off while it was being filled does not count.
            var full = all.Where(o => o && cart.Inside(o.transform.position)).ToList();
            float top = full.Max(o => cart.transform.InverseTransformPoint(o.transform.position).y);
            Step("heap: " + full.Count + " of " + all.Count + " stayed in it, the highest at " + top.ToString("0.00", Plain) + ", rim " + OreCart.Rim.ToString("0.00", Plain));
            Check(full.Count >= 8 && full.All(o => o.CanPickUp), "heap: every piece can be picked up");
            Write("HEAP " + string.Join(" ", full.Select(o => o.NetworkObjectId)));
            Mark("heap");
            yield return Wait(1f);
            int lost = 0;
            for (int i = 0; i < 8; i++)
            {
                cart.Sim.Braked = false;
                cart.Sim.V = i % 2 == 0 ? 3.5f : -3.5f;
                yield return Wait(1.1f);
                cart.Sim.V = 0f;
                cart.Sim.Braked = true;
                yield return Wait(1.3f);
                int now = full.Count(o => !o || !cart.Inside(o.transform.position));
                if (now > lost) Step("heap: stop " + (i + 1) + ", " + now + " of " + full.Count + " are out");
                lost = Mathf.Max(lost, now);
            }
            Check(lost == 0, "heap: after eight stops nothing fell out, lost " + lost + " of " + full.Count);
            yield return RigSnap("rig_host_7_heap");
            Mark("heaped");

            // The client picks one out of the standing cart with its own hands.
            full.RemoveAll(o => !o || !cart.Inside(o.transform.position));
            yield return Until(() => Marked("client", "took"), 40f, "heap: the client had its hands in it");
            if (failed) yield break;
            ulong took = ulong.Parse(Read("client", "TOOK").Trim());
            var hers = full.FirstOrDefault(o => o.NetworkObjectId == took);
            Check(hers && !cart.Inside(hers.transform.position), "heap: what the client took is out of the cart and stays out");
            full.Remove(hers);
            Check(full.All(o => o && cart.Inside(o.transform.position)), "heap: the others stayed when the client took one, out: " + full.Count(o => !o || !cart.Inside(o.transform.position)));

            // The lowest piece is taken from under the others: they settle and stay.
            var low = full.OrderBy(o => cart.transform.InverseTransformPoint(o.transform.position).y).First();
            yield return To(cart.transform.position - cart.transform.right * 1.2f, 0f);
            low.ServerInteract(NetworkManager.Singleton.LocalClientId);
            Check(low.IsCarried, "heap: a piece can be taken out of it");
            yield return Wait(3f);
            full.Remove(low);
            Check(full.All(o => o && cart.Inside(o.transform.position)), "heap: the others stay when one is taken, out: " + full.Count(o => !o || !cart.Inside(o.transform.position)));
            Check(!cart.Inside(low.transform.position) || low.IsCarried, "heap: the taken piece does not jump back");

            // Somebody joins while the loaded cart stands, and then it rolls.
            full.RemoveAll(o => !o || !cart.Inside(o.transform.position));
            Write("LATE " + string.Join(" ", full.Select(o => o.NetworkObjectId)));
            Mark("stands");
            yield return Until(() => Marked("client", "again"), 120f, "late: the client has left and joined again");
            if (failed) yield break;
            cart.Sim.Braked = false;
            cart.Sim.V = 3.5f;
            yield return Wait(1.1f);
            cart.Sim.V = 0f;
            cart.Sim.Braked = true;
            yield return Wait(1.3f);
            Write("CARTLATE " + cart.Sim.S.ToString("0.000", Plain));
            Mark("rolled");
            Check(full.All(o => o && cart.Inside(o.transform.position)), "late: the load is still in it");
            yield return Until(() => Marked("client", "saw"), 30f, "late: the client has seen it roll");

            // A carrier lets ore go over an empty cart that rolls.
            foreach (var o in all) if (o) o.GetComponent<NetworkObject>().Despawn();
            all.Clear();
            yield return Wait(.6f);
            var late = Drop(new Vector3(-2.2f, .8f, 0f), 4f, 1);
            yield return Wait(1f);
            cart.Sim.S = 14f;
            cart.Sim.Braked = false;
            cart.Sim.V = 3.5f;
            yield return Wait(.3f);
            late.SetCarrier(Hands(Self));
            Check(late.IsCarried, "heap: the host carries a piece");
            late.ServerRelease(cart.transform.TransformPoint(new Vector3(0f, 1.3f, .2f)), Quaternion.identity, false);
            late.Throw(cart.transform.forward * cart.Sim.V);
            yield return Wait(1f);
            var spot = cart.transform.InverseTransformPoint(late.transform.position);
            Check(cart.Inside(late.transform.position) && spot.y < .95f, "heap: let go over the rolling cart it lies at the bottom, " + spot.ToString("0.00"));
            cart.Sim.V = 0f;
            cart.Sim.Braked = true;
            yield return Wait(1.5f);
            Check(cart.Inside(late.transform.position) && late.CanPickUp, "heap: and it is still there when the cart stands");
            yield return IntoTheCart(cart, Drop);
            foreach (var o in all) if (o) o.GetComponent<NetworkObject>().Despawn();
        }

        // Ore let go by somebody who stands at the cart and looks into it, and ore let go over a cart that rolls away below it.
        private IEnumerator IntoTheCart(OreCart cart, Func<Vector3, float, int, OreItem> drop)
        {
            cart.Sim.S = 14f;
            yield return Wait(.5f);
            int missed = 0;
            var spots = new[] { new Vector3(1.02f, 0f, 0f), new Vector3(-1.02f, 0f, 0f), new Vector3(1.02f, 0f, .4f), new Vector3(-1.02f, 0f, -.4f), new Vector3(0f, 0f, 1.35f) };
            for (int i = 0; i < spots.Length; i++)
            {
                var eyes = Part<Transform>(Fingers, "eyes");
                yield return To(cart.transform.TransformPoint(spots[i]), 0f);
                LookAt(cart.transform.TransformPoint(new Vector3(0f, OreCart.Rim, spots[i].z * .5f)));
                yield return Wait(.3f);
                var ore = drop(new Vector3(-3f - i * .3f, .6f, 1.6f), 1.5f + i * 2f, 2 + i);
                yield return null;
                ore.SetCarrier(Hands(Self));
                yield return Wait(.25f);
                // The hands of a test hold no button, so they may have let go by themselves. That goes the same way.
                if (ore.IsCarried) Hands(Self).ServerDrop(eyes, eyes.localRotation, Hands(Self).ViewGrip);
                yield return Wait(1.2f);
                var at = cart.transform.InverseTransformPoint(ore.transform.position);
                bool inside = cart.Inside(ore.transform.position);
                Step("into: from " + spots[i].ToString("0.0") + " it went to " + at.ToString("0.00") + (inside ? "" : ", beside the cart"));
                if (!inside) missed++;
            }
            Check(missed == 0, "into: ore let go while looking into the cart lands in it, missed " + missed + " of " + spots.Length);

            // Out of its way, or the body stops it.
            yield return To(cart.transform.TransformPoint(new Vector3(-2.6f, 0f, -2f)), 0f);
            missed = 0;
            for (int i = 0; i < 10; i++)
            {
                cart.Sim.S = 14f;
                cart.Sim.V = 0f;
                cart.Sim.Braked = true;
                yield return Wait(.4f);
                cart.Sim.Braked = false;
                cart.Sim.V = 2.7f;
                // Another moment of the cart's own rhythm each time.
                yield return Wait(.15f + i * .037f);
                var ore = drop(new Vector3(0f, 1.35f, .1f), 3f, 3 + i);
                yield return Wait(1f);
                if (!cart.Inside(ore.transform.position))
                {
                    missed++;
                    Step("into: drop " + (i + 1) + " fell out, " + cart.transform.InverseTransformPoint(ore.transform.position).ToString("0.00"));
                }
                ore.GetComponent<NetworkObject>().Despawn();
            }
            cart.Sim.V = 0f;
            cart.Sim.Braked = true;
            Check(missed == 0, "into: ore let go over the rolling cart stays in it, lost " + missed + " of 10");
        }

        // ---------- the client ----------

        private IEnumerator RigClient()
        {
            yield return Join("join");
            if (failed) yield break;
            yield return RigStart();
            if (failed) yield break;
            var body = GameServices.LocalBody;
            int health = MyHealth.Health;

            // ---------- swing over the gap ----------
            yield return To(Spot(-2.75f, 0f, 0f), 90f);
            string hint = CaveRig.Hint(Self.position, out var act);
            Check(hint == "[E] Grab the rope" && act != null, "swing: the rope offers itself: " + hint);
            yield return RigSnap("rig_1_rope");
            yield return TapE();
            Check(Mine.Holding.Kind == HoldKind.Rope, "swing: the client holds the rope");
            Keep(Key.W);
            float speed = 0f, low = 0f;
            for (float end = Time.time + 9f; Time.time < end && (body.Driver != null && !(Self.position.x > RigArena.O.x + 2.7f && body.Velocity.x > .5f));)
            {
                yield return null;
                speed = Mathf.Max(speed, body.Velocity.magnitude);
                low = Mathf.Min(low, Self.position.y - RigArena.O.y);
            }
            Step("swing: at " + Place3(Self.position) + ", fastest " + speed.ToString("0.0", Plain) + ", lowest " + low.ToString("0.0", Plain));
            Keep(Key.Space);
            yield return Wait(.12f);
            yield return Balancing();
            yield return Wait(1f);
            Check(Upright, "swing: balanced, it lands on its feet");
            Check(body.Driver == null && Self.position.x > RigArena.O.x + 2.3f && Mathf.Abs(Self.position.y - RigArena.O.y) < .3f, "swing: it stands on the other side, " + Place3(Self.position));
            Check(MyHealth.Health == health, "swing: no harm done, health " + MyHealth.Health);

            Mark("swung");

            // ---------- down the shaft and up again ----------
            yield return To(Spot(-3.1f, 0f, 30f), 90f);
            hint = CaveRig.Hint(Self.position, out act);
            Check(hint == "[E] Go down the rope", "descent: the rope offers itself: " + hint);
            yield return TapE();
            Keep(Key.S);
            yield return Wait(2.2f);
            GameServices.LocalBody.LookAt(90f, -28f);
            yield return Wait(.15f);
            yield return RigSnap("rig_2_descent");
            Check(MyMiss < .12f, "descent: the own hands are on the rope, off by " + MyMiss.ToString("0.00", Plain));
            Step("descent: under way at " + Place3(Self.position));
            Check(Mine.Holding.Kind == HoldKind.Descent, "descent: the client hangs on the rope");
            yield return Until(() => body.Driver == null, 12f, "descent: it reaches the bottom");
            Keep();
            yield return Wait(.6f);
            Check(Self.position.y < RigArena.O.y - 9.7f && Upright && MyHealth.Health == health, "descent: it stands there unhurt, " + Place3(Self.position) + " health " + MyHealth.Health);
            // ---------- out of a jump, with E held before the rope is in reach ----------
            yield return To(Spot(-2.9f, 0f, 30f), 90f);
            Keep(Key.W, Key.Space);
            yield return Wait(.12f);
            Keep(Key.W, Key.E);
            yield return Until(() => Mine.Holding.Kind == HoldKind.Descent, 2f, "jump: the client caught the rope in the air");
            Keep(Key.W);
            yield return Wait(.6f);
            Check(Mine.Holding.Kind == HoldKind.Descent && Self.position.y > RigArena.O.y - 4f && Upright, "jump: it hangs there, W of the run-up does not climb yet, " + Place3(Self.position));
            Check(MyMiss < .12f, "jump: the own hands are on the rope, off by " + MyMiss.ToString("0.00", Plain));
            yield return RigSnap("rig_2_caught");
            Keep(Key.S);
            yield return Until(() => body.Driver == null, 12f, "jump: down to the bottom");
            Keep();
            yield return Wait(.6f);
            Check(Upright && Self.position.y < RigArena.O.y - 9.7f, "jump: it stands at the bottom, " + Place3(Self.position));
            Mark("bottom");
            yield return Wait(1.5f);
            hint = CaveRig.Hint(Self.position, out act);
            Check(hint == "[E] Climb the rope", "descent: the way up: " + hint);
            yield return TapE();
            Keep(Key.W);
            yield return Until(() => body.Driver == null, 16f, "descent: it is up again");
            Keep();
            yield return Wait(.6f);
            Check(Mathf.Abs(Self.position.y - RigArena.O.y) < .3f && Flat(Self.position, Spot(-3.1f, 0f, 30f)) < .8f, "descent: it stands at the edge, " + Place3(Self.position));
            // a second jump, E only over the open shaft: the rope is caught in the air
            yield return To(Spot(-2.9f, 0f, 30f), 90f);
            Keep(Key.W, Key.Space);
            yield return Wait(.2f);
            // over the edge itself the rope still offers the way down
            for (float end = Time.time + 1f; (hint = CaveRig.Hint(Self.position, out act)) != "[E] Grab the rope" && Time.time < end;) yield return null;
            Check(hint == "[E] Grab the rope", "catch: the rope offers itself in the air: " + hint);
            Keep(Key.W, Key.E);
            yield return Until(() => Mine.Holding.Kind == HoldKind.Descent, 2f, "catch: the client caught the rope over the shaft");
            Keep(Key.W);
            yield return Wait(.6f);
            Check(Mine.Holding.Kind == HoldKind.Descent && Self.position.y > RigArena.O.y - 4f && Upright, "catch: it hangs there, " + Place3(Self.position));
            Check(MyMiss < .12f, "catch: the own hands are on the rope, off by " + MyMiss.ToString("0.00", Plain));
            Keep(Key.S, Key.LeftShift);
            yield return Until(() => MyHealth.Tumbling, 8f, "descent: whoever slides down too fast falls over");
            Keep();
            yield return Fresh("descent");
            Check(MyHealth.Health >= health - 20, "descent: the slide costs little, health " + MyHealth.Health);

            // ---------- the railing ----------
            // Between two posts (75 and 78): the ropes give way, a post is solid and stops the falling body.
            yield return To(Spot(-3f, 0f, 76.5f), 90f);
            Keep(Key.W);
            yield return Wait(1.6f);
            Check(Self.position.x < RigArena.O.x && Self.position.x > RigArena.O.x - 1.2f && Upright, "railing: it holds back a walking player, " + Place3(Self.position));
            GameServices.LocalBody.LookAt(90f, 48f);
            yield return Wait(.2f);
            yield return RigSnap("rig_3_railing");
            yield return To(Spot(-7f, 0f, 76.5f), 90f);
            Keep(Key.W, Key.LeftShift);
            float quickest = 0f, slowestFrame = 0f, nearest = 9f;
            FrameWatch.Now(() =>
            {
                quickest = Mathf.Max(quickest, GameServices.LocalBody.Velocity.x);
                slowestFrame = Mathf.Max(slowestFrame, Time.deltaTime);
                nearest = Mathf.Min(nearest, RigArena.O.x - Self.position.x);
            });
            yield return Until(() => MyHealth.Tumbling, 4f, "railing: a running player goes over it");
            FrameWatch.Now(null);
            Keep();
            Step("measure railing: ran up to " + quickest.ToString("0.0", Plain) + " m/s with health " + MyHealth.Health + ", came as near as " + nearest.ToString("0.00", Plain) + " m, slowest frame " +
                 (slowestFrame * 1000f).ToString("0", Plain) + " ms");
            yield return Fresh("railing");
            Check(Self.position.x > RigArena.O.x, "railing: it lands on the other side, " + Place3(Self.position));

            // ---------- the cart ----------
            var cart = RigArena.TheCart;
            yield return To(RigArena.Rail(6.4f) + new Vector3(0f, .1f, 0f), 90f);
            Mark("cartready");
            yield return Until(() => Marked("host", "loaded"), 40f, "cart: the ore is in it");
            if (failed) yield break;
            var ores = Read("host", "ORES").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Where(w => ulong.TryParse(w, out _)).Select(w => NetworkManager.Singleton.SpawnManager.SpawnedObjects[ulong.Parse(w)]).ToArray();
            yield return RigSnap("rig_4_cart");
            hint = CaveRig.Hint(Self.position, out act);
            Check(hint == "[E] Hold the cart", "cart: the handle offers itself: " + hint);
            yield return TapE();
            Check(Mine.Holding.Kind == HoldKind.CartPush, "cart: the client holds it");
            float from = cart.Sim.S, drift = 0f, away = 0f;
            var rest = ores.Select(o => cart.transform.InverseTransformPoint(o.transform.position)).ToArray();
            Keep(Key.W);
            FrameWatch.Now(() =>
            {
                if (cart.Sim.V < .3f) return;
                for (int i = 0; i < ores.Length; i++) drift = Mathf.Max(drift, (cart.transform.InverseTransformPoint(ores[i].transform.position) - rest[i]).magnitude);
                away = Mathf.Max(away, Flat(Self.position, cart.StandAt(false, 0f, Self.position.y)));
            });
            yield return Wait(4f);
            FrameWatch.Now(null);
            GameServices.LocalBody.LookAt(90f, 38f);
            yield return Wait(.15f);
            yield return RigSnap("rig_5_push");
            Keep();
            Step("cart: pushed " + (cart.Sim.S - from).ToString("0.0", Plain) + " m, ore moved in it by " + drift.ToString("0.00", Plain) + ", player off the handle by " + away.ToString("0.00", Plain));
            Check(cart.Sim.S - from > 5f, "cart: it rolls when it is pushed");
            Check(drift < .3f, "cart: the ore lies still in it on the client");
            yield return Until(() => Mathf.Abs(cart.Sim.V) < .02f, 5f, "cart: held back, it stands on the slope");
            yield return Wait(1f);
            Mark("pushed");
            yield return Until(() => Read("host", "CART") != null, 10f, "cart: the host says where it is");
            yield return Wait(.5f);
            float hosts = float.Parse(Read("host", "CART").Trim().Split(' ').Last(), Plain);
            Check(Mathf.Abs(hosts - cart.Sim.S) < .05f, "cart: both see it in the same place, " + hosts.ToString("0.00", Plain) + " and " + cart.Sim.S.ToString("0.00", Plain));
            yield return TapE();
            yield return Wait(.6f);
            Check(body.Driver == null, "cart: let go");
            yield return To(cart.transform.position + new Vector3(0f, 0f, -1.2f), 0f);
            Check(cart.Sim.V == 0f, "cart: left alone it stands on its brake");
            yield return Until(() => { hint = CaveRig.Hint(Self.position, out act); return hint == "[E] Tip out the ore"; }, 3f, "cart: it offers to be tipped");
            yield return TapE();
            Mark("tipped");
            yield return Wait(.6f);
            yield return RigSnap("rig_6_tip");
            yield return Wait(3f);
            yield return To(cart.transform.position + new Vector3(0f, 0f, 1.2f), 180f);
            yield return Until(() => { hint = CaveRig.Hint(Self.position, out act); return hint == "[E] Climb in"; }, 3f, "ride: the empty cart offers a seat");
            yield return TapE();
            yield return Wait(.6f);
            Check(Mine.Holding.Kind == HoldKind.CartRide, "ride: the client sits in it");
            Mark("inside");
            float top = 0f;
            for (float end = Time.time + 40f; Time.time < end && !MyHealth.Tumbling;)
            {
                yield return null;
                top = Mathf.Max(top, Mathf.Abs(cart.Sim.V));
            }
            Check(MyHealth.Tumbling, "ride: thrown out at the end of the rails, fastest " + top.ToString("0.0", Plain));
            yield return Fresh("ride");
            Check(Self.position.y > RigArena.Rail(RigArena.TrackLength + 22f).y - .5f && Self.position.y < RigArena.O.y, "ride: landed at " + Place3(Self.position) + ", health " + MyHealth.Health);
            yield return Until(() => Marked("host", "rode"), 10f, "ride: the host saw it too");

            // ---------- a springy cap ----------
            yield return To(Spot(-5f, 0f, 78f), 90f);
            int whole = MyHealth.Health;
            CaveRig.Bounce(body, 14.5f);
            float peak = 0f;
            for (float end = Time.time + 4f; Time.time < end && (body.Driver != null || peak < .5f);)
            {
                yield return null;
                peak = Mathf.Max(peak, Self.position.y - RigArena.O.y);
            }
            yield return Wait(.8f);
            Check(Mathf.Abs(peak - 5.84f) < .35f, "spring: it goes up " + peak.ToString("0.0", Plain) + " m");
            Check(Upright && MyHealth.Health == whole && body.Driver == null, "spring: a soft landing, health " + MyHealth.Health);

            yield return RigDangers();
            if (failed) yield break;

            // ---------- water ----------
            yield return To(Spot(-2f, 0f, 92f), 90f);
            Keep(Key.W);
            yield return Until(() => Mine.Holding.Kind == HoldKind.Swim, 5f, "water: walking in, it swims");
            yield return Wait(1f);
            Keep();
            yield return Wait(3f);
            float deep = RigArena.Pool.Level - Self.position.y;
            Check(Mathf.Abs(deep - Swim.Float) < .15f, "water: it floats with the head out, feet " + deep.ToString("0.00", Plain) + " m deep");
            Mark("wet");
            yield return RigSnap("rig_7_swim");
            Keep(Key.W, Key.LeftCtrl);
            yield return Wait(2f);
            Keep(Key.LeftCtrl);
            yield return Wait(1.5f);
            Check(RigArena.Pool.Level - Self.position.y > 2.5f && body.Air < .98f, "water: it dives, feet " + (RigArena.Pool.Level - Self.position.y).ToString("0.0", Plain) + " m deep, air " + body.Air.ToString("0.00", Plain));
            // The lobby has no air of its own for this, so the test sets the one a cave has under water.
            CaveTest.Look.Air(Game.Murk, new Color(.10f, .12f, .13f), new Color(.05f, .06f, .07f), .085f, Color.gray);
            GameServices.LocalBody.LookAt(90f, -35f);
            yield return Wait(.2f);
            yield return RigSnap("rig_8_under");
            GameServices.LocalBody.LookAt(-90f, 0f);
            Keep(Key.Space, Key.W);
            yield return Until(() => body.Driver == null && body.Controller.isGrounded && Self.position.y > RigArena.O.y - .2f, 12f, "water: it climbs out over the edge");
            Keep();
            yield return Wait(.5f);
            Check(MyHealth.Health >= 1 && Upright, "water: out and well, " + Place3(Self.position) + " health " + MyHealth.Health);
            yield return To(Spot(8f, -.6f, 107f), 90f);
            yield return Wait(.5f);
            float z = Self.position.z;
            yield return Wait(2f);
            Check(Self.position.z - z > 1.4f, "water: the stream carries it, " + (Self.position.z - z).ToString("0.0", Plain) + " m in 2 s");

            // ---------- a wrecked cart on the rails ----------
            var wreck = RigArena.Wreck;
            Check(!wreck.Free, "wreck: it is in the way of a cart");
            yield return To(Spot(-6f, 0f, 124.1f), 0f);
            yield return Until(() => { hint = CaveRig.Hint(Self.position, out act); return hint == "[E] Shove it off the rails"; }, 3f, "wreck: it offers to be shoved");
            yield return RigSnap("rig_11_wreck");
            yield return TapE();
            yield return Until(() => wreck.Off && !wreck.Sliding, 4f, "wreck: it slides off");
            yield return Wait(.3f);
            Check(wreck.Free && wreck.transform.position.z > RigArena.O.z + 127.5f, "wreck: the rails are free, it lies away from the client at " + Place3(wreck.transform.position));
            Check(Upright && CaveRig.Hint(Self.position, out act) == null, "wreck: the client stands, and there is nothing left to shove");
            yield return RigSnap("rig_12_shoved");
            Write("WRECK " + Numbers(wreck.transform.position));
            Mark("shoved");
            yield return Until(() => Marked("host", "walled"), 30f, "wreck: the host shoves the other one");
            if (failed) yield break;
            yield return Wait(.5f);
            Check(RigArena.Walled.Off && Vector3.Distance(RigArena.Walled.transform.position, Parse(Read("host", "WALLED"))) < .02f, "wreck: both see the other one at " + Place3(RigArena.Walled.transform.position));
            Mark("rigdone");
            yield return StandInTheWay();
            if (failed) yield break;
            yield return Until(() => Marked("host", "heap"), 40f, "heap: the cart is full");
            if (failed) yield break;
            var heap = Read("host", "HEAP").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Where(w => ulong.TryParse(w, out _)).Select(w => NetworkManager.Singleton.SpawnManager.SpawnedObjects[ulong.Parse(w)]).ToArray();
            var truck = RigArena.TheCart;
            int outside = 0;
            FrameWatch.Now(() => outside = Mathf.Max(outside, heap.Count(o => !o || !truck.Inside(o.transform.position))));
            yield return Until(() => Marked("host", "heaped"), 40f, "heap: the cart has stopped eight times");
            FrameWatch.Now(null);
            Check(outside == 0, "heap: the client never saw one outside, most " + outside + " of " + heap.Length);

            // The topmost piece, taken with the right button while the cart stands.
            var top1 = heap.OrderByDescending(o => truck.transform.InverseTransformPoint(o.transform.position).y).First();
            Write("TOOK " + top1.NetworkObjectId);
            yield return To(truck.transform.position + truck.transform.right * 1.25f, 0f);
            yield return Grab();
            LookAt(top1.transform.position);
            yield return Wait(.5f);
            Check(Prompt == "Pick up ore", "heap: held ore offers itself, the hint says \"" + Prompt + "\"");
            Buttons(true);
            yield return Until(() => HasInHand(top1), 3f, "heap: the client holds a piece from the cart");
            yield return Wait(.5f);
            // Away from the cart, and there it is let go.
            GameServices.LocalBody.LookAt(180f, 0f);
            yield return Wait(.5f);
            Buttons(false);
            yield return Until(() => !HasInHand(top1), 3f, "heap: and lets it go beside the cart");
            yield return Wait(1.5f);
            Check(!truck.Inside(top1.transform.position), "heap: the client sees it lie outside");
            Mark("took");

            // Leaves and joins again while the loaded cart stands.
            yield return Until(() => Marked("host", "stands"), 40f, "late: the loaded cart stands");
            if (failed) yield break;
            RigArena.Clear();
            connection.Leave();
            yield return Until(InMenu, 15f, "late: the client left");
            yield return Wait(2f);
            yield return Join("late join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2, 60f, "late: it is back");
            if (failed) yield break;
            yield return Wait(1f);
            RigArena.Build();
            truck = RigArena.TheCart;
            GameServices.LocalBody.Teleport(RigArena.Rail(6.4f) + new Vector3(0f, .1f, -3.5f), 45f);
            yield return Wait(3.5f);
            heap = Read("host", "LATE").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Where(w => ulong.TryParse(w, out _)).Select(w => NetworkManager.Singleton.SpawnManager.SpawnedObjects[ulong.Parse(w)]).ToArray();
            int Out() => heap.Count(o => !o || !truck.Inside(o.transform.position));
            Check(heap.Length > 0 && Out() == 0, "late: whoever joins sees the load in the standing cart, outside " + Out() + " of " + heap.Length);
            var lay = heap.Select(o => truck.transform.InverseTransformPoint(o.transform.position)).ToArray();
            float slid = 0f;
            outside = 0;
            FrameWatch.Now(() =>
            {
                outside = Mathf.Max(outside, Out());
                for (int i = 0; i < heap.Length; i++) if (heap[i]) slid = Mathf.Max(slid, (truck.transform.InverseTransformPoint(heap[i].transform.position) - lay[i]).magnitude);
            });
            Mark("again");
            yield return Until(() => Marked("host", "rolled"), 30f, "late: the cart has rolled");
            FrameWatch.Now(null);
            Check(outside == 0 && slid < .3f, "late: nothing leaves it as it rolls, outside " + outside + ", moved in it by " + slid.ToString("0.00", Plain));
            float there = float.Parse(Read("host", "CARTLATE").Trim(), Plain);
            Check(Mathf.Abs(there - truck.Sim.S) < .05f, "late: both see the cart in the same place, " + there.ToString("0.00", Plain) + " and " + truck.Sim.S.ToString("0.00", Plain));
            Mark("saw");
            yield return Until(() => Marked("host", "end"), 90f, "rig: the host is through");
            RigArena.Clear();
        }
    }

    // Looks at the finished frame, after every other LateUpdate. In batch mode there may be no end of frame to wait for.
    [DefaultExecutionOrder(32000)]
    internal sealed class FrameWatch : MonoBehaviour
    {
        private static FrameWatch one;
        private Action look;

        public static void Now(Action what)
        {
            if (one == null) one = new GameObject("Frame watch").AddComponent<FrameWatch>();
            one.look = what;
        }

        private void LateUpdate() => look?.Invoke();
    }
}
