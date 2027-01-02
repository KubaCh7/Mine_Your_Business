using System.Collections.Generic;
using CaveTest;
using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Audio
{
    // The menu, the train, the lift and the air of the lobby and the caves.
    public sealed partial class GameSounds
    {
        private const float TrainNose = 4.7f, TrainTail = -32.95f, TrainTop = 12, BrakeFrom = 7.2f;
        private const float FreightNose = 5.3f, FreightTail = -56, Bogies = 12.5f;

        private Train.Stage stage;
        private float doors, railDone, trainSpeed, trainAt, hornAt = -9;
        private bool braked, doorsKnown;
        private int liftWay, twinWay;
        private Transform twin;
        private float twinY, twinAt;
        private float nextWhisper, nextFar, streamAt;
        private string lastFar;
        private Vector3 stream;
        private bool streaming;
        private readonly List<Lamp> fires = new List<Lamp>();
        private float firesAt;

        private void ForgetPlaces()
        {
            stage = Train.Stage.Away;
            doorsKnown = braked = streaming = false;
            liftWay = twinWay = 0;
            twin = null;
            railDone = trainAt = trainSpeed = 0;
            nextWhisper = Time.time + 8;
            nextFar = 0;
            fires.Clear();
        }

        private void TickMenu()
        {
            if (!menu || !menu.Front || !menu.Front.Live) return;
            KeepAround("menu music", "menu_music", .42f, 1, true);
            KeepAround("menu train", "train_inside", .16f);
        }

        // ---------- the train ----------

        private void Heard(SoundId id, Vector3 point)
        {
            if (!game) return;
            switch (id)
            {
                case SoundId.TrainHorn:
                    bool express = game.freight && game.freight.Running && (game.freight.transform.position - point).sqrMagnitude < 25;
                    if (Time.time < hornAt + 1) return;
                    hornAt = Time.time;
                    // The horn is also the clock of the shift, so it carries through the whole cave.
                    At(express ? "horn_freight" : "horn", point, express ? .95f : .8f, 600, 1, .01f, InCave ? 45 : 14);
                    break;
                case SoundId.OrePickup: At("pickup", point, .4f, 14); break;
                case SoundId.OreDelivered:
                    if (Time.time < paidAt + .5f) return;
                    paidAt = Time.time;
                    At("ore_paid", point, .6f, 30, 1, .02f, 3);
                    break;
            }
        }

        private void TickTrain()
        {
            var t = game.train;
            var line = t.transform;
            if (t.stage != stage)
            {
                stage = t.stage;
                braked = false;
                // the recording holds the whole row of beeps
                if (stage == Train.Stage.Closing) At("door_beep", OnTrain(line, TrainNose, TrainTail, 2.4f), .28f, 28, 1, 0, 4);
            }
            // off the rails of this place, or not there yet
            if (stage == Train.Stage.Away || stage == Train.Stage.Ordered) { doorsKnown = false; TickFreight(); return; }
            bool aboard = game.Alive && t.Aboard;
            var near = OnTrain(line, TrainNose, TrainTail, 1);
            float speed = Mathf.Abs(t.v), k = Mathf.Clamp01(speed / TrainTop);

            if (aboard) KeepAround("train inside", "train_inside", .10f + .42f * k, .85f + .2f * k);
            else
            {
                Keep("train idle", "train_idle", near, .22f, 34, 1, 4);
                if (speed > .05f) Keep("train roll", "train_roll", near, .15f + .75f * k, 110, .72f + .33f * k, 8);
            }

            // the joints of the rails, by the way the train has gone
            railDone += Mathf.Min(speed * Time.deltaTime, 2);
            if (railDone > Bogies)
            {
                railDone = 0;
                if (aboard) Own("rail_joint", .16f + .16f * k); else At("rail_joint", near, .5f * k, 60, 1, .03f, 6);
            }
            if (!braked && (stage == Train.Stage.Coming || stage == Train.Stage.Arriving) && speed < BrakeFrom && speed > 3 && speed < trainSpeed)
            {
                braked = true;
                if (aboard) Own("train_brake", .20f, .96f, 0); else At("train_brake", near, .55f, 95, 1, .02f, 8);
            }
            trainSpeed = speed;

            // the doors move a little in every frame; when the train is put somewhere they jump, and that is silent
            if (doorsKnown && Mathf.Abs(t.doors - doors) < .5f)
            {
                var door = OnTrain(line, TrainNose, TrainTail, 2);
                if (doors <= 0 && t.doors > 0) At("door_open", door, .5f, 40, 1, .02f, 4);
                if (doors >= 1 && t.doors < 1) At("door_close", door, .5f, 40, 1, .02f, 4);
            }
            doors = t.doors;
            doorsKnown = true;
            TickFreight();
        }

        private void TickFreight()
        {
            var f = game.freight;
            if (!f || !f.Running || game.world) return;
            Keep("freight", "freight", OnTrain(f.transform, FreightNose, FreightTail, 1.5f), 1, 150, 1, 9);
        }

        // The point of a train that is nearest to the listener. The wagons stand behind the head, along its right side.
        private Vector3 OnTrain(Transform head, float nose, float tail, float height)
        {
            var way = head.right;
            float along = Mathf.Clamp(Vector3.Dot(Ear - head.position, way), tail, nose);
            return head.position + way * along + Vector3.up * height;
        }

        // ---------- the lift ----------

        private void TickLift()
        {
            var lift = game.lobby.lift;
            if (!lift || game.world) { liftWay = 0; return; }
            LiftSounds("lift", lift.Moving, ref liftWay, new Vector3(0, lift.Y, 0));
            // the film of the first ride has a lift of its own
            if (!game.cut) { twin = null; twinWay = 0; return; }
            if (!twin)
            {
                if (Time.time < twinAt) return;
                twinAt = Time.time + .25f;
                twin = lift.transform.Find("Platforma windy (film)");
                if (!twin) return;
                twinY = twin.localPosition.y;
            }
            float moved = twin.localPosition.y - twinY;
            twinY = twin.localPosition.y;
            int way = Mathf.Abs(moved) > 5 || Mathf.Abs(moved) < .0005f ? 0 : moved > 0 ? 1 : -1;
            if (Time.deltaTime > 0) LiftSounds("lift film", way, ref twinWay, twin.position);
        }

        private void LiftSounds(string key, int way, ref int before, Vector3 floor)
        {
            var point = Vector3.MoveTowards(floor + Vector3.up * .3f, new Vector3(Ear.x, floor.y + .3f, Ear.z), 2.5f);
            if (way != 0) Keep(key, "lift_motor", point, .34f, 75, way > 0 ? 1.04f : .94f, 6);
            if (way != 0 && before == 0) At("lift_start", point, .5f, 60, 1, .02f, 5);
            if (way == 0 && before != 0) At("lift_stop", point, .55f, 60, 1, .02f, 5);
            before = way;
        }

        // ---------- the air ----------

        private void TickAir()
        {
            if (game.busy) return;
            if (Under) { KeepAround("water", "underwater", .5f); return; }
            if (!game.world)
            {
                bool below = Ear.y < BossRoom.Floor + 14;
                KeepAround("lobby", "lobby", game.cut ? .10f : below ? .15f : .26f, below ? .9f : 1);
                TickFires();
                nextFar = 0;
                return;
            }
            var kind = game.world.cave.spec.type;
            bool wet = kind == CaveType.FloodedShaft, soft = kind == CaveType.FungalHollow;
            // Quiet on purpose: the breath and the claws of the monster have to stay on top.
            KeepAround("cave", wet ? "cave_flooded" : soft ? "cave_fungal" : "cave_rusty", soft ? .24f : .22f);
            TickStream();
            TickFar(wet, soft);
            if (Time.time < nextWhisper) return;
            nextWhisper = Time.time + Random.Range(5f, 15f);
            float pick = Random.value;
            string sound = wet ? pick < .7f ? "drip" : pick < .85f ? "bubbles" : "beams"
                : soft ? pick < .45f ? "spores" : pick < .85f ? "drip" : "pebbles"
                : pick < .4f ? "drip" : pick < .7f ? "pebbles" : "beams";
            var side = Random.insideUnitCircle.normalized * Random.Range(6f, 15f);
            // From somewhere around, picked on this machine only: it belongs to the air and tells nothing.
            Once(sound, Ear + new Vector3(side.x, Random.Range(1f, 5f), side.y), sound == "beams" ? .20f : .26f, 40, 1, .1f, 3, false);
        }

        private static readonly string[] RustyFar = { "far_groan", "far_knock", "far_iron", "far_boom", "far_wind", "beams" },
            FungalFar = { "far_choir", "far_groan", "far_wind", "far_boom" },
            FloodedFar = { "far_deep", "far_iron", "far_boom", "far_groan", "beams" };

        // Now and then something far away, also when nothing happens. Like the small sounds of the air it is picked on
        // this machine only, the monster does not hear it and it says nothing about where anything is.
        private void TickFar(bool wet, bool soft)
        {
            if (nextFar <= 0) nextFar = Time.time + Random.Range(18f, 35f);
            if (Time.time < nextFar) return;
            nextFar = Time.time + Random.Range(25f, 70f);
            var list = wet ? FloodedFar : soft ? FungalFar : RustyFar;
            int pick = Random.Range(0, list.Length);
            if (list[pick] == lastFar) pick = (pick + 1) % list.Length;
            lastFar = list[pick];
            FarAway(lastFar, .9f);
            // sometimes another knock answers the first one, from somewhere else
            if (lastFar == "far_knock" && Random.value < .35f)
                After(Random.Range(5f, 9f), () => { if (InCave && !Under) FarAway("far_knock", .6f); });
        }

        private void FarAway(string sound, float volume)
        {
            var side = Random.insideUnitCircle.normalized * Random.Range(24f, 42f);
            Once(sound, Ear + new Vector3(side.x, Random.Range(-6f, 8f), side.y), volume, 110, 1, .06f, 11, false);
        }

        private void TickFires()
        {
            if (Time.time >= firesAt)
            {
                firesAt = Time.time + .5f;
                fires.Clear();
                foreach (var lamp in game.lobby.look.lamps)
                    if (lamp.f == Flick.Fire && lamp.on && lamp.alive && (lamp.p - Ear).sqrMagnitude < 12 * 12) fires.Add(lamp);
                fires.Sort((a, b) => (a.p - Ear).sqrMagnitude.CompareTo((b.p - Ear).sqrMagnitude));
                if (fires.Count > 2) fires.RemoveRange(2, fires.Count - 2);
            }
            foreach (var lamp in fires) Keep(lamp, "fire", lamp.p, .30f, 13, 1, 1.2f);
        }

        // The nearest place where the water runs: looked for on two rings around the listener.
        private void TickStream()
        {
            var rig = CaveRig.On;
            if (!rig || rig.waters.Count == 0) { streaming = false; return; }
            if (Time.time >= streamAt)
            {
                streamAt = Time.time + .4f;
                bool found = false;
                float best = float.MaxValue;
                for (int i = 0; i <= 16; i++)
                {
                    float turn = i * Mathf.PI / 4, ring = i == 0 ? 0 : i <= 8 ? 4 : 10;
                    var p = Ear + new Vector3(Mathf.Cos(turn), 0, Mathf.Sin(turn)) * ring;
                    foreach (var water in rig.waters)
                    {
                        if (!water) continue;
                        var on = new Vector3(p.x, water.Level, p.z);
                        float far = (on - Ear).sqrMagnitude;
                        if (far >= best || !water.Holds(on) || water.CurrentAt(on).sqrMagnitude < .16f) continue;
                        best = far;
                        stream = on;
                        found = true;
                    }
                }
                streaming = found;
            }
            if (streaming) Keep("stream", "stream", stream, .34f, 24, 1, 3);
        }
    }
}
