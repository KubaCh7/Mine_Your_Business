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
        public int Slot;                // 1-3, or 0
    }

    [RequireComponent(typeof(PlayerCarry))]
    public sealed class PlayerInteractor : NetworkBehaviour
    {
        [SerializeField] private Transform eyes;
        [SerializeField] private MiningSettings settings;
        private PlayerCarry carry;
        private PlayerHealth health;
        private string prompt, key;
        private readonly RaycastHit[] hits = new RaycastHit[8];
        private PromptPlate plate;
        private SlotBar bar;
        private TermScreen barScreen;
        private const float WindSeconds = 1.2f, AskAgain = .25f;
        private float windStart = -1f, askAt;
        private bool wound;
        // For tests: the hand stays closed without the mouse button.
        internal bool GripLocked { get; set; }
        // How far a throw is wound up, 0-1.
        internal float Wind => windStart < 0f ? 0f : Mathf.Clamp01((Time.time - windStart) / WindSeconds);

        private void Awake()
        {
            carry = GetComponent<PlayerCarry>();
            health = GetComponent<PlayerHealth>();
        }

        // Right button: hold a thing in the hand, let go and it drops. Left button: use the tool. Q: wind up a throw.
        // 1, 2, 3: tool slots. E: levers, counters, the cashier.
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
                return;
            }
            if (input.Slot > 0) SlotRpc(input.Slot - 1);
            // The host may give a thing into the hand after the button was let go, so this asks until the hand is empty.
            if (carry.Loose && !input.Grip && !GripLocked)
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
                prompt = "Hold to push  " + carry.Cart.Load;
                return;
            }
            TickThrow(input.Wind, input.WindTaken);
            if (carry.Lure && carry.Lure.Recalling) return;

            var target = Target(eyes.forward, out var spot);
            if (carry.Holding && !carry.Heavy && target && target.TryGetComponent<Cart>(out var cart))
            {
                key = "RMB";
                prompt = cart.Count < Cart.Room ? "Let go to load  " + cart.Load : "Cart is full";
                return;
            }
            if (CarriesCash && spot is ICashReceiver { CashPrompt: not null } till)
            {
                prompt = till.CashPrompt;
                if (input.Use) CashRpc(carry.Held.NetworkObjectId, eyes.forward);
                return;
            }
            if (carry.Lure && spot is IGoodsReceiver receiver)
            {
                string offer = receiver.HandoverPrompt(carry.Lure);
                if (offer != null)
                {
                    prompt = offer;
                    if (input.Use) HandoverRpc(carry.Lure.NetworkObjectId, eyes.forward);
                    return;
                }
            }
            if (!carry.Loose && target && Offer(target, spot, input)) return;
            if (!carry.Occupied) return;
            if (carry.Holding)
            {
                key = carry.Heavy ? "RMB" : "Q";
                prompt = carry.Heavy ? (carry.Dragging ? "Hold to drag  1/2" : "Hold to carry  2/2") : "Throw";
                return;
            }
            if (!carry.Lure.IsPaid)
            {
                prompt = "Put back  (unpaid)";
                if (input.Use) PutBackRpc(carry.Lure.NetworkObjectId);
                return;
            }
            string keep = !carry.Loose ? "" : carry.HasFreeSlot ? "  /  1-3: Keep" : "  /  No free slot";
            if (carry.HasDrink && !carry.Lure.Empty)
            {
                key = "LMB";
                prompt = "Drink  /  Q: Throw" + keep;
                if (input.Click) DrinkRpc(carry.Lure.NetworkObjectId);
            }
            else
            {
                key = "Q";
                prompt = (carry.HasDrink ? "Throw glass" : "Throw rattle") + keep;
            }
            if (carry.Lure.Cracked) prompt += "  (cracked)";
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
                key = "RMB";
                prompt = (cart.TakesOut(spot) ? "Take out  " : "Push cart  ") + cart.Load;
                if (input.Grab) InteractRpc(target.NetworkObjectId, eyes.forward);
                return true;
            }
            bool isOre = target.TryGetComponent<OreItem>(out var ore);
            bool join = isOre && ore.Heavy && ore.IsCarried && !ore.Heavy.Paired;
            if (isOre && !ore.CanPickUp && !join) return false;
            var item = target.GetComponent<NoiseLure>();
            if (item && !item.Available) return false;
            bool take = isOre || item;
            key = take ? "RMB" : "E";
            if (item && item.IsBandage && item.IsPaid)
            {
                int count = health.Bandages;
                prompt = count >= 3 ? "No room  3/3" : "Bandage  " + count + "/3";
                if (input.Grab && count < 3) InteractRpc(target.NetworkObjectId, eyes.forward);
                return true;
            }
            if (item && item.IsPickaxe && item.IsPaid && (carry.HasPickaxe || !carry.HasFreeSlot))
            {
                prompt = carry.HasPickaxe ? "You already have a pickaxe" : "No free slot";
                return true;
            }
            prompt = item && item.IsPickaxe ? "Take pickaxe" :
                item && item.IsBandage ? "Take bandage" :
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

        private ulong CarriedId => carry.Holding ? carry.Held.NetworkObjectId : carry.Lure ? carry.Lure.NetworkObjectId :
            carry.Cart ? carry.Cart.NetworkObjectId : 0;
        private bool CanThrow => carry.Holding ? !carry.Heavy : carry.Lure ? carry.Lure.IsPaid && !carry.Lure.Recalling : carry.PickaxeOut;
        // A short press of Q must not cost anybody the pickaxe.
        private const float PickaxeWind = .4f;

        private void TickThrow(bool down, bool taken)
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
            if (!CanThrow) windStart = -1f;
            else if (start) windStart = Time.time;
            else if (!down && windStart >= 0f)
            {
                if (carry.Occupied || Wind >= PickaxeWind)
                {
                    ThrowRpc(CarriedId, eyes.forward, Wind);
                    carry.ThrowTime = Time.time;
                }
                windStart = -1f;
            }
        }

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

        private NetworkObject Target(Vector3 direction, out IInteractable spot)
        {
            spot = null;
            var origin = eyes.position;
            int count = Physics.SphereCastNonAlloc(origin, .095f, direction, hits, settings.reach,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            if (count == hits.Length) return null;
            var hit = Nearest(count);
            // The wide aim touches a counter before the thin stack of cash on it, and a shelf before the thing below.
            // Whatever lies exactly under the crosshair wins then.
            var exact = Nearest(Physics.RaycastNonAlloc(origin, direction, hits, settings.reach,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide));
            if (exact.collider && exact.collider.GetComponentInParent<IInteractable>() is { } aimed &&
                (aimed is OreItem or NoiseLure || !hit.collider || hit.collider.GetComponentInParent<IInteractable>() == null)) hit = exact;
            if (!hit.collider) return null;
            var target = hit.collider.GetComponentInParent<NetworkObject>();
            // One network object can have several spots, e.g. a shop with a counter and shelves.
            var found = hit.collider.GetComponentInParent<IInteractable>();
            if (!target || !target.IsSpawned || found == null) return null;
            // Do not let the forgiving aim radius reach around a wall.
            var offset = hit.collider.bounds.center - origin;
            count = Physics.RaycastNonAlloc(origin, offset.normalized, hits, offset.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == hits.Length) return null;
            for (int i = 0; i < count; i++)
            {
                var obstacle = hits[i].collider;
                if (obstacle is CharacterController) continue;
                if (!obstacle.transform.IsChildOf(transform) &&
                    obstacle.GetComponentInParent<NetworkObject>() != target) return null;
            }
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
            if (target && target.NetworkObjectId == expectedId) spot.ServerInteract(OwnerClientId);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void HandoverRpc(ulong expectedId, Vector3 direction)
        {
            if (!carry.Lure || carry.Lure.NetworkObjectId != expectedId || carry.Lure.Recalling ||
                !health.IsAlive || health.Busy || health.Drinking ||
                !Mathf.Approximately(direction.sqrMagnitude, 1f) || Vector3.Dot(direction, transform.forward) < 0f) return;
            Target(direction, out var spot);
            if (spot is IGoodsReceiver receiver && receiver.HandoverPrompt(carry.Lure) != null)
                receiver.ServerHandover(OwnerClientId, carry.Lure);
        }

        private bool CarriesCash => carry.Holding && carry.Held.Amount > 0;

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void CashRpc(ulong expectedId, Vector3 direction)
        {
            if (CarriesCash && carry.Held.NetworkObjectId == expectedId && HandsFree) ServerPayIn(direction);
        }

        // Gives the carried stack to the counter or the cashier the player looks at.
        private bool ServerPayIn(Vector3 direction)
        {
            if (!Mathf.Approximately(direction.sqrMagnitude, 1f) || Vector3.Dot(direction, transform.forward) < 0f) return false;
            Target(direction, out var spot);
            if (spot is not ICashReceiver { CashPrompt: not null } till) return false;
            till.ServerTakeCash(carry.Held);
            return true;
        }

        // Puts the carried ore or cash into the cart the player looks at.
        private bool ServerFill(Vector3 direction)
        {
            if (carry.Heavy || !Mathf.Approximately(direction.sqrMagnitude, 1f) || Vector3.Dot(direction, transform.forward) < 0f) return false;
            var target = Target(direction, out _);
            return target && target.TryGetComponent<Cart>(out var cart) && cart.ServerLoad(carry.Held);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void PutBackRpc(ulong expectedId)
        {
            if (carry.Lure && carry.Lure.NetworkObjectId == expectedId && !carry.Lure.IsPaid) carry.Lure.ServerPutBack();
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
            if (CarriedId != expectedId || !CanThrow || !carry.Occupied && !(power >= PickaxeWind) || !HandsFree || float.IsNaN(power) ||
                !Mathf.Approximately(direction.sqrMagnitude, 1) || Vector3.Dot(transform.forward, direction) < -.05f) return;
            carry.ServerThrow(eyes, direction, power);
        }

        // The button was let go. Over a counter or a rack the thing is handed over, elsewhere it drops.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void ReleaseRpc(ulong expectedId, Quaternion view, Vector3 grip, Vector3 direction)
        {
            if (!carry.Loose || CarriedId != expectedId) return;
            if (carry.Cart)
            {
                carry.Cart.ServerLetGo();
                return;
            }
            if (carry.Holding)
            {
                if (CarriesCash && ServerPayIn(direction) || ServerFill(direction)) return;
                carry.ServerDrop(eyes, view, grip);
                return;
            }
            if (carry.Lure.Recalling || health.Drinking) return;
            if (Mathf.Approximately(direction.sqrMagnitude, 1f) && Vector3.Dot(direction, transform.forward) >= 0f)
            {
                Target(direction, out var spot);
                if (spot is IGoodsReceiver receiver && receiver.HandoverPrompt(carry.Lure) != null)
                {
                    receiver.ServerHandover(OwnerClientId, carry.Lure);
                    return;
                }
            }
            if (!carry.Lure.IsPaid) carry.Lure.ServerPutBack();
            else carry.DropLure(eyes, view);
        }

        private void LateUpdate()
        {
            bool show = IsSpawned && IsOwner && health.IsAlive && !health.Busy && !health.Examining &&
                GameServices.LocalBody is { InputLocked: false };
            if (barScreen == null)
            {
                if (!show) return;
                bar = new SlotBar();
                barScreen = new TermScreen(bar, TextAnchor.LowerCenter, 0, 10);
            }
            if (show)
                for (int i = 0; i < PlayerCarry.SlotCount; i++)
                {
                    bar.Names[i] = carry.InSlot(i, out var item) ? "PICKAXE" : item ? item.ShortName : null;
                    string button = SlotKey(i);
                    bar.Keys[i] = button.Length == 1 ? button : (i + 1).ToString();
                }
            bar.Active = carry.ActiveSlot;
            barScreen.Open = show;
            barScreen.Tick();
        }

        private void OnGUI()
        {
            if (!Core.Hud.Hidden) barScreen?.Draw();
            if (!IsSpawned || !IsOwner || Core.Hud.Hidden || Event.current.type != EventType.Repaint || !health.IsAlive) return;
            if (prompt == null && windStart < 0f) return;
            plate ??= new PromptPlate();
            float top = Screen.height * .63f;
            if (windStart >= 0f) plate.Meter(Wind, top);
            else plate.Draw(Chosen(key), prompt.Replace("Q: ", Chosen("Q") + ": ").Replace("1-3: ", Slots + ": "), top);
        }

        // The name of the key the player chose for E or Q in the settings.
        private static string Chosen(string button) =>
            button == "E" ? CaveTest.Binds.Name(UnityEngine.InputSystem.Key.E) :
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
