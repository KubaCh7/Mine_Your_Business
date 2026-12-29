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
            public Vector3 Point, From;
            public ulong Victim;
            public double Began;
            public bool Done;
            public bool Active => Began > 0;
            public bool Equals(Pit other) => Point.Equals(other.Point) && Began == other.Began &&
                Done == other.Done && Victim == other.Victim && From.Equals(other.From);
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

        bool ICaveColony.ServerEnter(IWorldService service, float step)
        {
            every = step;
            SetCave(service is CaveTest.NetWorld net ? net.Cave : null);
            return world;
        }

        public int Count => pits.Count;
        public Pit At(int index) => pits[index];

        public override void OnNetworkSpawn()
        {
            rules = Resources.Load<CaveEncounterSettings>("CaveEncounterSettings");
            if (IsClient) art = new BroodArt(this);
            if (!IsServer) return;
            sites = new PitSites(world, rules.grabRadius);
            desired = Random.Range(rules.minPits, Mathf.Max(rules.minPits, rules.maxPits) + 1);
            Fill();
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

        public static Vector3 CapturePosition(Vector3 from, Vector3 mouth, float age, float pull, float dark, float eject)
        {
            float drag = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.72f * pull, pull, age));
            var inside = mouth - Vector3.up * 1.94f;
            var slide = Vector3.Lerp(from, mouth, drag) - Vector3.up * (1.94f * drag * drag * drag);
            if (age < pull) return slide;
            float t = Mathf.Clamp01((age - pull - dark) / eject);
            // Return along the cleared approach, landing on the player's original footing.
            return Vector3.Lerp(inside, from, t) + Vector3.up * (5.5f * t * (1 - t));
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
                views[i].Draw(pit, pit.Active ? (float)(Now - pit.Began) : -1, rules);
            }
            CareInput();
        }

        private void TickPit(int index, Pit pit)
        {
            if (!pit.Active)
            {
                foreach (var player in PlayerRegistry.All)
                {
                    if (!player.IsAlive || !player.Body || (player is PlayerHealth hp && hp.Busy)) continue;
                    if (player is CaveEncounter walker && (!walker.Miner.Free_ || !walker.Miner.Grounded)) continue;
                    if (immune.TryGetValue(player.ClientId, out double until) && Now < until) continue;
                    var from = player.Body.position;
                    if (Mathf.Abs(from.y - pit.Point.y) > .6f || (from - pit.Point).sqrMagnitude > rules.grabRadius * rules.grabRadius ||
                        !PitSites.Clear(pit.Point + Vector3.up * .32f, from + Vector3.up * .6f, player.Body)) continue;
                    // Nobody is pulled off a moving floor.
                    if (player.Body.TryGetComponent<PlatformRider>(out var rider) && rider.Platform != Platforms.None) continue;
                    pit.From = from;
                    pit.Began = Now;
                    pit.Victim = player.ClientId;
                    pits[index] = pit;
                    if (player is PlayerHealth miner)
                        miner.ServerGrab(NetworkObjectId, pit.Point, rules.pullSeconds, rules.darknessSeconds,
                            PlayerHealth.Finish.Pit, rules.ejectSeconds);
                    if (player is CaveEncounter cave)
                    {
                        cave.Miner.locked = true;
                        cave.Miner.cc.enabled = false;
                        startView = cave.Miner.cam.transform.rotation;
                    }
                    break;
                }
                return;
            }

            float age = (float)(Now - pit.Began);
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
                p.transform.position = CapturePosition(pit.From, pit.Point, age, rules.pullSeconds, rules.darknessSeconds, rules.ejectSeconds);
                p.cam.transform.rotation = PitGaze(startView, pit.From, pit.Point, age / rules.pullSeconds);
            }
        }

        internal static Quaternion PitGaze(Quaternion initial, Vector3 from, Vector3 mouth, float progress)
        {
            Vector3 face = Vector3.ProjectOnPlane(from - mouth, Vector3.up);
            if (face.sqrMagnitude < .001f) face = Vector3.forward * .04f;
            var gaze = Quaternion.LookRotation(-face - Vector3.up * .74f, -face.normalized);
            return Quaternion.Slerp(initial, gaze, Mathf.SmoothStep(0, 1, progress / .18f));
        }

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
                p.cam.transform.rotation = startView;
                p.shake = .65f;
                if (bite) p.game.Hit(toss, 0, false, null);
            }
            else return;
            if (!bite) return;
            immune[pit.Victim] = Now + rules.scatterSeconds;
            Bite(player);
        }
    }
}
