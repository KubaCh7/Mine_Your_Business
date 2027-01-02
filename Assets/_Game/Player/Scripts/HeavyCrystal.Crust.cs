using MineYourBusiness.Core;
using Unity.Netcode;
using UnityEngine;

namespace MineYourBusiness.Player
{
    // The big crystal as it is found: stuck in a ring of stones, with a light and a beam of its own colour, so that
    // it is seen across the cave. Each blow of a pickaxe takes the nearest stone away, with the last one it is loose.
    public sealed partial class HeavyCrystal
    {
        private const float Sunk = .1f;        // metres it sits deeper than it lies
        private readonly NetworkVariable<int> crust = new();   // one bit for each stone that is left, 0 = loose
        private bool bury;
        private float blows;                   // host: parts of a stone a better pickaxe has earned
        private GameObject stones, beam;
        private Mesh crustLook, crustHull;
        private Light glow;
        private float evenness = 1f;           // yellow looks brighter than blue at the same power

        private int Stones => Mathf.Clamp(settings.stones, 3, 24);
        private int All => (1 << Stones) - 1;
        public bool Buried => IsSpawned && crust.Value != 0;
        // For the hint: stones gone out of all.
        internal string Dug => Stones - Left(crust.Value) + "/" + Stones;

        private static int Left(int bits)
        {
            int count = 0;
            for (; bits != 0; bits &= bits - 1) count++;
            return count;
        }

        public void ServerBury() => bury = true;

        private void SpawnCrust()
        {
            if (IsServer)
            {
                crust.Value = bury ? All : 0;
                blows = 0f;
                if (bury)
                {
                    transform.position += Vector3.down * Sunk;
                    body.position = transform.position;
                    body.isKinematic = true;
                }
                bury = false;
            }
            crust.OnValueChanged += CrustChanged;
            if (!glow)
            {
                glow = new GameObject("Crystal light").AddComponent<Light>();
                glow.transform.SetParent(transform, false);
                glow.type = LightType.Point;
                glow.range = settings.lightRange;
                glow.shadows = LightShadows.None;
            }
            glow.enabled = true;
            glow.color = OreShapes.GreatShine(ore.ShapeSeed);
            evenness = Mathf.Clamp(.47f / glow.color.grayscale, .6f, 1.3f);
            if (!Buried) return;
            stones = new GameObject("Crystal crust") { layer = gameObject.layer };
            stones.transform.SetParent(transform, false);
            stones.AddComponent<MeshFilter>();
            stones.AddComponent<MeshRenderer>().sharedMaterials = Materials;
            crustHull = OreShapes.BuildCrust(ore.ShapeSeed, All, Stones, transform.localScale.x, false);
            var hull = stones.AddComponent<MeshCollider>();
            hull.convex = true;
            hull.sharedMesh = crustHull;
            ShowCrust();
            RaiseBeam();
        }

        private void DespawnCrust()
        {
            crust.OnValueChanged -= CrustChanged;
            bury = false;
            ClearCrust();
        }

        public override void OnDestroy()
        {
            ClearCrust();
            base.OnDestroy();
        }

        private void ClearCrust()
        {
            if (stones)
            {
                // At once: a physics step can come before the end of this frame.
                stones.SetActive(false);
                Destroy(stones);
            }
            if (beam)
            {
                Destroy(beam.GetComponent<MeshFilter>().sharedMesh);
                Destroy(beam.GetComponent<MeshRenderer>().sharedMaterial);
                Destroy(beam);
            }
            if (crustLook) Destroy(crustLook);
            if (crustHull) Destroy(crustHull);
            stones = beam = null;
            crustLook = crustHull = null;
        }

        private void ShowCrust()
        {
            var old = crustLook;
            crustLook = OreShapes.BuildCrust(ore.ShapeSeed, crust.Value, Stones, transform.localScale.x, true);
            stones.GetComponent<MeshFilter>().sharedMesh = crustLook;
            if (old) Destroy(old);
        }

        private Vector3 StoneAt(int i) => transform.TransformPoint(OreShapes.CrustAt(i, Stones) / transform.localScale.x);

