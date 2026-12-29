using MineYourBusiness.Core;
using MineYourBusiness.Player;
using UnityEngine;

namespace MineYourBusiness.Monsters
{
    // Local contact animation from the host's replicated pose, activity and anger.
    public sealed class MonsterMotion : MonoBehaviour
    {
        [System.Serializable]
        private class Limb
        {
            public Transform upper, lower, claw;
            public Transform[] fingers;
            [System.NonSerialized] public Vector3 planted, from, to, probeTip;
            [System.NonSerialized] public float stagger;
            [System.NonSerialized] public float progress, probing;
            [System.NonSerialized] public bool stepping;
            [System.NonSerialized] public Collider support;
        }

        [System.Serializable]
        private class Eye
        {
            public Transform eye, lid, nerve;
            [System.NonSerialized] public Vector3 anchor, direction, velocity, pivotVelocity;
        }

        [System.Serializable]
        private class Ear
        {
            public Transform root, fold, tip, drop;
            public SkinnedMeshRenderer shell;
            [System.NonSerialized] public MaterialPropertyBlock stains;
            [System.NonSerialized] public float bend, speed;
        }

        [System.Serializable]
        private class BodyEar
        {
            public Transform root;
            public float angle;
            public MeshRenderer shell;
            [System.NonSerialized] public float lift, tipLift, lastStain;
        }

        [SerializeField] private Transform spine, head, jaw;
        [SerializeField] private BodyEar[] bodyEars;
        private MonsterAI.ProbePose probe;
        private static readonly int Bleed = Shader.PropertyToID("_Bleed");
        private float gaze, gazeSpeed, twist, shift, flinch, pulse;
        private MaterialPropertyBlock bodyStain;
        [SerializeField] private Eye[] eyes;
        [SerializeField] private Limb[] limbs;
        [SerializeField] private Ear[] ears;
        private MonsterAI brain;
        private MonsterFoley sounds;
        private Vector3 previous, rest, skullRest;
        private float mealAge, followThrough;
        private Transform throat;
        private Renderer palate;
        private Mesh throatMesh;
        private Material[] throatColors;
        private Quaternion previousRotation;
        private float phase, pace, focus, blood, turn, search, brace, lunge, upright, swing;
        private bool placed, airborne;
        private PlayerHealth captive;
        private float grasp, bite, reachLow;
        private MonsterAI.Activity lastActivity;
        private bool returningClaw;
        private float draw, release, recoil, stealth;
        private float tuck, flight, contactTime;
        private readonly RaycastHit[] contacts = new RaycastHit[12];

        private void Awake()
        {
            brain = GetComponent<MonsterAI>();
            bodyStain = new MaterialPropertyBlock();
            sounds = new MonsterFoley(brain.Settings);
            rest = spine.localPosition;
            skullRest = head.localPosition;
        }

        private void OnEnable()
        {
            placed = airborne = false;
            tuck = flight = 0;
            contactTime = float.NegativeInfinity;
        }
        private void OnDisable()
        {
            sounds?.Clear();
            if (throat) throat.gameObject.SetActive(false);
            if (palate) palate.enabled = true;
        }

        private void OnDestroy()
        {
            if (throatMesh) Destroy(throatMesh);
            if (throatColors != null) foreach (var color in throatColors) Destroy(color);
        }
        internal void Roar() => sounds.Roar(jaw.position);
        internal void Puncture(Vector3 point) => sounds?.Impact(point);

