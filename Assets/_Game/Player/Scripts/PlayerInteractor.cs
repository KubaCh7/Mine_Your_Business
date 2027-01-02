using MineYourBusiness.Core;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // What the player's hands were asked to do in this frame.
    internal struct HandInput
    {
        public bool Use, UseTaken;      // E, and whether the world has its own use for E right now
        public bool Click;              // left button, just pressed
        public bool Grab, Grip;         // right button: just pressed, held down
        public bool Wind, WindTaken;    // Q held down, and whether the world has its own use for Q right now
        public bool Other, OtherHeld;   // F, the left hand: just pressed, held down
        public int Slot;                // 1-3, or 0
        public bool Pack;               // G, the backpack: just pressed
        public bool Pour;               // left button held down, for the backpack in the hands
    }

    [RequireComponent(typeof(PlayerCarry))]
    public sealed class PlayerInteractor : NetworkBehaviour
    {
        [SerializeField] private Transform eyes;
        [SerializeField] private MiningSettings settings;
        private PlayerCarry carry;
        private PlayerHealth health;
        private string prompt, key;
        private readonly RaycastHit[] hits = new RaycastHit[32];
        private PromptPlate plate;
        private SlotBar bar;
        private TermScreen barScreen;
        private const float WindSeconds = 1.2f, AskAgain = .25f;
        private float windStart = -1f, askAt;
        private bool wound, windLeft, pours;
        private float packHint = -1f;
        private bool hadPack;
        // For tests: the hand stays closed without the mouse button.
        internal bool GripLocked { get; set; }
        // How far a throw is wound up, 0-1.
        internal float Wind => windStart < 0f ? 0f : Mathf.Clamp01((Time.time - windStart) / WindSeconds);

        // While a fang is being pulled out its prompt is the only one (SpiderColony).
        internal static float QuietUntil { get; set; }

        private void Awake()
        {
            carry = GetComponent<PlayerCarry>();
            health = GetComponent<PlayerHealth>();
        }

        // Right button: hold a thing in the right hand, let go and it drops. Left button: use the tool.
        // F: the held thing goes to the left hand and stays there. Q: wind up a throw, with F down for the left hand.
        // 1, 2, 3: tool slots. E: levers, counters, the cashier. G: the backpack, from the back into the hands and back.
        internal void TickOwner(bool active, HandInput input)
        {
            Tick(active, input);
            // E belongs to the world in this frame.
            if (input.UseTaken && key == "E") prompt = null;
        }

        private void Tick(bool active, HandInput input)
        {
            prompt = null;
            key = "E";
            if (!IsSpawned || !IsOwner || !active)
            {
                windStart = -1f;
                wound = true;   // a key still held from a screen of the world does not start a throw
                if (pours && IsSpawned && IsOwner) PourRpc(pours = false);
                return;
            }
            if (input.Slot > 0) SlotRpc(input.Slot - 1);
            if (TickPack(input)) return;
            // The host may give a thing into the hand after the button was let go, so this asks until the hand is empty.
            // A thing out of a saved game stays in the hand until the button has been down once.
            if (input.Grip) carry.Given = 0;
            if (carry.Loose && !input.Grip && !GripLocked && carry.Given != CarriedId)
            {
                windStart = -1f;
                if (Time.time >= askAt)
                {
                    askAt = Time.time + AskAgain;
                    ReleaseRpc(CarriedId, eyes.localRotation, carry.ViewGrip, eyes.forward);
                }
                return;
            }
            if (carry.Cart)
            {
                windStart = -1f;
                key = "RMB";
                prompt = "Hold to push  " + carry.Cart.Load + (carry.Cart.Old && carry.Cart.Count > 0 ? "  /  LMB: Tip it out" : "");
                return;
            }
            if (input.Other && carry.CanPass) PassRpc(CarriedId);
            TickThrow(input.Wind, input.WindTaken, input.OtherHeld);
            if (carry.Lure && carry.Lure.Recalling) return;

            var target = Target(eyes.forward, out var spot, out var thing);
            if (!target && !thing && !carry.Loose && OreItem.Flying(eyes.position, eyes.forward, settings.reach, CatchBeside) is { } flying && Free(flying))
            {
                target = flying.NetworkObject;
                spot = flying;
            }
            if (carry.Holding && !carry.Heavy && target && target.TryGetComponent<Cart>(out var cart))
            {
                key = "RMB";
                prompt = cart.Count < cart.Room ? "Let go to load  " + cart.Load : cart.Old ? "Trolley is full" : "Cart is full";
                return;
            }
            if (carry.Holding && !carry.Heavy && carry.Held.Amount == 0 && target && target.TryGetComponent<Backpack>(out var bag))
            {
                key = "RMB";
                prompt = bag.Count < bag.Room ? "Let go to drop it in  " + bag.Load : "Backpack is full";
                return;
            }
            if (!carry.Loose && target && target.TryGetComponent<Backpack>(out bag))
            {
                bool free = !carry.Pack && carry.Left == null;
                key = free ? "G" : "RMB";
                prompt = free ? "Pick up backpack" + (bag.Count > 0 ? "  /  RMB: Take ore out  " + bag.Load : "") : bag.Count > 0 ? "Take ore out  " + bag.Load : null;
                if (input.Pack && free) PackRpc(target.NetworkObjectId, eyes.forward);
                else if (input.Pack && carry.Pack) PackRpc(0, eyes.forward);
                else if (input.Grab && bag.Count > 0) InteractRpc(target.NetworkObjectId, eyes.forward);
                return;
            }
            if (input.Pack && carry.Pack && !carry.Loose && carry.Left == null)
            {
                PackRpc(0, eyes.forward);
                return;
            }
            // Fresh from the hook: say once how it is used.
            if (carry.Pack && !hadPack) packHint = Time.time + PackHintSeconds;
            hadPack = carry.Pack;
            if (carry.Pack && !carry.Loose && !target && !thing && Time.time < packHint)
            {
                key = "G";
                prompt = "Take off backpack";
                return;
            }
            if (Cash && target && target.TryGetComponent<OreItem>(out var more) && more.Amount > 0 && more.CanGrab)
            {
                prompt = JoinText(Cash, more) + (carry.Loose ? "" : "  /  RMB: Pick up cash");
                if (input.Use) JoinRpc(Cash.NetworkObjectId, more.NetworkObjectId, eyes.forward);
                else if (input.Grab && !carry.Loose) InteractRpc(more.NetworkObjectId, eyes.forward);
                return;
            }
            if (Cash && spot is ICashReceiver { CashPrompt: not null } till)
            {
                prompt = till.CashPrompt;
                if (input.Use) CashRpc(Cash.NetworkObjectId, eyes.forward);
                return;
            }
            var ware = Ware;
            if (ware != null && spot is IGoodsReceiver receiver)
            {
                string offer = receiver.HandoverPrompt(ware);
                if (offer != null)
                {
                    prompt = offer;
                    if (input.Use) HandoverRpc(CarriedId, eyes.forward);
                    return;
                }
            }
            if (!carry.Loose && thing)
            {
                key = "RMB";
                prompt = "Pick up " + thing.nice;
                if (input.Grab) PickLooseRpc(thing.place, thing.index, eyes.forward);
                return;
            }
            if (!carry.Loose && target && Offer(target, spot, input)) return;
            if (!carry.Occupied) return;
            if (carry.Heavy)
            {
                key = "RMB";
                prompt = carry.Dragging ? "Hold to drag  1/2" : "Hold to carry  2/2";
                return;
            }
            if (ware is { IsPaid: false })
            {
                prompt = "Put back  (unpaid)";
                if (input.Use) PutBackRpc(CarriedId);
                return;
            }
            if (carry.Holding && CaveTest.CaveRig.IntoCart(eyes.position, eyes.forward, eyes.TransformPoint(carry.ViewGrip), OreCatalog.RadiusOf(carry.Held.WeightKg), out _, out _))
            {
                key = "RMB";
                prompt = "Let go to put it in the cart";
                return;
            }
            if (CarriesCash && spot == null && carry.Left is OreItem { Amount: > 0 } second)
            {
                prompt = JoinText(carry.Held, second) + "  /  Q: Throw";
                if (input.Use) JoinRpc(carry.Held.NetworkObjectId, second.NetworkObjectId, eyes.forward);
                return;
            }
            string pass = carry.CanPass ? "  /  F: Left hand" : "";
            if (carry.Holding || carry.Prop)
            {
                key = "Q";
                prompt = "Throw" + (carry.Prop && carry.Prop.IsPickaxe && carry.Loose ? carry.HasPickaxe ? "  /  You already have a pickaxe" : carry.HasFreeSlot ? "  /  1-3: Keep" : "  /  No free slot" : "") + pass;
                return;
            }
            string keep = !carry.Loose ? "" : carry.HasFreeSlot ? "  /  1-3: Keep" : "  /  No free slot";
            if (carry.HasDrink && !carry.Lure.Empty)
            {
                key = "LMB";
                prompt = "Drink  /  Q: Throw" + keep + pass;
                if (input.Click) DrinkRpc(carry.Lure.NetworkObjectId);
            }
            else
            {
                key = "Q";
                prompt = (carry.HasDrink ? "Throw glass" : "Throw rattle") + keep + pass;
            }
            if (carry.Lure.Cracked) prompt += "  (cracked)";
        }

        private const float PackHintSeconds = 8f;

        // With the backpack in both hands there is nothing else to do: G puts it on, Q sets it down, the left button
        // pours the ore out. It stays in the hands without the right button.
        private bool TickPack(HandInput input)
        {
            var pack = carry.HeldPack;
            bool pour = input.Pour && (pack ? pack.Count > 0 : carry.Cart && carry.Cart.Old && (input.Grip || GripLocked));
            if (pour != pours) PourRpc(pours = pour);
            if (!pack) return false;
            hadPack = true;
            packHint = -1f;
            windStart = -1f;
            bool down = input.Wind && !input.WindTaken && !wound;
            wound = input.Wind;
            key = "Q";
            prompt = "Put down  /  G: Put on" + PourHint(pack);
            if (down) SetPackDownRpc();
            else if (input.Pack) PackRpc(0, eyes.forward);
            return true;
        }

        private string PourHint(Backpack pack)
        {
            if (pack.Count == 0) return "";
            var cart = Cart.Before(transform.position, transform.forward);
            if (!cart) return "  /  LMB: Pour out  " + pack.Load;
            string name = cart.Old ? "trolley" : "cart";
            return cart.Count < cart.Room ? "  /  LMB: Pour into the " + name + "  " + pack.Load : "  /  The " + name + " is full";
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void PackRpc(ulong onFloor, Vector3 direction)
        {
            if (!HandsFree) return;
            Backpack bag = null;
            if (onFloor != 0)
            {
                if (!Mathf.Approximately(direction.sqrMagnitude, 1f) || Vector3.Dot(direction, transform.forward) < 0f) return;
                var target = Target(direction, out _);
                if (!target || target.NetworkObjectId != onFloor || !target.TryGetComponent(out bag)) return;
            }
            carry.ServerSwapPack(bag);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void SetPackDownRpc()
        {
            if (HandsFree) carry.ServerSetPackDown();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void PourRpc(bool on)
        {
            if (carry.HeldPack) carry.HeldPack.ServerPour(on && HandsFree);
            else if (carry.Cart) carry.Cart.ServerTip(on && HandsFree);
        }

        // What the thing under the crosshair offers to a hand that holds nothing. A tool from a slot may stay out.
        private bool Offer(NetworkObject target, IInteractable spot, HandInput input)
        {
            if (spot is IInteractPrompt custom)
            {
                prompt = custom.InteractPrompt;
                if (input.Use && prompt != null) InteractRpc(target.NetworkObjectId, eyes.forward);
                return prompt != null;
            }
            if (target.TryGetComponent<Cart>(out var cart))
            {
                if (cart.IsCarried) return false;
                bool takesOut = cart.TakesOut(spot);
                if (!takesOut && carry.Left != null)
                {
                    key = "F + Q";
                    prompt = "Throw  /  Both hands needed";
                    return true;
                }
                key = "RMB";
                prompt = (takesOut ? "Take out  " : "Push " + cart.Called + "  ") + cart.Load;
                if (input.Grab) InteractRpc(target.NetworkObjectId, eyes.forward);
                return true;
            }
            if (target.TryGetComponent<LooseItem>(out var prop))
            {
                if (prop.IsCarried) return false;
                key = "RMB";
                prompt = (prop.IsStored ? "Take " : "Pick up ") + prop.Called;
                if (input.Grab) InteractRpc(target.NetworkObjectId, eyes.forward);
                return true;
            }
            bool isOre = target.TryGetComponent<OreItem>(out var ore);
            bool join = isOre && ore.Heavy && ore.IsCarried && !ore.Heavy.Paired;
            if (isOre && !ore.CanGrab && !join) return false;
            if (isOre && ore.Heavy && carry.Left != null)
            {
                key = "F + Q";
                prompt = "Throw  /  Both hands needed";
                return true;
            }
            var item = target.GetComponent<NoiseLure>();
            if (item && !item.Available) return false;
            bool take = isOre || item;
            key = take ? "RMB" : "E";
            if (item && item.IsBandage && item.IsPaid)
            {
                int count = health.Bandages;
                bool full = count >= 3, busy = health.HandsTaken;
                prompt = full ? "No room  3/3" : busy ? "Empty your hands to take it" : "Bandage  " + count + "/3";
                if (input.Grab && !full && !busy) InteractRpc(target.NetworkObjectId, eyes.forward);
                return true;
            }
            prompt = item && item.IsBandage ? "Take bandage" :
                item && item.Empty ? "Pick up glass" :
                item && item.Spilled ? "Pick up and snap" :
                item && item.ItemKind == NoiseLure.Kind.Whisky ? "Pick up whisky" :
                item && item.Mix != 0 ? "Pick up ???" :
                item && item.IsShot ? "Pick up vodka" :
                item && item.IsDrink ? "Pick up beer" : item ? "Take rattle" :
                join ? "Help carry" : isOre && ore.Heavy ? "Drag  0/2" : isOre ? (ore.Amount > 0 ? "Pick up cash" : "Pick up ore") : "Use";
            if (take ? input.Grab : input.Use) InteractRpc(target.NetworkObjectId, eyes.forward);
            return true;
        }

        private ulong CarriedId => carry.Cart ? carry.Cart.NetworkObjectId : IdOf(carry.Right);
        private static ulong IdOf(IHandItem item) => item == null ? 0 : item.NetworkObject.NetworkObjectId;

        // Goods of the shop in the right hand: a bottle, a bandage, or a pickaxe that has no slot yet.
        private IGoods Ware => carry.Lure ? carry.Lure : carry.Prop && carry.Prop.IsPickaxe && carry.Loose ? carry.Prop : null;

        // A tool in the slot that is drawn can be thrown as well. That is how a pickaxe leaves its slot.
        private static bool CanThrow(IHandItem item) => item switch
        {
            OreItem ore => !ore.Heavy,
            NoiseLure lure => lure.IsPaid && !lure.Recalling,
            LooseItem prop => prop.IsPaid,
            Backpack => false,
            _ => item != null
        };

        // A short press of Q must not cost anybody the pickaxe.
        private const float PickaxeWind = .4f;
        private static bool TooShort(IHandItem item, float power) => item is LooseItem { IsPickaxe: true } && !(power >= PickaxeWind);

        private void TickThrow(bool down, bool taken, bool other)
        {
            if (taken)
            {
                // Whatever was wound up is called off, and the key has to be pressed again.
                windStart = -1f;
                wound = true;
                return;
            }
            bool start = down && !wound;
            wound = down;
            if (start) windLeft = other;
            var item = windLeft ? carry.Left : carry.Right;
            if (!CanThrow(item)) windStart = -1f;
            else if (start) windStart = Time.time;
            else if (!down && windStart >= 0f)
            {
                if (!TooShort(item, Wind))
                {
                    ThrowRpc(IdOf(item), eyes.forward, Wind);
                    carry.ThrowTime = Time.time;
                    carry.ThrewLeft = windLeft;
                }
                windStart = -1f;
            }
        }

        // For the arms: the left one is pulled back.
        internal bool WindsLeft => windLeft && windStart >= 0f;

        private RaycastHit Nearest(int count)
        {
            RaycastHit hit = default;
            for (int i = 0; i < count; i++)
            {
                if (hits[i].collider is CharacterController || hits[i].collider.transform.IsChildOf(transform)) continue;
                if (hits[i].collider.isTrigger && !hits[i].collider.GetComponent<HeavyCrystal>() &&
                    !hits[i].collider.GetComponent<NoiseLure>()) continue;
                if (!hit.collider || hits[i].distance < hit.distance) hit = hits[i];
            }
            return hit;
        }

        // What the crosshair is on: a thing of the network, or a loose thing of the world that nobody has touched yet.
        private NetworkObject Target(Vector3 direction, out IInteractable spot) => Target(direction, out spot, out _);

        private NetworkObject Target(Vector3 direction, out IInteractable spot, out CaveTest.Loose thing)
        {
            spot = null;
            thing = null;
            var origin = eyes.position;
            int count = Physics.SphereCastNonAlloc(origin, .095f, direction, hits, settings.reach,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            if (count == hits.Length) return null;
            var hit = Nearest(count);
            // The wide aim touches a counter before the thin stack of cash on it, and a shelf before the thing below.
            // Whatever lies exactly under the crosshair wins then.
            var exact = Nearest(Physics.RaycastNonAlloc(origin, direction, hits, settings.reach,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide));
            if (exact.collider && (exact.collider.GetComponent<CaveTest.Loose>() ||
                exact.collider.GetComponentInParent<IInteractable>() is { } aimed &&
                (aimed is OreItem or NoiseLure or LooseItem || !hit.collider || hit.collider.GetComponentInParent<IInteractable>() == null))) hit = exact;
            // While money is owed, a player who points at the counter wants to pay, even if the wide aim touches a bottle on it.
            bool pays = exact.collider && hit.collider && exact.collider.GetComponentInParent<IInteractable>() is ICashReceiver { CashPrompt: not null } &&
                        hit.collider.GetComponentInParent<IInteractable>() is IGoods;
            if (pays) hit = exact;
            if (!hit.collider) return null;
            var loose = hit.collider.GetComponent<CaveTest.Loose>();
            if (loose && (loose.taken || loose.Gone || !LooseKeeper.Current)) loose = null;
            var target = loose ? null : hit.collider.GetComponentInParent<NetworkObject>();
            // One network object can have several spots, e.g. a shop with a counter and shelves.
            var found = loose ? null : hit.collider.GetComponentInParent<IInteractable>();
            if (!loose && (!target || !target.IsSpawned || found == null)) return null;
            if (pays)
            {
                spot = found;
                return target;
            }
            // Do not let the forgiving aim radius reach around a wall.
            var offset = hit.collider.bounds.center - origin;
            count = Physics.RaycastNonAlloc(origin, offset.normalized, hits, offset.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == hits.Length) return null;
            for (int i = 0; i < count; i++)
            {
                var obstacle = hits[i].collider;
                if (obstacle is CharacterController) continue;
                if (obstacle.transform.IsChildOf(transform)) continue;
                if (loose ? obstacle.GetComponent<CaveTest.Loose>() != loose :
                    obstacle.GetComponentInParent<NetworkObject>() != target) return null;
            }
            thing = loose;
            spot = found;
            return target;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void InteractRpc(ulong expectedId, Vector3 direction)
        {
            if (!health.IsAlive || health.Busy || health.Drinking) return;
            if (carry.Loose || !Mathf.Approximately(direction.sqrMagnitude, 1f)
                || Vector3.Dot(direction, transform.forward) < 0f) return;
            var target = Target(direction, out var spot);
            if (target && target.NetworkObjectId == expectedId)
            {
                spot.ServerInteract(OwnerClientId);
                return;
            }
            // An ore in the air is already somewhere else here than on the machine of the player who reached for it.
            if (NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(expectedId, out var moving) && moving.TryGetComponent<OreItem>(out var ore) &&
                ore.CaughtLate(eyes.position, direction, settings.reach, CatchLate) && Free(ore)) ore.ServerInteract(OwnerClientId);
        }

        private const float CatchBeside = .35f, CatchLate = 1.5f;   // metres beside the aim: for the player, and for the host

        // No wall between the eyes and this ore.
        private bool Free(OreItem ore)
        {
            var way = ore.GetComponent<Collider>().bounds.center - eyes.position;
            int count = Physics.RaycastNonAlloc(eyes.position, way.normalized, hits, way.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == hits.Length) return false;
            for (int i = 0; i < count; i++)
                if (hits[i].collider is not CharacterController && !hits[i].collider.transform.IsChildOf(transform) &&
                    !hits[i].collider.GetComponentInParent<OreItem>()) return false;
            return true;
        }

        // A thing of the world that is not on the network yet. Every machine knows it by its number.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void PickLooseRpc(byte place, int index, Vector3 direction)
        {
            if (!HandsFree || carry.Loose || !LooseKeeper.Current || !Mathf.Approximately(direction.sqrMagnitude, 1f)
                || Vector3.Dot(direction, transform.forward) < 0f) return;
            var target = Target(direction, out _, out var thing);
            // It may have started to move here before the player has heard of it.
            var item = thing ? thing.place == place && thing.index == index ? LooseKeeper.Current.Adopt(thing) : null :
                target && target.TryGetComponent<LooseItem>(out var there) && there == LooseKeeper.Current.FindItem(place, index) ? there : null;
            if (item) item.ServerInteract(OwnerClientId);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void PassRpc(ulong expectedId)
        {
            if (HandsFree) carry.ServerPass(expectedId);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void HandoverRpc(ulong expectedId, Vector3 direction)
        {
            var ware = Ware;
            if (ware == null || CarriedId != expectedId || carry.Lure && carry.Lure.Recalling ||
                !health.IsAlive || health.Busy || health.Drinking ||
                !Mathf.Approximately(direction.sqrMagnitude, 1f) || Vector3.Dot(direction, transform.forward) < 0f) return;
            Target(direction, out var spot);
            if (spot is IGoodsReceiver receiver && receiver.HandoverPrompt(ware) != null)
                receiver.ServerHandover(OwnerClientId, ware);
        }

        // Owner, every frame in bed: money sleeps in the hand and stays there in the morning without the button, until
        // the button has been down once.
        internal void KeepCash()
        {
            if (CarriesCash) carry.Given = CarriedId;
        }

        private bool CarriesCash => carry.Holding && carry.Held.Amount > 0;
        // Money in either hand can be paid in.
        private OreItem Cash => CarriesCash ? carry.Held : carry.Left is OreItem { Amount: > 0 } stack ? stack : null;

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void CashRpc(ulong expectedId, Vector3 direction)
        {
            if (Cash && Cash.NetworkObjectId == expectedId && HandsFree) ServerPayIn(Cash, direction);
        }

        private static string JoinText(OreItem one, OreItem two) =>
            "Join cash  $" + one.Amount + " + $" + two.Amount + " = $" + ((long)one.Amount + two.Amount);

        // The stack in the hand takes another one: the one in the other hand, or the one that lies under the crosshair.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void JoinRpc(ulong intoId, ulong otherId, Vector3 direction)
        {
            var into = Cash;
            if (!HandsFree || health.InBed || carry.Cart || !into || into.NetworkObjectId != intoId) return;
            if (carry.Left is OreItem second && second != into && second.NetworkObjectId == otherId)
            {
                into.ServerJoin(second);
                return;
            }
            if (!Mathf.Approximately(direction.sqrMagnitude, 1f) || Vector3.Dot(direction, transform.forward) < 0f) return;
            var target = Target(direction, out _);
            if (target && target.NetworkObjectId == otherId && target.TryGetComponent<OreItem>(out var lying) && lying.CanGrab) into.ServerJoin(lying);
        }

        // Gives the carried stack to the counter or the cashier the player looks at.
        private bool ServerPayIn(OreItem stack, Vector3 direction)
        {
            if (!Mathf.Approximately(direction.sqrMagnitude, 1f) || Vector3.Dot(direction, transform.forward) < 0f) return false;
            Target(direction, out var spot);
            if (spot is not ICashReceiver { CashPrompt: not null } till) return false;
            till.ServerTakeCash(stack);
            return true;
        }

        // Puts the carried ore or cash into the cart the player looks at, or the ore into the backpack on the floor.
        private bool ServerFill(Vector3 direction)
        {
            if (carry.Heavy || !Mathf.Approximately(direction.sqrMagnitude, 1f) || Vector3.Dot(direction, transform.forward) < 0f) return false;
            var target = Target(direction, out _);
            return target && (target.TryGetComponent<Cart>(out var cart) && cart.ServerLoad(carry.Held) ||
                target.TryGetComponent<Backpack>(out var bag) && bag.ServerLoad(carry.Held));
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void PutBackRpc(ulong expectedId)
        {
            if (CarriedId == expectedId && Ware is { IsPaid: false } ware) ware.ServerPutBack();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void DrinkRpc(ulong expectedId)
        {
            if (!carry.HasDrink || carry.Lure.NetworkObjectId != expectedId || !HandsFree || carry.Lure.Recalling) return;
            carry.Lure.Drink(carry);
        }

        private bool HandsFree => health.IsAlive && !health.Busy && !health.Drinking;

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void SlotRpc(int slot)
        {
            if (HandsFree) carry.ServerSlot(slot);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void ThrowRpc(ulong expectedId, Vector3 direction, float power)
        {
            var item = expectedId == 0 || carry.Cart ? null : expectedId == CarriedId ? carry.Right : expectedId == IdOf(carry.Left) ? carry.Left : null;
            if (!CanThrow(item) || !HandsFree || float.IsNaN(power) || TooShort(item, power) ||
                !Mathf.Approximately(direction.sqrMagnitude, 1) || Vector3.Dot(transform.forward, direction) < -.05f) return;
            carry.ServerThrow(item, eyes, direction, power);
        }

        // The button was let go. Over a counter or a rack the thing is handed over, elsewhere it drops.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void ReleaseRpc(ulong expectedId, Quaternion view, Vector3 grip, Vector3 direction)
        {
            // In bed the hands hold only money. The button may have been let go just before this player heard of the bed.
            if (!carry.Loose || CarriedId != expectedId || health.InBed) return;
            if (carry.Cart)
            {
                carry.Cart.ServerLetGo();
                return;
            }
            var ware = Ware;
            if (ware == null)
            {
                if (carry.Holding && (CarriesCash && ServerPayIn(carry.Held, direction) || ServerFill(direction))) return;
                carry.ServerDrop(eyes, view, grip);
                return;
            }
            if (carry.Lure && carry.Lure.Recalling || health.Drinking) return;
            if (Mathf.Approximately(direction.sqrMagnitude, 1f) && Vector3.Dot(direction, transform.forward) >= 0f)
            {
                Target(direction, out var spot);
                if (spot is IGoodsReceiver receiver && receiver.HandoverPrompt(ware) != null)
                {
                    receiver.ServerHandover(OwnerClientId, ware);
                    return;
                }
            }
            if (!ware.IsPaid) ware.ServerPutBack();
            else if (carry.Lure) carry.DropLure(eyes, view);
            else carry.ServerDrop(eyes, view, grip);
        }

        private void LateUpdate()
        {
            bool show = IsSpawned && IsOwner && health.IsAlive && !health.Busy && !health.Examining &&
                GameServices.LocalBody is { InputLocked: false };
            if (barScreen == null)
            {
                if (!show) return;
                bar = new SlotBar();
                barScreen = new TermScreen(bar, TextAnchor.LowerCenter);
            }
            barScreen.Move(TextAnchor.LowerCenter, 0, Core.Hud.Thin ? 9 : 10);
            if (show)
            {
                for (int i = 0; i < PlayerCarry.SlotCount; i++)
                {
                    bar.Names[i] = carry.IsBuiltIn(i) ? "PICKAXE" : carry.InSlot(i)?.ShortName;
                    string button = SlotKey(i);
                    bar.Keys[i] = button.Length == 1 ? button : (i + 1).ToString();
                }
                string left = carry.Left?.ShortName;
                bar.Left = !Core.Hud.Thin && left is { Length: > SlotBar.Longest } ? left[..SlotBar.Longest] : left;
                string f = Chosen("F");
                bar.LeftKey = f.Length == 1 ? f : "L";
            }
            bar.Active = carry.ActiveSlot;
            barScreen.Open = show;
            barScreen.Tick();
        }

        private void OnGUI()
        {
            if (!Core.Hud.Hidden) barScreen?.Draw();
            if (!IsSpawned || !IsOwner || Core.Hud.Hidden || Event.current.type != EventType.Repaint || !health.IsAlive) return;
            if ((prompt == null || Time.time < QuietUntil) && windStart < 0f) return;
            plate ??= new PromptPlate();
            float top = Screen.height * .63f;
            if (windStart >= 0f) plate.Meter(Wind, top);
            else plate.Draw(Chosen(key), Named(prompt), top);
        }

        private static string Named(string text) => text.Replace("  F: ", "  " + Chosen("F") + ": ").Replace("  Q: ", "  " + Chosen("Q") + ": ").Replace("  G: ", "  " + Chosen("G") + ": ").Replace("1-3: ", Slots + ": ");

        // The name of the key the player chose for E, F, G or Q in the settings.
        private static string Chosen(string button) =>
            button == "F + Q" ? Chosen("F") + " + " + Chosen("Q") :
            button == "E" ? CaveTest.Binds.Name(UnityEngine.InputSystem.Key.E) :
            button == "F" ? CaveTest.Binds.Name(UnityEngine.InputSystem.Key.F) :
            button == "G" ? CaveTest.Binds.Name(UnityEngine.InputSystem.Key.G) :
            button == "Q" ? CaveTest.Binds.Name(UnityEngine.InputSystem.Key.Q) : button;

        // The three slot keys: "1-3", or their names one after another once the player has changed them.
        private static string Slots
        {
            get
            {
                string a = SlotKey(0), b = SlotKey(1), c = SlotKey(2);
                return a == "1" && b == "2" && c == "3" ? "1-3" : a + "/" + b + "/" + c;
            }
        }

        private static string SlotKey(int i) => CaveTest.Binds.Name(UnityEngine.InputSystem.Key.Digit1 + i);

        public override void OnNetworkDespawn()
        {
            barScreen?.Free();
            barScreen = null;
            windStart = -1f;
        }

        public override void OnDestroy()
        {
            plate?.Free();
            barScreen?.Free();
            base.OnDestroy();
        }
    }
}