        // Host: one blow. True when it came loose.
        internal bool ServerHit(Vector3 point)
        {
            if (!IsServer || !Buried) return false;
            int left = crust.Value;
            for (blows += 1f + CrewUpgrades.Of(Upgrade.Digging); blows >= 1f && left != 0; blows--)
            {
                int nearest = -1;
                float best = float.MaxValue;
                for (int i = 0; i < Stones; i++)
                {
                    float distance = (StoneAt(i) - point).sqrMagnitude;
                    if ((left & 1 << i) == 0 || distance >= best) continue;
                    best = distance;
                    nearest = i;
                }
                // More stones than that were only possible with other settings.
                if (nearest < 0) left = 0;
                else left &= ~(1 << nearest);
            }
            crust.Value = left;
            if (left != 0) return false;
            // Out of its hole with a small jump. That never damages it.
            body.isKinematic = false;
            body.position += Vector3.up * (Sunk + .04f);
            body.linearVelocity = Vector3.up * 1.3f;
            body.angularVelocity = Vector3.zero;
            body.WakeUp();
            ore.ServerSettle();
            return true;
        }

        // Host: somebody moved it to another place.
        internal void ServerFree()
        {
            if (IsServer && Buried) crust.Value = 0;
        }

        private void CrustChanged(int before, int now)
        {
            if (!stones) return;
            for (int i = 0; i < Stones; i++)
            {
                if ((before & ~now & 1 << i) == 0) continue;
                var at = StoneAt(i);
                var away = Vector3.ProjectOnPlane(at - transform.position, Vector3.up).normalized;
                OreRubble.Burst(at, Materials[OreShapes.RockPart], .13f, 7, 2.4f, away);
                OreRubble.Burst(at, Materials[OreShapes.RockPart], .05f, 9, 3.2f, away);
                OreRubble.Burst(at + Vector3.up * .2f, Materials[0], .035f, 4, 3f, away);
            }
            if (now == 0) ClearCrust();
            else ShowCrust();
        }

        // Brighter as long as it waits in the rock, quiet in the hands, where it would blind the carriers.
        private void Shine()
        {
            if (!glow) return;
            glow.enabled = IsSpawned && !ore.Broken;
            float power = Buried ? 1f + .22f * Mathf.Sin(Time.time * 1.9f) : ore.IsCarried ? .25f : .55f;
            glow.intensity = settings.lightPower * power * evenness;
            // Over the crystal: a light inside of it would reach only the floor round it.
            glow.transform.position = transform.position + Vector3.up * .95f;
        }

        private void RaiseBeam()
        {
            var shader = Resources.Load<Shader>("CaveTest/Shaft");
            if (!shader || settings.beamPower <= 0f) return;
            float height = settings.beamHeight;
            var foot = transform.position + Vector3.down * .3f;
            // It ends at the ceiling.
            if (Physics.Raycast(transform.position + Vector3.up, Vector3.up, out var roof, height, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                height = roof.point.y - foot.y + .5f;
            const int Sides = 20;
            var points = new Vector3[(Sides + 1) * 2];
            var normals = new Vector3[points.Length];
            var uv = new Vector2[points.Length];
            var faces = new int[Sides * 6];
            for (int i = 0; i <= Sides; i++)
            {
                float a = i * Mathf.PI * 2f / Sides;
                var way = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                points[i * 2] = way * .5f;
                points[i * 2 + 1] = way * .95f + Vector3.up * height;
                normals[i * 2] = normals[i * 2 + 1] = way;
                uv[i * 2] = new Vector2(i / (float)Sides, 0f);
                uv[i * 2 + 1] = new Vector2(i / (float)Sides, 1f);
                if (i == Sides) break;
                int k = i * 6, v = i * 2;
                (faces[k], faces[k + 1], faces[k + 2], faces[k + 3], faces[k + 4], faces[k + 5]) = (v, v + 1, v + 2, v + 2, v + 1, v + 3);
            }
            var mesh = new Mesh { name = "Crystal beam", vertices = points, normals = normals, uv = uv, triangles = faces };
            mesh.RecalculateBounds();
            var material = new Material(shader);
            material.SetColor("_Color", glow.color);
            material.SetFloat("_Power", settings.beamPower * evenness);
            beam = new GameObject("Crystal beam");
            beam.AddComponent<MeshFilter>().sharedMesh = mesh;
            var draw = beam.AddComponent<MeshRenderer>();
            draw.sharedMaterial = material;
            draw.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            draw.receiveShadows = false;
            // Stays upright and of its own size.
            beam.transform.SetPositionAndRotation(foot, Quaternion.identity);
            beam.transform.SetParent(transform, true);
        }
    }
}