        private void LateUpdate()
        {
            if (!brain.IsSpawned || Time.deltaTime <= 0) return;
            float dt = Mathf.Min(.05f, Time.deltaTime);
            var state = brain.State;
            bool groundMeal = state == MonsterAI.Activity.Toss || state == MonsterAI.Activity.Drag || state == MonsterAI.Activity.Maw;
            bool waiting = state == MonsterAI.Activity.ListenDown;
            bool eating = state == MonsterAI.Activity.Bite || state == MonsterAI.Activity.Maw;
            bool attacking = eating || state == MonsterAI.Activity.Reach || state == MonsterAI.Activity.Lift;
            captive = null;
            if (attacking || groundMeal || state == MonsterAI.Activity.Stab)
            {
                foreach (var item in PlayerRegistry.All)
                    if (item is PlayerHealth player && player && (player.HeldBy(brain.NetworkObjectId) || player.FallenBy(brain.NetworkObjectId)))
                    {
                        captive = player;
                        break;
                    }
            }
            if (state != lastActivity && state == MonsterAI.Activity.Lift) sounds.Roar(jaw.position);
            if (state != lastActivity && waiting)
            {
                sounds.Impact(brain.SweepPoint);
                followThrough = 1;
            }
            if (waiting && followThrough > 0 && brain.Age >= .43f)
            {
                followThrough = 0;
                sounds.Land(brain.SweepPoint + Vector3.up * .15f, Vector3.down);
            }
            if (groundMeal && captive)
            {
                if (mealAge < .46f && captive.GripAge >= .46f) sounds.Impact(captive.GripPosition);
                if (mealAge < PlayerHealth.LaunchAt && captive.GripAge >= PlayerHealth.LaunchAt)
                    sounds.Launch(captive.GripPosition);
                mealAge = captive.GripAge;
            }
            else mealAge = 0;
            if (state != lastActivity && (state == MonsterAI.Activity.Stab ||
                state == MonsterAI.Activity.Strike && brain.Thrusting)) sounds.Launch(jaw.position);
            if (state != lastActivity && eating) sounds.Bite(jaw.position);
            if (!attacking && (lastActivity == MonsterAI.Activity.Bite ||
                lastActivity == MonsterAI.Activity.Lift || lastActivity == MonsterAI.Activity.Reach)) placed = false;
            if (state != lastActivity)
                returningClaw = lastActivity == MonsterAI.Activity.Strike &&
                    (state == MonsterAI.Activity.Recover || state == MonsterAI.Activity.ListenDown);
            lastActivity = state;
            grasp = Mathf.MoveTowards(grasp, attacking && !groundMeal ? 1 : 0, dt * 4);
            bite = eating ? Mathf.SmoothStep(0, 1, brain.Age / brain.Settings.jump.biteSeconds) : 0;
            bool vaulting = state == MonsterAI.Activity.Vault;
            bool spring = state == MonsterAI.Activity.VaultWindup;
            bool kneeling = state == MonsterAI.Activity.Brace || spring;
            bool pouncing = state == MonsterAI.Activity.Charge;
            bool crouching = kneeling || state == MonsterAI.Activity.Crouch;
            bool flying = vaulting || pouncing || state == MonsterAI.Activity.Leap;
            bool landing = state == MonsterAI.Activity.Land;
            // The replicated state can arrive before the interpolated body reaches the floor.
            if (landing && airborne && !brain.IsServer && brain.Age < brain.Settings.jump.landing * .8f &&
                !Probe(transform.position, -transform.up, .56f, out _, out _))
            {
                landing = false;
                flying = true;
            }
            if (airborne && !flying)
            {
                placed = false;
                if (landing)
                {
                    contactTime = Time.time;
                    sounds.Land(transform.position, -transform.up);
                }
            }
            if (!airborne && flying) sounds.Launch(transform.position);
            airborne = flying;
            flight = flying ? (state == MonsterAI.Activity.Land ? 1 :
                Mathf.Clamp01(brain.Age / (vaulting ? brain.Settings.jump.vaultFlight : pouncing ? brain.Settings.jump.pounceFlight : brain.Settings.jump.flight))) : 0;
            float compression = kneeling ? Mathf.SmoothStep(0, 1, brain.Age / ((spring ? brain.Settings.jump.vaultWindup : brain.Settings.jump.kneelSeconds) * .52f)) :
                crouching ? Mathf.SmoothStep(0, 1, brain.Age / (brain.Settings.jump.windup * .72f)) :
                1 - Mathf.SmoothStep(0, 1, (Time.time - contactTime) / brain.Settings.jump.landing);
            tuck = Mathf.MoveTowards(tuck, compression, dt * (landing ? 18 : 8));
            var displacement = transform.position - previous;
            float distance = displacement.magnitude;
            if (distance > 1) placed = false;
            float blend = 1 - Mathf.Exp(-14 * dt);
            float yaw = placed ? Vector3.SignedAngle(previousRotation * Vector3.forward,
                transform.forward, transform.up) : 0;
            turn = Mathf.Lerp(turn, Mathf.Clamp(yaw / (dt * 240), -1, 1), blend);
            previousRotation = transform.rotation;
            previous = transform.position;
            if (!placed) distance = 0;
            pace = Mathf.Lerp(pace, Mathf.Clamp01(distance / dt / 4.7f), blend);
            phase = Mathf.Repeat(phase + distance * 3.34f + Mathf.Abs(yaw) * .019f, 2 * Mathf.PI);
            if (crouching || flying || landing) pace = turn = 0;
            bool probing = state == MonsterAI.Activity.Probe;
            probe = probing ? brain.Probe : default;
            sounds.Feel(probe);
            gaze = Mathf.SmoothDamp(gaze, probe.lookYaw, ref gazeSpeed, .13f, 380, dt);
            twist = Mathf.Lerp(twist, gaze * .34f, 1 - Mathf.Exp(-10 * dt));
            shift = Mathf.Lerp(shift, (probe.limb % 2 == 0 ? 1 : -1) * probe.weight, blend);
            bool striking = state == MonsterAI.Activity.Strike;
            bool dragging = groundMeal && captive && captive.Ending == PlayerHealth.Finish.Drag;
            reachLow = Mathf.Lerp(reachLow, dragging || state == MonsterAI.Activity.Stab ? .86f :
                waiting || state == MonsterAI.Activity.Trail ? .53f : 0, blend);
            focus = Mathf.Lerp(focus, waiting || kneeling || state == MonsterAI.Activity.Listen || state == MonsterAI.Activity.Stalk || state == MonsterAI.Activity.Creep || probing ? 1 : 0, blend);
            search = Mathf.Lerp(search, probing ? 1 : 0, blend);
            upright = Mathf.Lerp(upright, flying ? 0 : Mathf.InverseLerp(.16f, .94f, transform.up.y) * (1 - .74f * search) * (1 - tuck) * (1 - reachLow), blend);
            brace = Mathf.Lerp(brace, kneeling ? .6f * tuck : striking ? 1 : 0, blend);
            float strike = striking ? Mathf.Clamp01(brain.Age / brain.Settings.strikeWindup) : 0;
            float commit = brain.Settings.strikeCommit;
            recoil = returningClaw ? Mathf.Clamp01(brain.Age / Mathf.Min(brain.Settings.clawReturn,
                brain.Settings.recovery)) : 1;
            draw = PlayerHealth.Ease(0, commit * .82f, strike);
            release = striking ? PlayerHealth.Ease(commit, 1, strike) : 1 - PlayerHealth.Ease(.08f, .84f, recoil);
            stealth = Mathf.Lerp(stealth, state == MonsterAI.Activity.Stalk ? 1 : 0, blend);
            lunge = Mathf.Lerp(lunge, pouncing ? .85f * Mathf.Sin(Mathf.PI * flight) : release, 1 - Mathf.Exp(-32 * dt));
            blood = Mathf.Lerp(blood, brain.Anger, 1 - Mathf.Exp(-6 * dt));
            float age = brain.CueAge;
            var cue = brain.EarCue;
            float intensity = Mathf.Abs(cue.w);
            float snap = intensity * Mathf.Exp(-age * 3.8f) * Mathf.Sin(Mathf.Min(age, .32f) * 19);
            flinch = Mathf.Lerp(flinch, snap, 1 - Mathf.Exp(-29 * dt));
            pulse = Mathf.Lerp(pulse, brain.Bleeding, 1 - Mathf.Exp(-12 * dt));
            float breath = sounds.Breathe(jaw.position, blood, dt) * (1 + .38f * blood);
            swing = Mathf.Sin(phase) * Mathf.Sqrt(pace);
            float roll = Mathf.Cos(phase) * Mathf.Sqrt(pace);
            float coil = draw * (1 - release);
            float side = brain.Thrusting ? 1 : -1;
            float rise = .94f * upright - .22f * search - .27f * brace - .17f * lunge - .18f * tuck
                - .32f * stealth - .13f * coil;
            spine.localPosition = rest + new Vector3(.105f * roll + .075f * shift + side * (.14f * coil - .09f * release),
                rise + breath * .033f + .075f * Mathf.Cos(2 * phase) * pace + focus * .09f - .09f * pace,
                .16f * pace - .18f * brace + .44f * lunge - .22f * tuck - .12f * coil + .14f * stealth);
            spine.localRotation = Quaternion.Euler(-54f * upright + 12 * pace + 13 * search + 17 * lunge + 13 * tuck - 14 * Mathf.Sin(2 * Mathf.PI * flight),
                twist - 13 * swing + side * (24 * coil - 29 * release),
                6 * roll - 7 * turn - 5 * shift - side * (10 * coil - 8 * release));
            head.localRotation = Quaternion.Euler(-66 * grasp - 8 * bite + 58 * upright + 2 * breath - 7 * focus - 9 * pace,
                11 * swing + 21 * turn, 12 * focus - 12 * turn + 2 * breath + 8 * shift);
            // Snap toward the sound, then let the neck recoil more slowly than the face.
            float cock = focus * Mathf.Clamp(cue.x, -1, 1);
            // A slow lean that freezes mid-motion, then releases in a fraction of a second.
            float tiltTime = Mathf.Repeat((float)brain.NetworkManager.ServerTime.Time, 6.72f);
            float lean = Mathf.SmoothStep(0, 1, (tiltTime - .72f) / 1.07f) *
                (1 - Mathf.SmoothStep(0, 1, (tiltTime - 2.43f) / .16f)) *
                (1 - focus) * (1 - pace) * (1 - grasp) * (1 - brace);
            head.localRotation *= Quaternion.Euler(3.5f * lean, -3 * lean, -12 * lean);
            head.localRotation *= Quaternion.Euler(-16 * flinch, 32 * flinch * cue.x + 14 * cock,
                -25 * flinch * cue.x - 19 * cock + 2.4f * Mathf.Sin(phase * 1.5f));
            head.localPosition = skullRest + new Vector3(0, -.085f, .046f) * upright +
                Vector3.forward * (.065f * focus + .055f * flinch);
            head.localScale = Vector3.one;
            if (waiting)
            {
                float listen = Mathf.Sin(1.9f * brain.Age);
                head.localRotation *= Quaternion.Euler(16 - 4 * listen, 6 * listen, 4 * Mathf.Sin(brain.Age * 2.4f));
            }
            head.rotation = Quaternion.AngleAxis(Mathf.Clamp(gaze - twist, -78, 78), transform.up) * head.rotation;
            jaw.localRotation = Quaternion.Euler(6.5f + 2.4f * breath + 5 * pulse + 25 * blood + 26 * lunge + 22 * Mathf.Sin(Mathf.PI * flight) +
                sounds.Gape * (34 - 19 * lunge) * (1 - grasp) + 31 * grasp + (groundMeal ? 36 : 0) - 46 * bite, 1.4f * breath, -.9f - 2.6f * flinch);
            if (groundMeal && captive) OpenMaw(dragging);
            else if (throat && throat.gameObject.activeSelf) SetGullet(0);
            for (int i = 0; i < ears.Length; i++) AnimateEar(ears[i], i == 0 ? -1 : 1, dt, breath);
            AnimateBodyEars(dt, breath);
            AnimateEyes(dt);
            for (int i = 0; i < limbs.Length; i++) AnimateLimb(limbs[i], i, dt);
            placed = true;
        }

