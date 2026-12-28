using MineYourBusiness.Player;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MineYourBusiness.Monsters
{
    internal sealed class BroodView
    {
        private readonly Transform root, rim;
        private readonly BroodArt art;
        private readonly int seed;
        private const int Size = 84;
        private readonly MeshFilter[] swarm = new MeshFilter[Size];
        private readonly Vector3[] routes = new Vector3[Size];
        private bool scattered;
        private double began;
        private readonly AudioSource sound;
        private readonly AudioClip rustle, fall;

        internal BroodView(BroodArt kit, Transform parent, int index)
        {
            seed = 41 + index * 257;
            art = kit;
            root = new GameObject("Brood " + index).transform;
            root.SetParent(parent,false);
            rim = kit.Part(root,kit.rim);
            sound = root.gameObject.AddComponent<AudioSource>();
            sound.spatialBlend = 1;
            sound.minDistance = 1.5f;
            sound.maxDistance = 11;
            sound.rolloffMode = AudioRolloffMode.Linear;
            var settings = Resources.Load<CaveEncounterSettings>("CaveEncounterSettings");
            if (settings.monsterPrefab && settings.monsterPrefab.TryGetComponent<MonsterAI>(out var brain))
            {
                rustle = brain.Settings.scuttle;
                fall = brain.Settings.clawStone;
            }
        }

        private void CreateSwarm()
        {
            for (int i = 0; i < Size; i++)
            {
                var spider = art.Part(root,art.spider[0]);
                spider.localScale = Vector3.one * (.45f + .38f * Hash(i));
                swarm[i] = spider.GetComponent<MeshFilter>();
            }
        }

        private float Hash(int i) => Mathf.Repeat(Mathf.Sin(i * 73.317f + seed) * 3894.42f,1);
        private static Vector3 Radial(float r) => new(Mathf.Cos(r),0,Mathf.Sin(r));
        private static float Smooth(float a, float b, float t) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));

        internal void Draw(SpiderColony.Pit pit, float age, CaveEncounterSettings settings)
        {
            root.position = pit.Point;
            var cam = Camera.main;
            bool nearby = cam && (cam.transform.position - pit.Point).sqrMagnitude < 24*24;
            if (root.gameObject.activeSelf != nearby) root.gameObject.SetActive(nearby);
            if (!nearby) return;
            if (!swarm[0]) CreateSwarm();
            if (began != pit.Began)
            {
                began = pit.Began;
                scattered = false;
                if (pit.Active && rustle) { sound.pitch = 1.45f; sound.PlayOneShot(rustle,.68f); }
            }
            float elapsed = age - settings.pullSeconds - settings.darknessSeconds - settings.ejectSeconds;
            if (elapsed >= 0 && !scattered)
            {
                scattered = true;
                Scatter(pit.Point);
                if (fall) { sound.pitch = .68f; sound.PlayOneShot(fall,.8f); }
                if (rustle) sound.PlayOneShot(rustle,.6f);
            }
            float collapse = Smooth(0,.52f,elapsed);
            rim.localScale = Vector3.one * (1-collapse);
            rim.localPosition = Vector3.down * (.18f * collapse);
            float t = Time.time;
            float grab = Smooth(0,.34f,age/settings.pullSeconds) * (1-Smooth(.48f,.94f,age/settings.pullSeconds));
            float curl = Smooth(.26f,.44f,age/settings.pullSeconds);
            var toward = Vector3.ProjectOnPlane(pit.From-pit.Point,Vector3.up);
            var rotation = Quaternion.LookRotation(toward.sqrMagnitude > .001f ? toward : Vector3.forward);
            for (int i = 0; i < Size; i++)
            {
                float phase = i * 2.4f + seed;
                float r = Mathf.Sqrt((i+.5f)/Size) * .71f;
                float angle = phase + .34f * Mathf.Sin(t*2.7f + phase) + t * (i%2 == 0 ? 1 : -1);
                var dir = Radial(angle);
                var pos = dir * (r + .045f*Mathf.Sin(phase + t*8)) + Vector3.up * (.085f+.145f*r*r*2);
                var heading = Radial(angle + (i%2 == 0 ? 1.57f : -1.57f));
                if (grab > 0 && i < 75)
                {
                    var arm = Hand(i,toward.magnitude,curl,t);
                    pos = Vector3.Lerp(pos,rotation*arm,grab);
                    heading = Vector3.Slerp(heading,rotation*Vector3.forward,grab);
                }
                if (elapsed > 0)
                {
                    float run = Mathf.Clamp01(elapsed/settings.scatterSeconds);
                    pos = Vector3.Lerp(pos,routes[i],1-Mathf.Pow(1-run,2));
                    heading = routes[i].normalized;
                    pos.y += .2f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(run*5));
                    pos.y -= .35f * Smooth(.68f,1,run);
                }
                var mesh = swarm[i];
                mesh.transform.localPosition = pos;
                mesh.transform.localRotation = Quaternion.LookRotation(heading);
                var frame = art.spider[(i+(int)(t*24)) % art.spider.Length];
                if (mesh.sharedMesh != frame) mesh.sharedMesh = frame;
            }
        }

        private static Vector3 Hand(int i, float length, float curl, float t)
        {
            // Forearm spirals up from the shaft, then five chains close around the miner.
            var wrist = new Vector3(0,.63f,length-.32f);
            var palm = new Vector3(0,.84f,length-.17f);
            if (i < 25)
            {
                float k = i / 24f;
                return Vector3.Lerp(Vector3.up*.12f,wrist,k) + Radial(2.4f*i + t*3) * .108f +
                    Vector3.up * (.15f*Mathf.Sin(k*Mathf.PI));
            }
            if (i < 40) return Vector3.Lerp(wrist,palm,(i-25)/14f)
                + new Vector3((i%5-2)*.082f,.025f*Mathf.Sin(t*13+i),0);
            int digit = (i-40)/7;
            float joint = (i-40)%7 / 6f;
            float side = digit-2;
            float reach = digit == 0 ? .29f : .45f-.055f*Mathf.Abs(side);
            var knuckle = palm + new Vector3(side*.096f,digit==0 ? -.14f : 0,0);
            float arc = joint * (1.1f + curl*2.2f);
            return knuckle + new Vector3(side*joint*.063f - curl*side*joint*joint*.12f,
                reach*Mathf.Sin(arc)*.81f,reach*(1-Mathf.Cos(arc))*.57f)
                + Vector3.up*.013f*Mathf.Sin(17*t+i);
        }

        private void Scatter(Vector3 center)
        {
            for (int i = 0; i < Size; i++)
            {
                Vector3 dir = Radial(6.283f*Hash(i+93) + (float)began);
                float distance = 1.7f+Hash(i)*3.1f;
                if (Physics.Raycast(center+Vector3.up*.17f,dir,out var wall,distance,Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore)) distance = Mathf.Max(.35f,wall.distance-.1f);
                Vector3 end = center + dir*distance;
                if (Physics.Raycast(end+Vector3.up*.55f,Vector3.down,out var floor,1.8f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) end = floor.point;
                else end.y -= 2;
                routes[i] = end-center;
            }
        }

        internal void Dispose() => Object.Destroy(root.gameObject);
    }

    internal sealed class FangView
    {
        private readonly Transform root;
        private readonly Transform[] marks = new Transform[5];
        private readonly bool local;
        internal static float Angle(int index) => 43 + index * 9;

        internal FangView(BroodArt art, Transform parent, bool self)
        {
            local = self;
            root = new GameObject("Venom").transform;
            root.SetParent(parent,false);
            if (self) art.Part(root,art.arm);
            for (int i = 0; i < marks.Length; i++) marks[i] = art.Part(root,art.tooth);
        }

        internal void Hide() => root.gameObject.SetActive(false);
        internal void Show(bool show, Transform eye, Transform body)
        {
            root.gameObject.SetActive(show);
            if (!show) return;
            root.rotation = body.rotation;
            root.position = local ? eye.position + Vector3.down*.5f + body.forward*.24f : body.position;
        }

        internal Vector3 Position(int slot) => root.TransformPoint(0,.069f,.431f/Mathf.Tan(Angle(slot)*Mathf.Deg2Rad)-.24f);
        internal void Mark(int slot, Vector3 pos, bool active)
        {
            var tooth = marks[slot];
            tooth.gameObject.SetActive(active);
            tooth.position = pos;
            tooth.localRotation = local ? Quaternion.identity : Quaternion.Euler(68,0,0);
        }

        internal void Dispose() => Object.Destroy(root.gameObject);
    }
}
