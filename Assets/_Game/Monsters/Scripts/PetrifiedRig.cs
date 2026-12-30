using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;
using static MineYourBusiness.Monsters.BriarCarver;
using Phase = MineYourBusiness.Monsters.Petrified.Phase;
using Stance = MineYourBusiness.Monsters.Petrified.Stance;

namespace MineYourBusiness.Monsters
{
    // The look and the sound of one petrified miner, on every machine. Its joints only move from one stance to the next,
    // and nobody sees that happen.
    internal sealed class PetrifiedRig
    {
        private const float Thigh = .4f, Shin = .39f, Sole = .09f;
        private const int Torso = 0, Head = 1, ArmL = 2, ArmR = 3, ForeL = 4, ForeR = 5, LegL = 6, LegR = 7, ShinL = 8, ShinR = 9, Joints = 10;

        // Degrees round X (minus = forward for a limb, plus = forward for the torso and the head), Y and Z of every joint.
        private static readonly Vector3[][] Stances =
        {
            // Rest: tired, the head down, the pickaxe hangs
            new Vector3[] { new(8,0,0), new(24,-8,4), new(-6,0,-9), new(-10,0,9), new(-14,0,0), new(-22,0,0), new(-4,0,-4), new(3,0,4), new(5,0,0), new(6,0,0) },
            // Step: in the middle of a stride
            new Vector3[] { new(12,9,0), new(-9,-7,0), new(-34,0,-8), new(22,0,10), new(-30,0,0), new(-44,0,0), new(24,0,-2), new(-31,0,2), new(15,0,0), new(22,0,0) },
            // Reach: the free hand is nearly there
            new Vector3[] { new(17,17,-3), new(-14,-15,9), new(-88,12,-6), new(38,0,16), new(-9,0,0), new(-58,0,0), new(-36,0,-3), new(27,0,3), new(31,0,0), new(14,0,0) },
            // Raise: the pickaxe over the head
            new Vector3[] { new(-9,-13,0), new(12,10,-6), new(-62,18,-5), new(-166,0,8), new(-28,0,0), new(-38,0,0), new(-29,0,-4), new(20,0,4), new(24,0,0), new(12,0,0) },
            // Struck: the blow has landed
            new Vector3[] { new(38,16,0), new(-24,-12,0), new(24,0,-14), new(-62,-10,4), new(-20,0,0), new(-14,0,0), new(-46,0,-4), new(28,0,4), new(48,0,0), new(12,0,0) }
        };

        private sealed class Piece
        {
            internal Transform part;
            internal Vector3 from, speed, spin;
            internal Quaternion turn;
            internal float floor;
        }

        private readonly PetrifiedSettings rules;
        private readonly Transform root, hips, eyes;
        private readonly Transform[] joints = new Transform[Joints];
        private readonly List<Mesh> meshes = new();
        private readonly List<Piece> pieces = new();
        private readonly CapsuleCollider body;
        private readonly AudioSource voice;
        private readonly float size;
        private float walked, pressed;
        private int cracks;
        private bool shown, broken;