        // Project a direction onto the exposed side of the cheek and clear of the muzzle.
        private Vector3 EyeClearance(Vector3 direction, float side)
        {
            var local = head.InverseTransformDirection(direction);
            local.x = side * Mathf.Clamp(side * local.x, -.035f, .74f);
            local.z = Mathf.Max(local.z, .245f);
            return head.TransformDirection(local.normalized);
        }

        // A pendulum in a translating frame. The globe feels gravity and the acceleration
        // of the socket. Constant walking speed exerts no force on it.
        private void AnimateEyes(float dt)
        {
            int steps = Mathf.CeilToInt(dt * 120);
            float h = dt / steps;
            float damping = Mathf.Exp(-4.6f * h);
            float scale = head.lossyScale.y;
            for (int i = 0; i < eyes.Length; i++)
            {
                var socket = eyes[i];
                float side = i == 0 ? -1 : 1;
                socket.lid.localRotation = Quaternion.Euler(12, 0, side * 8);
                var anchor = socket.nerve.position;
                float length = (.14f + side * .007f) * scale;
                var restAxis = EyeClearance(Vector3.down, side);
                var motion = anchor - socket.anchor;
                if (!placed || motion.sqrMagnitude > .45f)
                {
                    socket.direction = restAxis;
                    socket.velocity = socket.pivotVelocity = motion = Vector3.zero;
                }
                var nextSpeed = Vector3.Lerp(socket.pivotVelocity, motion / dt, 1 - Mathf.Exp(-25 * dt));
                var acceleration = Vector3.ClampMagnitude((nextSpeed - socket.pivotVelocity) / dt, 19);
                socket.pivotVelocity = nextSpeed;
                socket.anchor = anchor;
                for (int step = 0; step < steps; step++)
                {
                    var previousAxis = socket.direction;
                    socket.velocity = socket.velocity * damping + (Physics.gravity - acceleration) * h;
                    var offset = previousAxis * length + socket.velocity * h;
                    var target = EyeClearance(offset.normalized, side);
                    // The tissue at the root limits the arc when the monster snaps upright.
                    socket.direction = Vector3.RotateTowards(restAxis, target, .81f, 0);
                    var speed = (socket.direction - previousAxis) * (length / h);
                    socket.velocity = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(speed, socket.direction), 1.4f);
                }
                var drop = head.InverseTransformDirection(socket.direction);
                socket.nerve.localRotation = Quaternion.FromToRotation(Vector3.down, drop);
                socket.nerve.localScale = new Vector3(1, length / (.14f * scale), 1);
                socket.eye.position = anchor + socket.direction * length;
                socket.eye.localRotation = Quaternion.Euler(16 - 28 * drop.z, side * 12 + 30 * drop.x, 23 * drop.x);
            }
        }

