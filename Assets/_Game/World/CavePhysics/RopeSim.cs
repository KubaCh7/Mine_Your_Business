using UnityEngine;

namespace CaveTest
{
    // A hanging rope as a chain of points. Pure math without the engine, so it is tested outside Unity.
    // Points keep their distance, fall with gravity, and lose speed to the air. The first point is always pinned,
    // the last one only for a rope that is tied at both ends (a railing).
    public sealed class RopeSim
    {
        public const float Step = 1f / 60f;
        const int Rounds = 14;   // at least; a longer chain needs one round per point
        const float Air = .991f, Slack = .96f, Still = .0009f;   // Slack: a nearly still rope settles instead of trembling

        public readonly Vector3[] P;
        readonly Vector3[] old;
        public readonly float Length;
        public readonly bool Tied;
        public Vector3 Top, End;
        public float Floor = float.NegativeInfinity;
        float calm, rest; int firm;   // firm: up to this point the weight of a body keeps it straight

        public bool Asleep { get { return calm > 1.2f; } }
        public float Link { get { return rest; } }
        public int Count { get { return P.Length; } }

        public RopeSim(Vector3 top, Vector3 end, float length, bool tied, float link = .32f)
        {
            Top = top; End = end; Length = length; Tied = tied;
            int n = Mathf.Clamp(Mathf.CeilToInt(length / link), 4, 64) + 1; rest = length / (n - 1);
            P = new Vector3[n]; old = new Vector3[n];
            for (int i = 0; i < n; i++) P[i] = old[i] = tied ? Vector3.Lerp(top, end, i / (n - 1f)) : top + Vector3.down * (rest * i);
            if (tied) for (int i = 0; i < 240; i++) Tick();
            calm = 0;
        }

        public void Wake() { calm = 0; }

        // A push on every point near a place, falling off to the edge of the reach.
        public void Push(Vector3 at, float reach, Vector3 speed)
        {
            for (int i = 1; i < P.Length; i++) { float d = (P[i] - at).magnitude; if (d < reach) { old[i] -= speed * (Step * (1 - d / reach)); calm = 0; } }
        }

        // Keeps the rope out of a standing body: a vertical capsule.
        public bool Clear(Vector3 foot, float height, float radius)
        {
            bool hit = false;
            for (int i = 1; i < P.Length - (Tied ? 1 : 0); i++)
            {
                var q = P[i]; float y = Mathf.Clamp(q.y, foot.y + radius, foot.y + height - radius);
                var d = q - new Vector3(foot.x, y, foot.z); float m = d.magnitude; if (m >= radius) continue;
                d.y *= .2f; m = d.magnitude; d = m > 1e-4f ? d / m : Vector3.right;
                var to = new Vector3(foot.x, q.y, foot.z) + new Vector3(d.x, 0, d.z).normalized * radius;
                P[i] = Vector3.Lerp(q, to, .5f); hit = true; calm = 0;
            }
            return hit;
        }

        public void Tick()
        {
            int n = P.Length, last = Tied ? n - 1 : n, from = firm + 1; firm = 0; float moved = 0;
            for (int i = from; i < last; i++)
            {
                var v = P[i] - old[i]; v *= v.sqrMagnitude < 9e-6f ? Slack : Air; old[i] = P[i]; if (v.sqrMagnitude > .03f) v = v.normalized * .173f;
                P[i] += v + Vector3.down * (9.81f * Step * Step); if (P[i].y < Floor) P[i].y = Floor;
            }
            P[0] = Top; if (Tied) P[n - 1] = End;
            for (int r = 0, k = Mathf.Max(Rounds, n); r < k; r++)
                for (int i = from; i < n; i++)
                {
                    var d = P[i] - P[i - 1]; float m = d.magnitude; if (m < 1e-6f) continue;
                    d *= (m - rest) / m; bool a = i == from, b = Tied && i == n - 1;
                    if (a && b) continue; if (a) P[i] -= d; else if (b) P[i - 1] += d; else { P[i - 1] += d * .5f; P[i] -= d * .5f; }
                }
            // a long rope does not stretch visibly, whatever pulls on it
            if (!Tied) for (int i = from; i < n; i++) { var d = P[i] - P[i - 1]; float m = d.magnitude; if (m > rest * 1.02f) { var to = P[i - 1] + d * (rest * 1.02f / m); old[i] += (to - P[i]) * .9f; P[i] = to; } }
            for (int i = 1; i < last; i++) moved = Mathf.Max(moved, (P[i] - old[i]).magnitude);
            calm = moved < Still ? calm + Step : 0;
        }

