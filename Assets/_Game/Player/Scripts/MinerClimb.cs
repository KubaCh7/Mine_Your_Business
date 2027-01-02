using CaveTest;
using MineYourBusiness.Core;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // Climbs the rope of a shaft hand over hand. A fist stays where it holds the rope while the body goes past it, then
    // reaches for the next place. The boots clamp the rope, and are pulled up (or let down) together.
    // Every machine works it out from how the body moves, so nothing has to be sent.
    internal sealed class MinerClimb
    {
        // Metres above the soles: between these heights the hands and the ankles hold the rope.
        private const float HandLow = 1.08f, HandHigh = 1.54f, FootLow = .24f, FootHigh = .47f;
        // The next hand goes when the one that leads is this far from where it took hold.
        private const float Stride = .08f;
        // No arm is longer than this. When the way turns round or the fall is braked, the fist slips a little instead.
        private const float Shortest = .95f, Longest = 1.57f;
        private const float Slides = 3.1f, Climbs = 2.7f;   // metres per second: from here on the rope runs through the hands

        private sealed class Limb
        {
            public float At, From, Goal, T = 1f, Seconds;   // At: height in the world. Goal: above the soles.
            public bool Holds => T >= 1f;
        }

        private readonly Limb[] hands = { new(), new() };
        private readonly Limb feet = new();
        private Hold rope;
        private float foot, weight, pace, sway;
        private bool sliding, single;

        internal bool On => weight > 0f;
        internal float Weight => Mathf.SmoothStep(0f, 1f, weight);
        internal float Miss { get; private set; }   // how far the worse holding hand is from the rope

        // Once a frame. full: the right hand carries something.
        internal void Tick(Hold hold, bool on, float sole, float speed, bool full, float dt)
        {
            if (on && weight <= 0f) Begin(sole);
            weight = Mathf.MoveTowards(weight, on ? 1f : 0f, dt * (on ? 5f : 7f));
            if (weight <= 0f) return;
            // After letting go the limbs keep their places on the body while the pose fades.
            float moved = sole - foot;
            foot = sole;
            if (!on || Mathf.Abs(moved) > 2f) { Ride(moved); return; }
            rope = hold;
            single = full;
            pace = Mathf.Lerp(pace, speed, 1f - Mathf.Exp(-16f * dt));
            sway += dt;
            float quick = Mathf.Abs(pace);
            sliding = quick > (sliding ? Climbs : Slides);
            if (sliding)
            {
                Slide(hands[0], 1.40f, dt);
                Slide(hands[1], 1.20f, dt);
                Slide(feet, .30f, dt);
                Within();
                return;
            }
            int way = pace > .15f ? 1 : pace < -.15f ? -1 : 0;
            foreach (var hand in hands) Move(hand, dt);
            Move(feet, dt);
            if (single) Alone(hands[1], HandLow, HandHigh, way, .24f);
            else Hands(way, Mathf.Lerp(.25f, .14f, quick / Descent.Down));
            Alone(feet, FootLow, FootHigh, way, .22f);
            Within();
        }

        private void Within()
        {
            foreach (var hand in hands) hand.At = Mathf.Clamp(hand.At, foot + Shortest, foot + Longest);
            feet.At = Mathf.Clamp(feet.At, foot + FootLow - .1f, foot + FootHigh + .12f);
        }

        private void Begin(float sole)
        {
            foot = sole;
            pace = 0f;
            sliding = false;
            Put(hands[0], 1.46f);
            Put(hands[1], 1.27f);
            Put(feet, .34f);
        }

        private void Put(Limb limb, float height) { limb.At = foot + height; limb.T = 1f; }

        private void Ride(float moved)
        {
            foreach (var hand in hands) { hand.At += moved; hand.From += moved; }
            feet.At += moved;
            feet.From += moved;
        }

        private void Slide(Limb limb, float height, float dt)
        {
            limb.At = foot + Mathf.MoveTowards(limb.At - foot, height, dt * 2f);
            limb.T = 1f;
        }

        private void Move(Limb limb, float dt)
        {
            if (limb.Holds) return;
            limb.T = Mathf.Min(1f, limb.T + dt / limb.Seconds);
            // Where the place will be at the moment of the grip.
            float to = foot + limb.Goal + pace * (1f - limb.T) * limb.Seconds;
            limb.At = Mathf.Lerp(limb.From, to, Mathf.SmoothStep(0f, 1f, limb.T));
        }

        private static void Go(Limb limb, float goal, float seconds)
        {
            limb.From = limb.At;
            limb.Goal = goal;
            limb.Seconds = seconds;
            limb.T = 0f;
        }

        private void Hands(int way, float seconds)
        {
            if (!hands[0].Holds || !hands[1].Holds) return;
            var upper = hands[0].At >= hands[1].At ? hands[0] : hands[1];
            var lower = upper == hands[0] ? hands[1] : hands[0];
            float high = upper.At - foot, low = lower.At - foot;
            if (way > 0 && high < HandHigh - Stride || way <= 0 && low < HandLow - .05f) Go(lower, HandHigh, seconds);
            else if (way < 0 && low > HandLow + Stride || high > HandHigh + .05f) Go(upper, HandLow, seconds);
            // Nobody hangs with one fist on top of the other.
            else if (way == 0 && high - low < .11f) Go(upper, Mathf.Min(HandHigh, low + .2f), seconds);
        }

        private void Alone(Limb limb, float low, float high, int way, float seconds)
        {
            if (!limb.Holds) return;
            float at = limb.At - foot;
            if (at < low && way >= 0) Go(limb, way > 0 ? high : (low + high) * .5f, seconds);
            else if (at > high && way <= 0) Go(limb, way < 0 ? low : (low + high) * .5f, seconds);
        }

        // After the clip and its corrections. root: the miner, upright. own: seen from its own eyes, lift: how much higher it is drawn then.
        internal void Apply(MinerPose pose, Transform root, bool own, float lift = 0f)
        {
            float w = Weight;
            Miss = 0f;
            if (w <= 0f) return;
            Vector3 right = root.right, up = root.up, ahead = root.forward;

            // Stepping off the edge the rope is still out of reach.
            if (!CaveRig.Line(rope, foot + 1f, out var middle, out _)) return;
            float gap = new Vector2(middle.x - root.position.x, middle.z - root.position.z).magnitude;
            float legs = w * Mathf.InverseLerp(1.1f, .6f, gap);
            float arms = w * Mathf.InverseLerp(2f, 1f, gap);
            w = legs;

            // ---------- body ----------
            // The side of the upper hand is stretched, the hip on that side stays behind.
            float reach = single ? -.5f : Mathf.Clamp((hands[0].At - hands[1].At) / .34f, -1f, 1f);
            float breath = Mathf.Sin(sway * 1.7f) * (1f - Mathf.Clamp01(Mathf.Abs(pace)));
            var face = pose.head.rotation;
            pose.hips.position += (ahead * .03f + right * (-.02f * reach) + up * (.008f * breath)) * w;
            Turn(pose.hips, Quaternion.AngleAxis(-4f * reach * w, ahead) * Quaternion.AngleAxis(-8f * w, right));
            Turn(pose.spine, Quaternion.AngleAxis(6f * reach * w, ahead) * Quaternion.AngleAxis((10f + breath) * w, right));
            Turn(pose.chest, Quaternion.AngleAxis(-7f * reach * w, up) * Quaternion.AngleAxis(5f * reach * w, ahead));
            pose.head.rotation = Quaternion.Slerp(pose.head.rotation, face, .8f);

            // ---------- legs ----------
            float free = feet.Holds ? 0f : Mathf.Sin(Mathf.PI * feet.T);
            for (int side = 0; side < 2; side++)
            {
                float e = side == 0 ? 1f : -1f;
                if (!CaveRig.Line(rope, feet.At + lift, out var at, out _)) break;
                // The boots press the rope from both sides, the right one a little higher.
                var ankle = at + right * (e * (.105f + .04f * free)) - ahead * (.03f + .06f * free) + up * (.02f * e);
                Leg(pose, side, ankle, ahead * .85f + right * (.75f * e) + up * .2f, w);
                Aim(pose.ft[side], pose.toe[side], ahead * .8f - up * .62f - right * (.10f * e), w);
            }

            // ---------- hands ----------
            for (int side = 0; side < 2; side++)
            {
                if (side == 0 && single) continue;
                float e = side == 0 ? 1f : -1f;
                var hand = hands[side];
                if (!CaveRig.Line(rope, hand.At + lift, out var at, out var axis)) continue;
                // A hand on its way goes around the other one.
                float off = hand.Holds ? 0f : Mathf.Sin(Mathf.PI * hand.T);
                var palm = at + (right * (.085f * e) - ahead * .05f) * off;
                if (own) pose.ua[side].localScale = Vector3.one;
                var got = MinerReach.Reach(pose, side, palm, axis * -e, true, right * (.8f * e) - up * .7f - ahead * .15f, arms);
                if (arms >= 1f && hand.Holds) Miss = Mathf.Max(Miss, Vector3.Distance(got, palm));
            }
        }

        private static void Turn(Transform bone, Quaternion by) => bone.rotation = by * bone.rotation;

        private static void Aim(Transform bone, Transform end, Vector3 way, float w) =>
            bone.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(end.position - bone.position, way), w) * bone.rotation;

        // Thigh and shin to the ankle, the knee towards the pole.
        private static void Leg(MinerPose pose, int side, Vector3 ankle, Vector3 pole, float w)
        {
            Transform thigh = pose.th[side], shin = pose.sh[side], foot = pose.ft[side];
            var hip = thigh.position;
            float a = Vector3.Distance(hip, shin.position), b = Vector3.Distance(shin.position, foot.position);
            var line = ankle - hip;
            float length = Mathf.Clamp(line.magnitude, .2f, (a + b) * .99f);
            line = line.normalized;
            float along = (a * a - b * b + length * length) / (2f * length);
            var knee = hip + line * along + Vector3.ProjectOnPlane(pole, line).normalized * Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
            Aim(thigh, shin, knee - hip, w);
            Aim(shin, foot, hip + line * length - knee, w);
        }
    }
}