        private void OpenMaw(bool dragging)
        {
            float age = captive.GripAge;
            float close = PlayerHealth.Ease(captive.BiteAt - .025f, captive.BiteAt + .15f, age);
            float open = dragging ? PlayerHealth.Ease(.71f, 1.68f, age) : PlayerHealth.Ease(1.14f, 1.94f, age);
            float braceWeight = PlayerHealth.Ease(.35f, .9f, age);
            float yaw = dragging ? -4 * (1 - open) : 0;
            float tilt = dragging ? Mathf.Lerp(-9, -34, PlayerHealth.Ease(1.34f, 1.86f, age)) : Mathf.Lerp(-9, -107, PlayerHealth.Ease(.94f, 1.75f, age));
            var rotation = transform.rotation * Quaternion.Euler(tilt + 16 * close, yaw, 0);
            float gape = open * (1 - close);
            jaw.localRotation = Quaternion.Euler(Mathf.Lerp(13, 79, gape), 0, 0);
            head.localScale = Vector3.one * (1 + .36f * gape);
            head.rotation = Quaternion.Slerp(head.rotation, rotation, braceWeight);
            // Anchor the space between the tooth rows, not the hinge, to the catch point.
            var opening = head.TransformPoint(0, -.24f, .19f);
            float pin = dragging ? PlayerHealth.Ease(.84f, 1.63f, age) : PlayerHealth.Ease(1.15f, 1.89f, age);
            head.position += (captive.BitePoint - opening) * pin;
            SetGullet(gape);
        }

        private void SetGullet(float gape)
        {
            if (!throat && gape > .15f) BuildGullet();
            if (!throat) return;
            bool open = gape > .15f;
            if (throat.gameObject.activeSelf != open) throat.gameObject.SetActive(open);
            if (palate) palate.enabled = !open;
            throat.localScale = new Vector3(1, .24f + .76f * gape, 1);
            throat.localRotation = Quaternion.Euler(12 + 25 * gape, 0, 0);
            throat.localPosition = Vector3.Lerp(new Vector3(0, -.13f, .22f), new Vector3(0, -.24f, .19f), gape);
        }

