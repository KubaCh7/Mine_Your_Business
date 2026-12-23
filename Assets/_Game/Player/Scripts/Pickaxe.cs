using MineYourBusiness.Core;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Player
{
    public sealed class Pickaxe : NetworkBehaviour
    {
        [SerializeField] private MiningSettings settings;
        [SerializeField] private Transform eyes, shoulder;
        [SerializeField] private ParticleSystem chips;
        [SerializeField] private Transform worldTool, leftSleeve, leftGlove;
        private const float Contact = .51f;
        private bool connected;
        private float phase = 1f;
        private bool struck, aiming;
        private double lastStart;
        private bool pending;

        public override void OnNetworkSpawn()
        {
            lastStart = double.NegativeInfinity;
            phase = 1f;
            struck = true;
            pending = aiming = false;
        }

        public override void OnNetworkDespawn()
        {
            aiming = pending = false;
            phase = 1f;
        }

        // Called after movement and mouse look so a hit uses this frame's aim.
        public void TickOwner(bool active, bool pressed)
        {
            if (!IsSpawned || !IsOwner) return;
            aiming = active && Trace(eyes.position, eyes.forward, out _);
            if (!active) struck = true;
            if (pressed && active && phase >= 1f)
            {
                phase = 0f;
                connected = false;
                struck = false;
                StartSwingRpc();
            }
            phase = Mathf.Min(1f, phase + Time.deltaTime / settings.swingSeconds);
            if (!struck && phase >= Contact)
            {
                struck = true;
                StrikeRpc(eyes.forward);
            }
        }

        private bool Trace(Vector3 origin, Vector3 direction, out RaycastHit hit)
        {
            return Physics.Raycast(origin, direction, out hit, settings.reach,
                       Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                   && hit.collider.GetComponentInParent<OreDeposit>();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void StartSwingRpc()
        {
            double now = Time.timeAsDouble;
            if (now - lastStart < settings.swingSeconds * .9f) return;
            lastStart = now;
            pending = true;
            ShowSwingRpc();
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void ShowSwingRpc()
        {
            if (!IsOwner) phase = 0f;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void StrikeRpc(Vector3 direction)
        {
            if (!pending) return;
            pending = false;
            double elapsed = Time.timeAsDouble - lastStart;
            if (elapsed < settings.swingSeconds * .18f || elapsed > settings.swingSeconds ||
                !Mathf.Approximately(direction.sqrMagnitude, 1f) ||
                Vector3.Dot(transform.forward, direction) < 0f) return;
            // Remote eyes are inactive. Derive the ray origin from the server's copy of the player.
            if (!Trace(eyes.position, direction, out var hit)) return;
            GameEvents.RaiseNoiseMade(new NoiseInfo
            {
                Kind = NoiseKind.Mining, Position = hit.point, Radius = settings.noiseRadius,
                SourceClientId = OwnerClientId
            });
            ImpactRpc(hit.point, hit.normal);
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void ImpactRpc(Vector3 point, Vector3 normal)
        {
            if (IsOwner)
            {
                connected = true;
                GetComponent<PlayerLook>().OnPickaxeImpact();
            }
            chips.transform.SetPositionAndRotation(point + normal * .025f, Quaternion.LookRotation(normal));
            chips.Emit(16);
            LocalSounds.Play(SoundId.PickaxeHit, point);
        }

        private static float Ease(float a, float b, float t) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t));

        private void LateUpdate()
        {
            if (!IsSpawned || IsOwner) return;
            phase = Mathf.Min(1f, phase + Time.deltaTime / settings.swingSeconds);
            float grip = Ease(0, .15f, phase) * (1f - Ease(.79f, 1f, phase));
            float raise = Ease(.10f, .34f, phase);
            float strike = Ease(.34f, Contact, phase);
            float recover = Ease(.59f, 1f, phase);
            shoulder.localRotation = Quaternion.Euler(-49f - 94f * raise + 77f * strike + 17f * recover,
                                                      0, -17f * grip);
            worldTool.localRotation = Quaternion.Euler(68f + 32f * (strike - recover), -10f, 7f * grip);

            var model = shoulder.parent;
            var target = model.InverseTransformPoint(worldTool.TransformPoint(Vector3.up * .19f));
            var palm = Vector3.Lerp(new Vector3(-.335f, .71f, 0), target, grip);
            var joint = new Vector3(-.335f, 1.31f, 0);
            leftGlove.localPosition = palm;
            leftSleeve.localPosition = (joint + palm) * .5f;
            leftSleeve.localRotation = Quaternion.FromToRotation(Vector3.down, palm - joint);
            leftSleeve.localScale = new Vector3(.14f, (joint - palm).magnitude * .9f, .24f);
        }

        // Animate a single rigid shaft, then solve both glove positions from its grip points.
        public void Pose(Transform hand, Transform support, Transform tool)
        {
            float grasp = Ease(0, .16f, phase) * (1f - Ease(.79f, 1f, phase));
            float load = Ease(.085f, .34f, phase);
            float drop = Mathf.InverseLerp(.34f, Contact, phase);
            drop *= drop;
            float rebound = Ease(.575f, .695f, phase);
            float settle = Ease(.68f, 1f, phase);
            float follow = connected ? 0f : Ease(Contact, .60f, phase) * (1f - Ease(.60f, .78f, phase));

            var rest = hand.localPosition + new Vector3(-.014f, -.014f, .061f);
            var ready = new Vector3(-5f, -36f, 7f);
            var angle = Vector3.Lerp(ready, new Vector3(-70f, 5f, 46f), load);
            var contactAngle = new Vector3(19f, -3f, 32f);
            angle = Vector3.Lerp(angle, contactAngle, drop);
            angle += new Vector3(-17f, -5f, -7f) * rebound + Vector3.right * (19f * follow);
            var rotation = Quaternion.Euler(Vector3.Lerp(angle, ready, settle));

            var palmOffset = new Vector3(0, -.012f, .056f);
            var idlePivot = rest + Quaternion.Euler(ready) * Quaternion.Euler(0, 0, -90) * palmOffset;
            var pivot = Vector3.Lerp(idlePivot, new Vector3(.04f, -.205f, .63f), grasp);
            pivot = Vector3.Lerp(pivot, new Vector3(.01f, .145f, .55f), load);
            // The point of the pick reaches the reticle at contact, independent of walk bob.
            var impact = Vector3.forward * .97f - Quaternion.Euler(contactAngle) * new Vector3(0, .265f, .315f);
            pivot = Vector3.Lerp(pivot, impact, drop);
            pivot += new Vector3(.038f, -.025f, -.108f) * rebound + Vector3.down * (.10f * follow);
            pivot = Vector3.Lerp(pivot, idlePivot, settle);

            float lowerGrip = -.128f * grasp;
            hand.localRotation = rotation * Quaternion.Euler(0, -24f * grasp, -90);
            hand.localPosition = pivot + rotation * (Vector3.up * lowerGrip) - hand.localRotation * palmOffset;
            var inverse = Quaternion.Inverse(hand.localRotation);
            tool.localRotation = inverse * rotation;
            tool.localPosition = inverse * (pivot - hand.localPosition);

            var guideRotation = rotation * Quaternion.Euler(0, 49f, 90);
            float upperGrip = .16f - .077f * drop;
            var guide = pivot + rotation * (Vector3.up * upperGrip) - guideRotation * palmOffset;
            support.localRotation = Quaternion.Slerp(support.localRotation, guideRotation, grasp);
            support.localPosition = Vector3.Lerp(support.localPosition, guide, grasp);
        }

        private void OnGUI()
        {
            if (!IsSpawned || !IsOwner || !aiming || Event.current.type != EventType.Repaint) return;
            var previous = GUI.color;
            float x = Screen.width * .5f, y = Screen.height * .5f;
            GUI.color = new Color(.07f, .09f, .1f, .75f);
            GUI.DrawTexture(new Rect(x - 3, y - 3, 6, 6), Texture2D.whiteTexture);
            GUI.color = new Color(1f, .85f, .38f);
            GUI.DrawTexture(new Rect(x - 2, y - 2, 4, 4), Texture2D.whiteTexture);
            GUI.color = previous;
        }
    }
}
