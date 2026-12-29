using System.Collections.Generic;
using MineYourBusiness.Core;
using MineYourBusiness.Player;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Monsters
{
    // One network object owns all burrows. The swarm and collapsing stones are local effects.
    [DefaultExecutionOrder(150)]
    public sealed partial class SpiderColony : NetworkBehaviour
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
        public int Count => pits.Count;
        public Pit At(int index) => pits[index];

        public override void OnNetworkSpawn()
        {
            rules = Resources.Load<CaveEncounterSettings>("CaveEncounterSettings");
            if (IsClient) art = new BroodArt(this);
            if (!IsServer) return;
            sites = new PitSites(world);
            desired = Random.Range(rules.minPits, Mathf.Max(rules.minPits, rules.maxPits) + 1);
            Fill();
        }

        private void Fill()
        {
            retry = Now + 1;
            while (pits.Count < desired && sites.Choose(pits, out var point))
                pits.Add(new Pit { Point = point });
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
                        startEye = cave.Miner.cam.transform.localPosition;
                        if (cave.Miner.body) startBody = cave.Miner.body.miner.transform.localPosition;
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
                    if (sites.Choose(pits, out var point)) pits[index] = new Pit { Point = point };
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
            if (player is PlayerHealth hp && hp.HeldBy(NetworkObjectId))
            {
                hp.ReleaseGrip(NetworkObjectId);
                hp.ServerTeleport(pit.From, hp.transform.rotation);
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
            }
            else return;
            if (!bite) return;
            immune[pit.Victim] = Now + rules.scatterSeconds;
            Bite(player);
        }
    }

    // Reconstruct from the host's two endpoints and clock on every peer. Feet are
    // the pivot: the boots get yanked forward before the shoulders hit the ground.
    internal readonly struct PitMotion
    {
        internal readonly Vector3 Feet;
        internal readonly Quaternion Facing, Body;
        internal readonly float Beat, Fall, Impact, Sink, Strain;
        private readonly float turn, height;

        internal static float Ease(float a, float b, float t) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a,b,t));

        internal PitMotion(Vector3 from, Vector3 mouth, float age, float pull, float dark, float eject)
        {
            Beat = Mathf.Clamp01(age / pull);
            float exit = Mathf.Clamp01((age - pull - dark) / eject);
            var toward = Vector3.ProjectOnPlane(mouth - from, Vector3.up);
            Facing = Quaternion.LookRotation(toward.sqrMagnitude < .001f ? Vector3.forward : toward);
            turn = Ease(0,.21f,Beat) * (1-Ease(.48f,1,exit));
            float tip = Mathf.InverseLerp(.255f,.415f,Beat);
            Fall = tip * tip;
            float hit = Mathf.Max(0, Beat-.415f);
            Impact = Mathf.Sin(98*hit)*Mathf.Exp(-27*hit);
            Sink = Ease(.765f,1,Beat);
            Strain = Fall * (1-Ease(.7f,.89f,Beat));
            float drag = .36f*Ease(.235f,.412f,Beat) + .29f*Ease(.456f,.593f,Beat)
                + .35f*Ease(.618f,.803f,Beat);
            var basePoint = Vector3.Lerp(from,mouth,drag);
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