        // Recessed palate with angular folds. The opening stretches with the lower jaw.
        private void BuildGullet()
        {
            foreach (Transform child in head)
                if (child.name == "Gullet") palate = child.GetComponent<Renderer>();
            if (!palate) return;
            var root = new GameObject("Gardziel");
            root.layer = head.gameObject.layer;
            throat = root.transform;
            throat.SetParent(head, false);
            const int sides = 18;
            float[] width = { .267f, .231f, .206f, .177f, .162f, .133f, .121f, 0f };
            float[] depth = { -.096f, .058f, .071f, .067f, .073f, .061f, .062f, .062f };
            const int toothSides = 6, toothCount = 14;
            int baseIndex = sides * width.Length;
            var points = new Vector3[baseIndex + toothCount * (2 * toothSides + 1)];
            throatMesh = new Mesh { name = "Fałdy gardzieli", subMeshCount = width.Length };
            for (int ring = 0; ring < width.Length; ring++)
                for (int i = 0; i < sides; i++)
                {
                    float angle = 2 * Mathf.PI * i / sides;
                    float r = width[ring] * (1 + .055f * Mathf.Cos(angle * 5 + ring * .51f));
                    float y = Mathf.Sin(angle);
                    points[ring * sides + i] = new Vector3(r * Mathf.Cos(angle),
                        r * y * (y > 0 ? .68f : .89f) + .002f * ring,
                        depth[ring] + (ring < 6 ? .01f * Mathf.Cos(4 * angle + ring * .47f) : 0));
                }
            // Short, recurved teeth inside the jaw. Leave the centre clear for the camera.
            var teeth = new int[toothCount * toothSides * 9];
            int cursor = 0;
            for (int tooth = 0; tooth < toothCount; tooth++)
            {
                int i = tooth < 7 ? tooth + 1 : tooth + 3;
                Vector3 gum = points[2 * sides + i];
                Vector3 inward = -new Vector3(gum.x, gum.y, 0).normalized;
                Vector3 side = Vector3.Cross(Vector3.forward, inward);
                float size = .73f + .19f * Mathf.Cos(i * 3.4f) + .17f * Mathf.Sin(i * 5.2f);
                int start = baseIndex + tooth * (2 * toothSides + 1);
                int tip = start + 2 * toothSides;
                points[tip] = gum + inward * (.092f * size) + Vector3.forward * .013f + side * (.009f * Mathf.Sin(i));
                for (int j = 0; j < toothSides; j++)
                {
                    float angle = 2 * Mathf.PI * j / toothSides;
                    var edge = (side * Mathf.Cos(angle) + Vector3.forward * Mathf.Sin(angle)) * (.024f * size);
                    int a = start + j, b = start + (j + 1) % toothSides;
                    points[a] = gum + edge - inward * .01f;
                    points[a + toothSides] = gum + inward * (.038f * size) + Vector3.forward * .026f + edge * .61f;
                    teeth[cursor++] = a; teeth[cursor++] = b; teeth[cursor++] = b + toothSides;
                    teeth[cursor++] = a; teeth[cursor++] = b + toothSides; teeth[cursor++] = a + toothSides;
                    teeth[cursor++] = a + toothSides; teeth[cursor++] = b + toothSides; teeth[cursor++] = tip;
                }
            }
            throatMesh.vertices = points;
            Color[] shades = { new(.20f,.052f,.079f), new(.27f,.045f,.069f), new(.22f,.035f,.055f),
                new(.16f,.027f,.045f), new(.113f,.018f,.035f), new(.077f,.008f,.016f), new(.005f,.001f,.002f) };
            throatColors = new Material[shades.Length + 1];
            throatColors[shades.Length] = new Material(palate.sharedMaterial) { color = new Color(.71f, .52f, .35f) };
            throatMesh.SetTriangles(teeth, shades.Length);
            for (int ring = 0; ring < shades.Length; ring++)
            {
                throatColors[ring] = new Material(palate.sharedMaterial) { color = shades[ring] };
                if (throatColors[ring].HasProperty("_Smoothness"))
                    throatColors[ring].SetFloat("_Smoothness", ring >= 5 ? 0 : .27f);
                int[] index = new int[sides * 6];
                for (int i = 0; i < sides; i++)
                {
                    int a = ring * sides + i, b = ring * sides + (i + 1) % sides;
                    int k = i * 6;
                    index[k] = a; index[k + 1] = b; index[k + 2] = b + sides;
                    index[k + 3] = a; index[k + 4] = b + sides; index[k + 5] = a + sides;
                }
                throatMesh.SetTriangles(index, ring);
            }
            throatMesh.RecalculateNormals();
            root.AddComponent<MeshFilter>().sharedMesh = throatMesh;
            root.AddComponent<MeshRenderer>().sharedMaterials = throatColors;
        }

