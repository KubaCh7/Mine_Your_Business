using System.Collections.Generic;
using UnityEngine;

namespace CaveTest
{
    // The way of the rails: distance along it to place, direction and slope. Pure math.
    public sealed class TrackPath
    {
        readonly Vector3[] p; readonly float[] at; public readonly bool Closed; public readonly float Length;
        public IReadOnlyList<Vector3> Points { get { return p; } }

        public TrackPath(IReadOnlyList<Vector3> points, bool closed)
        {
            var l = new List<Vector3>(); foreach (var q in points) if (l.Count == 0 || (q - l[l.Count - 1]).sqrMagnitude > .0025f) l.Add(q);
            if (closed && l.Count > 2 && (l[0] - l[l.Count - 1]).sqrMagnitude > .0025f) l.Add(l[0]);
            if (l.Count < 2) throw new System.ArgumentException("A track needs at least two points.");
            Closed = closed; p = l.ToArray(); at = new float[p.Length]; for (int i = 1; i < p.Length; i++) at[i] = at[i - 1] + (p[i] - p[i - 1]).magnitude; Length = at[p.Length - 1];
        }

        public float Wrap(float s) { return Closed ? Mathf.Repeat(s, Length) : Mathf.Clamp(s, 0, Length); }

        // Smooth between the points (Catmull-Rom), so the cart does not turn in jerks.
        public Vector3 At(float s)
        {
            s = Wrap(s); int lo = 0, hi = p.Length - 1; while (hi - lo > 1) { int m = (lo + hi) / 2; if (at[m] <= s) lo = m; else hi = m; }
            float t = (s - at[lo]) / Mathf.Max(1e-5f, at[hi] - at[lo]); Vector3 a = Pick(lo - 1), b = p[lo], c = p[hi], d = Pick(hi + 1);
            return .5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * (t * t) + (3 * b - a - 3 * c + d) * (t * t * t));
        }
        Vector3 Pick(int i)
        {
            int n = p.Length; if (i >= 0 && i < n) return p[i]; if (Closed) return i < 0 ? p[n - 2] : p[1]; return i < 0 ? 2 * p[0] - p[1] : 2 * p[n - 1] - p[n - 2];
        }
        public Vector3 Along(float s, float half = .5f)
        {
            float a = s - half, b = s + half; if (!Closed) { a = Mathf.Clamp(a, 0, Length - .1f); b = Mathf.Clamp(b, a + .1f, Length); } var d = At(b) - At(a); return d.sqrMagnitude > 1e-8f ? d.normalized : Vector3.forward;
        }
        public float Nearest(Vector3 q)
        {
            float best = float.MaxValue, s = 0; for (int i = 1; i < p.Length; i++) { var d = p[i] - p[i - 1]; float t = Mathf.Clamp01(Vector3.Dot(q - p[i - 1], d) / d.sqrMagnitude), m = (p[i - 1] + d * t - q).sqrMagnitude; if (m < best) { best = m; s = at[i - 1] + t * (at[i] - at[i - 1]); } }
            return s;
        }
    }

    // The ore cart on its rails, as the host moves it. One number for the place, one for the speed.
    public sealed class CartSim
    {
        public const float Empty = 120, Half = 1.05f;   // kilograms, metres from the middle to the buffer
        const float Roll = .24f, Drag = .018f, Park = .42f, Scrape = 2.2f, Force = 270, Grip = 420, Body = 900;

        public readonly TrackPath Track; public float S, V, Load;
        // The brake: on when somebody lets go of the standing cart, off with the first push. Let go while it rolls, it rolls on.
        public bool Braked = true;
        // Hit by another cart: the brake drags it to a stop, also downhill. Off as soon as somebody pushes or holds it.
        public bool Scraping;
        // How many stand in its way with their bodies, before it and behind it. They bring it to a stop, and there it stays on the brake.
        // Faster than Knock it bowls them over instead, and each of them costs it some of its speed (Bowl).
        public const float Knock = 3; public int Before, Behind;
        // The speed of the last blow against a buffer, and how many there were
        public float Blow; public int Blows;
        public float First { get { return Track.Closed ? 0 : Half; } }
        public float Last { get { return Track.Closed ? Track.Length : Track.Length - Half; } }
        public CartSim(TrackPath track, float s) { Track = track; S = track.Closed ? track.Wrap(s) : Mathf.Clamp(s, First, Mathf.Max(First, Last)); }

        // hands: how many hold it. want: the speeds they walk at, added up. pushing: how many of them push.
        public void Tick(int hands, int pushing, float want, float dt)
        {
            float mass = Empty + Load, slope = Track.Along(S).y, g = -9.81f * slope;
            if (hands > 0 || Braked) Scraping = false;
            if (pushing > 0)
            {
                Braked = false;                 want /= pushing; float a = Force * pushing / mass, gap = want - V;
                V += g * dt + Mathf.Clamp(gap / dt - g, -a, a) * dt;
            }
            else if (hands > 0)
            {
                // held back: the boots brake it
                float hold = Grip * hands / mass + Roll; V += g * dt; V = Mathf.MoveTowards(V, 0, (hold + Mathf.Abs(g) * .5f) * dt); Braked = Mathf.Abs(V) < .25f;
            }
            else if (Braked) V = 0;
            else if (Scraping) { V = Mathf.MoveTowards(V, 0, Scrape * dt); if (V == 0) { Scraping = false; Braked = true; } }
            else if (Mathf.Abs(V) < .04f && Mathf.Abs(g) < Park) V = 0;
            else { V += (g - Drag * V * Mathf.Abs(V)) * dt; V = Mathf.MoveTowards(V, 0, Roll * dt); }
            int bodies = V > 0 ? Before : V < 0 ? Behind : 0;
            if (bodies > 0 && Mathf.Abs(V) <= Knock) { V = Mathf.MoveTowards(V, 0, (Body * bodies / mass + Mathf.Abs(g)) * dt); if (V == 0) { Scraping = false; if (hands == 0) Braked = true; } }
            S += V * dt;
            if (Track.Closed) { S = Track.Wrap(S); return; }
            float edge = S < First ? First : S > Last ? Last : S; if (edge == S) return;
            S = edge; if (Mathf.Abs(V) > .6f) { Blow = V; Blows++; V *= -.18f; } else V = 0;
        }
        public void Bowl() { float mass = Empty + Load; V *= mass / (mass + 150); }
    }
}
