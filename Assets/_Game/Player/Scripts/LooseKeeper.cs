using System.Collections.Generic;
using CaveTest;
using MineYourBusiness.Core;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // The loose things of the lobby and the cave, shared by everybody. Each machine builds them on its own, in the same
    // order and at the same places, and only the host lets them move. The first time one moves, or somebody takes it,
    // the host puts a LooseItem in its place. So a mug nobody has touched costs the network nothing.
    // Also lays out the pickaxes: at the start of a run one for every seat of the crew lies on the lift. A lost one does
    // not come back before the next run. The shop sells more of them.
    // Sits on the DayManager prefab (Mine Your Business > Build Main scene).
    public sealed class LooseKeeper : NetworkBehaviour
    {
        private const float LookEvery = .1f, LayEvery = .5f, PushEvery = .15f;
        [SerializeField] private LooseItem prefab;
        [SerializeField] private int pickaxes = 4;
        // In a row on the lift platform, at the side the crew comes from. The middle of the platform is the middle of the lobby.
        [SerializeField] private Vector3 rowStart = new(-3.6f, .12f, 1.2f);
        [SerializeField] private float rowYaw = 90f, rowStep = .8f;

        private static LooseKeeper current;
        private static Game world;
        private readonly Dictionary<int, float> pushed = new();
        private float lookAt, layAt;
        private bool laid;

        internal static LooseKeeper Current => current;
        // The world of this machine, or null.
        internal static Game World
        {
            get
            {
                if (!world) world = FindFirstObjectByType<Game>();
                return world;
            }
        }
        internal LooseItem Prefab => prefab;

        public override void OnNetworkSpawn()
        {
            current = this;
            Loose.Push = Push;
            Loose.Still = !IsServer;
            if (IsServer) GameEvents.RunStarted += NewRun;
            foreach (var thing in FindObjectsByType<Loose>(FindObjectsInactive.Include, FindObjectsSortMode.None)) thing.Settle();
        }

        public override void OnNetworkDespawn()
        {
            GameEvents.RunStarted -= NewRun;
            if (current != this) return;
            current = null;
            Loose.Push = null;
            Loose.Still = false;
        }

        private void Update()
        {
            if (!IsSpawned || !IsServer || GameServices.World is not { Ready: true } || !World || World.busy) return;
            if (Time.unscaledTime >= lookAt)
            {
                lookAt = Time.unscaledTime + LookEvery;
                foreach (var thing in World.AllLoose())
                    if (thing && !thing.taken && !thing.Gone && !thing.rb.IsSleeping() && thing.Moved) Adopt(thing);
            }
            if (laid || Time.unscaledTime < layAt) return;
            layAt = Time.unscaledTime + LayEvery;
            LayPickaxes();
        }

        // Host: from now on this thing is on the network. Its speed goes on.
        internal LooseItem Adopt(Loose thing)
        {
            if (!IsServer || !thing || thing.taken || thing.Gone) return null;
            var speed = thing.rb.linearVelocity;
            var spin = thing.rb.angularVelocity;
            var item = Instantiate(prefab, thing.transform.position, thing.transform.rotation);
            item.ServerSetup(new LooseShape
            {
                Mesh = thing.GetComponent<MeshFilter>().sharedMesh.name, Name = thing.nice, Scale = thing.transform.lossyScale,
                Kg = thing.rb.mass, Form = (byte)thing.form, Glass = (byte)(thing.glass ? 1 : 0), Floats = (byte)(thing.floats ? 1 : 0),
                Place = thing.place, Index = thing.index, Seed = World.seed
            });
            item.NetworkObject.Spawn();
            item.Body.linearVelocity = speed;
            item.Body.angularVelocity = spin;
            return item;
        }

        internal LooseItem ServerSpawnPickaxe(Vector3 position, Quaternion rotation)
        {
            var item = Instantiate(prefab, position, rotation);
            item.ServerSetup(LooseItem.PickaxeShape);
            item.NetworkObject.Spawn();
            return item;
        }

        // A new run starts from zero: the pickaxes of the last one are gone, also out of the slots, and new ones lie on the lift.
        private void NewRun()
        {
            var old = new List<LooseItem>();
            foreach (var thing in NetworkManager.SpawnManager.SpawnedObjectsList)
                if (thing.TryGetComponent<LooseItem>(out var item) && item.IsPickaxe && item.IsPaid) old.Add(item);
            foreach (var item in old) item.ServerRemove();
            laid = false;
        }

        private void LayPickaxes()
        {
            if (GameServices.World.CaveReady || GameServices.Train is { Stage: not (TrainStage.Away or TrainStage.Waiting or TrainStage.Coming or TrainStage.Boarding) }) return;
            // Never into the shaft: the platform has to stand still, upstairs or below. Waiting for it to come up could last
            // until the crew has left without its pickaxes.
            float level = GameServices.World.LiftLevel;
            if (GameServices.Lift is { } lift && Mathf.Abs(lift.Goal - level) > .02f) return;
            laid = true;
            var turn = Quaternion.Euler(0f, rowYaw, 0f);
            // Flat on the floor, the handle towards the square.
            for (int i = 0; i < pickaxes; i++)
                ServerSpawnPickaxe(rowStart + Vector3.up * level + turn * Vector3.right * (rowStep * i), turn * Quaternion.Euler(0f, 0f, 90f) * Quaternion.Euler(90f, 0f, 0f));
        }

        // ---------- walking into things ----------

        // The world of this machine: the local player walks into a body. True: the network takes care of it.
        private bool Push(Rigidbody hit, Vector3 velocity)
        {
            var item = hit.GetComponent<LooseItem>();
            var thing = item ? null : hit.GetComponent<Loose>();
            if (!item && !thing || !IsSpawned) return false;
            if (item && item.IsCarried || thing && thing.taken) return true;
            int key = hit.GetInstanceID();
            if (pushed.TryGetValue(key, out float next) && Time.time < next) return true;
            if (pushed.Count > 200) pushed.Clear();
            pushed[key] = Time.time + (IsServer ? 0f : PushEvery);
            if (item) PushItemRpc(item.NetworkObjectId, velocity);
            else PushThingRpc(thing.place, thing.index, velocity);
            return true;
        }

        private static bool Fair(Vector3 velocity) => velocity.sqrMagnitude < 100f;   // also false for NaN

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void PushItemRpc(ulong id, Vector3 velocity)
        {
            if (Fair(velocity) && NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(id, out var thing) &&
                thing.TryGetComponent<LooseItem>(out var item)) item.Kick(velocity);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void PushThingRpc(byte place, int index, Vector3 velocity)
        {
            if (!Fair(velocity) || !World) return;
            var thing = World.FindLoose(place, index, World.seed);
            if (!thing) return;
            // Two players can push it before the first answer is back.
            var item = thing.taken ? FindItem(place, index) : Adopt(thing);
            if (item) item.Kick(velocity);
        }

        internal LooseItem FindItem(int place, int index)
        {
            foreach (var thing in NetworkManager.SpawnManager.SpawnedObjectsList)
                if (thing.TryGetComponent<LooseItem>(out var item) && item.Is(place, index, World ? World.seed : 0)) return item;
            return null;
        }
    }
}
