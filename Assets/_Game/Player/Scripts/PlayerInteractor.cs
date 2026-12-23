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
        private bool available;
        private readonly RaycastHit[] hits = new RaycastHit[8];
        private GUIStyle label;

        private void Awake() => carry = GetComponent<PlayerCarry>();

        public void TickOwner(bool active, bool pressed)
        {
            prompt = null;
            if (!IsSpawned || !IsOwner || !active) return;
            if (carry.Holding)
            {
                available = carry.TryDropPoint(out _);
                prompt = available ? "Odłóż rudę" : "Brak miejsca • cofnij się";
                if (pressed && available) DropRpc(carry.Held.NetworkObjectId);
                return;
            }

            var target = Target(eyes.forward);
            if (!target) return;
            available = true;
            prompt = target.TryGetComponent<OreItem>(out _) ? "Podnieś rudę" : "Użyj";
            if (pressed) InteractRpc(target.NetworkObjectId, eyes.forward);
        }

        private NetworkObject Target(Vector3 direction)
        {
            var origin = eyes.position;
            int count = Physics.SphereCastNonAlloc(origin, .095f, direction, hits, settings.reach,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == hits.Length) return null;
            RaycastHit hit = default;
            for (int i = 0; i < count; i++)
            {
                if (hits[i].collider.transform.IsChildOf(transform)) continue;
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
                if (!obstacle.transform.IsChildOf(transform) &&
                    obstacle.GetComponentInParent<NetworkObject>() != target) return null;
            }
            return target;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void InteractRpc(ulong expectedId, Vector3 direction)
        {
            if (carry.Holding || !Mathf.Approximately(direction.sqrMagnitude, 1f)
                || Vector3.Dot(direction, transform.forward) < 0f) return;
            var target = Target(direction);
            if (target && target.NetworkObjectId == expectedId)
                target.GetComponent<IInteractable>().ServerInteract(OwnerClientId);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void DropRpc(ulong expectedId)
        {
            if (carry.Holding && carry.Held.NetworkObjectId == expectedId) carry.ServerDrop();
        }

        private void OnGUI()
        {
            if (!IsSpawned || !IsOwner || prompt == null || Event.current.type != EventType.Repaint) return;
            label ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = 15
            };
            var saved = GUI.color;
            float x = Screen.width * .5f, y = carry.Holding ? Screen.height - 70f : Screen.height * .63f;
            float width = available ? 162 : 226;
            GUI.color = new Color(.04f, .09f, .14f, .89f);
            GUI.DrawTexture(new Rect(x - width / 2, y, width, 36), Texture2D.whiteTexture);
            if (available)
            {
                GUI.color = new Color(1f, .75f, .18f);
                GUI.DrawTexture(new Rect(x - width / 2 + 6, y + 5, 26, 26), Texture2D.whiteTexture);
                GUI.color = Color.white;
                label.normal.textColor = Color.black;
                GUI.Label(new Rect(x - width / 2 + 6, y + 5, 26, 26), "E", label);
            }
            GUI.color = Color.white;
            label.normal.textColor = Color.white;
            GUI.Label(new Rect(x - width / 2 + (available ? 30 : 0), y, width - (available ? 30 : 0), 36), prompt, label);
            GUI.color = saved;
        }
    }
}
