using UnityEngine;
using UnityEngine.Rendering;

namespace MineYourBusiness.Monsters
{
    // Local ballistic droplets, with short-lived splashes projected on the surface they hit.
    public sealed class EarBleeding : MonoBehaviour
    {
        [SerializeField] private Material fluid;
        [SerializeField] private Transform[] tips;
        private struct Drop
        {
            public Transform shape;
            public Vector3 velocity;
            public float size, life;
            public bool stain, spray;
        }

        private readonly Drop[] pool = new Drop[256];
        private readonly Vector3[] last = new Vector3[2];
        private readonly float[] fill = new float[2];
        private MonsterAI brain;
        private int cursor;
        private bool ready;
        private Mesh mesh;
        private Transform container;

        private void Awake()
        {
            brain = GetComponent<MonsterAI>();
            mesh = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
        }

        private void OnDestroy()
        {
            if (container) Destroy(container.gameObject);
        }

        private void OnDisable()
        {
            ready = false;
            foreach (var drop in pool)
                if (drop.shape) drop.shape.gameObject.SetActive(false);
        }

        private void Spawn(Vector3 point, Vector3 velocity, float size, bool spray)
        {
            ref var d = ref pool[cursor];
            cursor = (cursor + 1) % pool.Length;
            if (!d.shape)
            {
                var part = new GameObject("Blood bead");
                part.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = part.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = fluid;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                d.shape = part.transform;
                if (!container) container = new GameObject("Blood in world space").transform;
                d.shape.SetParent(container, false);
            }
            d.shape.gameObject.SetActive(true);
            d.shape.position = point;
            d.shape.localScale = Vector3.one * size;
            d.velocity = velocity;
            d.size = size;
            d.life = 1.8f;
            d.stain = false;
            d.spray = spray;
        }

        private void LateUpdate()
        {
            if (!brain.IsSpawned || !brain.IsClient || Time.deltaTime <= 0) return;
            float dt = Time.deltaTime;
            float flow = Mathf.InverseLerp(.29f, .94f, brain.Bleeding);
            for (int i = 0; i < pool.Length; i++)
            {
                ref var d = ref pool[i];
                if (!d.shape || !d.shape.gameObject.activeSelf) continue;
                d.life -= dt;
                if (d.life <= 0) { d.shape.gameObject.SetActive(false); continue; }
                if (d.stain)
                {
                    float s = d.size * Mathf.Clamp01(d.life * 1.8f);
                    d.shape.localScale = new Vector3(s, .004f, s * .77f);
                    continue;
                }
                Vector3 travel = d.velocity * dt + .5f * Physics.gravity * (dt * dt);
                d.velocity += Physics.gravity * dt;
                if (Physics.Raycast(d.shape.position, travel.normalized, out var hit, travel.magnitude,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && !(hit.collider is CharacterController))
                {
                    d.shape.SetPositionAndRotation(hit.point + hit.normal * .004f,
                        Quaternion.FromToRotation(Vector3.up, hit.normal));
                    d.life = d.spray ? .95f : 3.2f;
                    d.size *= Random.Range(1.9f, 3.2f);
                    d.stain = true;
                    if (!d.spray)
                        for (int j = 0; j < 2; j++)
                            Spawn(d.shape.position, hit.normal * Random.Range(.32f, 1f) +
                                Vector3.ProjectOnPlane(Random.insideUnitSphere, hit.normal) * 1.35f,
                                Random.Range(.009f, .021f), true);
                    continue;
                }
                d.shape.SetPositionAndRotation(d.shape.position + travel,
                    Quaternion.FromToRotation(Vector3.up, d.velocity.normalized));
                d.shape.localScale = new Vector3(1, 1 + Mathf.Min(2.4f, d.velocity.magnitude * .45f), 1) * d.size;
            }
            for (int i = 0; i < tips.Length; i++)
            {
                var point = tips[i].position;
                var v = ready ? Vector3.ClampMagnitude((point - last[i]) / dt, 6) : Vector3.zero;
                last[i] = point;
                if (flow <= 0) { fill[i] = 0; continue; }
                fill[i] += dt * (1 + 16 * flow * flow);
                if (fill[i] < 1) continue;
                fill[i] = Random.Range(0f, .26f);
                Spawn(point, v * .76f + Vector3.down * .57f + Random.insideUnitSphere * .38f,
                    Random.Range(.004f, .009f) * (.75f + .58f * flow), false);
            }
            ready = true;
        }

    }
}
