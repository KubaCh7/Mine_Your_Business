using MineYourBusiness.Core;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace MineYourBusiness.Player
{
    [RequireComponent(typeof(PlayerMovement))]
    public sealed class PlayerHealth : NetworkBehaviour, IPlayer
    {
        [SerializeField] private PlayerSettings settings;
        private readonly NetworkVariable<int> hp = new();
        private PlayerMovement movement;
        private float hurtUntil;
        public ulong ClientId => OwnerClientId;
        public Transform Body => transform;
        public bool IsAlive => hp.Value > 0;
        public int Health => hp.Value;
        internal float TestRespawnSeconds => settings.testRespawnSeconds;
        internal Vector3 Velocity => movement.ServerVelocity;
        internal float ChestHeight => movement.Crouching ? .66f : 1.04f;

        public override void OnNetworkSpawn()
        {
            movement = GetComponent<PlayerMovement>();
            if (IsServer) hp.Value = settings.maxHealth;
            hp.OnValueChanged += Changed;
            PlayerRegistry.Register(this);
            Changed(hp.Value, hp.Value);
        }

        public override void OnNetworkDespawn()
        {
            hp.OnValueChanged -= Changed;
            PlayerRegistry.Unregister(this);
        }

        private void Changed(int oldValue, int value)
        {
            if (oldValue > value) hurtUntil = Time.time + .32f;
            if (IsOwner)
            {
                GetComponent<CharacterController>().enabled = value > 0;
                if (value == 0) GetComponent<Pickaxe>().Stow();
            }
            else transform.Find("Miner").gameObject.SetActive(value > 0);
        }

        public void ServerTakeDamage(int amount, DeathCause cause)
        {
            if (!IsServer || !IsAlive || amount <= 0) return;
            if (amount >= Health) ServerKill(cause);
            else hp.Value -= amount;
        }

        public void ServerKill(DeathCause cause)
        {
            if (!IsServer || !IsAlive) return;
            hp.Value = 0;
            GetComponent<PlayerCarry>().ServerReleaseCargo();
            DeathRpc(transform.position);
            GameEvents.RaisePlayerDied(new PlayerDiedInfo { ClientId = ClientId, Position = transform.position, Cause = cause });
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void DeathRpc(Vector3 point) => LocalSounds.Play(SoundId.PlayerDeath, point);

        public void ServerRevive(Vector3 position)
        {
            if (!IsServer) return;
            hp.Value = settings.maxHealth;
            ServerTeleport(position, Quaternion.identity);
        }

        public void ServerTeleport(Vector3 position, Quaternion rotation)
        {
            if (!IsServer) return;
            movement.ResetMotion(position);
            PlaceRpc(position, rotation);
        }

        [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
        private void PlaceRpc(Vector3 position, Quaternion rotation)
        {
            var controller = GetComponent<CharacterController>();
            controller.enabled = false;
            movement.ResetMotion(position);
            GetComponent<NetworkTransform>().Teleport(position, rotation, transform.localScale);
            controller.enabled = IsAlive;
        }

        private void OnGUI()
        {
            if (!IsSpawned || !IsOwner || Event.current.type != EventType.Repaint) return;
            var color = GUI.color;
            if (!IsAlive || Time.time < hurtUntil)
            {
                GUI.color = new Color(.52f, .01f, .012f, IsAlive ? (hurtUntil - Time.time) * .78f : .52f);
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            }
            GUI.color = Color.white;
            GUI.Box(new Rect(22, Screen.height - 94, 192, 26), "ZDROWIE   " + Health + " / " + settings.maxHealth);
            if (!IsAlive) GUI.Box(new Rect(Screen.width / 2f - 115, Screen.height / 2f - 18, 230, 36), "NIE ŻYJESZ");
            GUI.color = color;
        }
    }
}