        internal PetrifiedRig(Transform parent, Material paint, PetrifiedSettings settings, int seed)
        {
            rules = settings;
            var random = new System.Random(seed);
            float Rand(float min, float max) => Lerp(min, max, (float)random.NextDouble());
            size = Rand(.96f, 1.05f);
            // Three kinds of stone and a little moss on what looks up.
            var stones = new[] { 0x8d8a83, 0x83868c, 0x948a7c };
            var stone = Dye(stones[random.Next(stones.Length)]);
            var pale = Color.Lerp(stone, Color.white, .13f);
            var worn = Color.Lerp(stone, Color.black, .3f);
            var moss = Color.Lerp(stone, Dye(0x5f7a45), .75f);
            var hole = Dye(0x1c1b1d);
            pale.a = worn.a = moss.a = hole.a = 0;
            var m = new BriarCarver();

            Transform Joint(string name, Transform owner, Vector3 at = default)
            {
                var joint = new GameObject(name).transform;
                joint.SetParent(owner, false);
                joint.localPosition = at;
                return joint;
            }
            void Bake(Transform t) => meshes.Add(m.Finish(t, paint));
            void Crack(Vector3 a, Vector3 b) => m.Spike(a, b, .011f, hole, .012f);

            root = Joint("Petrified " + seed, parent);
            root.localScale = Vector3.one * size;
            hips = Joint("Hips", root);
            m.Oval(Vector3.zero, new(.19f, .14f, .145f), worn, 0, 8);
            Bake(hips);

            var torso = joints[Torso] = Joint("Torso", hips, new(0, .05f, 0));
            m.Profile(Vector3.zero, Quaternion.identity, stone, .72f, 9, new(0, -.07f, .17f), new(0, .06f, .2f), new(0, .28f, .235f), new(0, .43f, .24f), new(0, .52f, .13f), new(0, .56f, .07f));
            // belt, braces and a coat that broke off at the hem
            m.Profile(Vector3.zero, Quaternion.identity, worn, .74f, 9, new(0, .0f, .2f), new(0, .005f, .222f), new(0, .06f, .222f), new(0, .065f, .2f));
            m.Oval(new(0, .035f, .165f), new(.045f, .036f, .02f), pale, 0, 6);
            for (int s = -1; s <= 1; s += 2)
            {
                m.Profile(new(.105f * s, .07f, .155f), Quaternion.Euler(-4, 0, -3 * s), worn, .5f, 5, new(0, 0, .024f), new(0, .19f, .026f), new(0, .39f, .022f));
                m.Oval(new(.2f * s, .47f, 0), new(.085f, .07f, .09f), moss, -14 * s, 7);
            }
            for (int j = 0; j < 11; j++)
            {
                float a = j * 2 * PI / 11;
                var p = new Vector3(Cos(a) * .19f, -.02f, Sin(a) * .145f);
                m.Spike(p, p + new Vector3(Cos(a) * .03f, -Rand(.07f, .17f), Sin(a) * .03f), .055f, stone);
            }
            Crack(new(-.08f, .44f, .165f), new(.03f, .27f, .182f));
            Crack(new(.03f, .27f, .182f), new(-.03f, .12f, .162f));
            Crack(new(.03f, .27f, .182f), new(.13f, .2f, .152f));
            for (int j = 0; j < 5; j++) m.Oval(new(Rand(-.16f, .16f), Rand(.32f, .5f), -.15f), Vector3.one * Rand(.03f, .06f), moss, 0, 5);
            Bake(torso);

            var head = joints[Head] = Joint("Head", torso, new(0, .55f, .01f));
            m.Profile(Vector3.zero, Quaternion.identity, pale, .95f, 8, new(0, -.02f, .06f), new(0, .04f, .085f), new(0, .12f, .112f), new(0, .21f, .113f), new(0, .27f, .08f));
            m.Oval(new(0, .115f, .112f), new(.022f, .032f, .028f), stone, 0, 6);
            m.Oval(new(0, .046f, .087f), new(.042f, .03f, .024f), hole, 0, 7);
            for (int s = -1; s <= 1; s += 2)
            {
                m.Oval(new(.043f * s, .148f, .094f), new(.028f, .02f, .02f), hole, 10 * s, 6);
                m.Oval(new(.045f * s, .177f, .1f), new(.04f, .012f, .018f), stone, 14 * s, 6);
                m.Oval(new(.113f * s, .125f, 0), new(.02f, .034f, .024f), pale, 0, 6);
            }
            for (int j = 0; j < 9; j++)
            {
                float x = (j - 4) * .021f;
                m.Spike(new(x, .03f + Abs(x) * .5f, .085f - x * x * 5), new(x * 1.15f, -Rand(.05f, .11f) + Abs(x) * .4f, .1f - x * x * 5), .019f, stone);
            }
            // helmet with a dead lamp
            m.Profile(new(0, .2f, 0), Quaternion.Euler(-6, 0, 0), stone, 1.08f, 10, new(0, 0, .13f), new(0, .008f, .168f), new(0, .025f, .165f), new(0, .04f, .134f), new(0, .11f, .113f), new(0, .15f, .06f), new(0, .158f, .002f));
            m.Oval(new(0, .285f, .128f), new(.04f, .04f, .026f), worn, 0, 8);
            m.Oval(new(0, .285f, .15f), new(.027f, .027f, .009f), hole, 0, 8);
            m.Oval(new(.05f, .34f, -.04f), new(.06f, .02f, .07f), moss, -20, 6);
            Bake(head);
            // Embers far back in the sockets, only when it is about to strike.
            eyes = Joint("Embers", head);
            for (int s = -1; s <= 1; s += 2) m.Oval(new(.043f * s, .148f, .112f), new(.009f, .009f, .006f), Dye(0xff5a22, 1), 0, 6);
            Bake(eyes);

            for (int i = 0; i < 2; i++)
            {
                int s = i * 2 - 1;
                var arm = joints[ArmL + i] = Joint("Arm", torso, new(.255f * s, .44f, 0));
                m.Profile(Vector3.zero, Quaternion.identity, stone, .95f, 7, new(0, -.29f, .058f), new(0, -.2f, .066f), new(0, -.06f, .077f), new(0, .04f, .06f));
                Crack(new(.02f * s, -.05f, .07f), new(-.02f * s, -.2f, .063f));
                Bake(arm);
                var fore = joints[ForeL + i] = Joint("Forearm", arm, new(0, -.27f, 0));
                m.Profile(Vector3.zero, Quaternion.identity, pale, .92f, 7, new(0, -.25f, .042f), new(0, -.12f, .054f), new(0, .03f, .058f));
                m.Profile(Vector3.zero, Quaternion.identity, worn, .95f, 7, new(0, -.09f, .064f), new(0, -.02f, .068f), new(0, .02f, .06f));
                m.Oval(new(0, -.285f, .005f), new(.047f, .055f, .036f), pale, 0, 7);
                for (int j = 0; j < 4; j++)
                {
                    float x = (j - 1.5f) * .023f;
                    m.Spike(new(x, -.32f, .008f), i == 0 ? new Vector3(x * 1.5f, -.42f + Abs(x) * .5f, .035f) : new Vector3(x, -.345f, .055f), .015f, pale, .008f);
                }
                m.Spike(new(-.04f * s, -.28f, .02f), new(-.075f * s, -.34f, .055f), .016f, pale);
                if (i == 1)
                {
                    // The pickaxe grew into the fist: handle across the palm, forwards.
                    var grip = new Vector3(0, -.315f, .02f);
                    m.Profile(grip, Quaternion.Euler(90, 0, 0), worn, 1, 6, new(0, -.24f, .017f), new(0, .1f, .019f), new(0, .46f, .021f));
                    var top = grip + Vector3.forward * .46f;
                    m.Oval(top, new(.034f, .045f, .042f), stone, 0, 6);
                    m.Spike(top, top + new Vector3(0, -.27f, -.055f), .031f, pale, .0f);
                    m.Spike(top, top + new Vector3(0, .23f, -.045f), .033f, pale, .0f);
                }
                Bake(fore);

                var leg = joints[LegL + i] = Joint("Leg", hips, new(.095f * s, -.03f, 0));
                m.Profile(Vector3.zero, Quaternion.identity, stone, 1, 7, new(0, -Thigh, .073f), new(0, -.2f, .087f), new(0, .04f, .1f));
                Bake(leg);
                var shin = joints[ShinL + i] = Joint("Shin", leg, new(0, -Thigh, 0));
                m.Oval(new(0, 0, .03f), new(.07f, .075f, .06f), pale, 0, 7);
                m.Profile(Vector3.zero, Quaternion.identity, stone, 1, 7, new(0, -.22f, .068f), new(0, .03f, .073f));
                m.Profile(Vector3.zero, Quaternion.identity, worn, 1.05f, 7, new(0, -Shin, .08f), new(0, -.2f, .076f), new(0, -.17f, .088f), new(0, -.15f, .07f));
                m.Oval(new(0, -Shin - .025f, .055f), new(.082f, .068f, .15f), worn, 0, 8);
                if (i == 0) m.Oval(new(0, -Shin + .02f, .13f), new(.06f, .03f, .06f), moss, 0, 6);
                Bake(shin);
            }

            // It is in the way like a stone. A body without weight, so looks, routes and lifts pass it over.
            var solid = root.gameObject.AddComponent<Rigidbody>();
            solid.isKinematic = true;
            body = root.gameObject.AddComponent<CapsuleCollider>();
            body.center = Vector3.up * .9f;
            body.height = 1.8f;
            body.radius = .26f;

            voice = root.gameObject.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.spatialBlend = 1;
            voice.dopplerLevel = 0;
            voice.minDistance = 2.5f;
            voice.maxDistance = 24;
            voice.rolloffMode = AudioRolloffMode.Custom;
            voice.SetCustomCurve(AudioSourceCurveType.CustomRolloff, new AnimationCurve(
                new Keyframe(0, 1), new Keyframe(.1f, 1), new Keyframe(.25f, .5f), new Keyframe(.5f, .2f), new Keyframe(1, 0)));
            for (int i = 0; i < Joints; i++) joints[i].localRotation = Quaternion.Euler(Stances[0][i]);
            root.gameObject.SetActive(false);
        }

