using System.Collections.Generic;
using CaveTest;
using UnityEngine;

namespace MineYourBusiness.Audio
{
    // Now and then something far away in the cave, also when nothing happens. It comes out of a real passage: a way is
    // followed through the tunnels to a place out of sight, and the sound is heard from the last point of that way that
    // can be seen from here, as it would be underground. It is picked on this machine only, the monster does not hear it
    // and it says nothing about where anything is.
    public sealed partial class GameSounds
    {
        private static readonly string[] RustyFar = { "far_groan", "far_knock", "far_iron", "far_boom", "far_wind", "beams" },
            FungalFar = { "far_choir", "far_groan", "far_wind", "far_boom", "far_knock" },
            FloodedFar = { "far_deep", "far_iron", "far_boom", "far_groan", "far_knock", "beams" };

        private const float WayShort = 28, WayLong = 75, EarHigh = 1.6f, MouthNear = 5;

        private readonly List<Vector3> way = new List<Vector3>();
        private readonly List<Tunnel> exits = new List<Tunnel>();
        private float nextFar;
        private string lastFar;
        private Vector3 lastMouth;

        private void TickFar(bool wet, bool soft)
        {
            if (nextFar <= 0) nextFar = Time.time + Random.Range(12f, 35f);
            if (Time.time < nextFar) return;
            // no rhythm: now and then two soon after each other, mostly a long silence
            nextFar = Time.time + (Random.value < .3f ? Random.Range(11f, 24f) : Random.Range(30f, 90f));
            var list = wet ? FloodedFar : soft ? FungalFar : RustyFar;
            int pick = Random.Range(0, list.Length);
            if (list[pick] == lastFar) pick = (pick + 1) % list.Length;
            lastFar = list[pick];
            FarAway(lastFar, .32f);
            // sometimes another knock answers the first one, out of another passage
            if (lastFar == "far_knock" && Random.value < .35f)
                After(Random.Range(5f, 9f), () => { if (InCave && !Under) FarAway("far_knock", .24f); });
        }

        private void FarAway(string sound, float volume)
        {
            float metres = 0;
            Vector3 mouth = Ear;
            // another passage than the last time, if there is one
            for (int i = 0; i < 5; i++)
            {
                metres = Wander(game.world.cave, Ear, Random.Range(WayShort, WayLong));
                if (way.Count == 0) return;
                mouth = Mouth();
                if (Vector3.Angle(mouth - Ear, lastMouth - Ear) > 50) break;
            }
            lastMouth = mouth;
            float far = Mathf.InverseLerp(WayShort, WayLong, metres);
            // The way is what makes it quiet, not the few metres to the corner it comes round.
            var source = Once(sound, mouth, volume * Mathf.Lerp(1, .6f, far), 130, 1, .06f, 45, false);
            if (!source) return;
            var dull = source.GetComponent<AudioLowPassFilter>();
            dull.cutoffFrequency = Mathf.Min(dull.cutoffFrequency, Mathf.Lerp(3200, 1300, far));
            SoundCheck.Write("  from " + Mathf.RoundToInt(metres) + " m away", way[way.Count - 1], source.volume, false);
        }

        // A random way through the passages, away from a point, until it is long enough or ends. Fills way, gives its length.
        private float Wander(Cave cave, Vector3 from, float length)
        {
            way.Clear();
            float metres = 0;
            var room = cave.RoomAt(from);
            if (room != null && !cave.rooms.Contains(room)) room = null;
            Tunnel came = null;
            if (room == null)
            {
                came = cave.TunnelAt(from, out _);
                if (came != null)
                {
                    int near = 0;
                    for (int i = 1; i < came.pts.Count; i++)
                        if ((came.pts[i] - from).sqrMagnitude < (came.pts[near] - from).sqrMagnitude) near = i;
                    bool on = Random.value < .5f;
                    for (int i = near; i >= 0 && i < came.pts.Count && metres < length; i += on ? 1 : -1) metres += Step(came.pts[i]);
                    room = on ? came.b : came.a;
                }
            }
            if (room == null)
                foreach (var one in cave.rooms)
                    if (room == null || (one.pos - from).sqrMagnitude < (room.pos - from).sqrMagnitude) room = one;
            for (int guard = 0; guard < 12 && metres < length && room != null; guard++)
            {
                exits.Clear();
                foreach (var one in cave.tunnels)
                    if (one != came && !one.blocked && one.pts.Count > 1 && (one.a == room || one.b == room)) exits.Add(one);
                if (exits.Count == 0) break;
                came = exits[Random.Range(0, exits.Count)];
                bool on = came.a == room;
                for (int i = 0; i < came.pts.Count && metres < length; i++) metres += Step(came.pts[on ? i : came.pts.Count - 1 - i]);
                room = on ? came.b : came.a;
            }
            return metres;
        }

        private float Step(Vector3 floor)
        {
            var p = floor + Vector3.up * EarHigh;
            float more = Vector3.Distance(way.Count == 0 ? Ear : way[way.Count - 1], p);
            way.Add(p);
            return more;
        }

        // Where the sound comes out: the last point of the way before rock closes it. When the way bends off right here,
        // the direction in which it goes.
        private Vector3 Mouth()
        {
            var world = MineYourBusiness.Core.GameServices.World;
            var ear = Ear;
            var mouth = ear;
            int i = 0;
            for (; i < way.Count; i++)
            {
                if (world != null && world.RockBetween(ear, way[i]) > .4f) break;
                mouth = way[i];
            }
            if ((mouth - ear).sqrMagnitude >= MouthNear * MouthNear) return mouth;
            foreach (var p in way)
                if ((p - ear).sqrMagnitude >= MouthNear * MouthNear) return ear + (p - ear).normalized * MouthNear;
            return way[way.Count - 1];
        }
    }
}
