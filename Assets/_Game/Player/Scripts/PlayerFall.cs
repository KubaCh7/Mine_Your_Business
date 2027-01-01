using MineYourBusiness.Core;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // Falls from high up, a hit by the freight train and every death: physics takes
    // the body over (Ragdoll). The host decides that it happens, what it costs and who dies of it. Every machine then
    // drops its own copy of the miner, and the owner's machine says where the player got up again.
    public sealed partial class PlayerHealth
    {
        // Fall: gets up again. Knockout: thrown by the world, blacks out and the world puts the player somewhere safe.
        internal enum ThrowKind : byte { None, Fall, Knockout, Death }

        internal struct Throw : INetworkSerializeByMemcpy
        {
            public double Start;
            public Vector3 Velocity;
            public ThrowKind Kind;
        }

        private const float HardestThrow = 18f, LongestThrow = 14f;

        private readonly NetworkVariable<Throw> thrown = new();
        // The owner's strength comes back and it is getting up. The others play the same.
        private readonly NetworkVariable<bool> rising = new(false, NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

        private PlayerMiner figure;

        internal Throw Thrown => thrown.Value;
        internal float ThrownAge => Mathf.Max(0f, (float)(NetworkManager.ServerTime.Time - thrown.Value.Start));
        internal bool Tumbling => IsAlive && thrown.Value.Kind != ThrowKind.None;
        internal bool Rising => rising.Value;

        // Where a dead body lies on the host. Every machine draws its own copy there, so all see it in one place.
        private readonly NetworkVariable<Vector3> remains = new();
        private float remainsAt;
        internal Vector3 Remains => remains.Value;

        internal void ServerRemains(Vector3 hips)
        {
            if (!IsServer || Time.time < remainsAt || (remains.Value - hips).sqrMagnitude < .0025f) return;
            remainsAt = Time.time + .15f;
            remains.Value = hips;
        }

        // Host: the player has just landed after falling that many metres.
        internal void ServerFall(float metres, Vector3 velocity)
        {
            if (!IsServer || !IsAlive || Down || Grabbed || Tumbling || metres <= settings.ragdollFall) return;
            velocity.y = 0f;
            ServerHit(Vector3.ClampMagnitude(velocity * 1.15f, 7f) + Vector3.down * 2f, FallDamage(metres), DeathCause.Other);
        }

        private int FallDamage(float metres) =>
            Mathf.RoundToInt(Mathf.Max(0f, metres - settings.harmlessFall) * settings.fallDamagePerMetre);

        // Host: a body that is limp already, or that balanced and stands, has reached the ground.
        internal void ServerImpact(float metres)
        {
            if (!IsServer || !IsAlive) return;
            ServerTakeDamage(FallDamage(metres), DeathCause.Other);
        }

        // Host: the one way in which something dangerous hits a player. Physics takes the body, dead or alive.
        internal bool ServerHit(Vector3 velocity, int damage, DeathCause cause, bool canKill = true)
        {
            if (!IsServer || !IsAlive || float.IsNaN(velocity.sqrMagnitude)) return false;
            // Whoever lies already is only hit again by something deadly.
            if ((Down || Grabbed || Tumbling) && (!canKill || damage < Health)) return false;
            velocity = Vector3.ClampMagnitude(velocity, HardestThrow);
            if (!canKill) damage = Mathf.Min(damage, Health - PlayerMovement.SpareHealth);
            ServerTakeDamage(damage, cause);
            ServerThrow(velocity, IsAlive ? ThrowKind.Fall : ThrowKind.Death);
            return true;
        }

        // Owner: a danger of the world has reached this player.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        internal void HitRpc(Vector3 velocity, int damage, bool canKill) => ServerHit(velocity, damage, DeathCause.Other, canKill);

        private void ServerThrow(Vector3 velocity, ThrowKind kind)
        {
            wrapping.Value = -1;
            GetComponent<PlayerCarry>().ServerReleaseCargo();
            GetComponent<Pickaxe>().Stow();
            if (kind == ThrowKind.Death) remains.Value = Vector3.zero;
            thrown.Value = new Throw { Start = NetworkManager.ServerTime.Time, Velocity = velocity, Kind = kind };
        }

        // Trailer, host: the same for a miner nobody plays. It stays alive.
        internal void StageThrow(Vector3 velocity)
        {
            if (IsServer && IsAlive && !Grabbed) ServerThrow(velocity, ThrowKind.Knockout);
        }

        // Owner: something of the world hit this player and throws it away. It never kills.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        internal void KnockoutRpc(Vector3 velocity)
        {
            if (!IsAlive || Grabbed || Tumbling || float.IsNaN(velocity.sqrMagnitude)) return;
            fall.Value = default;
            ServerThrow(Vector3.ClampMagnitude(velocity, HardestThrow), ThrowKind.Knockout);
        }

        // Owner: the cart, a rope or a hard landing took its feet away. Nothing is lost but a moment.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        internal void TumbleRpc(Vector3 velocity)
        {
            if (!IsAlive || Down || Grabbed || Tumbling || float.IsNaN(velocity.sqrMagnitude)) return;
            ServerThrow(Vector3.ClampMagnitude(velocity, HardestThrow), ThrowKind.Fall);
        }

        // Owner: it stands again, or the world has put it somewhere else.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        internal void StandUpRpc()
        {
            if (Tumbling) EndThrow();
        }

        internal void ShowRising(bool on)
        {
            if (IsOwner && rising.Value != on) rising.Value = on;
        }

        private void EndThrow()
        {
            thrown.Value = default;
            safeUntil = Mathf.Max(safeUntil, Time.time + 1.5f);
        }

        // The eyes of the owner stay in the falling body until they close. Then it watches the others.
        private void ShowSpectator()
        {
            if (IsOwner) GetComponent<PlayerLook>().SetSpectating(!IsAlive && !(figure && figure.Dying));
        }
    }
}