        internal void Dispose()
        {
            foreach (var mesh in meshes) Object.Destroy(mesh);
            foreach (var piece in pieces)
                if (piece.part) Object.Destroy(piece.part.gameObject);
            Object.Destroy(root.gameObject);
        }

        internal void Pose(Petrified.Statue s, double now, float dt)
        {
            bool there = s.phase != Phase.Away;
            if (there != shown)
            {
                shown = there;
                root.gameObject.SetActive(there);
                root.SetPositionAndRotation(s.feet, Quaternion.Euler(0, s.yaw, 0));
                Bend(s.stance, 1);
            }
            if (!there) return;
            if (s.phase == Phase.Broken)
            {
                Crumble(s, (float)(now - s.start));
                return;
            }
            var old = root.position;
            root.position = Vector3.Distance(old, s.feet) > 2 ? s.feet : Vector3.Lerp(old, s.feet, 1 - Exp(-23 * dt));
            root.rotation = Quaternion.Slerp(root.rotation, Quaternion.Euler(0, s.yaw, 0), 1 - Exp(-18 * dt));
            // The blow falls at the end of the windup, so whoever looks away hears it come and never sees it.
            Bend(s.stance, 1 - Exp(-(s.stance == Stance.Struck ? 30 : 13) * dt));
            bool glow = s.stance is Stance.Raise or Stance.Struck;
            if (eyes.gameObject.activeSelf != glow) eyes.gameObject.SetActive(glow);

            // Heavy steps: the only warning.
            walked += Vector3.Distance(old, root.position);
            if (s.phase == Phase.Walk && walked > .95f)
            {
                walked = 0;
                Sound(rules.sounds.clawStone, .5f, .8f);
            }
            if (s.cracks != cracks)
            {
                cracks = s.cracks;
                Sound(rules.sounds.clawDust, .62f, .7f);
            }
            Squeeze(dt);
        }

