using UnityEngine;

namespace MineYourBusiness.Player
{
    // Local debris without physics: flies out, bounces once on the floor below and shrinks away.
    // It never touches players, ores or the monster.
    internal sealed class OreRubble : MonoBehaviour
    {
        private static Mesh[] stones;
        private static Material plain, broken;
        private Vector3 velocity, spin;
        private float floor, age, life, size;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            stones = null;
            plain = null;
        }

        // The ordinary material of loose stone, known from the first ore of a cave.
        internal static void Use(Material stone) => plain = stone;

        // A piece of bare cave wall comes off, in the colour of that wall.
        internal static void Wall(Vector3 point, Vector3 normal)
        {
            if (!plain || Core.GameServices.World == null || !Core.GameServices.World.WallLook(point, out _, out var look)) return;
            if (!broken) broken = new Material(plain);
            broken.SetColor("_BaseColor", Color.Lerp(new Color32(look.r, look.g, look.b, 255), Color.white, .12f));
            Burst(point + normal * .06f, broken, .075f, 7, 2.4f, normal);
            Burst(point + normal * .06f, broken, .035f, 8, 3.1f, normal);
        }

        internal static void Burst(Vector3 center, Material material, float size, int count, float speed, Vector3 away = default)
        {
            if (stones == null || !stones[0])
            {
                stones = new Mesh[6];
                for (int i = 0; i < stones.Length; i++) stones[i] = OreShapes.Rock(101 + i, 1f);
            }
            // One ray for the whole burst is enough: the pieces stay close.
            float floor = Physics.Raycast(center, Vector3.down, out var hit, 6f, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore) ? hit.point.y : center.y - 6f;
            var view = Camera.main;
            var toView = view ? (view.transform.position - center).normalized : Vector3.zero;
            for (int i = 0; i < count; i++)
            {
                var piece = new GameObject("Rubble");
                piece.AddComponent<MeshFilter>().sharedMesh = stones[Random.Range(0, stones.Length)];
                piece.AddComponent<MeshRenderer>().sharedMaterial = material;
                var rubble = piece.AddComponent<OreRubble>();
                var way = Random.onUnitSphere;
                way.y = Mathf.Abs(way.y) * .8f + .2f;
                way += away * .35f;
                // Never fly into the player's face: turn that part of the push sideways.
                float close = Vector3.Dot(way, toView);
                if (close > 0f) way -= toView * (close * 1.25f);
                piece.transform.SetPositionAndRotation(center + way * size * .5f, Random.rotation);
                rubble.size = size * Random.Range(.5f, 1f);
                rubble.velocity = way * speed * Random.Range(.55f, 1.1f);
                rubble.spin = Random.insideUnitSphere * 540f;
                rubble.life = Random.Range(1.3f, 2.4f);
                rubble.floor = floor + rubble.size * .4f;
                piece.transform.localScale = Vector3.one * rubble.size;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            age += dt;
            if (age >= life)
            {
                Destroy(gameObject);
                return;
            }
            velocity += Physics.gravity * dt;
            var place = transform.position + velocity * dt;
            if (place.y < floor && velocity.y < 0f)
            {
                place.y = floor;
                velocity = velocity.y < -1.2f
                    ? new Vector3(velocity.x * .5f, -velocity.y * .28f, velocity.z * .5f) : Vector3.zero;
                spin *= .4f;
            }
            transform.position = place;
            transform.Rotate(spin * dt, Space.World);
            transform.localScale = Vector3.one * (size * Mathf.Clamp01((life - age) / .45f));
        }
    }
}
