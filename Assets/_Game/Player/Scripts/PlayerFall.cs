using MineYourBusiness.Core;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // Falls from high up, a hit by the freight train and every death that is not the monster's finish: physics takes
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
        private bool finished;   // the monster has torn this player apart, so there is no body to drop

        internal Throw Thrown => thrown.Value;
        internal float ThrownAge => Mathf.Max(0f, (float)(NetworkManager.ServerTime.Time - thrown.Value.Start));
        internal bool Tumbling => IsAlive && thrown.Value.Kind != ThrowKind.None;
        internal bool Rising => rising.Value;
        internal float CorpseSeconds => settings.corpseSeconds;

        // Host: the player has just landed after falling that many metres.
        internal void ServerFall(float metres, Vector3 velocity)
        {
            if (!IsServer || !IsAlive || Down || Grabbed || Tumbling || metres <= settings.ragdollFall) return;
            int damage = Mathf.RoundToInt(Mathf.Max(0f, metres - settings.harmlessFall) * settings.fallDamagePerMetre);
            velocity.y = 0f;
            var push = Vector3.ClampMagnitude(velocity * 1.15f, 7f) + Vector3.down * 2f;
            if (damage >= Health)
            {
                ServerKill(DeathCause.Other);
                ServerThrow(push, ThrowKind.Death);
                return;
            }
            if (damage > 0) ServerTakeDamage(damage, DeathCause.Other);
            ServerThrow(push, ThrowKind.Fall);
        }

        private void ServerThrow(Vector3 velocity, ThrowKind kind)
        {
            wrapping.Value = -1;
            GetComponent<PlayerCarry>().ServerReleaseCargo();
            GetComponent<Pickaxe>().Stow();
            thrown.Value = new Throw { Start = NetworkManager.ServerTime.Time, Velocity = velocity, Kind = kind };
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