        private void Sound(AudioClip clip, float pitch, float gain)
        {
            var ears = Camera.main;
            if (!clip || !ears) return;
            var from = root.position + Vector3.up;
            Player.AcousticWall.ApplyOcclusion(voice, !Physics.Linecast(from, ears.transform.position, out var hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                hit.rigidbody || hit.collider is CharacterController, Vector3.Distance(from, ears.transform.position));
            voice.pitch = pitch * Random.Range(.93f, 1.07f);
            voice.PlayOneShot(clip, gain);
        }

        private void Bend(Stance stance, float share)
        {
            var goal = Stances[(int)stance];
            for (int i = 0; i < Joints; i++) joints[i].localRotation = Quaternion.Slerp(joints[i].localRotation, Quaternion.Euler(goal[i]), share);
            // The lower foot stands on the ground.
            hips.localPosition = Vector3.up * Lerp(hips.localPosition.y, Max(Leg(goal, 0), Leg(goal, 1)) + .03f, share);
        }

        private static float Leg(Vector3[] pose, int i)
        {
            float hip = pose[LegL + i].x * Deg2Rad, knee = hip + pose[ShinL + i].x * Deg2Rad;
            return Thigh * Cos(hip) + (Shin + Sole) * Cos(knee);
        }

        // In a narrow passage it must not lock anybody in: who keeps pushing against it gets past.
        private void Squeeze(float dt)
        {
            var mine = Core.GameServices.LocalBody as Component;
            if (!mine) return;
            var gap = mine.transform.position - root.position;
            bool touching = Abs(gap.y) < 1.8f && new Vector2(gap.x, gap.z).magnitude < .82f;
            pressed = touching ? pressed + dt : 0;
            if (pressed > 1.4f) body.enabled = false;
            else if (!touching) body.enabled = true;
        }

        // Every part falls by itself, worked out from the time alone, and stays as a heap.
        private void Crumble(Petrified.Statue s, float age)
        {
            if (!broken)
            {
                broken = true;
                body.enabled = false;
                eyes.gameObject.SetActive(false);
                Sound(rules.sounds.clawDust, .42f, 1);
                Sound(rules.sounds.clawStone, .38f, 1);
                var random = new System.Random(s.seed);
                float Rand(float min, float max) => Lerp(min, max, (float)random.NextDouble());
                var parts = new List<Transform>(joints) { hips };
                foreach (var part in parts)
                {
                    var at = part.position;
                    var turn = part.rotation;
                    float a = Rand(0, 2 * PI), push = Rand(.3f, 1.1f);
                    // The heap lies on the floor under the statue, whatever is beside it.
                    pieces.Add(new Piece { part = part, from = at, turn = turn, floor = s.feet.y + Rand(.05f, .12f),
                        speed = new Vector3(Cos(a) * push, Rand(.1f, 1.2f), Sin(a) * push), spin = new Vector3(Rand(-1, 1), Rand(-1, 1), Rand(-1, 1)) * 260 });
                }
                foreach (var piece in pieces) piece.part.SetParent(root, true);
            }
            foreach (var piece in pieces)
            {
                // time until it lies: h + vt - gt²/2 = 0
                float h = Max(0, piece.from.y - piece.floor), v = piece.speed.y;
                float t = Min(age, (v + Sqrt(v * v + 2 * 9.81f * h)) / 9.81f);
                piece.part.SetPositionAndRotation(piece.from + piece.speed * t + Vector3.down * (.5f * 9.81f * t * t),
                    piece.turn * Quaternion.Euler(piece.spin * t));
            }
        }
    }
}
