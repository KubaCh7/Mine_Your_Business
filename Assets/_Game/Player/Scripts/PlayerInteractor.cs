using MineYourBusiness.Core;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Player
{
    [RequireComponent(typeof(PlayerCarry))]
    public sealed class PlayerInteractor : NetworkBehaviour
    {
        [SerializeField] private Transform eyes;
        [SerializeField] private MiningSettings settings;
        private PlayerCarry carry;
        private string prompt;
        private bool useKey;
        private readonly RaycastHit[] hits = new RaycastHit[8];
        private GUIStyle label;

        private void Awake() => carry = GetComponent<PlayerCarry>();

        // useTaken: E belongs to the world in this frame. Only the hint for the mouse button stays then.
        public void TickOwner(bool active, bool pressed, bool toss, bool useTaken = false)
        {
            Tick(active, pressed, toss);
            if (useTaken && (useKey || !carry.Lure)) prompt = null;
        }

        private void Tick(bool active, bool pressed, bool toss)
        {
            prompt = null;
            useKey = false;
            if (!IsSpawned || !IsOwner || !active) return;
            if (carry.Lure && TickGoods(pressed)) return;
            if (carry.HasDrink)
            {
                if (carry.Lure.Recalling) return;
                prompt = (carry.Lure.Empty ? "Throw glass" : "Drink") + "   \u00b7   [E] Drop";
                if (carry.Lure.Cracked) prompt += "   (cracked)";
                if (pressed) UseDrinkRpc(carry.Lure.NetworkObjectId, true, eyes.localRotation);
                else if (toss && carry.Lure.Empty) ThrowRpc(carry.Lure.NetworkObjectId, eyes.forward);
                else if (toss) UseDrinkRpc(carry.Lure.NetworkObjectId, false, eyes.localRotation);
                return;
            }
            if (carry.Lure)
            {
                prompt = "Throw rattle";
                if (toss) ThrowRpc(carry.Lure.NetworkObjectId, eyes.forward);
                return;
            }
            if (carry.Holding)
            {
                prompt = carry.Heavy ? (carry.Dragging ? "Let go  •  1/2" : "Let go  •  2/2") : "Drop ore";
                if (pressed) DropRpc(carry.Held.NetworkObjectId, eyes.localRotation, carry.ViewGrip);
                return;
            }

            var target = Target(eyes.forward, out var spot);
            if (!target) return;
            if (spot is IInteractPrompt custom)
            {
                prompt = custom.InteractPrompt;
                if (pressed && prompt != null) InteractRpc(target.NetworkObjectId, eyes.forward);
                return;
            }
            bool isOre = target.TryGetComponent<OreItem>(out var ore);
            bool join = isOre && ore.Heavy && ore.IsCarried && !ore.Heavy.Paired;
            if (isOre && !ore.CanPickUp && !join) return;
            var item = target.GetComponent<NoiseLure>();
            if (item && !item.Available) return;
            if (item && item.IsBandage && item.IsPaid)
            {
                int count = GetComponent<PlayerHealth>().Bandages;
                prompt = count >= 3 ? "No room   3/3" : "Bandage    " + count + "/3";
                if (pressed && count < 3) InteractRpc(target.NetworkObjectId, eyes.forward);
                return;
            }
            prompt = item && item.IsBandage ? "Take bandage" :
                item && item.Empty ? "Pick up glass" :
                item && item.Spilled ? "Pick up and snap" :
                item && item.ItemKind == NoiseLure.Kind.Whisky ? "Pick up whisky" :
                item && item.Mix != 0 ? "Pick up ???" :
                item && item.IsShot ? "Pick up vodka" :
                item && item.IsDrink ? "Pick up beer" : item ? "Take rattle" :
                join ? "Help carry" : isOre && ore.Heavy ? "Drag  •  0/2" : isOre ? "Pick up ore" : "Use";
            if (pressed) InteractRpc(target.NetworkObjectId, eyes.forward);
        }

        // Goods in hand: hand them over at a counter or a rack. Unpaid ones can only be put back.
        private bool TickGoods(bool pressed)
        {
            if (carry.Lure.Recalling) return false;
            Target(eyes.forward, out var spot);
            string offer = (spot as IGoodsReceiver)?.HandoverPrompt(carry.Lure);
            if (offer == null && carry.Lure.IsPaid) return false;
            useKey = true;
            prompt = offer ?? "Put back   (unpaid)";
            if (!pressed) return true;
            if (offer != null) HandoverRpc(carry.Lure.NetworkObjectId, eyes.forward);
            else PutBackRpc(carry.Lure.NetworkObjectId);
            return true;
        }

        private NetworkObject Target(Vector3 direction, out IInteractable spot)
        {
            spot = null;
            var origin = eyes.position;
            int count = Physics.SphereCastNonAlloc(origin, .095f, direction, hits, settings.reach,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            if (count == hits.Length) return null;
            RaycastHit hit = default;
            for (int i = 0; i < count; i++)
            {
                if (hits[i].collider is CharacterController || hits[i].collider.transform.IsChildOf(transform)) continue;
                if (hits[i].collider.isTrigger && !hits[i].collider.GetComponent<HeavyCrystal>() &&
                    !hits[i].collider.GetComponent<NoiseLure>()) continue;
                if (!hit.collider || hits[i].distance < hit.distance) hit = hits[i];
            }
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
            var health = GetComponent<PlayerHealth>();
            if (!health.IsAlive || health.Busy || health.Drinking) return;
            if (carry.Occupied || !Mathf.Approximately(direction.sqrMagnitude, 1f)
                || Vector3.Dot(direction, transform.forward) < 0f) return;
            var target = Target(direction, out var spot);
            if (target && target.NetworkObjectId == expectedId) spot.ServerInteract(OwnerClientId);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void HandoverRpc(ulong expectedId, Vector3 direction)
        {
            var health = GetComponent<PlayerHealth>();
            if (!carry.Lure || carry.Lure.NetworkObjectId != expectedId || carry.Lure.Recalling ||
                !health.IsAlive || health.Busy || health.Drinking ||
                !Mathf.Approximately(direction.sqrMagnitude, 1f) || Vector3.Dot(direction, transform.forward) < 0f) return;
            Target(direction, out var spot);
            if (spot is IGoodsReceiver receiver && receiver.HandoverPrompt(carry.Lure) != null)
                receiver.ServerHandover(OwnerClientId, carry.Lure);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void PutBackRpc(ulong expectedId)
        {
            if (carry.Lure && carry.Lure.NetworkObjectId == expectedId && !carry.Lure.IsPaid) carry.Lure.ServerPutBack();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void UseDrinkRpc(ulong expectedId, bool drop, Quaternion view)
        {
            if (!carry.HasDrink || carry.Lure.NetworkObjectId != expectedId) return;
            var health = GetComponent<PlayerHealth>();
            if (!health.IsAlive || health.Busy || health.Drinking || carry.Lure.Recalling) return;
            if (drop) carry.DropGlass(eyes, view);
            else carry.Lure.Drink(carry);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void ThrowRpc(ulong expectedId, Vector3 direction)
        {
            if (!carry.Lure || carry.Lure.NetworkObjectId != expectedId || !GetComponent<PlayerHealth>().IsAlive ||
                !Mathf.Approximately(direction.sqrMagnitude, 1) || Vector3.Dot(transform.forward, direction) < -.05f) return;
            carry.Lure.Throw(carry, eyes.position, direction);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void DropRpc(ulong expectedId, Quaternion view, Vector3 grip)
        {
            if (carry.Holding && carry.Held.NetworkObjectId == expectedId)
                carry.ServerDrop(eyes, view, grip);
        }

        private void OnGUI()
        {
            if (!IsSpawned || !IsOwner || prompt == null || Event.current.type != EventType.Repaint ||
                !GetComponent<PlayerHealth>().IsAlive) return;
            label ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = 15
            };
            var saved = GUI.color;
            float x = Screen.width * .5f, y = carry.Occupied ? Screen.height - 70f : Screen.height * .63f;
            float width = carry.HasDrink ? (carry.Lure.Cracked ? 372 : 280) : carry.Lure ? 216 : 210;
            bool mouse = carry.Lure && !useKey;
            float key = mouse ? 48 : 26;
            width = Mathf.Max(width, label.CalcSize(new GUIContent(prompt)).x + key + 28);
            GUI.color = new Color(.04f, .09f, .14f, .89f);
            GUI.DrawTexture(new Rect(x - width / 2, y, width, 36), Texture2D.whiteTexture);
            GUI.color = new Color(1f, .75f, .18f);
            GUI.DrawTexture(new Rect(x - width / 2 + 6, y + 5, key, 26), Texture2D.whiteTexture);
            GUI.color = Color.white;
            label.normal.textColor = Color.black;
            GUI.Label(new Rect(x - width / 2 + 6, y + 5, key, 26), mouse ? "LMB" : "E", label);
            label.normal.textColor = Color.white;
            GUI.Label(new Rect(x - width / 2 + key + 6, y, width - key - 6, 36), prompt, label);
            GUI.color = saved;
        }
    }
}
