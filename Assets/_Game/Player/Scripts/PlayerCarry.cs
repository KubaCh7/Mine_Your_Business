using System.Collections.Generic;
using MineYourBusiness.Core;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Player
{
    public sealed partial class PlayerCarry : NetworkBehaviour
    {
        private const float GripDistance = .52f;
        private const float OreRadius = .32f;
        private readonly RaycastHit[] obstacles = new RaycastHit[8];
        internal static readonly Quaternion GripRotation = Quaternion.Euler(12, -22, 4);
        internal Vector3 ViewGrip { get; set; }
        // Everything this player carries, on every machine: one thing in each hand and the tools in the slots.
        private readonly List<IHandItem> carried = new();
        internal IHandItem Right { get; private set; }
        internal IHandItem Left { get; private set; }

        // What the right hand holds. Carrying, handing over, drinking and digging are its work.
        public OreItem Held => Right as OreItem;
        public bool Holding => Held;
        internal NoiseLure Lure => Right as NoiseLure;
        internal LooseItem Prop => Right as LooseItem;
        internal bool HasDrink => Lure && Lure.IsDrink;
        // The cart this player pushes. Both hands are on its handle and whatever is in the slots stays there.
        private Cart cart;
        internal Cart Cart
        {
            get => cart;
            set
            {
                if (cart == value) return;
                cart = value;
                Sort();
            }
        }
        internal bool Occupied => Cart || Right != null && !PickaxeOut;

        // Three tool slots, owned by the host: nothing, or the network id of a thing this player carries.
        // The tool of the active slot is in the right hand by itself. Everything else is only held while the button is
        // down, or stays in the left hand once F has put it there.
        internal const int SlotCount = 3;
        private const ulong NoTool = 0, BuiltInTool = ulong.MaxValue;
        private readonly NetworkVariable<ulong> slot1 = new(NoTool), slot2 = new(NoTool), slot3 = new(NoTool), leftId = new(NoTool);
        private readonly NetworkVariable<byte> active = new();
        private NetworkVariable<ulong> Slot(int i) => i == 0 ? slot1 : i == 1 ? slot2 : slot3;

        // For tests and for the test scenes without a lobby: every new player has a pickaxe in slot 1 that is no thing
        // of its own and cannot be thrown away. The game itself never does this.
        internal static bool? BuiltInPickaxe { get; set; }

        internal int ActiveSlot => active.Value;
        internal bool IsBuiltIn(int i) => Slot(i).Value == BuiltInTool;
        internal bool PickaxeSelected => IsBuiltIn(active.Value) || InSlot(active.Value) is LooseItem { IsPickaxe: true };
        // The pickaxe of the active slot is in the hand, ready to dig.
        internal bool PickaxeOut => !Cart && (Right == null ? IsBuiltIn(active.Value) : Prop && Prop.IsPickaxe && SlotOf(Right) >= 0);
        // It is put away while the hands hold a rope or the cart, or swim.
        internal bool ToolShown => PickaxeOut && !(holder ? holder : holder = GetComponent<PlayerMovement>()).HandsHeld;
        private PlayerMovement holder;
        internal bool HasPickaxe
        {
            get
            {
                for (int i = 0; i < SlotCount; i++)
                    if (IsBuiltIn(i) || InSlot(i) is LooseItem { IsPickaxe: true }) return true;
                return false;
            }
        }
        internal bool Loose => Cart || Right != null && SlotOf(Right) < 0;
        internal bool HasFreeSlot => slot1.Value == NoTool || slot2.Value == NoTool || slot3.Value == NoTool;

        internal int SlotOf(IHandItem item)
        {
            ulong id = item.NetworkObject.NetworkObjectId;
            for (int i = 0; i < SlotCount; i++)
                if (Slot(i).Value == id) return i;
            return -1;
        }

        internal IHandItem InSlot(int i) => Find(Slot(i).Value);

        internal IHandItem Find(ulong id)
        {
            foreach (var item in carried)
                if (item.NetworkObject.NetworkObjectId == id) return item;
            return null;
        }

        // Kilograms in both hands and in the backpack. The tools in the slots weigh nothing.
        internal float LoadKg => KgOf(Right) + KgOf(Left) + (Pack ? Pack.WeightKg : 0f);
        // The part of it that is a backpack, on the back or in the hands.
        internal float PackKg => (Pack ? Pack.WeightKg : 0f) + (HeldPack ? HeldPack.WeightKg : 0f);
        private float KgOf(IHandItem item) => item is LooseItem prop ? prop.IsPickaxe ? 0f : prop.Kg : item is OreItem ore ? ore.WeightKg : item is Backpack pack ? pack.WeightKg : 0f;

        // Host: a number key. With a tool held in the hand it goes into that slot, otherwise the slot is drawn.
        internal void ServerSlot(int i)
        {
            if (!IsServer || i < 0 || i >= SlotCount || Cart || (Lure && Lure.Recalling)) return;
            if (!Loose)
            {
                active.Value = (byte)i;
                return;
            }
            // One pickaxe is enough for everybody. A second one can only be held, thrown or given to somebody.
            if (!Right.IsTool || Right is LooseItem { IsPickaxe: true } && HasPickaxe) return;
            if (Slot(i).Value != NoTool)
            {
                // The tool that was there moves over. Nothing is thrown away when all three are full.
                int free = slot1.Value == NoTool ? 0 : slot2.Value == NoTool ? 1 : slot3.Value == NoTool ? 2 : -1;
                if (free < 0) return;
                Slot(free).Value = Slot(i).Value;
            }
            Slot(i).Value = Right.NetworkObject.NetworkObjectId;
            active.Value = (byte)i;
        }

        // A barrel or a crate is held from both sides, unless F has filled the left hand before.
        internal bool BothHands => Occupied && !Cart && !Heavy && Left == null && HandItems.Big(Right);

        // F puts what the right hand holds into the empty left one.
        internal bool CanPass => Loose && !Cart && Left == null && Right.OneHanded;

        internal void ServerPass(ulong expected)
        {
            if (IsServer && CanPass && Right.NetworkObject.NetworkObjectId == expected) leftId.Value = expected;
        }

        public override void OnNetworkSpawn()
        {
            foreach (var id in new[] { slot1, slot2, slot3, leftId }) id.OnValueChanged += Moved;
            active.OnValueChanged += Drawn;
            if (IsServer && (BuiltInPickaxe ?? GameServices.World == null)) slot1.Value = BuiltInTool;
            if (IsOwner)
            {
                Backpacks.Mine = this;
                LocalHands.Mine = this;
            }
            Sort();
        }

        private void Moved(ulong before, ulong now) => Sort();
        private void Drawn(byte before, byte now)
        {
            Sort();
            GetComponent<Pickaxe>().Stow();
        }

        // Which thing is in which hand follows from the slots, so every machine works it out by itself.
        private void Sort()
        {
            IHandItem right = null, left = null, tool = null;
            foreach (var item in carried)
            {
                int slot = SlotOf(item);
                if (item.NetworkObject.NetworkObjectId == leftId.Value) left = item;
                else if (slot < 0) right = item;
                else if (slot == active.Value) tool = item;
            }
            right ??= tool;
            if (Cart) right = null;
            bool changed = right != Right;
            Right = right;
            Left = left;
            // The pickaxe of a slot is drawn by the arms themselves.
            foreach (var item in carried) item.ShowInHand(item == left || item == right && !PickaxeOut);
            if (changed) GetComponent<Pickaxe>().Stow();
        }

        // ---------- the saved game, host only ----------

        // Everything this player has on them, and where.
        internal void ServerHolds(Dictionary<NetworkObject, SavedHold> into)
        {
            foreach (var item in carried)
            {
                int slot = SlotOf(item);
                into[item.NetworkObject] = item == Left ? SavedHold.Left : slot >= 0 ? SavedHold.Slot1 + slot : SavedHold.Right;
            }
            if (Pack) into[Pack.NetworkObject] = SavedHold.Back;
        }

        // Floor beside this player where the nth thing can lie, not behind a wall.
        internal Vector3 FloorBeside(int nth)
        {
            var from = ReleasePoint(transform.position + Vector3.up * .6f + Quaternion.Euler(0f, nth * 50f, 0f) * transform.forward * .7f, .6f);
            return Physics.Raycast(from, Vector3.down, out var ground, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                ? ground.point : new Vector3(from.x, transform.position.y, from.z);
        }

        // On the machine of this player: what the saved game put into the right hand, 0 = nothing (PlayerInteractor).
        internal ulong Given { get; set; }

        [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
        private void GivenRpc(ulong id) => Given = id;

        // Gives a thing back to where this player had it. False: there is something else now.
        internal bool ServerTakeBack(NetworkObject thing, SavedHold hold, bool drawn)
        {
            if (!IsServer || !IsSpawned || Cart || !thing || !thing.IsSpawned) return false;
            if (hold == SavedHold.Pocket)
            {
                if (!GetComponent<PlayerHealth>().StoreBandage(true)) return false;
                thing.Despawn();
                return true;
            }
            if (!thing.TryGetComponent<IHandItem>(out var item)) return false;
            switch (hold)
            {
                case SavedHold.Back:
                    if (!CanTakeBackpack || item is not Backpack) return false;
                    break;
                case SavedHold.Right:
                    if (Loose || item is Backpack && Pack) return false;
                    GivenRpc(thing.NetworkObjectId);
                    break;
                case SavedHold.Left:
                    if (leftId.Value != NoTool) return false;
                    leftId.Value = thing.NetworkObjectId;
                    break;
                case SavedHold.Slot1:
                case SavedHold.Slot2:
                case SavedHold.Slot3:
                    int i = hold - SavedHold.Slot1;
                    if (Slot(i).Value != NoTool || !item.IsTool || item is LooseItem { IsPickaxe: true } && HasPickaxe) return false;
                    Slot(i).Value = thing.NetworkObjectId;
                    if (drawn) active.Value = (byte)i;
                    break;
                default: return false;
            }
            switch (item)
            {
                case Backpack pack: pack.ServerGive(this, hold == SavedHold.Back); break;
                case LooseItem prop: prop.ServerGive(this); break;
                case NoiseLure lure: lure.ServerGive(this); break;
                case OreItem ore: ore.SetCarrier(this); break;
            }
            return true;
        }

        internal float ThrowTime { get; set; } = float.NegativeInfinity;
        internal bool ThrewLeft { get; set; }
        internal HeavyCrystal Heavy => Holding ? Held.Heavy : null;
        internal bool Dragging => Heavy && !Heavy.Paired;
        public Vector3 WorldGrip => transform.TransformPoint(0, 1.08f, GripDistance);

        // The thing calls these on every machine when it gets this player as its carrier, and when it leaves it.
        internal void Attach(IHandItem item)
        {
            if (!carried.Contains(item)) carried.Add(item);
            if (item is OreItem) ViewGrip = new Vector3(.24f, -.336f, .864f);
            Sort();
        }

        internal void Detach(IHandItem item)
        {
            if (!carried.Remove(item)) return;
            if (IsSpawned && IsServer)
            {
                ulong id = item.NetworkObject.NetworkObjectId;
                for (int i = 0; i < SlotCount; i++)
                    if (Slot(i).Value == id) Slot(i).Value = NoTool;
                if (leftId.Value == id) leftId.Value = NoTool;
            }
            Sort();
        }

        public override void OnNetworkDespawn()
        {
            foreach (var id in new[] { slot1, slot2, slot3, leftId }) id.OnValueChanged -= Moved;
            active.OnValueChanged -= Drawn;
            ServerReleaseCargo(true);
            carried.Clear();
            cart = null;
            Right = Left = null;
            Pack = null;
            if (ReferenceEquals(Backpacks.Mine, this)) Backpacks.Mine = null;
            if (ReferenceEquals(LocalHands.Mine, this)) LocalHands.Mine = null;
        }

        // all: the slots are emptied too (death, leaving the game). Otherwise only the hands open.
        // keepCash: money stays in the hand that holds it (going to bed).
        internal void ServerReleaseCargo(bool all = false, bool keepCash = false)
        {
            if (!IsServer || !NetworkManager || NetworkManager.ShutdownInProgress) return;
            if (Cart && Cart.IsSpawned) Cart.ServerLetGo();
            // It stays beside the body with everything in it, and somebody else can take it.
            if (all && Pack && Pack.IsSpawned) Pack.ServerRelease(PackSpot(-.45f), transform.eulerAngles.y);
            int nth = 0;
            foreach (var item in carried.ToArray())
            {
                if (!item.NetworkObject.IsSpawned || !all && SlotOf(item) >= 0 || keepCash && item is OreItem { Amount: > 0 }) continue;
                // Several things at once must not start inside one another.
                var at = ReleasePoint(WorldGrip + transform.right * (item == Left ? -.3f : 0f) + Vector3.up * (.22f * nth++), 1.08f);
                switch (item)
                {
                    case NoiseLure lure: lure.ReturnUnused(this); break;
                    case LooseItem { IsPaid: false } unpaid: unpaid.ServerPutBack(); break;
                    case LooseItem prop: prop.ServerRelease(at, transform.rotation, Vector3.zero); break;
                    case Backpack pack: pack.ServerRelease(PackSpot(.45f), transform.eulerAngles.y + 180f); break;
                    case OreItem ore when ore.Heavy: ore.Heavy.Leave(this, false); break;
                    case OreItem ore: ore.ServerRelease(at, transform.rotation, hover: false); break;
                }
            }
        }

        internal Vector3 ReleasePoint(Vector3 target, float height, float radius = OreRadius)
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

        // power 0-1 is how long the throw was wound up. Heavy things fly slower. The thing is in one of the two hands.
        internal void ServerThrow(IHandItem item, Transform eyes, Vector3 aim, float power)
        {
            if (!IsServer || item == null || item != Right && item != Left) return;
            power = Mathf.Clamp01(power);
            var way = Quaternion.LookRotation(aim);
            float height = Mathf.Min(eyes.localPosition.y, 1.5f);
            var side = way * Vector3.right * (item == Left ? -.22f : .12f);
            float Speed(float kg) => Mathf.Lerp(MinThrow, MaxThrow, power) / Mathf.Sqrt(1f + kg / ThrowKg);
            switch (item)
            {
                case OreItem ore when !ore.Heavy:
                {
                    float speed = Speed(ore.WeightKg);
                    ore.ServerRelease(ReleasePoint(eyes.position + side + aim * .75f, height), way * GripRotation, false);
                    ore.Throw(aim * speed + Vector3.up * (speed * .12f));
                    break;
                }
                case LooseItem prop:
                {
                    float speed = Speed(prop.Kg), radius = Mathf.Clamp(prop.Size.magnitude * .3f, .08f, OreRadius);
                    var point = ReleasePoint(eyes.position + side + aim * .75f, height, radius);
                    prop.ServerRelease(point, prop.IsPickaxe ? way : way * GripRotation, aim * speed + Vector3.up * (speed * .12f));
                    break;
                }
                case NoiseLure lure:
                    lure.Throw(this, eyes.position, ReleasePoint(eyes.position + side + aim * .7f, height, .16f), aim, power);
                    break;
            }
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
            if (!IsServer || Lure || Cart || !Loose) return;
            if (Heavy)
            {
                Heavy.Leave(this, true);
                return;
            }
            // Keep the release within arm's reach. The host owns the position and wall sweep.
            if (!Mathf.Approximately(Quaternion.Dot(view, view), 1f)
                || !((view * Vector3.forward).z >= 0f)
                || !(Mathf.Abs(grip.x) <= .8f && grip.y >= -1.1f && grip.y <= .2f && grip.z >= .5f && grip.z <= 1.5f)) return;
            var rotation = transform.rotation * view;
            var target = eyes.position + rotation * grip;
            float height = Mathf.Min(eyes.localPosition.y, 1.5f);
            // Held over the ore cart it goes into it, not against its side.
            if (Holding && CaveTest.CaveRig.IntoCart(eyes.position, rotation * Vector3.forward, target, Core.OreCatalog.RadiusOf(Held.WeightKg), out var inCart, out var along))
            {
                var ore = Held;
                ore.ServerRelease(inCart, rotation * GripRotation, hover: false);
                if (along != Vector3.zero) ore.Throw(along);
                return;
            }
            if (Prop) Prop.ServerRelease(ReleasePoint(target, height, Mathf.Clamp(Prop.Size.magnitude * .3f, .08f, OreRadius)),
                rotation * GripRotation, Vector3.zero);
            else Held.ServerRelease(ReleasePoint(target, height), rotation * GripRotation, hover: false);
        }
    }
}