        private void AnimateBodyEars(float dt, float breath)
        {
            var cue = brain.EarCue;
            float age = brain.CueAge;
            float bearing = Mathf.Atan2(cue.x, cue.z) * Mathf.Rad2Deg;
            float strength = Mathf.Abs(cue.w);
            bool near = cue.w < 0;
            float arc = 23 + 78 * strength * strength + (near ? 16 : 0);
            foreach (var ear in bodyEars)
            {
                float angle = Mathf.Abs(Mathf.DeltaAngle(bearing, ear.angle));
                float time = age - .0014f * angle;
                float envelope = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(brain.Settings.earHold,
                    brain.Settings.earHold + brain.Settings.earRelax, time));
                float response = Mathf.InverseLerp(arc + 10, arc - 10, angle);
                // Stay cocked towards the last nearby rustle while feeling around in the dark.
                if (near) envelope = Mathf.Max(envelope, search * .59f);
                float flick = Mathf.Sin(17 * age + ear.angle * .033f);
                float target = time < 0 || strength == 0 ? 0 : response * envelope *
                    (.74f + .26f * strength + (near ? .09f * flick : 0));
                if (strength < .18f) target *= .46f;
                if (!placed) ear.tipLift = ear.lift = 0;
                ear.lift = Mathf.Lerp(ear.lift, target, 1 - Mathf.Exp(-(target > ear.lift ? 16 : 5) * dt));
                ear.tipLift = Mathf.Lerp(ear.tipLift, ear.lift, 1 - Mathf.Exp(-12 * dt));
                // Gravity stays in world space even when the spine turns upside down.
                var p = ear.root.localPosition;
                var outward = spine.TransformDirection(new Vector3(p.x, p.y - .055f, p.z * .37f).normalized);
                var down = Vector3.down;
                float inward = Mathf.Min(0, Vector3.Dot(down, outward));
                var resting = (down + outward * (.31f - inward) - spine.forward * .24f).normalized;
                var listen = (outward + transform.up * .74f + transform.TransformDirection(
                    new Vector3(cue.x, cue.y, cue.z)) * .39f).normalized;
                float lift = Mathf.Clamp01(ear.lift * .65f + ear.tipLift * .35f);
                // Staining starts in the ears facing a loud pulse. Clear the override once healed.
                float stain = Mathf.InverseLerp(.32f, 1, pulse) * (.44f + .56f * lift);
                if (Mathf.Abs(stain - ear.lastStain) > .026f || (stain == 0 && ear.lastStain > 0))
                {
                    bodyStain.SetFloat(Bleed, stain);
                    ear.shell.SetPropertyBlock(stain > 0 ? bodyStain : null);
                    ear.lastStain = stain;
                }
                var axis = Vector3.Slerp(resting, listen, lift);
                var face = Vector3.ProjectOnPlane(outward + transform.forward * .52f, axis);
                if (face.sqrMagnitude < .0001f) face = Vector3.Cross(axis, transform.right);
                ear.root.rotation = Quaternion.LookRotation(face, axis) *
                    Quaternion.Euler(3 * breath + 5 * swing + 7 * lift * flick, 0, 0);
            }
        }

        private void AnimateEar(Ear ear, float side, float dt, float breath)
        {
            var cue = brain.EarCue;
            float attention = Mathf.Abs(cue.w) * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(
                brain.Settings.earHold, brain.Settings.earHold + brain.Settings.earRelax, brain.CueAge)));
            float lift = Mathf.Clamp01(.68f * focus + attention * (.84f + side * cue.x * .45f));
            var rotation = Quaternion.Euler(-12 + 11 * lift + 3 * breath - pace * 11,
                side * 16 + cue.x * 32 * attention, -side * (27 - 17 * lift + 8 * pace) - 7 * turn);
            ear.root.localRotation = Quaternion.Slerp(ear.root.localRotation, rotation, 1 - Mathf.Exp(-17 * dt));
            float sag = Vector3.Dot(ear.root.up, Vector3.up);
            float target = -7 - sag * 8 - pace * 11 + lift * 15 + 10 * flinch;
            ear.bend = Mathf.SmoothDamp(ear.bend, target, ref ear.speed, .115f, 290, dt);
            ear.fold.localRotation = Quaternion.Euler(ear.bend, 0, -6 - 4 * breath);
            ear.tip.localRotation = Quaternion.Euler(ear.bend * .56f - ear.speed * .034f, 0, 3 * breath + side * 9 * turn);

            ear.stains ??= new MaterialPropertyBlock();
            ear.stains.SetFloat(Bleed, pulse);
            ear.shell.SetPropertyBlock(ear.stains);
            // Drip from the lowest end, including when suspended from the ceiling.
            var low = ear.root.TransformPoint(0, .048f, .074f);
            var high = ear.tip.TransformPoint(.084f, .22f, -.086f);
            ear.drop.position = high.y < low.y ? high : low;
            ear.drop.rotation = Quaternion.identity;
            float amount = Mathf.InverseLerp(.29f, .9f, pulse) * (1.1f + .2f * breath);
            if (ear.drop.gameObject.activeSelf != (amount > .005f)) ear.drop.gameObject.SetActive(amount > .005f);
            if (amount > .005f) ear.drop.localScale = Vector3.one * amount;
        }

        private bool Probe(Vector3 origin, Vector3 direction, float reach, out Vector3 result, out Collider surface)
        {
            int count = Physics.RaycastNonAlloc(origin, direction, contacts, reach,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            result = default;
            surface = null;
            for (int i = 0; i < count; i++)
            {
                var hit = contacts[i];
                if (hit.distance >= nearest || !CrawlRoute.Surface(hit.collider)) continue;
                result = hit.point + hit.normal * .02f;
                surface = hit.collider;
                nearest = hit.distance;
            }
            return nearest < float.MaxValue;
        }

        private Vector3 Anchor(Vector3 target, out Collider surface)
        {
            // Catch a wall before planting through it, and wrap a free foot around a convex lip.
            Vector3 up = transform.up;
            Vector3 reach = target - transform.position;
            if (Probe(transform.position, reach.normalized, reach.magnitude, out var hit, out surface)) return hit;
            if (Probe(target + up * .32f, -up, 1.2f, out hit, out surface)) return hit;
            if (Probe(target - up * .64f, -reach.normalized, reach.magnitude, out hit, out surface)) return hit;
            return transform.position + reach * .48f - up * .4f;
        }

        private void AnimateLimb(Limb limb, int i, float dt)
        {
            int row = i / 2;
            float side = i % 2 == 0 ? -1 : 1;
            // The first eight sockets keep their original sweep sectors. Two extra pairs
            // brace the flanks independently between the feelers.
            limb.stagger = row * 1.15f + side * .68f;
            float z = row < 4 ? .8f - row * .54f : (row == 4 ? .53f : -.55f);
            float radius = .285f - .07f * Mathf.Abs(z - .18f);
            Vector3 socket = spine.TransformPoint(side * radius, row < 4 ? .085f : .155f, z * .51f - .106f);
            bool arm = row < 2;
            float gait = upright * (arm ? 1 : .75f);
            float span = row >= 4 ? 1.44f : 1.16f;
            float stance = row == 4 ? 1.19f : row == 5 ? .96f : row == 2 ? .59f : .46f;
            Vector3 neutral = transform.TransformPoint(side * Mathf.Lerp(span, stance, gait),
                0, z * 1.26f);
            bool swipe = brain.State == MonsterAI.Activity.Strike;
            if (arm && captive && captive.FallenBy(brain.NetworkObjectId) && i == 1)
            {
                bool stab = brain.State == MonsterAI.Activity.Stab;
                float age = captive.GripAge;
                float extension = stab ? Mathf.SmoothStep(0, 1, brain.Age / .32f) : captive.ArmReach;
                bool toss = !stab && captive.Ending == PlayerHealth.Finish.Toss;
                if (toss) extension *= 1 - PlayerHealth.Ease(PlayerHealth.LaunchAt, 1.43f, age);
                var ankle = (stab ? captive.Body.position : captive.GripPosition) +
                    captive.FallFacing * 1.08f + Vector3.up * .19f;
                if (toss) ankle += Vector3.up * (.55f * PlayerHealth.Ease(.56f, 1.13f, age));
                if (!stab && !toss) ankle += Vector3.up * (.46f * PlayerHealth.Ease(.46f, .73f, age));
                var restPoint = transform.TransformPoint(.94f, stab ? 1.15f : .03f, .52f);
                var tip = Vector3.Lerp(restPoint, ankle, extension) + Vector3.up * (.51f * Mathf.Sin(extension * Mathf.PI));
                PoseLimb(limb, true, socket, brain.ClampArm(tip), side);
                return;
            }
            if (arm && captive && captive.Ending == PlayerHealth.Finish.Ceiling && captive.Grabbed)
            {
                // Both pairs uncoil in sequence, closing around the shoulders and waist.
                float t = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.08f * row, 1, captive.ArmReach));
                var restPoint = transform.TransformPoint(side * 1.04f, -.3f, z);
                var body = captive.IsOwner ? captive.GripPosition : captive.Body.position;
                var hold = body + Vector3.up * (1.39f - .54f * row) +
                    captive.Body.right * (side * .34f) + captive.Body.forward * (.18f - .32f * row);
                float bow = Mathf.Sin(t * Mathf.PI);
                var tip = Vector3.Lerp(restPoint, hold, t) + captive.Body.right * (side * bow * .29f);
                limb.probing = 0;
                limb.stepping = false;
                limb.planted = brain.ClampArm(tip);
                PoseLimb(limb, true, socket, limb.planted, side);
                return;
            }
            if (airborne)
            {
                // Reach forward at launch, fold in mid-flight and spread to absorb the impact.
                float fold = Mathf.Sin(Mathf.PI * flight);
                float spread = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.6f, .98f, flight));
                var reach = transform.TransformPoint(side * (.8f - .29f * fold + .32f * spread),
                    .1f + .27f * fold - .54f * spread, z * (2.12f - .94f * fold - spread));
                if (brain.State == MonsterAI.Activity.Vault && row == 0)
                {
                    float rake = PlayerHealth.Ease(.12f, .34f, flight) * (1 - PlayerHealth.Ease(.75f, .96f, flight));
                    var strike = transform.TransformPoint(side * .32f, -.86f, Mathf.Lerp(.58f, -.52f, flight));
                    reach = Vector3.Lerp(reach, strike, rake);
                }
                limb.probing = 0;
                PoseLimb(limb, arm, socket, brain.ClampArm(reach), side);
                return;
            }
            if (!placed || tuck > .12f)
            {
                limb.planted = Anchor(neutral, out limb.support);
                limb.probing = 0;
                limb.stepping = false;
            }
            float error = (limb.planted - (neutral - transform.up * .46f)).magnitude;
            float cycle = Mathf.Sin(phase + row * 2.39f) * side;
            if (!limb.stepping && ((error > .23f && cycle > 0) || error > .54f) &&
                (pace > .025f || Mathf.Abs(turn) > .04f))
            {
                limb.from = limb.planted;
                var heading = search > .5f ? transform.TransformDirection(-turn * .7f, 0, .35f) : transform.forward;
                limb.to = Anchor(neutral + heading * (.52f * pace), out limb.support);
                limb.progress = 0;
                limb.stepping = (limb.to - limb.from).sqrMagnitude > .0025f;
            }
            if (limb.stepping)
            {
                limb.progress = Mathf.Min(1, limb.progress + dt * Mathf.Lerp(4.6f, 12, pace));
                limb.planted = Vector3.Lerp(limb.from, limb.to, Mathf.SmoothStep(0, 1, limb.progress))
                    + transform.up * (.31f * Mathf.Sin(Mathf.PI * limb.progress));
                if (limb.progress >= 1)
                {
                    limb.stepping = false;
                    if (limb.support && (!arm || upright < .4f) && limb.probing < .05f &&
                        (probe.limb != i || probe.weight <= 0))
                        sounds.Step(limb.support, limb.planted, pace);
                }
            }
            Vector3 foot = limb.planted;
            if (arm)
            {
                var hand = transform.TransformPoint(side * (.76f + .22f * row + .32f * brace),
                    .21f + .22f * row + .13f * Mathf.Abs(swing) + .58f * brace,
                    .36f - row * .68f - side * .56f * swing - .46f * brace);
                // The four hands hang at different heights, then reach in sequence toward a pulse.
                float age = brain.CueAge - .076f * (row * 2 + (brain.EarCue.x * side < 0 ? 1 : 0));
                float wake = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0, .13f, age)) *
                    (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.21f, .82f, age)));
                float feel = Mathf.Abs(brain.EarCue.w) * wake * (1 - brace);
                var direction = new Vector3(brain.EarCue.x, brain.EarCue.y, brain.EarCue.z);
                hand += transform.TransformDirection(direction) * (.55f * feel) +
                    transform.up * (.32f * feel + .072f * Mathf.Sin(limb.stagger + Time.time * 2.3f));
                foot = Vector3.Lerp(foot, hand, upright);
                if (lunge > .01f)
                    foot = Vector3.Lerp(foot, transform.TransformPoint(side * (.26f + row * .28f),
                        .48f - row * .24f, 2.32f - row * .68f), lunge * (airborne ? 1 : .38f));
                foot = brain.ClampArm(foot);
            }
            if (probe.limb == i && probe.weight > 0)
            {
                limb.probeTip = probe.tip;
                limb.probing = Mathf.SmoothStep(0, 1, Mathf.Clamp01(probe.weight / .4f));
            }
            else limb.probing = Mathf.MoveTowards(limb.probing, 0, dt * 7);
            foot = Vector3.Lerp(foot, limb.probeTip, limb.probing);
            if (i == (brain.Thrusting ? 1 : 0) && (swipe || recoil < 1))
                foot = brain.ClampArm(AttackTip(foot));
            PoseLimb(limb, arm, socket, foot, side);
        }

        // Pull back from the actual gait pose, then follow through even on a miss.
        // Both the host hit check and the claw stop tracking at strikeCommit.
        private Vector3 AttackTip(Vector3 restPoint)
        {
            bool thrust = brain.Thrusting;
            if (recoil < 1)
            {
                var through = thrust ? -transform.forward * .18f : transform.right * .82f + transform.up * .14f;
                var tip = brain.SweepPoint + through * PlayerHealth.Ease(.04f, .4f, recoil);
                return Vector3.Lerp(tip, restPoint, PlayerHealth.Ease(.18f, 1, recoil));
            }
            var ready = thrust ? transform.TransformPoint(1.13f, 1.06f, -.34f)
                : transform.TransformPoint(-1.68f, .63f, -.3f);
            var arc = thrust ? transform.up * .12f : transform.up * .39f - transform.right * .68f;
            return Vector3.Lerp(Vector3.Lerp(restPoint, ready, draw), brain.SweepPoint, release) +
                arc * Mathf.Sin(release * Mathf.PI);
        }

        private void PoseLimb(Limb limb, bool arm, Vector3 socket, Vector3 foot, float side)
        {
            Vector3 axis = foot - socket;
            Vector3 outward = transform.right * side;
            var pole = arm ? outward - transform.forward * .62f + transform.up * .32f :
                outward * .48f + transform.forward * .88f + transform.up;
            Vector3 bend = Vector3.ProjectOnPlane(pole, axis).normalized;
            // Shorten on landing; the tendons uncoil in sequence during a search or lunge.
            float ripple = Mathf.Sin(phase * 1.42f + limb.stagger + Time.time * 1.55f);
            float tremor = Mathf.Pow(Mathf.Max(0, Mathf.Cos(limb.stagger + Time.time * 1.23f)), 26);
            bend = Quaternion.AngleAxis(side * (7 * ripple + 14 * tremor * focus), axis) * bend;
            float length = (arm ? 1.25f : 1.09f) + .092f * ripple + .21f * focus +
                .29f * limb.probing + .18f * flinch - .24f * tuck;
            float height = Mathf.Sqrt(Mathf.Max(.035f, length * length - axis.sqrMagnitude * .25f));
            // A long feeler bows on the way out and straightens at full extension.
            height += .34f * limb.probing * Mathf.Sin(probe.weight * Mathf.PI);
            var elbow = (socket + foot) * .5f + bend * height;
            if (airborne || captive || tuck > .01f || limb.probing > .01f) elbow = brain.ClampArm(elbow);
            Segment(limb.upper, socket, elbow);
            if (arm && limb.fingers.Length == 5)
            {
                PoseHand(limb, elbow, foot, side, ripple);
                return;
            }
            Segment(limb.lower, elbow, foot);
            limb.claw.SetPositionAndRotation(foot, Quaternion.FromToRotation(transform.up, (elbow - foot).normalized) * transform.rotation);
        }

        private void PoseHand(Limb limb, Vector3 elbow, Vector3 contact, float side, float ripple)
        {
            float reach = Mathf.Max(limb.probing, lunge, grasp, airborne ? 1 : 0);
            var axis = (elbow - contact).normalized;
            var up = Vector3.Slerp(transform.up, axis, Mathf.Lerp(.32f * upright, 1, reach)).normalized;
            if (up.sqrMagnitude < .001f) up = transform.up;
            var facing = Vector3.ProjectOnPlane(transform.forward + transform.right * (.38f * side), up);
            if (facing.sqrMagnitude < .001f) facing = Vector3.Cross(transform.right, up);
            float grasping = captive ? 1 : 0;
            float curl = Mathf.Clamp01((.27f + .11f * ripple + .27f * pulse) * upright * (1 - reach) +
                .86f * grasping + .28f * tuck);
            // The fingertip is the IK target. Shorten the radius to make room for the wrist.
            var wrist = Vector3.MoveTowards(contact, contact + up, Mathf.Min(.39f - .093f * curl,
                (elbow - contact).magnitude * .67f));
            Segment(limb.lower, elbow, wrist);
            limb.claw.SetPositionAndRotation(wrist, Quaternion.LookRotation(facing, up) *
                Quaternion.AngleAxis(side * (14 * ripple * upright + 23 * reach), Vector3.up));
            for (int i = 0; i < limb.fingers.Length; i++)
            {
                float strain = Mathf.Sin(Time.time * 3.26f + limb.stagger - i * .93f);
                float t = brain.CueAge - .036f * i - .022f * (1 + side);
                float snap = Mathf.Max(0, 1 - Mathf.Abs(t - .17f) * 5) * Mathf.Abs(brain.EarCue.w);
                float fold = Mathf.Clamp01(curl + .12f * strain * upright + snap * .44f);
                float fan = (i - 1.5f) * (6 * reach + 6 * pulse - 8 * curl);
                limb.fingers[i].localRotation = i == 4 ? Quaternion.Euler(29 * fold, -40 * fold, 34 * fold) :
                    Quaternion.Euler(56 * fold, 0, fan + 3 * strain);
            }
        }

        private static void Segment(Transform t, Vector3 start, Vector3 end)
        {
            t.position = start;
            t.rotation = Quaternion.FromToRotation(Vector3.up, end - start);
            float length = Mathf.Max(.001f, Vector3.Distance(start, end));
            float width = Mathf.Clamp(.97f / Mathf.Sqrt(length), .65f, 1.14f);
            t.localScale = new Vector3(width, length, width);
        }
    }
}
