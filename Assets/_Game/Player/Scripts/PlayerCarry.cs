using MineYourBusiness.Core;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Player
{
    public sealed class PlayerCarry : NetworkBehaviour
    {
        private const float GripDistance = .52f;
        private const float OreRadius = .32f;
        private readonly RaycastHit[] obstacles = new RaycastHit[8];
        internal static readonly Quaternion GripRotation = Quaternion.Euler(12, -22, 4);
        internal Vector3 ViewGrip { get; set; }
        public OreItem Held { get; private set; }
        public bool Holding => Held != null;
        internal NoiseLure Lure { get; set; }
        internal bool HasDrink => Lure && Lure.IsDrink;
        // The cart this player pushes. Both hands are on its handle.
        internal Cart Cart { get; set; }
        internal bool Occupied => Holding || Lure || Cart;

        // Three tool slots, owned by the host: nothing, the pickaxe, or the network id of a thing this player carries.
        // The tool of the active slot is in the hand by itself. Everything else is only held while the button is down.
        internal const int SlotCount = 3;
        private const ulong NoTool = 0, PickaxeTool = ulong.MaxValue;
        private readonly NetworkVariable<ulong> slot1 = new(PickaxeTool), slot2 = new(NoTool), slot3 = new(NoTool);
        private readonly NetworkVariable<byte> active = new();
        private NetworkVariable<ulong> Slot(int i) => i == 0 ? slot1 : i == 1 ? slot2 : slot3;
        internal int ActiveSlot => active.Value;
        internal bool PickaxeSelected => Slot(active.Value).Value == PickaxeTool;
        internal bool PickaxeOut => !Occupied && PickaxeSelected;
        internal bool Loose => Holding || Cart || (Lure && SlotOf(Lure) < 0);
        internal bool HasPickaxe => slot1.Value == PickaxeTool || slot2.Value == PickaxeTool || slot3.Value == PickaxeTool;
        internal bool HasFreeSlot => slot1.Value == NoTool || slot2.Value == NoTool || slot3.Value == NoTool;

        internal int SlotOf(NoiseLure item)
        {
            for (int i = 0; i < SlotCount; i++)
                if (Slot(i).Value == item.NetworkObjectId) return i;
            return -1;
        }

        // What a slot holds: true for the pickaxe, a thing, or neither.
        internal bool InSlot(int i, out NoiseLure item)
        {
            item = null;
            ulong id = Slot(i).Value;
            if (id == PickaxeTool) return true;
            if (id != NoTool && NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(id, out var thing)) thing.TryGetComponent(out item);
            return false;
        }

        // Host: a number key. With a tool held in the hand it goes into that slot, otherwise the slot is drawn.
        internal void ServerSlot(int i)
        {
            if (!IsServer || i < 0 || i >= SlotCount || Holding || Cart || (Lure && Lure.Recalling)) return;
            if (!Loose)
            {
                active.Value = (byte)i;
                return;
            }
            if (!Lure.IsPaid || Lure.IsBandage) return;
            if (Slot(i).Value != NoTool)
            {
                // The tool that was there moves over. Nothing is thrown away when all three are full.
                int free = slot1.Value == NoTool ? 0 : slot2.Value == NoTool ? 1 : slot3.Value == NoTool ? 2 : -1;
                if (free < 0) return;
                Slot(free).Value = Slot(i).Value;
            }
            Slot(i).Value = Lure.NetworkObjectId;
            active.Value = (byte)i;
        }

        // Host: that thing left this player.
        internal void ServerForget(NoiseLure item)
        {
            int i = SlotOf(item);
            if (IsSpawned && i >= 0) Slot(i).Value = NoTool;
        }

        // Host: a tool from a slot is only out while its slot is active and the hand holds nothing else.
        private void Update()
        {
            if (!IsSpawned || !IsServer) return;
            bool full = Loose;
            for (int i = 0; i < SlotCount; i++)
                if (!InSlot(i, out var item) && item) item.ServerStow(full || i != active.Value);
        }

        // Host: a pickaxe bought or picked up goes straight into a free slot. One is enough for everybody.
        internal bool ServerGivePickaxe()
        {
            if (!IsServer || HasPickaxe) return false;
            for (int i = 0; i < SlotCount; i++)
                if (Slot(i).Value == NoTool)
                {
                    Slot(i).Value = PickaxeTool;
                    return true;
                }
            return false;
        }

        // A new game: whoever lost the pickaxe in the last one gets a new one.
        private void NewRun() => ServerGivePickaxe();

        public override void OnNetworkSpawn()
        {
            active.OnValueChanged += Drawn;
            if (IsServer) GameEvents.RunStarted += NewRun;
        }

        private void Drawn(byte before, byte now) => GetComponent<Pickaxe>().Stow();
        internal float ThrowTime { get; set; } = float.NegativeInfinity;
        internal HeavyCrystal Heavy => Holding ? Held.Heavy : null;
        internal bool Dragging => Heavy && !Heavy.Paired;
        public Vector3 WorldGrip => transform.TransformPoint(0, 1.08f, GripDistance);

        internal void Attach(OreItem item)
        {
            Held = item;
            ViewGrip = new Vector3(0, -.336f, .864f);
            GetComponent<Pickaxe>().Stow();
        }

        internal void Detach(OreItem item)
        {
            if (Held == item) Held = null;
        }

        public override void OnNetworkDespawn()
        {
            active.OnValueChanged -= Drawn;
            GameEvents.RunStarted -= NewRun;
            ServerReleaseCargo(true);
            Held = null;
            Cart = null;
            Lure = null;
        }

        // all: the slots are emptied too (death, leaving the game). Otherwise only the hands open.
        internal void ServerReleaseCargo(bool all = false)
        {
            if (all && IsServer && !NetworkManager.ShutdownInProgress)
                for (int i = 0; i < SlotCount; i++)
                    if (!InSlot(i, out var item) && item && item != Lure) item.ReturnUnused(this);
            if (Cart && Cart.IsServer && Cart.IsSpawned && !NetworkManager.ShutdownInProgress) Cart.ServerLetGo();
            if (Lure && Lure.IsServer && Lure.IsSpawned && !NetworkManager.ShutdownInProgress)
                Lure.ReturnUnused(this);
            if (Holding && Held.IsServer && Held.IsSpawned && !NetworkManager.ShutdownInProgress)
            {
                if (Heavy) Heavy.Leave(this, false);
                else Held.ServerRelease(ReleasePoint(WorldGrip, 1.08f), transform.rotation, hover: false);
            }
        }

        private Vector3 ReleasePoint(Vector3 target, float height, float radius = OreRadius)
        {
            // Only retract the grip if it would put the ore through a wall. No floor required.
            Vector3 start = transform.position + Vector3.up * height;
            Vector3 offset = target - start;
            float distance = offset.magnitude;
            if (distance < .001f) return start;
            Vector3 forward = offset / distance;
            int count = Physics.SphereCastNonAlloc(start, radius, forward, obstacles, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == obstacles.Length) return start;
            for (int i = 0; i < count; i++)
            {
                if (obstacles[i].collider.transform.IsChildOf(transform)) continue;
                distance = Mathf.Min(distance, Mathf.Max(0f, obstacles[i].distance - .01f));
            }
            return start + forward * distance;
        }

        // Lets go of a loose thing: a glass falls, a rattle is set down on the floor in front of the player.
        internal void DropLure(Transform eyes, Quaternion view)
        {
            if (!IsServer || !Lure) return;
            if (Lure.IsDrink) DropGlass(eyes, view);
            else Lure.SetDown(this, ReleasePoint(WorldGrip, 1.08f));
        }

        // power 0-1 is how long the throw was wound up. Heavy things fly slower.
        internal void ServerThrow(Transform eyes, Vector3 aim, float power)
        {
            if (!IsServer || Heavy) return;
            power = Mathf.Clamp01(power);
            var way = Quaternion.LookRotation(aim);
            if (Holding)
            {
                float speed = Mathf.Lerp(MinThrow, MaxThrow, power) / Mathf.Sqrt(1f + Held.WeightKg / ThrowKg);
                var item = Held;
                item.ServerRelease(ReleasePoint(eyes.position + aim * .75f, Mathf.Min(eyes.localPosition.y, 1.5f)), way * GripRotation, false);
                item.Throw(aim * speed + Vector3.up * (speed * .12f));
            }
            else if (Lure) Lure.Throw(this, eyes.position, ReleasePoint(eyes.position + aim * .7f, Mathf.Min(eyes.localPosition.y, 1.5f), .16f), aim, power);
            else if (PickaxeOut) ThrowPickaxe(eyes, aim, power);
        }

        // The pickaxe is only a mark in a slot. Thrown away it becomes a thing that lies there for anybody.
        private void ThrowPickaxe(Transform eyes, Vector3 aim, float power)
        {
            var prefab = NoiseLure.PrefabOf(NetworkManager);
            if (!prefab) return;
            Slot(active.Value).Value = NoTool;
            var point = ReleasePoint(eyes.position + aim * .75f, Mathf.Min(eyes.localPosition.y, 1.5f), .2f);
            var turn = Quaternion.LookRotation(aim) * Quaternion.Euler(-70f, 0f, 0f);
            var item = Instantiate(prefab, point, turn);
            item.ServerSetup(NoiseLure.IdOf(NoiseLure.Kind.Pickaxe), true);
            item.NetworkObject.Spawn(true);
            item.ServerToss(OwnerClientId, point, turn, aim * Mathf.Lerp(MinThrow, MaxThrow * .8f, power) + Vector3.up);
        }

        private const float MinThrow = 3f, MaxThrow = 13f, ThrowKg = 9f;

        internal void DropGlass(Transform eyes, Quaternion view)
        {
            if (!IsServer || !HasDrink || !Mathf.Approximately(Quaternion.Dot(view, view), 1f)
                || !((view * Vector3.forward).z >= 0)) return;
            var rotation = transform.rotation * view;
            var target = eyes.position + rotation * new Vector3(.21f, -.21f, .8f);
            var point = ReleasePoint(target, Mathf.Min(eyes.localPosition.y, 1.5f), .16f);
            Lure.ReleaseGlass(this, point, rotation * GripRotation);
        }

        internal void ServerDrop(Transform eyes, Quaternion view, Vector3 grip)
        {
            if (!IsServer || !Holding) return;
            if (Heavy)
            {
                Heavy.Leave(this, true);
                return;
            }
            // Keep the release within arm's reach. The host owns the position and wall sweep.
            if (!Mathf.Approximately(Quaternion.Dot(view, view), 1f)
                || !((view * Vector3.forward).z >= 0f)
                || !(Mathf.Abs(grip.x) <= .08f && grip.y >= -.8f && grip.y <= -.22f
                    && Mathf.Abs(grip.z - .864f) < .01f)) return;
            var rotation = transform.rotation * view;
            var target = eyes.position + rotation * grip;
            var point = ReleasePoint(target, Mathf.Min(eyes.localPosition.y, 1.5f));
            Held.ServerRelease(point, rotation * GripRotation, hover: false);
        }
    }
}
