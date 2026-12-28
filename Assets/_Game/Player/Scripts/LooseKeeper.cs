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
    // Also keeps the pickaxes: one for every seat of the crew lies in the lobby, and a lost one comes back there.
    // Sits on the DayManager prefab (Mine Your Business > Build Main scene).
    public sealed class LooseKeeper : NetworkBehaviour
    {
        private const float LookEvery = .1f, CountEvery = 1.5f, PushEvery = .15f;
        [SerializeField] private LooseItem prefab;
        [SerializeField] private int pickaxes = 4;
        // In a row on the lift platform, at the side the crew comes from. The middle of the platform is the middle of the lobby.
        [SerializeField] private Vector3 pickaxePlace = new(-3.6f, .12f, 1.2f);
        [SerializeField] private float pickaxeYaw = 90f, pickaxeStep = .8f;

        private static LooseKeeper current;
        private static Game world;
        private readonly Dictionary<int, float> pushed = new();
        private float lookAt, countAt;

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
            foreach (var thing in FindObjectsByType<Loose>(FindObjectsInactive.Include, FindObjectsSortMode.None)) thing.Settle();
        }

        public override void OnNetworkDespawn()
        {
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
            if (Time.unscaledTime < countAt) return;
            countAt = Time.unscaledTime + CountEvery;
            CountPickaxes();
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

        private void CountPickaxes()
        {
            if (GameServices.World.CaveReady || GameServices.Train is { Stage: not (TrainStage.Away or TrainStage.Waiting or TrainStage.Coming or TrainStage.Boarding) }) return;
            int count = 0;
            foreach (var thing in NetworkManager.SpawnManager.SpawnedObjectsList)
                if (thing.TryGetComponent<LooseItem>(out var item) && item.IsPickaxe) count++;
            // Never into the shaft: the platform has to stand upstairs.
            if (count >= pickaxes || Mathf.Abs(GameServices.World.LiftLevel) > .02f || GameServices.Lift is { } lift && Mathf.Abs(lift.Goal) > .02f) return;
            var turn = Quaternion.Euler(0f, pickaxeYaw, 0f);
            for (int i = 0; i < pickaxes && count < pickaxes; i++)
            {
                var at = pickaxePlace + turn * Vector3.right * (pickaxeStep * i);
                bool taken = false;
                foreach (var thing in NetworkManager.SpawnManager.SpawnedObjectsList)
                    if (thing.TryGetComponent<LooseItem>(out var item) && item.IsPickaxe && !item.IsCarried &&
                        Vector3.ProjectOnPlane(thing.transform.position - at, Vector3.up).magnitude < pickaxeStep * .6f) taken = true;
                if (taken) continue;
                // Flat on the floor, the handle towards the square.
                ServerSpawnPickaxe(at, turn * Quaternion.Euler(0f, 0f, 90f) * Quaternion.Euler(90f, 0f, 0f));
                count++;
            }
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
