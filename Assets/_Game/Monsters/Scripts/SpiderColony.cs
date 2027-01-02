using System.Collections.Generic;
using MineYourBusiness.Core;
using MineYourBusiness.Player;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Monsters
{
    // One network object owns all burrows. The swarm and collapsing stones are local effects.
    [DefaultExecutionOrder(150)]
    // In the network game CaveMonster (Core) spawns it for a shift and despawns it when the train leaves; the venom of
    // its fangs ends with it.
    public sealed partial class SpiderColony : NetworkBehaviour, ICaveColony
    {
        public struct Pit : INetworkSerializeByMemcpy, System.IEquatable<Pit>
        {
            public Vector3 Point, From, Front;
            // Alert, retreat and actual contact are distinct server timestamps.
            public double Alert, Retreat;
            public ulong Victim;
            public double Began;
            internal PitTiming Timing;
            public bool Done;
            public bool Active => Began > 0;
            public bool Chasing => Alert > 0 && !Active && Retreat == 0;
            public bool Returning => Retreat > 0;
            public float ReturnTime(CaveEncounterSettings rules) =>
                rules.emergeSeconds + Vector3.Distance(Front,Point)/rules.chaseSpeed;
            public bool Equals(Pit other) => Point.Equals(other.Point) && Began == other.Began &&
                Alert == other.Alert && Retreat == other.Retreat && Front.Equals(other.Front) &&
                Timing.Equals(other.Timing) && Done == other.Done && Victim == other.Victim && From.Equals(other.From);
        }

        private NetworkList<Pit> pits;
        private NetworkList<Bites> injuries;
        private CaveTest.World world;
        private PitSites sites;
        private CaveEncounterSettings rules;
        private double Now => NetworkManager.ServerTime.Time;
        private float Release => rules.pullSeconds + rules.darknessSeconds + rules.ejectSeconds;
        private double retry;
        private int desired;
        private float every;    // seconds between two pits opening for the first time, 0 = all at once
        private readonly Dictionary<ulong, double> immune = new();
        private readonly List<BroodView> views = new();
        public Shader broodShader;
        public Mesh hollow, distant;
        public Mesh[] stride;
        private BroodArt art;

        private void Awake()
        {
            pits = new NetworkList<Pit>();
            injuries = new NetworkList<Bites>();
        }

        public void SetCave(CaveTest.World cave) => world = cave;

        bool ICaveColony.ServerEnter(IWorldService service, float step, IReadOnlyList<Vector3> ahead)
        {
            every = step;
            SetCave(service is CaveTest.NetWorld net ? net.Cave : null);
            if (!world || ahead == null) return world;
            sites = new PitSites(world, Resources.Load<CaveEncounterSettings>("CaveEncounterSettings").grabRadius);
            foreach (var place in ahead)
                if (sites.Called(place, out var point))
                {
                    first = point;
                    return true;
                }
            return false;
        }
        // Called by the admin: the first pit opens here.
        private Vector3? first;

        string ICaveColony.Encounter => "Spiders";
        public int Count => pits.Count;
        public Pit At(int index) => pits[index];

        public override void OnNetworkSpawn()
        {
            rules = Resources.Load<CaveEncounterSettings>("CaveEncounterSettings");
            if (IsClient) art = new BroodArt(this);
            if (!IsServer) return;
            sites ??= new PitSites(world, rules.grabRadius);
            desired = Random.Range(rules.minPits, Mathf.Max(rules.minPits, rules.maxPits) + 1);
            if (first is { } point)
            {
                pits.Add(new Pit { Point = point });
                retry = Now + every;
            }
            else Fill();
        }

        private void Fill()
        {
            retry = Now + 1;
            while (pits.Count < desired && Site(out var point))
            {
                pits.Add(new Pit { Point = point });
                if (every <= 0f) continue;
                // the danger grows: one more pit at a time
                retry = Now + every;
                return;
            }
        }

        private bool Site(out Vector3 point)
        {
            var taken = new List<Vector3>();
            foreach (var pit in pits) taken.Add(pit.Point);
            return sites.Choose(taken, PitSites.Rocks(), out point);
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer)
            {
                foreach (var pit in pits)
                    if (pit.Active && !pit.Done) Free(pit, false);
            }
            foreach (var view in views) view.Dispose();
            views.Clear();
            ClearCare();
            art?.Dispose();
            art = null;
        }

        private static IPlayer Find(ulong id)
        {
            foreach (var player in PlayerRegistry.All)
                if (player.ClientId == id && player.Body) return player;
            return null;
        }

        private void LateUpdate()
        {
            if (!IsSpawned) return;
            if (IsServer)
            {
                if (pits.Count < desired && Now >= retry) Fill();
                for (int i = 0; i < pits.Count; i++) TickPit(i, pits[i]);
                TickVenom();
            }
            if (!IsClient) return;
            while (views.Count < pits.Count) views.Add(new BroodView(art, transform, views.Count));
            for (int i = 0; i < pits.Count; i++)
            {
                var pit = pits[i];
                views[i].Draw(pit, Now, rules);
            }
            CareInput();
        }

        // Send one front per chasing colony at most 20 times/s, never one object per spider.
        private readonly double[] lastStep = new double[4];

        private bool CanPursue(IPlayer player)
        {
            if (player == null || !player.IsAlive || !player.Body) return false;
            if (immune.TryGetValue(player.ClientId, out double until) && Now < until) return false;
            // Nobody is pulled off a moving floor, off a rope, out of the rail cart or out of deep water.
            if (player.Body.TryGetComponent<PlatformRider>(out var rider) && rider.Platform != Platforms.None) return false;
            if (player.Body.TryGetComponent<IHolder>(out var holder) && holder.Holding.Kind is not (HoldKind.None or HoldKind.CartPush)) return false;
            if (player is PlayerHealth hp) return !hp.Busy && !hp.Watching;
            return player is CaveEncounter cave && cave.InCave && cave.Miner.Free_ && !cave.Miner.locked;
        }

        // For tests, on the host: why the last chase was given up, and what keeps a waiting pit from this player.
        internal string LastRetreat { get; private set; } = "none";
        internal string Obstacle(int index, IPlayer player)
        {
            var pit = pits[index];
            if (pit.Active) return "holds somebody or is done";
            if (pit.Returning) return "returning";
            if (pit.Chasing) return "chasing";
            if (!CanPursue(player)) return "this player may not be taken now";
            var from = player.Body.position;
            if (Mathf.Abs(from.y - pit.Point.y) > .6f) return "too high or low";
            if ((from - pit.Point).sqrMagnitude > rules.grabRadius * rules.grabRadius) return "out of reach";
            return PitSites.Clear(pit.Point + Vector3.up * .32f, from + Vector3.up * .6f, player.Body) ? "nothing" : "something stands between them";
        }

        private void Retreat(int index, Pit pit, string why)
        {
            LastRetreat = "pit " + index + ": " + why + ", front " + pit.Front.ToString("F2") + " after " + (Now - pit.Alert).ToString("F2") + " s";
            pit.Retreat = Now;
            pits[index] = pit;
        }

        private void Pursue(int index, Pit pit)
        {
            if (pit.Returning)
            {
                if (Now - pit.Retreat >= pit.ReturnTime(rules)) pits[index] = new Pit { Point = pit.Point };
                return;
            }
            if (!pit.Chasing)
            {
                foreach (var player in PlayerRegistry.All)
                {
                    if (!CanPursue(player) || (player is CaveEncounter cave && !cave.Miner.Grounded)) continue;
                    var from = player.Body.position;
                    if (Mathf.Abs(from.y - pit.Point.y) > .6f || (from - pit.Point).sqrMagnitude > rules.grabRadius * rules.grabRadius ||
                        !PitSites.Clear(pit.Point + Vector3.up * .32f, from + Vector3.up * .6f, player.Body)) continue;
                    pit.Victim = player.ClientId;
                    pit.Alert = Now;
                    pit.Front = pit.Point;
                    lastStep[index] = Now + rules.emergeSeconds;
                    pits[index] = pit;
                    break;
                }
                return;
            }

            var target = Find(pit.Victim);
            string over = !CanPursue(target) ? "this player may not be taken now" :
                Now - pit.Alert > rules.chaseSeconds ? "the time is over" :
                Vector3.Distance(pit.Point,target.Body.position) > rules.chaseRadius ? "the player is too far" : null;
            if (over != null)
            {
                Retreat(index, pit, over);
                return;
            }
            double dt = Now - lastStep[index];
            if (dt < .05) return;
            lastStep[index] = Now;
            var feet = target.Body.position;
            var goal = new Vector3(feet.x,pit.Front.y,feet.z);
            var step = Vector3.MoveTowards(pit.Front,goal,rules.chaseSpeed * Mathf.Min(.12f,(float)dt));
            // Follow rock, not the height of a jumping miner. A gap or corner breaks
            // pursuit so neither spiders nor the eventual drag pass through a wall.
            RaycastHit ground = default;
            string stop = !PitSites.Clear(pit.Point+Vector3.up*.32f,feet+Vector3.up*.45f,target.Body) ? "something between the pit and the player" :
                !PitSites.Clear(pit.Front+Vector3.up*.22f,step+Vector3.up*.22f,target.Body) ? "something in front of the swarm" :
                !Physics.Raycast(step+Vector3.up*.36f,Vector3.down,out ground,.82f,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ? "no ground" :
                ground.normal.y < .65f ? "the ground is too steep" :
                Mathf.Abs(ground.point.y-pit.Point.y) > .6f ? "the ground is too high or low" : null;
            if (stop != null)
            {
                Retreat(index, pit, stop);
                return;
            }
            pit.Front = ground.point;
            if (Vector3.Distance(feet,pit.Front) > rules.contactRadius ||
                (target is CaveEncounter walker && !walker.Miner.Grounded))
            {
                pits[index] = pit;
                return;
            }

            // Only contact can lock controls, drop carried items or start the camera animation.
            pit.From = feet;
            pit.Began = Now;
            if (target is PlayerHealth)
                foreach (var other in PlayerRegistry.All)
                    if (other.ClientId != pit.Victim && other.IsAlive && other.Body)
                    {
                        pit.Timing.Extra = rules.extraDragSeconds;
                        break;
                    }
            pits[index] = pit;
            if (target is PlayerHealth miner)
                miner.ServerGrab(NetworkObjectId,pit.Point,rules.pullSeconds,rules.darknessSeconds,
                    PlayerHealth.Finish.Pit,rules.ejectSeconds,pit.Timing);
            else if (target is CaveEncounter solo)
            {
                var p = solo.Miner;
                p.locked = true;
                p.cc.enabled = false;
                startView = p.cam.transform.rotation;
                startEye = p.cam.transform.localPosition;
                if (p.body) startBody = p.body.miner.transform.localPosition;
            }
        }

        private void TickPit(int index, Pit pit)
        {
            if (!pit.Active)
            {
                Pursue(index, pit);
                return;
            }

            float age = (float)(Now - pit.Began);
            if (pit.Timing.Saved)
            {
                if (age >= pit.Timing.SavedAt + pit.Timing.Rise)
                {
                    Free(pit, false);
                    pits[index] = new Pit { Point = pit.Point };
                }
                return;
            }
            age = pit.Timing.AnimationAge(age,rules.pullSeconds);
            if (pit.Done)
            {
                if (age > Release + rules.scatterSeconds && Now >= nextMove[index])
                {
                    nextMove[index] = Now + 1;
                    if (Site(out var point)) pits[index] = new Pit { Point = point };
                }
                return;
            }
            var target = Find(pit.Victim);
            if (target == null || (target is PlayerHealth h && !h.HeldBy(NetworkObjectId)) ||
                (target is CaveEncounter c && !c.InCave))
            {
                pit.Done = true;
                pits[index] = pit;
                return;
            }
            if (age >= Release)
            {
                Free(pit, true);
                pit.Done = true;
                pits[index] = pit;
            }
            else if (target is CaveEncounter solo)
            {
                var p = solo.Miner;
                var motion = new PitMotion(pit.From, pit.Point, age, rules.pullSeconds, rules.darknessSeconds, rules.ejectSeconds);
                p.transform.position = motion.Feet;
                motion.View(p.cam.transform, startEye, startView);
                // CaveTest hides the skinned body when the camera leaves standing height.
                if (p.body)
                {
                    var model = p.body.miner;
                    foreach (var part in model.parts) part.enabled = true;
                    motion.Pose(model.transform, p.transform.rotation, startBody);
                    motion.Brace(model.pose);
                }
            }
        }

        private Vector3 startEye, startBody;
        private readonly double[] nextMove = new double[4];
        private Quaternion startView;

        private void Free(Pit pit, bool bite)
        {
            var player = Find(pit.Victim);
            // Out of the hole and over the ground, away from it.
            var toss = Vector3.ProjectOnPlane(pit.From - pit.Point, Vector3.up).normalized * 2.6f + Vector3.up * .8f;
            if (player is PlayerHealth hp && hp.HeldBy(NetworkObjectId))
            {
                if (NetworkManager.ShutdownInProgress) return;
                if (bite) hp.ServerSpit(NetworkObjectId, toss);
                else
                {
                    hp.ReleaseGrip(NetworkObjectId);
                    hp.ServerTeleport(pit.From, hp.transform.rotation);
                }
            }
            else if (player is CaveEncounter cave && cave.InCave)
            {
                var p = cave.Miner;
                p.locked = false;
                p.cc.enabled = true;
                p.Carry(pit.From, 0);
                p.cam.transform.localPosition = startEye;
                p.cam.transform.rotation = startView;
                if (p.body)
                {
                    p.body.miner.transform.localPosition = startBody;
                    p.body.miner.transform.localRotation = Quaternion.identity;
                    p.body.Whole(false);
                }
                p.shake = .65f;
                if (bite) p.game.Hit(toss, 0, false, null);
            }
            else return;
            if (!bite) return;
            immune[pit.Victim] = Now + rules.scatterSeconds;
            Bite(player);
        }
    }

    // Shared by the colony and player snapshots. Stretch only the grounded drag,
    // keeping the fall, submersion and ejection at their normal speeds.
    internal struct PitTiming : System.IEquatable<PitTiming>
    {
        internal float Extra, SavedAt, Rise;
        internal bool Saved => SavedAt > 0;
        internal float Recovery(float age) => Saved ? PitMotion.Ease(SavedAt,SavedAt+Rise,age) : 0;
        public bool Equals(PitTiming other) => Extra == other.Extra && SavedAt == other.SavedAt && Rise == other.Rise;

        internal float AnimationAge(float age, float pull)
        {
            if (Saved) age = Mathf.Min(age,SavedAt);
            if (Extra == 0) return age;
            float start = pull * Mathf.InverseLerp(.21f,1,PitMotion.Grounded);
            float end = pull * Mathf.InverseLerp(.21f,1,PitMotion.Submerge);
            return age - Extra * Mathf.InverseLerp(start,end+Extra,age);
        }
    }

    // Reconstruct from the host's two endpoints and clock on every peer. Feet are
    // the pivot: the boots get yanked forward before the shoulders hit the ground.
    internal readonly struct PitMotion
    {
        internal const float Grounded = .415f, Submerge = .765f;
        internal readonly Vector3 Feet;
        internal readonly Quaternion Facing, Body;
        internal readonly float Beat, Fall, Impact, Sink, Strain;
        private readonly float turn, height;

        internal static float Ease(float a, float b, float t) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a,b,t));

        internal PitMotion(Vector3 from, Vector3 mouth, float age, float pull, float dark, float eject,
            PitTiming timing = default)
        {
            float rise = timing.Recovery(age);
            age = timing.AnimationAge(age,pull);
            // The first fifth of the original motion is now the playable pursuit.
            float progress = Mathf.Clamp01(age / pull);
            Beat = Mathf.Lerp(.21f,1,progress);
            float exit = Mathf.Clamp01((age - pull - dark) / eject);
            var toward = Vector3.ProjectOnPlane(mouth - from, Vector3.up);
            Facing = Quaternion.LookRotation(toward.sqrMagnitude < .001f ? Vector3.forward : toward);
            turn = Ease(0,.16f,progress) * (1-Ease(.48f,1,exit)) * (1-rise);
            float tip = Mathf.InverseLerp(.255f,Grounded,Beat)*(1-rise);
            Fall = tip * tip;
            float hit = Mathf.Max(0, Beat-Grounded);
            Impact = Mathf.Sin(98*hit)*Mathf.Exp(-27*hit)*(1-rise);
            Sink = Ease(Submerge,1,Beat);
            Strain = Fall * (1-Ease(.7f,.89f,Beat));
            float drag = .36f*Ease(.235f,.412f,Beat) + .29f*Ease(.456f,.593f,Beat)
                + .35f*Ease(.618f,.803f,Beat);
            var basePoint = Vector3.Lerp(from,mouth,drag*(1-rise));
            float rim = 1-Ease(.36f,.88f,Vector3.Distance(basePoint,mouth));
            height = Fall * (.145f + .047f*Impact + .16f*rim) * (1-Sink);
            float angle = -(90+5*rim)*Fall*(1-Mathf.Pow(Sink,.72f)) + 3*Impact + 1.4f*Strain*Mathf.Sin(Beat*46);
            Body = Facing * Quaternion.Euler(angle, 0, 6*Mathf.Sin(tip*Mathf.PI)+3*Strain*Mathf.Sin(Beat*33));
            // Follow the rim feet first, then straighten below the lip.
            Feet = basePoint + Vector3.up * (.09f*Mathf.Sin(Mathf.PI*tip) - 1.94f*Sink);
            if (age >= pull)
                Feet = Vector3.Lerp(mouth - Vector3.up*1.94f, from, exit) + Vector3.up*(5.5f*exit*(1-exit));
        }

        internal Vector3 At(float x, float y, float z) =>
            Feet + Vector3.up * height + Body * new Vector3(x,y,z);

        internal void Pose(Transform model, Quaternion initial, Vector3 offset)
        {
            model.SetPositionAndRotation(At(0,0,0) + initial * offset * (1-turn),
                Quaternion.Slerp(initial, Body, turn));
        }

        // CaveTest uses the skinned miner in place of the network view rig.
        // Adjust the animated bones after the idle clip has run for this frame.
        internal void Brace(CaveTest.MinerPose rig)
        {
            float weight = Ease(.18f,.37f,Beat)*(1-Sink);
            if (weight <= 0) return;
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? 1 : -1;
                float wave = side*Mathf.Sin(Beat*47);
                Aim(rig.ua[i],rig.la[i],Body*new Vector3(side*.52f,-.79f,.39f+.23f*wave),weight);
                Aim(rig.la[i],rig.ha[i],Body*new Vector3(-side*.48f,-.68f,.57f-.21f*wave),weight);
                float kick = (.5f+.5f*side*Mathf.Sin(Beat*54))*Strain;
                Aim(rig.th[i],rig.sh[i],Body*new Vector3(.1f*side,-1,.49f*kick),weight);
                Aim(rig.sh[i],rig.ft[i],Body*new Vector3(0,-1,-.12f*kick),weight);
            }
        }

        private static void Aim(Transform joint, Transform end, Vector3 direction, float weight)
        {
            var turn = Quaternion.FromToRotation(end.position-joint.position,direction);
            joint.rotation = Quaternion.Slerp(Quaternion.identity,turn,weight)*joint.rotation;
        }

        internal void View(Transform eyes, Vector3 initialOffset, Quaternion initial)
        {
            float recoil = Ease(.26f,.41f,Beat) - Ease(.415f,.53f,Beat);
            float sway = Mathf.Sin(Beat*44)*Strain;
            float pitch = 38 - 19*Ease(.245f,.39f,Beat) - 25*recoil + 6*Impact + 19*Sink;
            var tilt = Quaternion.Euler(pitch, 2*sway, 12*recoil - 7*Impact + 3*sway);
            var start = eyes.parent.TransformPoint(initialOffset);
            var eye = At(.024f*sway,1.59f,.43f*Fall*(1-Sink));
            eyes.SetPositionAndRotation(Vector3.Lerp(start, eye, turn), Quaternion.Slerp(initial, Facing * tilt, turn));
        }
    }
}