        // Somebody hangs on it: straight from the top to the hands, the tail below hangs free.
        public void Hold(Vector3 hands, float weight)
        {
            float far = (hands - Top).magnitude; int k = Mathf.Clamp(Mathf.RoundToInt(far / rest), 1, P.Length - 1);
            for (int i = 1; i <= k; i++) { var to = Vector3.Lerp(Top, hands, i / (float)k); P[i] = Vector3.Lerp(P[i], to, weight); if (weight >= 1) old[i] = P[i]; }
            // the tail follows the hands, it is not whipped by them
            if (weight >= 1) firm = k; calm = 0;
        }

        public Vector3 At(float metres)
        {
            float x = Mathf.Clamp(metres / rest, 0, P.Length - 1.001f); int i = (int)x; return Vector3.Lerp(P[i], P[i + 1], x - i);
        }

        public float Longest { get { float m = 0; for (int i = 1; i < P.Length; i++) m = Mathf.Max(m, (P[i] - P[i - 1]).magnitude); return m / rest; } }
    }

    // Somebody who hangs on a rope by the hands: gravity, legs that swing it, and a rope that does not get longer.
    public struct Pendulum
    {
        public const float Gravity = 13, Pump = 4.6f, Widest = .42f;   // Widest: cosine of the largest angle the legs reach
        public Vector3 Speed;
        public float Length;

        public Vector3 Move(Vector3 hands, Vector3 pivot, Vector3 wish, float dt)
        {
            var arm = hands - pivot; float m = Mathf.Max(arm.magnitude, .01f); var down = arm / m;
            // legs help only as far as the rope is not too high already on that side
            float energy = Speed.sqrMagnitude * .5f + Gravity * Length * (1 + down.y); if (energy > Gravity * Length * (1 - Widest) && Vector3.Dot(wish, Speed) > 0) wish = Vector3.zero;
            Speed += (Vector3.down * Gravity + wish * Pump) * dt; Speed *= 1 - .07f * dt;
            var to = hands + Speed * dt; var d = to - pivot; float l = d.magnitude;
            if (l > Length) { d /= l; to = pivot + d * Length; float outward = Vector3.Dot(Speed, d); if (outward > 0) Speed -= d * outward; }
            return to - hands;
        }

        // What the body really did, when rock was in the way. Returns the speed of the blow.
        public float Stopped(Vector3 wanted, Vector3 got, float dt)
        {
            var lost = wanted - got; if (lost.sqrMagnitude < 9e-6f || dt <= 0) return 0; var n = lost.normalized; float into = Vector3.Dot(Speed, n);
            if (into <= 0) return 0; Speed -= n * (into * 1.25f); return into;
        }
    }

    // Going down a fixed rope hand under hand, or sliding.
    public struct Descent
    {
        public const float Up = 1.55f, Down = 2.3f, Slide = 9, Hurts = 6.6f;
        public float At, Speed;   // metres below the top, metres per second downwards

        public void Tick(float move, bool slide, float load, float length, float dt)
        {
            float want = move < -.1f ? slide ? Slide : Down : move > .1f ? -Up * load : 0;
            // the hands brake harder than the weight pulls
            float rate = want > Speed ? slide ? 7.5f : 10 : Speed > Down ? 8.5f : 16;
            Speed = Mathf.MoveTowards(Speed, want, rate * dt); At = Mathf.Clamp(At + Speed * dt, 0, length); if (At <= 0 && Speed < 0) Speed = 0;
        }
    }
}
