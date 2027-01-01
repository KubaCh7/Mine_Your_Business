using System.Collections.Generic;
using MineYourBusiness.Core;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Economy
{
    // The big open bay between the train and the square: the crew throws its ore in here and finds all of it again.
    // Ore stays a loose thing with a body, so it lies in a real heap and anybody can take it out by hand. The host
    // watches over it:
    //  - nothing that lands in the bay is damaged (OreItem asks Holds),
    //  - what lies in the bay leaves it only in somebody's hands. If it rolls or jumps out, it is put back,
    //  - ore that has fallen out of the lobby, off the platform or down the shaft, turns up here (ServerRescue).
    // During a trip CargoKeeper keeps the heap still and hidden, like everything in the lobby. The quota counts ore in
    // the bay like all ore in the lobby (QuotaManager). The screen shows only what lies here.
    // The pivot is the middle of the floor, the open side with the low sill is local -Z.
    public sealed class OreBay : NetworkBehaviour, IOreBay
    {
        // Inner size of the bay. ShopBuilder.OreBay.cs builds the walls around it.
        public const float Wide = 5.8f, Deep = 2.8f, Slab = .06f, Wall = 1.1f, Sill = .22f;
        private const float Reach = 2.6f;         // metres above the floor in which nothing is damaged
        private const float LookEvery = .1f;
        private const float DropHeight = .7f, FreeRadius = .35f;

        [SerializeField] private PixelPlate screen;

        private struct Sum : INetworkSerializeByMemcpy
        {
            public int Value, Pieces;
        }

        private readonly NetworkVariable<Sum> sum = new();
        // Host only: what lies in the bay, and what had to be held still because its lobby was not there to hold it.
        private readonly HashSet<ICargo> kept = new();
        private readonly List<ICargo> gone = new();
        private readonly List<Rigidbody> parked = new();
        private float lookAt;

        public int Value => sum.Value.Value;
        public int Pieces => sum.Value.Pieces;

        public override void OnNetworkSpawn()
        {
            GameServices.OreBay = this;
            sum.OnValueChanged += Changed;
            Paint();
        }

        public override void OnNetworkDespawn()
        {
            if (ReferenceEquals(GameServices.OreBay, this)) GameServices.OreBay = null;
            sum.OnValueChanged -= Changed;
            kept.Clear();
            parked.Clear();
        }

        // The lobby stands on the host and nothing in it is stowed. Without a day (test scenes) that is always so.
        private static bool Open => GameServices.Day is not DayManager day ||
                                    (day.CrewInLobby || day.Stage == TrainStage.Boarding) && GameServices.World is { Ready: true, CaveReady: false };

        // The cave is built at the same coordinates as the lobby, and there is no bay in it.
        public bool Holds(Vector3 point) => GameServices.World is not { CaveReady: true } && Inside(point, Reach);

        private bool Inside(Vector3 point, float height)
        {
            var at = transform.InverseTransformPoint(point);
            return Mathf.Abs(at.x) < Wide * .5f + .1f && Mathf.Abs(at.z) < Deep * .5f + .1f && at.y > -.3f && at.y < height;
        }

        private void Update()
        {
            if (!IsSpawned || !IsServer || Time.time < lookAt || !Open) return;
            lookAt = Time.time + LookEvery;
            foreach (var body in parked)
                if (body) body.isKinematic = false;
            parked.Clear();

            var now = new Sum();
            gone.Clear();
            foreach (var thing in kept)
                if (!Lives(thing) || thing.IsCarried) gone.Add(thing);
            foreach (var thing in gone) kept.Remove(thing);
            gone.Clear();
            foreach (var spawned in NetworkManager.SpawnManager.SpawnedObjectsList)
            {
                if (!spawned.TryGetComponent<ICargo>(out var thing) || thing.IsCarried || thing is Player.Cart { Old: true }) continue;
                // Something that only flies over the bay is not caught out of the air.
                if (Inside(spawned.transform.position, Wall)) kept.Add(thing);
                else if (kept.Contains(thing) && !Holds(spawned.transform.position)) gone.Add(thing);
                if (!kept.Contains(thing) || thing.Value <= 0) continue;
                now.Value += thing.Value;
                now.Pieces++;
            }
            foreach (var thing in gone) PutBack(thing);
            if (now.Value != sum.Value.Value || now.Pieces != sum.Value.Pieces) sum.Value = now;
        }

        private static bool Lives(ICargo thing) => thing is NetworkBehaviour { IsSpawned: true } item && item;

        public bool ServerRescue(ICargo thing)
        {
            if (!IsSpawned || !IsServer || !Lives(thing) || thing.IsCarried) return false;
            if (Open)
            {
                PutBack(thing);
                kept.Add(thing);
                return true;
            }
            // The crew is away and there is no floor here. It waits in its place until the lobby stands again.
            if (!kept.Contains(thing)) return false;
            PutBack(thing);
            if (((Component)thing).TryGetComponent<Rigidbody>(out var body))
            {
                body.isKinematic = true;
                parked.Add(body);
            }
            return true;
        }

        private void PutBack(ICargo thing)
        {
            // Several can come back in one frame, and physics has not seen the first of them yet.
            Physics.SyncTransforms();
            thing.ServerTeleport(FreeSpot());
        }

        // Above the floor where nothing lies, from the back wall to the front. A full bay: on top of the heap.
        private Vector3 FreeSpot()
        {
            for (int row = 0; row < 3; row++)
                for (int i = 0; i < 6; i++)
                {
                    var spot = transform.TransformPoint((i - 2.5f) * .85f, DropHeight, (1 - row) * .8f);
                    if (!Physics.CheckSphere(spot + Vector3.down * .25f, FreeRadius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return spot;
                }
            return transform.TransformPoint(Random.Range(-2f, 2f), Wall + .4f, Random.Range(-.3f, .8f));
        }

        // ---------- what everybody sees ----------

        private void Changed(Sum before, Sum now) => Paint();

        private void Paint()
        {
            var theme = TermTheme.Ice;
            var c = screen.C;
            c.Clear(theme.Back);
            c.Frame(0, 0, c.W, c.H, theme.Mid);
            c.Mid(6, "$" + Value, Value > 0 ? theme.Pale : theme.Mid, 4);
            c.Mid(39, Pieces == 0 ? "LEAVE YOUR ORE HERE" : Pieces == 1 ? "1 PIECE, KEPT SAFE" : Pieces + " PIECES, KEPT SAFE", theme.Ink);
            screen.Show();
        }
    }
}
