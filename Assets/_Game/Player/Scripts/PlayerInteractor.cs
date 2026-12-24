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
        private readonly RaycastHit[] hits = new RaycastHit[8];
        private GUIStyle label;

        private void Awake() => carry = GetComponent<PlayerCarry>();

        public void TickOwner(bool active, bool pressed, bool toss)
        {
            prompt = null;
            if (!IsSpawned || !IsOwner || !active) return;
            if (carry.Lure)
            {
                prompt = "Rzuć grzechotkę";
                if (toss) ThrowRpc(carry.Lure.NetworkObjectId, eyes.forward);
                return;
            }
            if (carry.Holding)
            {
                prompt = carry.Heavy ? (carry.Dragging ? "Puść  •  1/2" : "Puść  •  2/2") : "Upuść rudę";
                if (pressed) DropRpc(carry.Held.NetworkObjectId, eyes.localRotation, carry.ViewGrip);
                return;
            }

            var target = Target(eyes.forward);
            if (!target) return;
            bool isOre = target.TryGetComponent<OreItem>(out var ore);
            bool join = isOre && ore.Heavy && ore.IsCarried && !ore.Heavy.Paired;
            if (isOre && !ore.CanPickUp && !join) return;
            prompt = target.GetComponent<NoiseLure>() ? "Weź grzechotkę" :
                join ? "Pomóż nieść" : isOre && ore.Heavy ? "Ciągnij  •  0/2" : isOre ? "Podnieś rudę" : "Użyj";
            if (pressed) InteractRpc(target.NetworkObjectId, eyes.forward);
        }

        private NetworkObject Target(Vector3 direction)
        {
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
            if (!target || !target.IsSpawned || target.GetComponent<IInteractable>() == null) return null;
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
            return target;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void InteractRpc(ulong expectedId, Vector3 direction)
        {
            if (!GetComponent<PlayerHealth>().IsAlive) return;
            if (carry.Occupied || !Mathf.Approximately(direction.sqrMagnitude, 1f)
                || Vector3.Dot(direction, transform.forward) < 0f) return;
            var target = Target(direction);
            if (target && target.NetworkObjectId == expectedId)
                target.GetComponent<IInteractable>().ServerInteract(OwnerClientId);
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
            float width = carry.Lure ? 216 : 184;
            float key = carry.Lure ? 48 : 26;
            GUI.color = new Color(.04f, .09f, .14f, .89f);
            GUI.DrawTexture(new Rect(x - width / 2, y, width, 36), Texture2D.whiteTexture);
            GUI.color = new Color(1f, .75f, .18f);
            GUI.DrawTexture(new Rect(x - width / 2 + 6, y + 5, key, 26), Texture2D.whiteTexture);
            GUI.color = Color.white;
            label.normal.textColor = Color.black;
            GUI.Label(new Rect(x - width / 2 + 6, y + 5, key, 26), carry.Lure ? "LPM" : "E", label);
            label.normal.textColor = Color.white;
            GUI.Label(new Rect(x - width / 2 + key + 6, y, width - key - 6, 36), prompt, label);
            GUI.color = saved;
        }
    }
}
