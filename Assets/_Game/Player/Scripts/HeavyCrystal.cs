using MineYourBusiness.Core;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // OreItem owns the first grip, ground checks, impacts and the ICargo lifecycle.
    [RequireComponent(typeof(OreItem))]
    public sealed partial class HeavyCrystal : NetworkBehaviour, ICrystal
    {
        private const ulong Empty = ulong.MaxValue;
        private const float Patience = .75f;   // seconds two carriers may be too far apart, one of them may just have been moved
        private const float Jump = 4f;         // metres to the hands from which it is put there at once
        [SerializeField] private CrystalSettings settings;
        private readonly NetworkVariable<ulong> partnerId = new(Empty);
        private readonly RaycastHit[] hits = new RaycastHit[12];
        private PlayerCarry partner;
        private OreItem ore;
        private Rigidbody body;
        private Vector3 previous;
        private float dragged, apart;
        private AudioSource scrape;
        private AudioSource reflectedDrag;
        private float nextTrace, reflectionGain, directGain = 1;
        private ParticleSystem debris;
        private PlayerCarry lastSolo;
        private Vector3 lastRock, lastPlayer;
        private float movingUntil, chipDistance, pitchBase, speed;
        private static int nextModel = -1, nextColour;
        private Material template;
        public bool Paired => partnerId.Value != Empty;
        public float DragSpeed => settings.dragSpeed;

        private void Awake()
        {
            ore = GetComponent<OreItem>();
            body = GetComponent<Rigidbody>();
            scrape = GetComponent<AudioSource>();
            debris = GetComponentInChildren<ParticleSystem>();
        }

        // Every machine: one of the models and colours of OreShapes.Great.cs, the seed says which.
        internal void Dress(int seed, MeshCollider shape)
        {
            var model = ore.Visual.GetComponent<MeshRenderer>();
            if (!template) template = model.sharedMaterial;
            var (look, hull) = OreShapes.BuildGreat(seed, transform.localScale.x);
            model.GetComponent<MeshFilter>().sharedMesh = look;
            model.sharedMaterials = Materials;
            debris.GetComponent<ParticleSystemRenderer>().sharedMaterial = Materials[0];
            shape.sharedMesh = null;
            shape.sharedMesh = hull;
            body.ResetInertiaTensor();
        }

        internal Material[] Materials => OreShapes.GreatMaterials(ore.ShapeSeed, template ? template : ore.Template);

        public void ServerSetup(float kg)
        {
            // Steps of 4 meet all 15 models before one comes again, steps of 3 all 8 colours.
            if (nextModel < 0)
            {
                nextModel = Random.Range(0, OreShapes.GreatModels);
                nextColour = Random.Range(0, OreShapes.GreatColours);
            }
            nextModel = (nextModel + 4) % OreShapes.GreatModels;
            nextColour = (nextColour + 3) % OreShapes.GreatColours;
            ore.ServerSetup(OreCatalog.Main.HeavyTypeId, kg, OreShapes.GreatSeed(nextModel, nextColour));
        }

        public override void OnNetworkSpawn()
        {
            partnerId.OnValueChanged += ChangePartner;
            ChangePartner(Empty, partnerId.Value);
            SpawnCrust();
        }

        public override void OnNetworkDespawn()
        {
            DespawnCrust();
            partnerId.OnValueChanged -= ChangePartner;
            lastSolo = null;
            scrape.Stop();
            if (reflectedDrag) reflectedDrag.Stop();
            scrape.volume = 0;
            debris.Clear();
            if (partner) partner.Detach(ore);
            partner = null;
        }

        private void ChangePartner(ulong before, ulong after)
        {
            if (partner && partner != ore.Carrier) partner.Detach(ore);
            partner = null;
            if (Paired && NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(after, out var obj)
                && obj.TryGetComponent(out partner)) partner.Attach(ore);
        }

        internal bool TryJoin(PlayerCarry player)
        {
            if (!IsServer || Paired || !ore.Carrier || player.Loose || player.Left != null ||
                Vector3.Distance(ore.Carrier.transform.position, player.transform.position) > settings.maxSeparation)
                return false;
            apart = 0f;
            partnerId.Value = player.NetworkObjectId;
            return true;
        }

        internal void ClearPartner() => partnerId.Value = Empty;

        internal void Leave(PlayerCarry player, bool hover)
        {
            if (!IsServer || !ore.IsCarried) return;
            if (player == partner) ClearPartner();
            else if (player == ore.Carrier)
            {
                if (partner && partner.IsSpawned)
                {
                    ore.SetCarrier(partner);
                    ClearPartner();
                }
                else ore.ServerRelease(body.position, body.rotation, hover);
            }
        }

        private void Update()
        {
            Shine();
            if (Paired && !partner && IsSpawned) ChangePartner(Empty, partnerId.Value);
        }

        // Use the replicated positions on each client. No per-frame audio RPCs.
        private void LateUpdate()
        {
            if (!IsSpawned) return;
            Ride();
            if (!IsClient || Time.deltaTime <= 0) return;
            var solo = !Paired && ore.IsCarried ? ore.Carrier : null;
            var rock = transform.position;
            var player = solo ? solo.transform.position : Vector3.zero;
            var delta = Vector3.ProjectOnPlane(rock - lastRock, Vector3.up);
            float distance = delta.magnitude;
            if (!solo || lastSolo != solo)
            {
                movingUntil = chipDistance = speed = 0;
            }
            else if (Vector3.ProjectOnPlane(player - lastPlayer, Vector3.up).sqrMagnitude > .000001f)
                movingUntil = Time.time + .1f;
            lastPlayer = player;
            lastRock = rock;
            lastSolo = solo;

            float dt = Time.deltaTime;
            float gain = 0;
            if (Time.time < movingUntil && distance < .6f &&
                Physics.Raycast(rock, Vector3.down, out var floor, .64f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                floor.normal.y > .45f && floor.collider is not CharacterController)
            {
                speed = Mathf.Lerp(speed, Mathf.Min(distance / dt, 3f), 1 - Mathf.Exp(-14 * dt));
                float effort = Mathf.Clamp01(speed / 1.4f);
                gain = .65f * Mathf.Sqrt(effort);
                if (!scrape.isPlaying && gain > .08f)
                {
                    scrape.time = Random.value * scrape.clip.length * .95f;
                    pitchBase = Random.Range(.83f, .94f);
                    scrape.Play();
                }
                float texture = Mathf.PerlinNoise(Time.time * 2, pitchBase * 13f) - .5f;
                scrape.pitch = pitchBase + .17f * effort + .08f * texture;
                gain *= 1f + .12f * texture;
                chipDistance += distance;
                while (chipDistance >= .065f)
                {
                    chipDistance -= .065f;
                    var back = -delta.normalized;
                    var side = Vector3.Cross(floor.normal, back) * Random.Range(-.34f, .34f);
                    debris.Emit(new ParticleSystem.EmitParams {
                        position = floor.point + Vector3.ProjectOnPlane(back * .36f + side, floor.normal)
                            + floor.normal * .035f,
                        velocity = floor.normal * Random.Range(.65f, 1.4f) + back * .45f + side * 1.7f,
                        startSize = Random.Range(.022f, .055f)
                    }, 1);
                }
            }
            else speed = 0;
            UpdateReflectedDrag(gain, dt);
            scrape.volume = Mathf.MoveTowards(scrape.volume, gain * directGain, dt * 6f);
            if (scrape.volume == 0 && scrape.isPlaying) scrape.Stop();
        }

        private void UpdateReflectedDrag(float gain, float dt)
        {
            if (gain <= 0) { nextTrace = reflectionGain = 0; directGain = 1; }
            else if (Time.time >= nextTrace && Camera.main)
            {
                nextTrace = Time.time + .09f;
                var listener = Camera.main.transform.position;
                bool direct = AcousticWall.Trace(transform.position, listener, 28f, out var path, out _);
                AcousticWall.ApplyOcclusion(scrape, direct, Vector3.Distance(transform.position, listener));
                directGain = direct ? 1f : .26f;
                float delay = (path.distance - Vector3.Distance(transform.position, listener)) / 343f;
                reflectionGain = delay > .002f ? path.gain * .65f : 0;
                if (reflectionGain > .02f)
                {
                    if (!reflectedDrag)
                    {
                        reflectedDrag = new GameObject("Drag reflection").AddComponent<AudioSource>();
                        reflectedDrag.transform.SetParent(transform, false);
                        reflectedDrag.gameObject.AddComponent<AudioLowPassFilter>().cutoffFrequency = 3200;
                        reflectedDrag.loop = true;
                        reflectedDrag.clip = scrape.clip;
                        reflectedDrag.dopplerLevel = 0;
                        reflectedDrag.spatialBlend = 1;
                        reflectedDrag.rolloffMode = AudioRolloffMode.Linear;
                        reflectedDrag.maxDistance = 28;
                        reflectedDrag.volume = 0;
                    }
                    reflectedDrag.transform.position = path.point;
                    if (!reflectedDrag.isPlaying)
                    {
                        reflectedDrag.time = scrape.time;
                        reflectedDrag.PlayDelayed(delay);
                    }
                }
            }
            if (!reflectedDrag) return;
            reflectedDrag.pitch = scrape.pitch;
            reflectedDrag.volume = Mathf.MoveTowards(reflectedDrag.volume, gain * reflectionGain, dt * 3);
            if (reflectedDrag.volume == 0 && reflectedDrag.isPlaying) reflectedDrag.Stop();
        }

        private void FixedUpdate()
        {
            if (IsSpawned && IsServer && Buried && !body.isKinematic) body.isKinematic = true;
            if (!IsSpawned || !IsServer || !ore.Carrier)
            {
                dragged = 0f;
                previous = body.position;
                return;
            }
            if (Paired) Together();
            // Whoever rides on the train or the lift has it placed every frame, see Ride.
            if (FloorOf(ore.Carrier) != Platforms.None)
            {
                dragged = 0f;
                previous = body.position;
                return;
            }
            var target = InHands(ore.Carrier, partner);
            // Its carriers were moved to another place.
            if (Vector3.Distance(body.position, target) > Jump)
            {
                body.position = previous = target;
                GetComponent<NetworkTransform>().Teleport(target, body.rotation, transform.localScale);
            }
            else body.position = Vector3.MoveTowards(body.position, target, 10f * Time.fixedDeltaTime);
            if (!partner)
            {
                dragged += Vector3.ProjectOnPlane(body.position - previous, Vector3.up).magnitude;
                if (dragged >= .8f)
                {
                    dragged = 0;
                    GameEvents.RaiseNoiseMade(new NoiseInfo { Kind = NoiseKind.CrystalDrag,
                        Position = body.position, Radius = settings.noiseRadius, SourceClientId = ore.Carrier.OwnerClientId });
                }
            }
            else dragged = 0;
            previous = body.position;
        }

        // Host: a partner who walked off lets go. On the way to a cave and back the two machines may stand in different
        // places for a while, that does not count.
        private void Together()
        {
            bool moving = GameServices.Train is { Stage: TrainStage.Leaving or TrainStage.Loading or TrainStage.Arriving };
            if (partner && partner.IsSpawned && (moving ||
                Vector3.Distance(ore.Carrier.transform.position, partner.transform.position) <= settings.maxSeparation))
            {
                apart = 0f;
                return;
            }
            apart += Time.fixedDeltaTime;
            if (!partner || !partner.IsSpawned || apart > Patience)
            {
                apart = 0f;
                ClearPartner();
            }
        }

        private static int FloorOf(PlayerCarry player) =>
            player && player.TryGetComponent<PlatformRider>(out var rider) && Platforms.Get(rider.Platform) ? rider.Platform : Platforms.None;

        // On a moving floor the crystal would lag behind, so every machine puts it into the hands of its own copies of the
        // carriers, after PlatformRider has placed those.
        private void Ride()
        {
            int floor = FloorOf(ore.Carrier);
            if (floor == Platforms.None) return;
            Physics.SyncTransforms();
            var target = InHands(ore.Carrier, FloorOf(partner) == floor ? partner : null);
            transform.position = target;
            if (IsServer) body.position = target;
        }

        // Where it hangs between two carriers, or lies in front of one who drags it. Never behind a wall.
        private Vector3 InHands(PlayerCarry one, PlayerCarry two)
        {
            var first = one.transform;
            var start = first.position + Vector3.up;
            var target = first.position + first.forward * 1.12f + Vector3.up * .52f;
            if (two)
            {
                target = (first.position + two.transform.position) * .5f + Vector3.up * 1.05f;
                // Side by side, hold it out in front. Facing each other, hold it between players.
                target += (first.forward + two.transform.forward) * .43f;
            }
            var offset = target - start;
            float distance = offset.magnitude;
            int count = Physics.SphereCastNonAlloc(start, .48f, offset.normalized, hits, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (hits[i].collider is CharacterController) continue;
                distance = Mathf.Min(distance, Mathf.Max(0, hits[i].distance - .02f));
            }
            target = start + offset.normalized * distance;
            if (!two && Physics.Raycast(target + Vector3.up * .4f, Vector3.down, out var floor,
                    1.6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                target.y = floor.point.y + .51f;
            return target;
        }
    }
}
