using System;
using System.Collections;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // -shaft: two windows, -netsmoke host -shaft -nomonster and -netsmoke client -shaft -nomonster. Nobody stays on the
    // wrong side of the lift.
    // 1. The host rides down on a heap its feet do not find, and steps off at the bottom: no fall of 52 m.
    // 2. The client upstairs calls the platform and rides down to the host in the room.
    // 3. The client dies there and comes back to life there, beside the crew. Then it goes up and calls it again.
    // 4. Both are upstairs: the platform comes by itself.
    public sealed partial class NetSmoke
    {
        private bool shaftRun;

        private static bool LiftAt(float level) => Mathf.Abs(GameServices.World.LiftLevel - level) < .01f && Mathf.Abs(GameServices.Lift.Goal - level) < .01f;

        // Two narrow blocks with a gap between them: the body rests on both, a ray from its middle goes through.
        private static GameObject Heap()
        {
            var heap = new GameObject("Test heap");
            heap.transform.SetParent(Platforms.Get(Platforms.Lift), false);
            foreach (float side in new[] { -.25f, .25f })
            {
                var block = new GameObject("Block").AddComponent<BoxCollider>();
                block.transform.SetParent(heap.transform, false);
                block.transform.localPosition = new Vector3(side, .35f, 2f);
                block.size = new Vector3(.2f, .7f, .8f);
            }
            return heap;
        }

        private IEnumerator ShaftHost()
        {
            var hosting = connection.HostAsync();
            yield return new WaitUntil(() => hosting.IsCompleted);
            Check(hosting.Result, "the host started on port " + port);
            if (!hosting.Result) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && GameServices.Lift != null, 90f, "the host sees 2 players");
            if (failed) yield break;
            yield return Wait(2f);

            // ---------- the ride on a heap ----------
            var heap = Heap();
            Physics.SyncTransforms();
            GameServices.LocalBody.Teleport(new Vector3(0f, .78f, 2f), -90f);
            yield return Wait(1f);
            Check(Self.position.y > .6f, "heap: the host stands on it, height " + Self.position.y.ToString("0.00", Plain));
            int health = Health();
            GameServices.Lift.Send(LiftBottom);
            yield return Until(() => LiftAt(LiftBottom), 30f, "heap: the platform reached the bottom");
            yield return Wait(.5f);
            Check(SelfAlive, "heap: the host rode down alive");
            Destroy(heap);
            yield return Wait(1.5f);
            Check(SelfAlive && Health() == health && !GameServices.LocalBody.Down,
                "heap: stepping off it is no fall, health " + (SelfAlive ? Health() : 0) + " of " + health);
            if (failed) yield break;

            // ---------- the client calls ----------
            GameServices.World.GetRoomSpawn(2, out var room, out float yaw);
            GameServices.LocalBody.Teleport(room, yaw);
            yield return Wait(.5f);
            Check(Self.position.y < LiftBottom + .5f && Self.position.y > LiftBottom - .5f, "room: the host stands on its floor, " + Text(Self.position));
            Mark("below");
            yield return Until(() => Marked("client", "down"), 90f, "call: the client came down with the platform");
            if (failed) yield break;

            // ---------- a death at the bottom ----------
            var other = Other();
            other.ServerKill(DeathCause.Other);
            yield return Wait(2f);
            Check(!other.IsAlive, "death: the client is dead for a moment");
            yield return Until(() => Other().IsAlive, 8f, "death: and lives again");
            yield return Until(() => Marked("client", "woke"), 20f, "death: it says where");
            yield return Until(() => Marked("client", "called2"), 60f, "call: the client called the platform once more");
            yield return Until(() => LiftAt(0f), 30f, "call: the platform went up empty");

            // ---------- everybody upstairs ----------
            GameServices.Lift.Send(LiftBottom);
            yield return Until(() => LiftAt(LiftBottom), 30f, "empty: the platform is below again");
            GameServices.LocalBody.Teleport(Place(0), -90f);
            yield return Until(() => LiftAt(0f), 30f, "empty: with nobody below it came up by itself");
            Mark("shaftdone");
            yield return Wait(2f);
        }

        private IEnumerator ShaftClient()
        {
            yield return Join("join");
            if (failed) yield break;
            yield return Until(() => InLobby() && Players == 2 && Day != null && GameServices.Lift != null, 90f, "the client sees 2 players");
            yield return Until(() => Marked("host", "below"), 90f, "call: the host is in the room");
            if (failed) yield break;
            yield return CallLift("call");
            if (failed) yield break;
            Check(Deck(-2.2f), "call: the client stands on the platform");
            yield return Wait(1f);
            Check(LiftAt(0f), "call: it waits for who called it, although the host is below");
            GameServices.Lift.Send(LiftBottom);
            yield return Until(() => LiftAt(LiftBottom), 30f, "call: the client rode down");
            yield return Wait(.5f);
            Mark("down");

            yield return Until(() => !SelfAlive, 20f, "death: the client died");
            yield return Until(() => SelfAlive, 12f, "death: and lives again");
            yield return Wait(1f);
            GameServices.World.GetRoomSpawn(1, out var room, out _);
            Check(Flat(Self.position, room) < 1f && Mathf.Abs(Self.position.y - LiftBottom) < .5f, "death: in the room beside the lift, " + Text(Self.position));
            yield return Snap("shaft_room");
            Mark("woke");

            GameServices.LocalBody.Teleport(Place(1), -90f);
            yield return Wait(1f);
            yield return CallLift("call 2");
            Mark("called2");
            yield return Until(() => Marked("host", "shaftdone"), 120f, "the host is done");
        }

        // Upstairs at the edge, looking into the shaft: E calls the platform.
        private IEnumerator CallLift(string what)
        {
            Check(LiftAt(LiftBottom), what + ": the platform is below");
            GameServices.LocalBody.Teleport(new Vector3(-7.6f, .3f, 0f), 90f);
            yield return Wait(1f);
            Check(Self.position.y > -1f, what + ": the client stands at the edge, " + Text(Self.position));
            var lift = FindFirstObjectByType<CaveTest.Lift>();
            string hint = lift.Call(out Action act);
            Check(act != null && GameServices.LocalBody.UseTaken, what + ": the edge offers E, \"" + hint + "\"");
            yield return Snap("shaft_call");
            if (act == null) yield break;
            act();
            yield return Until(() => LiftAt(0f), 30f, what + ": the platform came up");
        }
    }
}
