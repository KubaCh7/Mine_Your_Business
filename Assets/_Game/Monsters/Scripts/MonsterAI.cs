using MineYourBusiness.Core;
using MineYourBusiness.Player;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Monsters
{
    [RequireComponent(typeof(MonsterHearing))]
    public sealed partial class MonsterAI : NetworkBehaviour
    {
        // Keep the existing network IDs: Brace is the kneel, Charge is now airborne.
        public enum Activity : byte { Idle, Listen, Crawl, Probe, Strike, Brace, Charge, Recover, Stalk, Crouch, Leap, Land, Creep, Reach, Lift, Bite, Roam, ListenDown, Stab, Toss, Drag, Maw, Trail, VaultWindup, Vault }
        [SerializeField] private MonsterSettings settings;
        private readonly NetworkVariable<Activity> state = new();
        private readonly NetworkVariable<byte> anger = new();
        private readonly NetworkVariable<double> began = new();
        // The sound is a snapshot, never a reference to a hidden player's transform.
        private readonly NetworkVariable<Vector3> sweepPoint = new();
        internal Vector3 SweepPoint => sweepPoint.Value;
        private readonly NetworkVariable<PlayerHealth.Zone> thrustZone = new();
        internal bool Thrusting => thrustZone.Value != PlayerHealth.Zone.None;
        private int sweeps;
        private float nextPierce;

        private PlayerHealth.Zone ChooseZone(PlayerHealth targetPlayer)
        {
            if (Time.time < nextPierce || (sweeps < 2 && Random.value > .44f))
            {
                sweeps++;
                return PlayerHealth.Zone.None;
            }
            sweeps = 0;
            nextPierce = Time.time + 7;
            int first = Random.Range(0, 6);
            for (int i = 0; i < 6; i++)
            {
                var zone = (PlayerHealth.Zone)(1 + (first + i) % 6);
                if (!targetPlayer.Wounded(zone)) return zone;
            }
            return PlayerHealth.Zone.Chest;
        }

        private Vector3 ContactPoint(PlayerHealth player)
        {
            var zone = thrustZone.Value;
            if (zone == PlayerHealth.Zone.None) return player.Body.position + Vector3.up * .23f;
            bool arm = zone == PlayerHealth.Zone.LeftArm || zone == PlayerHealth.Zone.RightArm;
            bool leg = zone == PlayerHealth.Zone.LeftLeg || zone == PlayerHealth.Zone.RightLeg;
            float side = zone == PlayerHealth.Zone.LeftLeg || zone == PlayerHealth.Zone.LeftArm ? -1 : 1;
            float height = arm ? 1.06f : leg ? .47f : zone == PlayerHealth.Zone.Head ? 1.49f : 1.13f;
            var near = Vector3.ProjectOnPlane(transform.position - player.Body.position, Vector3.up).normalized;
            return player.Body.position + Vector3.up * (height * player.ChestHeight) +
                player.Body.right * (side * (arm ? .29f : leg ? .15f : 0)) + near * .14f;
        }
        private readonly NetworkVariable<Vector4> earCue = new();
        private readonly NetworkVariable<double> cueTime = new(-1000);
        // A loud pulse injures the ears even if the hunter is calm. A silent attack
        // may orient them but should never start a fresh bleed.
        private readonly NetworkVariable<Vector2> acousticPeak = new();
        public float Bleeding
        {
            get
            {
                var peak = acousticPeak.Value;
                float age = (float)NetworkManager.ServerTime.Time - peak.y;
                return peak.x * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(settings.earHold,
                    settings.earHold + settings.earRelax, age)));
            }
        }

        internal void RecordLoudness(float level)
        {
            if (level > .025f && level >= Bleeding)
                acousticPeak.Value = new Vector2(Mathf.Clamp01(level), (float)NetworkManager.ServerTime.Time);
        }
        internal Vector4 EarCue => earCue.Value;
        internal float CueAge => Mathf.Max(0, (float)(NetworkManager.ServerTime.Time - cueTime.Value));
        public Activity State => state.Value;
        public float Anger => anger.Value / 255f;
        internal MonsterSettings Settings => settings;
        internal float Age => Mathf.Max(0, (float)(NetworkManager.ServerTime.Time - began.Value));
        private MonsterHearing hearing;
        private CrawlRoute route;
        private Vector3 target, lastPlan, normal, facing;
        private Vector3 centre, orbitUp, radial;
        private float nextArc;
        private int direction;
        private float glance;
        private float stalkUntil, confidence, stalkPauseAt;
        private int flankSide;
        private bool leading;
        private float startAt, speed, heardAt, nextPounce, nextPlan;
        private bool plan, tracking;
        private bool pendingCrash, heardDuringStrike;
        private float huntUntil, stepTime, nextContact;
        private ulong stepSource;
        private Vector3 previousStep, stepVelocity;
        private float distractedUntil, crashUntil;
        private PlayerHealth victim;
        private IPlayer strikeTarget;
        private Vector3 takeoff, landing;
        private Quaternion launchRotation, landingRotation;
        private float arch, nextLeap, nextScan, flightSeconds;
        private bool ascending, ambushPending, roamingJump;
        private float roamAt, roamJumpAt, roamUntil;
        private Vector3 previousRoam;
        private float perchAt, creepUntil, grabAfter;
        private bool Feeding => State == Activity.Reach || State == Activity.Lift || State == Activity.Bite;
        private float nextVault, vaultProgress;
        private bool vaultHit;
        private bool Jumping => State == Activity.VaultWindup || State == Activity.Vault ||
            State == Activity.Brace || State == Activity.Charge ||
            State == Activity.Crouch || State == Activity.Leap || State == Activity.Land;
        private readonly RaycastHit[] hits = new RaycastHit[20];

        public override void OnNetworkSpawn()
        {
            if (!IsServer) return;
            route = new CrawlRoute();
            ascending = ambushPending = false;
            grabAfter = chaseBegan = lastStain = sniffAt = 0;
            tossNext = Random.value < .5f;
            SchedulePerch();
            roamingJump = false;
            roamAt = Time.time + 1.5f;
            ScheduleRoamJump();
            previousRoam = transform.position;
            Change(Activity.Idle);
            anger.Value = 0;
            earCue.Value = Vector4.zero;
            cueTime.Value = -1000;
            acousticPeak.Value = Vector2.zero;
            speed = nextVault = nextPounce = nextPlan = glance = nextLeap = nextScan = 0;
            stalkUntil = 0;
            leading = false;
            plan = tracking = false;
            heardDuringStrike = pendingCrash = false;
            huntUntil = nextContact = 0;
            stepTime = float.NegativeInfinity;
            stepVelocity = Vector3.zero;
            distractedUntil = crashUntil = 0;
            facing = transform.forward;
            normal = transform.up;
            hearing = GetComponent<MonsterHearing>();
            hearing.Listen(this);
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer) ReleaseDown();
            if (hearing) hearing.Forget();
            route = null;
            victim = null;
            strikeTarget = null;
        }

        private void Change(Activity next)
        {
            if (next != Activity.Crawl) leading = false;
            if (next != Activity.Strike && !(State == Activity.Strike && next == Activity.Recover))
                thrustZone.Value = PlayerHealth.Zone.None;
            glance = 0;
            state.Value = next;
            began.Value = NetworkManager.ServerTime.Time;
            if (next == Activity.Idle)
                roamAt = Time.time + settings.jump.patrolPause * Random.Range(.7f, 1.5f);
            if (next != Activity.Crawl && next != Activity.Stalk && next != Activity.Creep && next != Activity.Roam) speed = 0;
        }

        private void Stop(Activity next)
        {
            if (next == Activity.Idle) huntUntil = 0;
            if (next == Activity.Strike)
            {
                heardDuringStrike = false;
                thrustZone.Value = victim ? ChooseZone(victim) : PlayerHealth.Zone.None;
                sweepPoint.Value = victim ? ContactPoint(victim) : strikeTarget.Body.position + Vector3.up * .75f;
            }
            route.Clear();
            stalkUntil = 0;
            plan = tracking = false;
            if (next == Activity.Probe)
            {
                orbitUp = transform.up;
                var towards = Vector3.ProjectOnPlane(target - transform.position, orbitUp);
                if (State == Activity.Recover || towards.sqrMagnitude < .04f || towards.magnitude > settings.searchRadius * 1.5f)
                    towards = transform.forward * settings.searchRadius;
                centre = transform.position + Vector3.ClampMagnitude(towards, settings.searchRadius);
                radial = -towards.normalized;
                direction = Vector3.Dot(transform.right, towards) > 0 ? 1 : -1;
                nextArc = .68f;
            }
            Change(next);
        }

        internal void Glance(Vector3 offset, float clarity)
        {
            SignalEars(offset, Mathf.Lerp(.055f, .16f, clarity), false);
            if (State != Activity.Idle) return;
            var flat = Vector3.ProjectOnPlane(offset, transform.up);
            if (flat.sqrMagnitude < .0001f) return;
            float angle = Vector3.SignedAngle(transform.forward, flat, transform.up);
            float limit = settings.faintTurn * Mathf.Lerp(.36f, 1, clarity);
            glance = Mathf.Clamp(angle * .3f, -limit, limit);
        }

        internal void SignalEars(Vector3 offset, float intensity, bool close)
        {
            float level = Mathf.Clamp01(intensity);
            if (close) level = Mathf.Max(.65f, level);
            if (CueAge < .13f && Mathf.Abs(earCue.Value.w) >= level) return;
            var local = transform.InverseTransformDirection(offset.normalized);
            earCue.Value = new Vector4(local.x, local.y, local.z, close ? -level : level);
            cueTime.Value = NetworkManager.ServerTime.Time;
        }

        internal void Investigate(Vector3 guess, float clarity)
        {
            if (tracking || (State != Activity.Idle && State != Activity.Listen && State != Activity.Stalk &&
                State != Activity.Roam)) return;
            if (State == Activity.Roam) route.Clear();
            // Only take a few steps along a noisy bearing. Never consult a player's live transform.
            if (stalkUntil == 0)
            {
                Change(Activity.Listen);
                startAt = Time.time + settings.stalkDelay;
                stalkPauseAt = startAt + settings.stalkMemory * .32f;
                flankSide = Vector3.Dot(transform.right, guess) > 0 ? -1 : 1;
            }
            confidence = Mathf.Clamp01(clarity);
            stalkUntil = Time.time + settings.stalkMemory;
            target = transform.position + Vector3.ClampMagnitude(guess, settings.stalkSpeed * settings.stalkMemory);
            plan = true;
        }

        // Keep the side stable across repeated hints. Prefer a screened approach on the same floor.
        private Vector3 StalkPoint()
        {
            var delta = Vector3.ProjectOnPlane(target - transform.position, Vector3.up);
            if (transform.up.y < .9f || delta.magnitude < settings.probeReach) return target;
            var side = Vector3.Cross(Vector3.up, delta.normalized) * flankSide;
            var mid = transform.position + delta * .74f;
            var offset = side * Mathf.Min(settings.stalkOffset, delta.magnitude * .5f);
            var choice = target;
            for (int i = 0; i < 2; i++)
            {
                var point = mid + (i == 0 ? offset : -offset);
                if (!Support(point, out var floor)) continue;
                point = floor.point + floor.normal * .46f;
                if (!route.ClearStep(transform.position, point)) continue;
                if (choice == target) choice = point;
                if (!route.ClearStep(point, transform.position + delta)) return point;
            }
            return choice;
        }

        // Extrapolate a short crossing, never the miner's live position. Discard a guess
        // that would send the hunter through a wall, over a drop or back past the sound.
        private Vector3 InterceptPoint()
        {
            if (Time.time >= huntUntil || Time.time - stepTime >= settings.strideMemory ||
                transform.up.y < .85f || stepVelocity.sqrMagnitude < 1) return target;
            var gap = Vector3.ProjectOnPlane(target - transform.position, Vector3.up);
            float horizon = Mathf.Min(settings.interceptSeconds, gap.magnitude / settings.jump.chaseSpeed);
            var offset = Vector3.ClampMagnitude(stepVelocity * horizon, settings.interceptDistance);
            if (Vector3.Dot(gap, gap + offset) <= 0 || offset.sqrMagnitude < .04f) return target;
            var start = target + Vector3.up * .46f;
            if (!FloorBelow(start + offset + Vector3.up * .35f, 1.25f, out var floor)) return target;
            var goal = floor.point + floor.normal * .46f;
            return route.ClearStep(start, goal) ? goal : target;
        }

        private void Pursue()
        {
            route.Clear();
            plan = tracking = true;
            pendingCrash = false;
            stalkUntil = 0;
            heardAt = startAt = nextPlan = Time.time;
            facing = target - transform.position;
            Change(Activity.Listen);
        }

        internal void InvestigateCrash(Vector3 point)
        {
            if (Feeding || (OnGroundHunt && State != Activity.ListenDown)) return;
            if (State == Activity.ListenDown) ReleaseDown();
            ambushPending = false;
            roamingJump = false;
            huntUntil = 0;
            stepTime = float.NegativeInfinity;
            stepVelocity = Vector3.zero;
            target = point;
            distractedUntil = Time.time + settings.distractionSeconds;
            crashUntil = Time.time + settings.crashMemory;
            pendingCrash = true;
            // A crash can redirect the wind-up, but never bend a jump in mid-air.
            if (State == Activity.VaultWindup || State == Activity.Brace || (!Jumping && State != Activity.Strike && State != Activity.Recover))
                Pursue();
        }

        private void RememberSound(Vector3 point, NoiseInfo sound, bool direct)
        {
            bool stride = sound.Kind == NoiseKind.Footstep && sound.Radius >= 1;
            stepVelocity = Vector3.zero;
            if (!direct || !(stride || sound.Kind == NoiseKind.Voice || sound.Kind == NoiseKind.Mining))
            {
                huntUntil = 0;
                stepTime = float.NegativeInfinity;
                return;
            }
            if (hearing.Anger >= settings.moveThreshold)
            {
                if (Time.time >= huntUntil) chaseBegan = Time.time;
                huntUntil = Time.time + settings.jump.huntMemory;
            }
            if (!stride) { stepTime = float.NegativeInfinity; return; }
            float elapsed = Time.time - stepTime;
            if (sound.SourceClientId == stepSource && elapsed > .12f && elapsed < .72f)
            {
                var motion = Vector3.ProjectOnPlane(point - previousStep, Vector3.up);
                if (motion.magnitude <= 8.5f * elapsed) stepVelocity = motion / elapsed;
            }
            stepSource = sound.SourceClientId;
            previousStep = point;
            stepTime = Time.time;
        }

        internal void Hear(Vector3 point, NoiseInfo sound, bool direct)
        {
            if (Feeding || pendingCrash || Time.time < distractedUntil) return;
            if (OnGroundHunt)
            {
                if (State == Activity.ListenDown && victim && sound.SourceClientId == victim.ClientId &&
                    sound.Kind == NoiseKind.Footstep && direct)
                {
                    scuffPoint = point;
                    scuffAt = Time.time;
                }
                return;
            }
            RememberSound(point, sound, direct);
            if (State == Activity.Strike || State == Activity.Recover)
            {
                if (sound.Radius >= 1)
                {
                    heardAt = Time.time;
                    target = point;
                    heardDuringStrike = true;
                }
                return;
            }
            if (State == Activity.Creep && direct && sound.Kind == NoiseKind.Footstep && sound.Radius >= 9)
            {
                target = point;
                Pursue();
                return;
            }
            if (State == Activity.Creep || (ascending && Jumping))
            {
                if (sound.Radius >= 1)
                {
                    target = point;
                    heardAt = Time.time;
                    creepUntil = Time.time + settings.jump.creepMemory;
                    ambushPending = true;
                    roamingJump = false;
                }
                return;
            }
            if (Jumping)
            {
                if (roamingJump && sound.Radius >= 1 && hearing.Anger >= settings.moveThreshold)
                {
                    roamingJump = false;
                    target = point;
                    heardAt = Time.time;
                    tracking = true;
                    if (State == Activity.Crouch) { Pursue(); return; }
                }
                // During the kneel, adjust the aim until the last beat. In flight, only remember the sound.
                if (sound.Radius >= 1)
                {
                    target = point;
                    heardAt = Time.time;
                    if (State == Activity.Brace && direct && Age < settings.jump.kneelSeconds - .18f)
                        AimPounce();
                }
                return;
            }
            crashUntil = 0;
            heardAt = Time.time;
            target = point;
            if (State == Activity.Probe && (target - transform.position).magnitude < settings.probeReach) return;
            if (State == Activity.Idle || State == Activity.Probe || State == Activity.Roam || State == Activity.Trail)
            {
                route.Clear();
                Change(Activity.Listen);
                startAt = Time.time + settings.listenTime;
            }
            tracking |= hearing.Anger >= settings.moveThreshold;
            // A single close rustle warrants reaching out, not knowing which object is a player.
            if (direct && (target - transform.position).magnitude < settings.probeReach) tracking = true;
            if (!tracking && (point - transform.position).magnitude >= settings.distantRange)
            {
                Investigate(point - transform.position, Mathf.Abs(EarCue.w));
                return;
            }
            if (stalkUntil > 0)
            {
                stalkUntil = 0;
                route.Clear();
                plan = false;
                Change(Activity.Listen);
                startAt = Time.time;
            }
            // A sprint can still provoke the fast drop. Walking and voices favour a quiet approach.
            if (tracking && direct && transform.up.y < -.8f && Time.time >= grabAfter &&
                (sound.Kind == NoiseKind.Voice || (sound.Kind == NoiseKind.Footstep && sound.Radius < 9) ||
                 sound.Kind == NoiseKind.Mining))
            {
                BeginCreep();
                return;
            }
            if (tracking && (leading || route.Done || (lastPlan - point).sqrMagnitude > .16f)) plan = true;
        }

        private bool AimPounce()
        {
            // Lead only footsteps from the same source. Keep a safe landing if the new arc is blocked.
            float lead = settings.jump.pounceFlight + .15f;
            var prediction = Time.time - stepTime < settings.strideMemory ?
                Vector3.ClampMagnitude(stepVelocity * lead, 2.8f) : Vector3.zero;
            var savedLanding = landing;
            var savedRotation = landingRotation;
            float savedArch = arch;
            if (FindPounceArc(target + prediction) ||
                (prediction.sqrMagnitude > .04f && FindPounceArc(target))) return true;
            landing = savedLanding;
            landingRotation = savedRotation;
            arch = savedArch;
            return false;
        }

        private bool FindPounceArc(Vector3 aim)
        {
            if (TryArc(aim, true)) return true;
            // Keep the landing inside claw reach even when the centre line clips a prop.
            var side = Vector3.Cross(Vector3.up, aim - transform.position).normalized;
            for (int i = 1; i <= 2; i++)
            {
                var shift = side * (settings.jump.impactRadius * .43f * i);
                if (TryArc(aim + shift, true, shift.magnitude) ||
                    TryArc(aim - shift, true, shift.magnitude)) return true;
            }
            return false;
        }

        // Roll once per opportunity, not every frame. Commit to a recent audible
        // stride and leave enough space for the miner to slide before we land.
        private bool TryVault()
        {
            var cfg = settings.jump;
            if ((State != Activity.Crawl && State != Activity.Listen) || Time.time < nextVault || Time.time < nextPounce ||
                Time.time >= huntUntil || Time.time - stepTime > settings.strideMemory ||
                transform.up.y < .9f || cfg.vaultChance <= 0) return false;
            var offset = Vector3.ProjectOnPlane(InterceptPoint() - transform.position, Vector3.up);
            float distance = offset.magnitude;
            if (distance < 2.65f || distance > 5.25f || Mathf.Abs(target.y - transform.position.y) > 1.2f)
                return false;
            var heading = offset / distance;
            if (Vector3.Dot(transform.forward, heading) < .6f || !Support(transform.position, out _)) return false;
            nextVault = Time.time + cfg.vaultInterval;
            if (Random.value > cfg.vaultChance) return false;
            takeoff = transform.position;
            var beyond = takeoff + offset + heading * (cfg.vaultPush + 1.25f);
            if (!FloorBelow(beyond + Vector3.up * .7f, 1.85f, out var floor)) return false;
            landing = floor.point + floor.normal * .46f;
            var side = Vector3.Cross(Vector3.up, heading);
            arch = 1.75f;
            if (!SupportedEdge(heading) || !SupportedEdge(-heading) || !SupportedEdge(side) ||
                !SupportedEdge(-side) || !ClearArc()) return false;
            ascending = roamingJump = vaultHit = false;
            vaultProgress = 0;
            normal = transform.up;
            facing = heading;
            landingRotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(heading, floor.normal), floor.normal);
            route.Clear();
            nextPounce = nextVault;
            Change(Activity.VaultWindup);
            return true;
        }

        private void VaultContact(float t)
        {
            // Sweep the claws between frames so even a short flight hits at most once.
            float from = Mathf.Max(.32f, vaultProgress);
            float to = Mathf.Min(.82f, t);
            vaultProgress = t;
            if (vaultHit || to <= from) return;
            Vector3 reach = Vector3.down * .86f;
            var hit = Touch(FlightPoint(from) + reach, FlightPoint(to) + reach, .68f);
            if (hit == null) return;
            vaultHit = true;
            var cfg = settings.jump;
            var push = Vector3.ProjectOnPlane(landing - takeoff, Vector3.up).normalized * cfg.vaultPush;
            if (hit is PlayerHealth miner)
            {
                miner.ServerHit(push * 3f + Vector3.up * 3.4f, settings.strikeDamage, DeathCause.Monster);
                return;
            }
            hit.ServerTakeDamage(settings.strikeDamage, DeathCause.Monster);
            if (hit.IsAlive && hit is IVaultReceiver receiver)
                receiver.ServerPush(push, cfg.vaultRecoil, cfg.vaultPitch);
        }

        private bool TryPounce()
        {
            if (Time.time >= huntUntil || Time.time < nextPounce || transform.up.y < .85f ||
                Time.time - chaseBegan < settings.jump.runBeforePounce || State != Activity.Crawl) return false;
            var offset = target - transform.position;
            float distance = Vector3.ProjectOnPlane(offset, Vector3.up).magnitude;
            if (distance < 4.1f || distance > settings.jump.range + .4f || !AimPounce()) return false;
            route.Clear();
            ascending = roamingJump = false;
            nextPounce = Time.time + settings.jump.pounceInterval;
            Change(Activity.Brace);
            return true;
        }

        private float FreeSpace(Vector3 from, Vector3 delta, float radius) =>
            FreeSpace(from, delta, radius, out _);

        private float FreeSpace(Vector3 from, Vector3 delta, float radius, out RaycastHit contact)
        {
            contact = default;
            float length = delta.magnitude;
            if (length < .001f) return 0;
            int count = Physics.SphereCastNonAlloc(from, radius, delta / length, hits, length,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == hits.Length) return 0;
            for (int i = 0; i < count; i++)
                if (hits[i].collider is not CharacterController && hits[i].distance <= length)
                {
                    contact = hits[i];
                    length = contact.distance;
                }
            return contact.collider ? Mathf.Max(0, length - .025f) : length;
        }

        private static float Chest(IPlayer p) => p is PlayerHealth player ? player.ChestHeight : 1.04f;

        private bool Reachable(IPlayer p)
        {
            Vector3 from = transform.position + transform.up * .32f;
            Vector3 delta = p.Body.position + Vector3.up * Chest(p) - from;
            return FreeSpace(from, delta, .075f) >= delta.magnitude - .001f;
        }

        // Probe the front first, then trace one continuous arc around both flanks and the back.
        private static readonly int[] Order = { 0, 1, 3, 5, 7, 6, 4, 2 };
        internal readonly struct ProbePose
        {
            public readonly int limb;
            public readonly float weight, yaw, lookYaw;
            public readonly Vector3 tip;
            public readonly RaycastHit contact;

            public ProbePose(MonsterAI owner)
            {
                float step = Mathf.Clamp01(owner.Age / owner.settings.probeSeconds) * Order.Length;
                int slot = Mathf.Min((int)step, Order.Length - 1);
                limb = Order[slot];
                int row = limb / 2;
                float side = limb % 2 == 0 ? -1 : 1;
                float t = step - slot;
                float reach = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.12f, .43f, t));
                float withdraw = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.72f, .98f, t));
                weight = reach * (1 - withdraw);
                float stroke = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.41f, .78f, t));
                if (slot == 0 || slot >= 5) stroke = 1 - stroke;
                float angle = Mathf.Lerp(row * 45f - 3, (row + 1) * 45f + 3, stroke);
                yaw = side * angle;
                // Look ahead of the claw and cross back through centre between shoulders.
                float lead = slot == 0 || slot >= 5 ? -10 : 10;
                lookYaw = side * Mathf.Clamp(angle + lead, 0, 112);
                if (slot == 4) lookYaw *= 1 - withdraw;
                float height = Mathf.Lerp(.32f, -.26f, row / 3f) + .17f * Mathf.Sin(t * 2 * Mathf.PI);
                // Rake the surface briefly at full extension. A wall can stop the tip earlier.
                float sweep = Mathf.Clamp01(1 - Mathf.Abs(t - .61f) / .16f);
                height = Mathf.Lerp(height, -.55f, Mathf.SmoothStep(0, 1, sweep));
                var axis = Quaternion.AngleAxis(yaw, owner.transform.up) * owner.transform.forward;
                Vector3 extended = axis * owner.settings.tentacleReach + owner.transform.up * height;
                var rest = owner.transform.TransformVector(side * .75f, row < 2 ? .21f : -.4f, .42f - row * .29f);
                tip = owner.ClampArm(owner.transform.position + Vector3.Lerp(rest, extended, weight)
                    + owner.transform.up * (.24f * Mathf.Sin(weight * Mathf.PI)), out contact);
            }
        }

        internal ProbePose Probe => new(this);

        internal Vector3 ClampArm(Vector3 point) => ClampArm(point, out _);

        private Vector3 ClampArm(Vector3 point, out RaycastHit contact)
        {
            var from = transform.position + transform.up * .45f;
            var delta = point - from;
            return from + delta.normalized * FreeSpace(from, delta, .095f, out contact);
        }

        private IPlayer Touch(Vector3 from, Vector3 to, float radius)
        {
            Vector3 line = to - from;
            float best = float.MaxValue;
            IPlayer result = null;
            foreach (var p in PlayerRegistry.All)
            {
                if (!p.IsAlive || (p is PlayerHealth player && !player.CanSweep)) continue;
                // Remote controllers are disabled. Test the replicated standing/crouched capsule.
                Vector3 center = p.Body.position + Vector3.up * Chest(p);
                float u = Mathf.Clamp01(Vector3.Dot(center - from, line) / Mathf.Max(.0001f, line.sqrMagnitude));
                Vector3 contact = from + u * line;
                center.y = Mathf.Clamp(contact.y, p.Body.position.y + .32f, center.y + .38f);
                if ((center - contact).sqrMagnitude > radius * radius || u >= best || !Reachable(p)) continue;
                best = u;
                result = p;
            }
            return result;
        }

        // Walk successive chords around the last sound. Keep the centre fixed even on slopes.
        private void Circle(float dt)
        {
            if (Age < nextArc) return;
            if (route.Done)
            {
                var step = Quaternion.AngleAxis(direction * 36, orbitUp);
                var candidate = radial;
                for (int i = 0; i < 2; i++)
                {
                    candidate = step * candidate;
                    var point = route.SurfacePoint(centre + candidate * settings.searchRadius, orbitUp);
                    if (!route.Plan(transform.position, point, true)) continue;
                    radial = candidate;
                    break;
                }
                if (route.Done)
                {
                    // Reverse at a blocked arc instead of pushing into the same wall.
                    direction = -direction;
                    radial = Vector3.ProjectOnPlane(transform.position - centre, orbitUp).normalized;
                    if (radial.sqrMagnitude < .01f) radial = -transform.forward;
                    nextArc = Age + .14f;
                    return;
                }
            }
            if (!Follow(dt, settings.searchSpeed))
            {
                nextArc = Age + .075f;
                return;
            }
            var inward = Vector3.ProjectOnPlane(centre - transform.position, normal);
            if (inward.sqrMagnitude > .04f)
                facing = inward.normalized + facing.normalized * .6f;
            Turn(dt);
        }

        private void Search(float dt)
        {
            if (Age >= settings.probeSeconds) { Stop(Activity.Idle); return; }
            Circle(dt);
            var pose = Probe;
            if (pose.weight < .42f) return;
            Vector3 start = transform.position + transform.up * .36f;
            BeginStrike(Touch(Vector3.Lerp(start, pose.tip, .17f), pose.tip, .49f));
        }

        private void Strike()
        {
            if (Age < settings.strikeWindup)
            {
                if (victim && victim.IsSpawned && Age < settings.strikeWindup * settings.strikeCommit)
                {
                    var contact = ContactPoint(victim);
                    if ((contact - sweepPoint.Value).sqrMagnitude > .018f && Reachable(victim)) sweepPoint.Value = contact;
                    facing = sweepPoint.Value - transform.position;
                }
                return;
            }
            // A player without a grapple rig can still dodge the committed swing.
            var hit = strikeTarget;
            strikeTarget = null;
            if (hit != null && hit is not PlayerHealth && hit.IsAlive && Reachable(hit) &&
                (hit.Body.position + Vector3.up * .75f - SweepPoint).sqrMagnitude <= 1f &&
                (SweepPoint - transform.position).magnitude <= settings.tentacleReach)
            {
                PunctureRpc(SweepPoint);
                hit.ServerTakeDamage(settings.strikeDamage, DeathCause.Monster);
            }
            if (victim && victim.IsSpawned && victim.IsAlive)
            {
                var offset = victim.Body.position + Vector3.up * victim.ChestHeight - transform.position;
                if (offset.magnitude < settings.tentacleReach + .48f &&
                    (Vector3.ProjectOnPlane(offset, Vector3.up).sqrMagnitude < .64f ||
                     Vector3.Dot(transform.forward, offset.normalized) > .05f) && Reachable(victim))
                {
                    var contact = ContactPoint(victim);
                    var from = transform.position + (Thrusting ? Vector3.up * .42f : Vector3.zero);
                    var path = contact - from;
                    // Commit to the last aim before impact so a sidestep or duck can evade the point.
                    float tolerance = Thrusting ? .48f : 1f;
                    if ((contact - SweepPoint).sqrMagnitude <= tolerance * tolerance &&
                        FreeSpace(from, path, .085f) >= path.magnitude - .02f)
                    {
                        if (!Thrusting && Sweep(victim)) return;
                        if (Thrusting && victim.CanSweep && victim.Pierce(thrustZone.Value))
                        {
                            PunctureRpc(contact);
                            huntUntil = 0;
                            nextPounce = Mathf.Max(nextPounce, Time.time + 5);
                        }
                    }
                }
            }
            victim = null;
            Stop(Activity.Recover);
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void PunctureRpc(Vector3 point)
        {
            if (TryGetComponent<MonsterMotion>(out var motion)) motion.Puncture(point);
        }

        private bool TryCloseStrike()
        {
            if (Time.time < nextContact || transform.up.y < .72f) return false;
            nextContact = Time.time + .075f;
            var from = transform.position + Vector3.up * .32f;
            var reach = Vector3.zero;
            // Physical contact works in silence. A fresh sound guides a longer swipe.
            if (Time.time < huntUntil && State != Activity.Roam && State != Activity.Idle)
                reach = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(target - from, Vector3.up), 1.45f);
            return BeginStrike(Touch(from, from + reach, 1.03f));
        }

        private bool BeginStrike(IPlayer hit)
        {
            if (hit == null) return false;
            strikeTarget = hit;
            victim = hit as PlayerHealth;
            facing = hit.Body.position - transform.position;
            SignalEars(facing, 1, true);
            Stop(Activity.Strike);
            return true;
        }

        private void Impact()
        {
            var centre = transform.position + Vector3.up * .32f;
            var hit = Touch(centre, centre, settings.jump.impactRadius);
            if (hit == null) return;
            sweepPoint.Value = hit.Body.position + Vector3.up * .23f;
            if (hit is PlayerHealth player) Sweep(player);
            else hit.ServerTakeDamage(settings.chargeDamage, DeathCause.Monster);
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void RoarRpc()
        {
            LocalSounds.Play(SoundId.MonsterRoar, transform.position);
            if (TryGetComponent<MonsterMotion>(out var motion)) motion.Roar();
        }

        private void Update()
        {
            if (!IsSpawned || !IsServer) return;
            float dt = Time.deltaTime;
            hearing.CoolDown(dt);
            byte level = (byte)Mathf.RoundToInt(hearing.Anger * 255f);
            if (anger.Value != level) anger.Value = level;
            if (OnGroundHunt) { GroundHunt(dt); return; }
            if ((State == Activity.Idle || State == Activity.Roam || State == Activity.Trail || State == Activity.Listen ||
                 State == Activity.Stalk || State == Activity.Probe || State == Activity.Crawl) &&
                TryCloseStrike()) return;
            if ((State == Activity.Idle || State == Activity.Roam ||
                (State == Activity.Probe && Time.time >= huntUntil)) && Sniff()) return;
            switch (State)
            {
                case Activity.Trail: TrackBlood(dt); return;
                case Activity.Creep: Creep(dt); return;
                case Activity.Reach:
                case Activity.Lift:
                case Activity.Bite: Feed(); return;
                case Activity.Roam: Roam(dt); return;
                case Activity.Idle:
                    if (Mathf.Abs(glance) > .01f)
                    {
                        float turn = glance * (1 - Mathf.Exp(-8 * dt));
                        transform.rotation *= Quaternion.Euler(0, turn, 0);
                        glance -= turn;
                    }
                    if (Time.time >= roamAt && hearing.Silent) ChooseRoam();
                    return;
                case Activity.VaultWindup:
                case Activity.Brace:
                case Activity.Crouch:
                    Turn(dt);
                    bool attacking = State == Activity.Brace;
                    bool vault = State == Activity.VaultWindup;
                    if (Age >= (vault ? settings.jump.vaultWindup : attacking ? settings.jump.kneelSeconds : settings.jump.windup))
                    {
                        if (!ClearArc() || !StillSupported())
                        {
                            nextLeap = Time.time + .5f;
                            if (roamingJump || (ascending && !ambushPending && !pendingCrash)) Stop(Activity.Idle);
                            else Pursue();
                            ascending = roamingJump = false;
                            return;
                        }
                        launchRotation = transform.rotation;
                        flightSeconds = vault ? settings.jump.vaultFlight : attacking ? settings.jump.pounceFlight : settings.jump.flight;
                        Change(vault ? Activity.Vault : attacking ? Activity.Charge : Activity.Leap);
                        if (attacking) RoarRpc();
                    }
                    return;
                case Activity.Vault:
                case Activity.Charge:
                case Activity.Leap: Fly(); return;
                case Activity.Land:
                    if (Age >= settings.jump.landing)
                    {
                        if (roamingJump)
                        {
                            roamingJump = ascending = false;
                            Stop(Activity.Idle);
                        }
                        else if (ascending)
                        {
                            ascending = false;
                            if (pendingCrash) Pursue();
                            else if (ambushPending) BeginCreep();
                            else Stop(Activity.Idle);
                        }
                        else if (pendingCrash || (target - transform.position).magnitude > settings.probeReach) Pursue();
                        else Stop(Activity.Probe);
                    }
                    return;
                case Activity.Probe: Search(dt); break;
                case Activity.Strike: Strike(); break;
                case Activity.Recover:
                    if (heardDuringStrike || pendingCrash)
                    {
                        facing = target - transform.position;
                        Turn(dt);
                    }
                    if (Age >= settings.recovery)
                    {
                        if (pendingCrash || heardDuringStrike) Pursue();
                        else Stop(Activity.Probe);
                        heardDuringStrike = false;
                    }
                    return;
                default: Approach(dt); break;
            }
            if (State != Activity.Idle && State != Activity.Probe) Turn(dt);
        }

        private void Approach(float dt)
        {
            bool cautious = stalkUntil > 0;
            if (cautious ? Time.time >= stalkUntil :
                hearing.Silent && Time.time >= huntUntil && Time.time >= crashUntil && (!tracking || Time.time - heardAt > settings.approachMemory))
            {
                Stop(tracking ? Activity.Probe : Activity.Idle);
                return;
            }
            facing = target - transform.position;
            if (tracking && Time.time >= startAt && facing.magnitude < settings.probeReach * .8f &&
                FreeSpace(transform.position, facing, .05f) >= facing.magnitude - .16f)
            {
                Stop(Activity.Probe);
                return;
            }
            if (tracking && Time.time >= startAt && Time.time >= nextLeap && Time.time >= nextScan)
            {
                nextScan = Time.time + .22f;
                if (TryVault() || TryPounce()) return;
                if (Time.time >= perchAt && Time.time >= huntUntil && Time.time >= crashUntil && facing.magnitude > 3.5f &&
                    transform.up.y > .85f && TryPerch(true)) return;
                if ((transform.up.y < -.8f || Time.time >= huntUntil || Mathf.Abs(facing.y) > 1.35f) &&
                    TryLeap()) return;
            }
            if (cautious && Time.time >= stalkPauseAt && Time.time < stalkPauseAt + settings.stalkPause)
            {
                speed = Mathf.MoveTowards(speed, 0, dt * settings.acceleration);
                return;
            }
            if (leading && Time.time - stepTime >= settings.strideMemory)
            {
                leading = false;
                plan = true;
            }
            if (plan && Time.time >= startAt && Time.time >= nextPlan)
            {
                plan = false;
                nextPlan = Time.time + (cautious ? .46f : .12f);
                lastPlan = target;
                var goal = cautious ? StalkPoint() : InterceptPoint();
                leading = !cautious && goal != target;
                if (!route.PlanApproach(transform.position, goal) && goal != target)
                {
                    leading = false;
                    route.Plan(transform.position, target);
                }
                if (route.Done) { Stop(cautious ? Activity.Idle : Activity.Probe); return; }
                Change(cautious ? Activity.Stalk : Activity.Crawl);
            }
            if (route.Done) return;
            float drive = Mathf.InverseLerp(settings.moveThreshold, 1, hearing.Anger);
            float desired = cautious ? settings.stalkSpeed * Mathf.Lerp(.64f, 1, confidence)
                : Mathf.Lerp(settings.startSpeed, settings.topSpeed, drive);
            if (Time.time < crashUntil) desired = Mathf.Max(desired, settings.searchSpeed);
            if (Time.time < huntUntil) desired = Mathf.Max(desired, settings.jump.chaseSpeed);
            if (!Follow(dt, desired))
            {
                plan = true;
                nextPlan = Time.time + .12f;
            }
            else if (route.Done && cautious) Stop(Activity.Idle);
            else if (route.Done && (leading || Vector3.Distance(transform.position, target) > 2.2f))
            {
                leading = false;
                plan = true;
            }
            else if (route.Done) Stop(Activity.Probe);
        }

        private void ScheduleRoamJump() =>
            roamJumpAt = Time.time + settings.jump.patrolJumpInterval * Random.Range(.65f, 1.3f);

        private Vector3 WanderDirection()
        {
            var forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            if (forward.sqrMagnitude < .01f) forward = Vector3.forward;
            return Quaternion.AngleAxis(Random.Range(-150f, 150f), Vector3.up) * forward.normalized;
        }

        private void ChooseRoam()
        {
            var position = transform.position;
            bool onRoof = transform.up.y < -.65f;
            if (Time.time >= roamJumpAt || (!onRoof && Time.time >= perchAt))
            {
                ScheduleRoamJump();
                roamingJump = true;
                if (!onRoof && transform.up.y > .85f && Time.time >= perchAt && TryPerch(false)) return;
                for (int i = 0; i < 5; i++)
                {
                    target = position + WanderDirection() * Random.Range(2.8f, 5.2f);
                    if (TryLeap()) return;
                }
                if (!onRoof && transform.up.y > .85f && TryPerch(false)) return;
                roamingJump = false;
            }

            // Pick independent short destinations, not player positions, even on a ceiling.
            for (int i = 0; i < 5; i++)
            {
                var point = position + WanderDirection() * Random.Range(1.7f, 2.8f);
                Vector3 goal;
                if (onRoof)
                {
                    if (!Roof(point - Vector3.up * 1.05f, out goal) ||
                        Mathf.Abs(goal.y - position.y) > 1.0f) continue;
                }
                else goal = route.SurfacePoint(point, transform.up);
                if (Vector3.Distance(goal, position) < 1.1f ||
                    (goal - previousRoam).sqrMagnitude < .65f) continue;
                if (!route.Plan(position, goal, true)) continue;
                previousRoam = position;
                roamUntil = Time.time + 6.5f;
                Change(Activity.Roam);
                return;
            }
            Stop(Activity.Idle);
        }

        private void Roam(float dt)
        {
            if (route.Done || Time.time >= roamUntil || !Follow(dt, settings.jump.patrolSpeed))
            {
                Stop(Activity.Idle);
                return;
            }
            Turn(dt);
        }

        private void SchedulePerch() =>
            perchAt = Time.time + settings.jump.perchInterval * Random.Range(.7f, 1.35f);

        private bool Roof(Vector3 from, out Vector3 anchor)
        {
            anchor = default;
            int count = Physics.RaycastNonAlloc(from, Vector3.up, hits, settings.jump.drop + .46f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == hits.Length) return false;
            RaycastHit roof = default;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.collider is CharacterController || (roof.collider && hit.distance >= roof.distance)) continue;
                roof = hit;
            }
            if (!roof.collider || roof.rigidbody || roof.normal.y > -.94f) return false;
            anchor = roof.point + Vector3.down * .46f;
            return true;
        }

        private bool StillSupported()
        {
            if (ascending)
                return Roof(landing - Vector3.up * .25f, out var anchor) && (anchor - landing).sqrMagnitude < .01f;
            return Support(landing, out var support) &&
                (support.point + support.normal * .46f - landing).sqrMagnitude <= .025f;
        }

        private bool TryPerch(bool pursuing)
        {
            SchedulePerch();
            takeoff = transform.position;
            if (!Support(takeoff, out _) || !Roof(takeoff, out landing) || landing.y - takeoff.y < 2.45f)
                return false;
            arch = (landing.y - takeoff.y) * .17f;
            if (!ClearArc()) return false;
            normal = Vector3.up;
            facing = Vector3.ProjectOnPlane(pursuing ? target - takeoff : transform.forward, normal);
            if (facing.sqrMagnitude < .01f) facing = Vector3.forward;
            landingRotation = Quaternion.LookRotation(facing, Vector3.down);
            ascending = true;
            ambushPending = pursuing;
            route.Clear();
            Change(Activity.Crouch);
            return true;
        }

        private void BeginCreep()
        {
            ambushPending = false;
            route.Clear();
            stalkUntil = 0;
            tracking = true;
            nextPlan = 0;
            creepUntil = Time.time + settings.jump.creepMemory;
            Change(Activity.Creep);
        }

        private void Creep(float dt)
        {
            // Search above a remembered sound. Only test actual bodies at arm's reach.
            var flat = Vector3.ProjectOnPlane(target - transform.position, Vector3.up);
            if (flat.sqrMagnitude < .72f * .72f)
            {
                // Stabilise against roof beams before reaching down with both arms.
                normal = Vector3.down;
                if (flat.sqrMagnitude > .025f) facing = flat;
                Turn(dt);
                if (transform.up.y > -.998f) return;
                if (!TryGrab())
                {
                    if (Time.time < huntUntil) Pursue();
                    else Stop(Activity.Idle);
                }
                return;
            }
            if (Time.time > creepUntil) { Stop(Activity.Idle); return; }
            if (Time.time >= nextPlan && (route.Done || (target - lastPlan).sqrMagnitude > .36f))
            {
                nextPlan = Time.time + .32f;
                lastPlan = target;
                var checkpoint = transform.position + Vector3.ClampMagnitude(flat, 2.4f);
                if (!Roof(checkpoint - Vector3.up * 1.15f, out var goal) ||
                    Mathf.Abs(goal.y - transform.position.y) > .85f || !route.Plan(transform.position, goal))
                {
                    Pursue();
                    return;
                }
            }
            if (route.Done) return;
            if (route.Current.Normal.y > -.42f || !Follow(dt, settings.jump.creepSpeed))
            {
                Pursue();
                return;
            }
            normal = Vector3.Slerp(Vector3.down, normal, .28f);
            Turn(dt);
        }

        private bool TryGrab()
        {
            float best = settings.jump.grabRadius;
            PlayerHealth found = null;
            foreach (var item in PlayerRegistry.All)
            {
                if (item is not PlayerHealth player || !player.IsSpawned || !player.CanSweep) continue;
                var delta = player.Body.position - transform.position;
                float distance = Vector3.ProjectOnPlane(delta, Vector3.up).magnitude;
                if (distance > best || -delta.y < 2.95f || -delta.y > settings.jump.drop || !Reachable(player)) continue;
                if (!LiftClear(player)) continue;
                found = player;
                best = distance;
            }
            if (!found) return false;
            var cfg = settings.jump;
            victim = found;
            Change(Activity.Reach);
            victim.ServerGrab(NetworkObjectId, Mouth, cfg.reachSeconds, cfg.liftSeconds);
            return true;
        }

        private Vector3 Mouth => transform.position + transform.forward * .81f + Vector3.down * .53f;

        private bool LiftClear(PlayerHealth player)
        {
            var from = player.Body.position + Vector3.up * player.ChestHeight;
            var delta = Mouth - from;
            return FreeSpace(from, delta, .32f) >= delta.magnitude - .001f;
        }

        private void OnDisable()
        {
            if (!IsSpawned || !IsServer || (!Feeding && !OnGroundHunt)) return;
            ReleaseDown();
            Stop(Activity.Idle);
        }

        private void Feed()
        {
            if (!victim || !victim.IsSpawned || !victim.IsAlive || !victim.HeldBy(NetworkObjectId) ||
                !LiftClear(victim))
            {
                if (victim && victim.IsSpawned) victim.ReleaseGrip(NetworkObjectId);
                victim = null;
                Stop(Activity.Idle);
                return;
            }
            var cfg = settings.jump;
            float age = victim.GripAge;
            if (age >= cfg.reachSeconds + cfg.liftSeconds + cfg.biteSeconds)
            {
                var meal = victim;
                victim = null;
                grabAfter = Time.time + cfg.creepMemory;
                Stop(Activity.Idle);
                meal.ServerDevour(NetworkObjectId);
            }
            else if (age >= cfg.reachSeconds + cfg.liftSeconds && State != Activity.Bite)
                Change(Activity.Bite);
            else if (age >= cfg.reachSeconds && State == Activity.Reach)
                Change(Activity.Lift);
        }

        private bool Support(Vector3 point, out RaycastHit floor) =>
            FloorBelow(point + Vector3.up * .1f, .8f, out floor);

        private bool FloorBelow(Vector3 origin, float distance, out RaycastHit floor)
        {
            floor = default;
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, hits, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == hits.Length) return false;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.collider is CharacterController || hit.distance > distance) continue;
                floor = hit;
                distance = hit.distance;
            }
            return floor.collider && !floor.rigidbody && floor.normal.y > .85f;
        }

        private Vector3 FlightPoint(float t) =>
            Vector3.Lerp(takeoff, landing, t) + Vector3.up * (4 * arch * t * (1 - t));

        private bool ClearArc()
        {
            var from = takeoff;
            for (int i = 1; i <= 16; i++)
            {
                var to = FlightPoint(i / 16f);
                if (!route.ClearStep(from, to)) return false;
                from = to;
            }
            return true;
        }

        private bool TryLeap()
        {
            if (!TryArc(target, false)) return false;
            route.Clear();
            Change(Activity.Crouch);
            return true;
        }

        private bool TryArc(Vector3 destination, bool attack, float lateral = 0)
        {
            takeoff = transform.position;
            bool inverted = transform.up.y < -.8f;
            if (!inverted && (transform.up.y < .85f || !Support(takeoff, out _))) return false;
            var flat = Vector3.ProjectOnPlane(destination - takeoff, Vector3.up);
            var heading = flat.sqrMagnitude > .01f ? flat.normalized :
                Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            float reach = Mathf.Min(settings.jump.range, flat.magnitude);
            // Patrol favours ledges. An attack can cross flat ground but must land near its aim.
            float minimum = attack ? Mathf.Max(1.7f, flat.magnitude - (settings.jump.impactRadius - lateral)) :
                inverted ? 0 : 2.25f;
            float scanHeight = inverted ? 0 : settings.jump.rise + .15f;
            for (float d = reach; d >= minimum; d -= .55f)
            {
                var above = takeoff + heading * d + Vector3.up * scanHeight;
                if (!FloorBelow(above, scanHeight + settings.jump.drop + .46f, out var floor)) continue;
                landing = floor.point + floor.normal * .46f;
                float rise = landing.y - takeoff.y;
                if (rise > settings.jump.rise || -rise > settings.jump.drop || (inverted && rise > -1.65f)) continue;
                if (attack && Mathf.Abs(landing.y - destination.y) > 1.65f) continue;
                if (!attack && !inverted && Mathf.Abs(rise) < .55f &&
                    Support(Vector3.Lerp(takeoff, landing, .5f), out _)) continue;
                // Keep both rows of claws on top, away from the narrow rim of a wall.
                var side = Vector3.Cross(Vector3.up, heading);
                if (!SupportedEdge(heading) || !SupportedEdge(-heading) ||
                    !SupportedEdge(side) || !SupportedEdge(-side)) continue;
                arch = inverted ? -rise * .14f : Mathf.Clamp(.19f * d + .32f + .24f * Mathf.Abs(rise), .85f, 1.65f);
                if (!ClearArc()) continue;
                facing = heading;
                normal = inverted ? Vector3.down : transform.up;
                landingRotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(heading, floor.normal), floor.normal);
                return true;
            }
            return false;
        }

        private bool SupportedEdge(Vector3 offset) =>
            Support(landing + offset * .42f, out var edge) &&
            Mathf.Abs(edge.point.y + .46f - landing.y) < .2f;

        private void Fly()
        {
            float t = Mathf.Clamp01(Age / flightSeconds);
            var point = FlightPoint(t);
            // Catch a newly dropped obstacle even if it entered the path after takeoff.
            if (!route.ClearStep(transform.position, point))
            {
                // A moving obstacle crossed the arc. Drop to the nearest support instead of
                // starting a surface crawl in mid-air. Retain the last heard sound.
                if (FloorBelow(transform.position, settings.jump.drop + settings.jump.rise + 2, out var floor))
                {
                    var below = floor.point + floor.normal * .46f;
                    if (route.ClearStep(transform.position, below))
                    {
                        if (State == Activity.Vault) huntUntil = 0;
                        ascending = false;
                        takeoff = transform.position;
                        launchRotation = transform.rotation;
                        landing = below;
                        arch = 0;
                        flightSeconds = Mathf.Clamp(Vector3.Distance(below, takeoff) / 9, .12f, settings.jump.flight);
                        Change(Activity.Leap);
                        return;
                    }
                }
                // A low overhang or a vertical face can also serve as a climbing surface.
                nextLeap = Time.time + settings.jump.cooldown;
                normal = transform.up;
                ascending = false;
                if (roamingJump) Stop(Activity.Idle);
                else Pursue();
                roamingJump = false;
                return;
            }
            transform.SetPositionAndRotation(point, Quaternion.Slerp(launchRotation, landingRotation,
                Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.08f, .84f, t))));
            if (State == Activity.Vault) VaultContact(t);
            if (t < 1) return;
            normal = transform.up;
            facing = transform.forward;
            nextLeap = Time.time + settings.jump.cooldown;
            if (State == Activity.Charge || (State == Activity.Leap && !roamingJump && !ascending && !pendingCrash && Time.time < huntUntil))
                Impact();
            if (!OnGroundHunt) Change(Activity.Land);
        }

        private bool Follow(float dt, float desired)
        {
            speed = Mathf.MoveTowards(speed, desired, dt * settings.acceleration * (State == Activity.Probe ? 2 : 1));
            float budget = speed * dt;
            while (!route.Done && budget > 0)
            {
                var next = route.Current;
                var ahead = route.Ahead;
                // Ore can move after planning. Invalidate this leg and replan from the current pose.
                if (!route.ClearStep(transform.position, next.Point))
                {
                    route.Clear();
                    return false;
                }
                float distance = Vector3.Distance(next.Point, transform.position);
                normal = Vector3.Slerp(next.Normal, ahead.Normal, .35f);
                facing = ahead.Point - transform.position;
                transform.position = Vector3.MoveTowards(transform.position, next.Point, budget);
                budget -= distance;
                if (budget >= 0) route.Advance();
            }
            return true;
        }

        private void Turn(float dt)
        {
            Vector3 up = Vector3.RotateTowards(transform.up, normal, 8.5f * dt, 0);
            Vector3 forward = Vector3.ProjectOnPlane(facing, up);
            Vector3 transported = Quaternion.FromToRotation(transform.up, up) * transform.forward;
            if (forward.sqrMagnitude > .001f)
            {
                float yaw = Vector3.SignedAngle(transported, forward, up);
                float limit = settings.turnDegreesPerSecond * dt;
                transported = Quaternion.AngleAxis(Mathf.Clamp(yaw, -limit, limit), up) * transported;
            }
            transform.rotation = Quaternion.LookRotation(transported, up);
        }
    }
}
