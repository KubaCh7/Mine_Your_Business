using MineYourBusiness.Core;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace MineYourBusiness.Player
{
    [RequireComponent(typeof(NetworkObject), typeof(NetworkTransform), typeof(SphereCollider))]
    public sealed class NoiseLure : NetworkBehaviour, IInteractable
    {
        private const ulong Ready = ulong.MaxValue, Flying = Ready - 1, Spent = Ready - 2;
        [SerializeField] private MiningSettings settings;
        [SerializeField] private Transform model;
        [SerializeField] private ParticleSystem shards;
        private readonly NetworkVariable<ulong> state = new(Ready);
        private readonly RaycastHit[] hits = new RaycastHit[12];
        private static SoundVariation breaks;
        private PlayerCarry holder;
        private SphereCollider shape;
        private Vector3 velocity, home;
        private Vector3 launchPoint, launchVelocity;
        private double launchedAt = -1;
        private ulong thrower;
        private float expires;
        internal Transform Visual => model;
        internal bool InFlight => state.Value == Flying;

        public override void OnNetworkSpawn()
        {
            shape = GetComponent<SphereCollider>();
            home = transform.position;
            state.OnValueChanged += Changed;
            Changed(Ready, state.Value);
        }

        public override void OnNetworkDespawn()
        {
            state.OnValueChanged -= Changed;
            Detach();
        }

        private void Detach()
        {
            if (holder && holder.Lure == this) holder.Lure = null;
            holder = null;
        }

        private void Changed(ulong old, ulong next)
        {
            if (next == Flying && holder) holder.ThrowTime = Time.time;
            Detach();
            shape.enabled = next == Ready;
            model.localScale = Vector3.one;
            model.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            model.gameObject.SetActive(next != Spent);
            ResolveHolder();
        }

        private void ResolveHolder()
        {
            if (state.Value >= Spent || holder ||
                !NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(state.Value, out var owner)) return;
            if (!owner.TryGetComponent(out holder)) return;
            holder.Lure = this;
            holder.GetComponent<Pickaxe>().Stow();
        }

        public void ServerInteract(ulong clientId)
        {
            // PlayerInteractor also checks aim and occlusion on the host.
            if (!IsServer || !IsSpawned || state.Value != Ready ||
                !NetworkManager.ConnectedClients.TryGetValue(clientId, out var client) ||
                !client.PlayerObject || !client.PlayerObject.TryGetComponent<PlayerCarry>(out var carry) ||
                carry.Occupied || !carry.GetComponent<PlayerHealth>().IsAlive ||
                Vector3.Distance(carry.transform.position, transform.position) > settings.reach + .3f) return;
            state.Value = carry.NetworkObjectId;
        }

        internal void ReturnUnused(PlayerCarry player)
        {
            if (!IsServer || holder != player) return;
            // Only an unthrown piece may return to the spawn point after death or disconnect.
            state.Value = Ready;
            GetComponent<NetworkTransform>().Teleport(home, Quaternion.identity, Vector3.one);
        }

        internal void Throw(PlayerCarry player, Vector3 origin, Vector3 aim)
        {
            if (!IsServer || holder != player || state.Value != player.NetworkObjectId) return;
            thrower = player.OwnerClientId;
            state.Value = Flying;
            velocity = aim * settings.throwSpeed + Vector3.up * settings.throwLift;
            expires = Time.time + 8;
            GetComponent<NetworkTransform>().Teleport(origin, Quaternion.identity, Vector3.one);
            Advance(aim * .55f);
            if (InFlight) LaunchRpc(transform.position, velocity);
        }

        [Rpc(SendTo.NotServer, InvokePermission = RpcInvokePermission.Server)]
        private void LaunchRpc(Vector3 start, Vector3 speed)
        {
            launchPoint = start;
            launchVelocity = speed;
            // Both the launch and impact arrive on the same reliable channel. The interpolated
            // server clock would apply its render delay again and leave the jar behind the burst.
            launchedAt = Time.timeAsDouble;
        }

        private void LateUpdate()
        {
            // Render the same parabola between network ticks. Only the server tests for impact.
            if (!IsSpawned || IsServer || !InFlight || launchedAt < 0 || !model.gameObject.activeSelf) return;
            float t = Mathf.Max(0, (float)(Time.timeAsDouble - launchedAt));
            model.position = launchPoint + (launchVelocity + Physics.gravity * (.5f * t)) * t;
        }

        private void FixedUpdate()
        {
            if (!IsSpawned) return;
            if (state.Value < Spent)
            {
                ResolveHolder();
                if (IsServer && holder) transform.position = holder.WorldGrip;
                return;
            }
            if (!IsServer || state.Value == Ready) return;
            if (Time.time >= expires) { NetworkObject.Despawn(); return; }
            if (!InFlight) return;
            float dt = Time.fixedDeltaTime;
            Advance((velocity + Physics.gravity * (.5f * dt)) * dt);
            velocity += Physics.gravity * dt;
            transform.Rotate(470 * dt, 210 * dt, 0);
        }

        private void Advance(Vector3 delta)
        {
            // Sweep the full ballistic segment, including the first half metre from the camera.
            int count = Physics.SphereCastNonAlloc(transform.position, shape.radius, delta.normalized, hits,
                delta.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            RaycastHit contact = default;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.collider is CharacterController cc && cc.TryGetComponent<PlayerCarry>(out var player)
                    && player.OwnerClientId == thrower) continue;
                if (!contact.collider || hit.distance < contact.distance) contact = hit;
            }
            if (!contact.collider) { transform.position += delta; return; }

            var point = contact.point + contact.normal * .045f;
            transform.position = point;
            state.Value = Spent;
            expires = Time.time + .25f;
            ShatterRpc(point, contact.normal);
            GameEvents.RaiseNoiseMade(new NoiseInfo { Kind = NoiseKind.ItemDrop, Position = point,
                Radius = settings.breakRadius, SourceClientId = thrower });
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void ShatterRpc(Vector3 point, Vector3 normal)
        {
            model.gameObject.SetActive(false);
            var fx = shards.transform;
            fx.SetParent(null, true);
            fx.SetPositionAndRotation(point, Quaternion.FromToRotation(Vector3.forward, normal));
            shards.Play();
            var audio = fx.GetComponent<AudioSource>();
            breaks.Play(audio, audio.clip, .93f, 1, .075f);
            Destroy(fx.gameObject, 3f);
        }
    }
}
