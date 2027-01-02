using System.Collections.Generic;
using MineYourBusiness.Core;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MineYourBusiness.Player
{
    public sealed partial class PlayerHealth : IPockets
    {
        internal const int RiseTaps = 9;
        internal const float EscapeWindow = 3.8f;
        internal enum Finish : byte { Ceiling, Toss, Drag, Pit }
        private struct Fall : INetworkSerializeByMemcpy
        {
            public double Start;
            public ulong Attacker;
            public Vector3 Facing;
            public int Taps;
        }
        private readonly NetworkVariable<Fall> fall = new();
        internal enum Zone : byte { None, Head, Chest, LeftArm, RightArm, LeftLeg, RightLeg }
        private readonly NetworkVariable<byte> wounds = new(), rolls = new();
        private readonly NetworkVariable<Zone> dressing = new();
        internal int Bandages => rolls.Value;
        internal Zone Dressing => dressing.Value;
        internal bool Wounded(Zone part) => part >= Zone.Head && part <= Zone.RightLeg &&
            (wounds.Value & (1 << (int)part)) != 0;
        internal bool LegWound => Wounded(Zone.LeftLeg) || Wounded(Zone.RightLeg);
        internal float Weakness => Mathf.Clamp01(1 - (float)Health / MaxHealth);
        internal float Mobility => (1 - .39f * Weakness) * (LegWound ? .89f : 1);
        internal float Dexterity => (1 - .42f * Weakness) *
            (Wounded(Zone.LeftArm) || Wounded(Zone.RightArm) ? .78f : 1);
        internal float Recovery => (1 - .52f * Weakness) * (Wounded(Zone.Chest) ? .7f : 1);
        internal float Dimming => Mathf.Clamp01(Weakness + (Wounded(Zone.Head) ? .23f : 0));
        internal bool Examining { get; private set; }
        private TraumaView chart;
        private readonly NetworkVariable<float> treatmentTime = new(WrapSeconds);
        private readonly NetworkVariable<double> wrapping = new(-1d);
        private float nextTap, nextBlood, nextNoise, nextDamage, safeUntil;
        private const float WrapSeconds = 1.65f;
        internal bool Down => IsAlive && fall.Value.Start > 0;
        internal bool Injured => wounds.Value != 0;
        internal bool Wrapping => wrapping.Value >= 0;
        internal bool Busy => Down || Grabbed || Wrapping || Tumbling || InBed;
        // The player lies in a bed of the crew quarters.
        internal bool InBed => IsSpawned && GameServices.Night != null && GameServices.Night.BedOf(OwnerClientId) >= 0;
        internal bool CanSweep => IsAlive && !Watching && !Down && !Grabbed && !Tumbling && Time.time >= safeUntil;
        internal bool FallenBy(ulong id) => Down && fall.Value.Attacker == id;
        internal float DownAge => Since(fall.Value.Start);
        internal int Taps => fall.Value.Taps;
        internal Vector3 FallFacing => fall.Value.Facing;
        internal Finish Ending => grip.Value.Kind;
        internal float WrapAmount => Wrapping ? Mathf.Clamp01(Since(wrapping.Value) / treatmentTime.Value) : 0;
        internal float FloorPose => !Down ? 0 : Mathf.Clamp01(DownAge * DownAge / (.43f * .43f));
        internal bool OnBack => Down || (Grabbed && Ending != Finish.Ceiling);

        internal bool KnockDown(ulong monster, Vector3 source)
        {
            if (!IsServer || !CanSweep) return false;
            var direction = Vector3.ProjectOnPlane(source - transform.position, Vector3.up);
            if (direction.sqrMagnitude < .01f) direction = transform.forward;
            wrapping.Value = -1;
            fall.Value = new Fall { Start = NetworkManager.ServerTime.Time, Attacker = monster, Facing = direction.normalized };
            nextTap = Time.time;
            nextNoise = Time.time + .45f;
            GetComponent<PlayerCarry>().ServerReleaseCargo();
            GetComponent<Pickaxe>().Stow();
            return true;
        }

        internal void Stand(ulong monster, bool wounded = false)
        {
            if (!IsServer || !FallenBy(monster)) return;
            fall.Value = default;
            safeUntil = Time.time + (wounded ? 3.8f : 2.45f);
            if (!wounded) return;
            Pierce(Wounded(Zone.RightLeg) ? Zone.LeftLeg : Zone.RightLeg);
        }

        internal bool Pierce(Zone part)
        {
            if (!IsServer || !IsAlive || Watching || Grabbed || Down || part < Zone.Head || part > Zone.RightLeg) return false;
            wrapping.Value = -1;
            safeUntil = Time.time + 3.8f;
            ServerTakeDamage(30, DeathCause.Monster);
            if (!IsAlive) return true;
            if (!Injured) nextDamage = Time.time + 5;
            wounds.Value |= (byte)(1 << (int)part);
            FlinchRpc(part);
            nextBlood = 0;
            return true;
        }

        [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
        private void FlinchRpc(Zone part)
        {
            CloseChart();
            GetComponent<PlayerLook>().Flinch(part);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        internal void StruggleRpc()
        {
            if (!Down || Grabbed || DownAge >= EscapeWindow || Time.time < nextTap) return;
            nextTap = Time.time + .083f;
            var value = fall.Value;
            value.Taps++;
            fall.Value = value;
            Rustle();
            if (value.Taps >= RiseTaps) Stand(value.Attacker);
        }

        private void Rustle()
        {
            if (Time.time < nextNoise) return;
            nextNoise = Time.time + .42f;
            GameEvents.RaiseNoiseMade(new NoiseInfo { Kind = NoiseKind.Footstep, Radius = .65f,
                Position = transform.position + Vector3.up * .18f, SourceClientId = ClientId });
            movement.Scuff();
        }

        // back: out of a save, where it was in the pocket already. That needs no free hands.
        internal bool StoreBandage(bool back = false)
        {
            if (!IsServer || Bandages >= 3 || (back ? !IsAlive : BusyExceptWrap || Wrapping)) return false;
            rolls.Value++;
            return true;
        }

        // Death clears the pocket before the storage hears about it, so remember what was inside.
        private int lostRolls;

        public void ServerEmptyPockets(List<int> itemIds)
        {
            if (!IsServer) return;
            for (int i = rolls.Value + lostRolls; i > 0; i--) itemIds.Add(NoiseLure.IdOf(NoiseLure.Kind.Bandage));
            rolls.Value = 0;
            lostRolls = 0;
        }

        internal void CloseChart()
        {
            if (!Examining) return;
            Examining = false;
            GetComponent<PlayerLook>().SetCapture(true);
        }

        internal bool WrapInput(PlayerLook look)
        {
            var keys = Keyboard.current;
            bool toggle = keys != null && keys[CaveTest.Binds.Of(Key.B)].wasPressedThisFrame;
            bool cancel = keys != null && keys.escapeKey.wasPressedThisFrame;
            if (Wrapping)
            {
                CloseChart();
                if (toggle || cancel) WrapRpc(Zone.None);
                return true;
            }
            if (Examining)
            {
                if (toggle || cancel || BusyExceptWrap)
                    CloseChart();
                else if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
                {
                    var part = TraumaView.Hover();
                    if (Bandages > 0 && Wounded(part))
                    {
                        CloseChart();
                        WrapRpc(part);
                    }
                }
                return true;
            }
            if (toggle && IsAlive && !Busy && HandsTaken) handsHint = Time.time;
            if (!toggle || BusyExceptWrap || !look.Controlling) return false;
            Examining = true;
            look.SetCapture(false);
            return true;
        }

        // A bandage needs both hands free. A pickaxe out of its slot is put away by itself.
        internal bool HandsTaken => GetComponent<PlayerCarry>() is { } carry && (carry.Occupied || carry.Left != null);
        private bool BusyExceptWrap => !IsAlive || Grabbed || Down || Tumbling || Drinking || HandsTaken;
        private float handsHint = -9f;     // when B was pressed with something in the hands
        private PromptPlate handsPlate;

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void WrapRpc(Zone part)
        {
            if (part == Zone.None) { wrapping.Value = -1; return; }
            if (!Wounded(part) || Bandages == 0 || Wrapping || BusyExceptWrap) return;
            treatmentTime.Value = WrapSeconds / Mathf.Max(.65f, Dexterity);
            dressing.Value = part;
            wrapping.Value = NetworkManager.ServerTime.Time;
        }

        private void ResetSurvival()
        {
            fall.Value = default;
            lostRolls = rolls.Value;
            wounds.Value = rolls.Value = 0;
            dressing.Value = Zone.None;
            wrapping.Value = -1;
            safeUntil = 0;
            trailCount = 0;
        }

        private void SurvivalTick()
        {
            if (Tumbling && ThrownAge > LongestThrow) EndThrow();
            if (Down && !Grabbed)
            {
                if (DownAge > EscapeWindow + 2f) Stand(fall.Value.Attacker);
                else if (movement.ServerVelocity.sqrMagnitude > .025f) Rustle();
            }
            if (!Injured) return;
            if (Wrapping)
            {
                if (BusyExceptWrap || !Wounded(Dressing) || Bandages == 0) wrapping.Value = -1;
                else if (WrapAmount >= 1)
                {
                    wrapping.Value = -1;
                    rolls.Value--;
                    wounds.Value = (byte)(wounds.Value & ~(1 << (int)Dressing));
                    hp.Value = Mathf.Min(FullUnits, hp.Value + 35 * HealthUnit);
                    if (!Injured) return;
                }
            }
            if (Time.time >= nextDamage)
            {
                nextDamage += 5;
                ServerTakeDamage(3, DeathCause.Monster);
                if (!IsAlive) return;
            }
            if (Time.time < nextBlood || Grabbed) return;
            nextBlood = Time.time + .22f;
            if (trailCount > 0)
            {
                var last = trail[(trailCount - 1) % trail.Length];
                if ((last.point - transform.position).sqrMagnitude < .7f && Time.time - last.time < 3) return;
            }
            if (!Physics.Raycast(transform.position + Vector3.up * .15f, Vector3.down, out var hit,
                .65f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || hit.normal.y < .5f) return;
            trail[trailCount++ % trail.Length] = (hit.point, Time.time);
            BloodRpc(hit.point, hit.normal);
        }

        // Local evidence only. A hunter cannot read the bleeding player's current position.
        private readonly (Vector3 point, float time)[] trail = new (Vector3, float)[48];
        private int trailCount;
        internal bool NextStain(Vector3 from, float after, out Vector3 point, out float timestamp)
        {
            timestamp = 0;
            point = default;
            float best = 3.6f;
            for (int i = trailCount - 1; i >= Mathf.Max(0, trailCount - trail.Length); i--)
            {
                var mark = trail[i % trail.Length];
                if (mark.time <= after || Time.time - mark.time > 23) break;
                float distance = Vector3.Distance(mark.point, from);
                if (distance > best || Mathf.Abs(mark.point.y - from.y) > 1.3f) continue;
                if (Physics.Linecast(from, mark.point + Vector3.up * .18f, out var obstacle,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                    obstacle.collider is not CharacterController) continue;
                best = distance;
                point = mark.point;
                timestamp = mark.time;
            }
            return timestamp > 0;
        }

        private Material bloodInk;
        private GameObject stainRoot;
        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void BloodRpc(Vector3 point, Vector3 up)
        {
            if (!stainRoot) stainRoot = new GameObject("Ślad krwi górnika");
            if (!bloodInk) bloodInk = new Material(transform.Find("Miner").GetComponentInChildren<Renderer>(true).sharedMaterial)
                { color = new Color(.55f, .013f, .028f) };
            var stain = new GameObject("Krople").transform;
            stain.SetParent(stainRoot.transform);
            stain.SetPositionAndRotation(point + up * .008f, Quaternion.FromToRotation(Vector3.up, up) *
                Quaternion.Euler(0, point.z * 129f, 0));
            for (int i = 0; i < 4; i++)
            {
                var bead = new GameObject("Krew");
                bead.transform.SetParent(stain, false);
                bead.transform.localPosition = new Vector3(Mathf.Sin(i * 5), 0, Mathf.Cos(i * 5)) * (i * .068f);
                bead.transform.localScale = new Vector3(.21f, .012f, .27f) / (1 + 1.7f * i);
                bead.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
                var renderer = bead.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = bloodInk;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            Destroy(stain.gameObject, 23);
        }
    }
}
