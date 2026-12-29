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
            rim.localPosition = Vector3.up * (.025f - .205f * collapse);
            float t = Time.time;
            float beat = age / settings.pullSeconds;
            bool detail = (cam.transform.position - pit.Point).sqrMagnitude < 49 || pit.Active;
            var toward = Vector3.ProjectOnPlane(pit.From-pit.Point,Vector3.up);
            for (int i = 0; i < Size; i++)
            {
                float phase = i * 2.4f + seed;
                float r = .695f * Mathf.Sqrt((i+.5f)/Size);
                float angle = phase + .34f*Mathf.Sin(t*2.7f + phase) + t*(i%2 == 0 ? 1 : -1);
                var dir = Radial(angle);
                float radius = r + .042f*Mathf.Sin(phase+t*8);
                var pos = dir*radius + Vector3.up*(.09f+.198f*Smooth(.335f,.593f,radius));
                var facing = Quaternion.LookRotation(Radial(angle + (i%2 == 0 ? 1.57f : -1.57f)));
                float size = .44f + .33f*Hash(i);
                if (beat >= 0 && beat < .96f && i < 75)
                    FormHand(i,toward,beat,t,ref pos,ref facing,ref size);
                if (elapsed > 0)
                {
                    float run = Mathf.Clamp01(elapsed/settings.scatterSeconds);
                    pos = Vector3.Lerp(pos,routes[i],1-Mathf.Pow(1-run,2));
                    facing = Quaternion.LookRotation(routes[i]);
                    pos.y += .2f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(run*5));
                    pos.y -= .35f * Smooth(.68f,1,run);
                }
                var mesh = swarm[i];
                mesh.transform.localPosition = pos;
                mesh.transform.localRotation = facing;
                mesh.transform.localScale = Vector3.one * size;
                var frame = !detail ? art.distant : art.spider[(i+(int)(t*24)) % art.spider.Length];
                if (mesh.sharedMesh != frame) mesh.sharedMesh = frame;
            }
        }

        // Local +Z points from the throat to the miner. The palm faces their eyes.
        // Each spider has a destination on a bone and a different time to climb into place.
        private static readonly float[] Length = { .38f, .52f, .595f, .54f, .42f };
        private static readonly float[] Spread = { -63, -21, -6, 11, 31 };

        private static void FormHand(int i, Vector3 toward, float beat, float time, ref Vector3 pos,
            ref Quaternion facing, ref float size)
        {
            float distance = Mathf.Max(.04f, toward.magnitude);
            var azimuth = Quaternion.LookRotation(toward.sqrMagnitude > .001f ? toward : Vector3.forward);
            float reach = Smooth(.645f, .77f, beat);
            float sink = Smooth(.735f, .955f, beat);
            float tilt = -Mathf.Atan2(.84f, distance) * Mathf.Rad2Deg;
            var plane = Quaternion.Euler(tilt * (1 - .75f*reach), 0, -7 + 11*reach);
            var palm = Vector3.Lerp(new Vector3(0,.745f,-.05f), new Vector3(0,.925f,distance-.34f), reach);
            palm = Vector3.Lerp(palm, new Vector3(0,.04f,0), sink);
            var wrist = palm - plane*Vector3.up*.235f;
            float delay, targetSize;
            Vector3 point, direction;
            if (i < 16)
            {
                float u = (i / 2) / 7f;
                float angle = u*4.4f + time*1.6f + (i%2)*Mathf.PI;
                point = Vector3.Lerp(Vector3.up*.145f, wrist, u) + Radial(angle)*(.093f-.025f*u);
                direction = wrist - Vector3.up*.145f;
                delay = .015f + .126f*u;
                targetSize = .86f;
            }
            else if (i < 40)
            {
                int row = (i-16)/5;
                float x = ((i-16)%5 - (row == 4 ? 1.5f : 2)) * (.072f+row*.009f);
                point = palm + plane*new Vector3(x, -.195f + row*.093f, .02f - .64f*x*x);
                direction = plane * new Vector3(x*.6f,1,.1f);
                delay = .131f + .024f*row + .018f*Mathf.Abs(x)*5;
                targetSize = .82f;
            }
            else
            {
                int finger = (i-40)/7;
                float u = ((i-40)%7+1)/7f;
                bool thumb = finger == 0;
                float spread = Spread[finger] + 2.8f*Mathf.Sin(7*time+finger);
                float close = Smooth(.61f+.012f*finger,.754f+.012f*finger,beat);
                var basePoint = thumb ? new Vector3(-.174f,-.052f,0) :
                    new Vector3((finger-2.5f)*.143f,.173f-.018f*Mathf.Abs(finger-2.5f),0);
                var axis = plane*Quaternion.Euler(0,0,-spread*(1-.58f*close));
                point = palm + plane*basePoint;
                // The proximal joint leads. Middle and terminal joints hook in sequence.
                direction = Vector3.up;
                for (int j = 0; j < 3; j++)
                {
                    float start = j == 0 ? 0 : j == 1 ? .43f : .76f;
                    float end = j == 0 ? .43f : j == 1 ? .76f : 1;
                    if (u <= start) break;
                    float bend = -8 + j*14 + (j==0 ? 50 : j==1 ? 107 : 158)*Smooth(.11f*j,1,close);
                    direction = axis * (Quaternion.Euler(bend,0,0)*Vector3.up);
                    point += direction * ((Mathf.Min(u,end)-start)*Length[finger]);
                }
                delay = .18f + .115f*u + Mathf.Abs(finger-2)*.012f;
                targetSize = .72f-.15f*u;
            }

            var gather = Smooth(delay,delay+.122f,beat);
            var release = Smooth(.83f,.96f,beat);
            if (release >= 1) return;
            Vector3 startPoint = Quaternion.Inverse(azimuth)*pos;
            var feeder = Vector3.Lerp(startPoint,Vector3.up*.21f + Radial(i*2.4f)*.115f,Smooth(.012f,delay,beat));
            if (i >= 16) feeder = Vector3.Lerp(feeder, wrist, Smooth(delay-.09f,delay+.042f,beat));
            if (i >= 40) feeder = Vector3.Lerp(feeder,palm,Smooth(delay,delay+.064f,beat));
            point += Radial(i*2.4f + time*11)*.007f;
            pos = Vector3.Lerp(azimuth*Vector3.Lerp(feeder,point,gather),pos,release);
            facing = Quaternion.Slerp(facing,azimuth*Quaternion.LookRotation(direction,plane*Vector3.forward),gather*(1-release));
            size = Mathf.Lerp(size,targetSize,gather*(1-release));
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

    // The fangs in one player. In the network game they sit on what is really seen of a miner: the own left forearm in
    // front of the eyes, or the body of somebody else, on the surface of its clothes (MinerSkin). In the solo scene the
    // own fangs sit on an arm drawn for them.
    internal sealed class FangView
    {
        private const float OwnScale = .8f;    // of a fang on the own arm, which is close to the eyes
        private readonly PlayerMiner figure;
        private readonly MinerSkin.Spot[] spots = new MinerSkin.Spot[5];
        private readonly float side;
        private int worn = -1;
        private readonly Transform root;
        private readonly Transform[] marks = new Transform[5];
        private readonly bool local;
        internal static float Angle(int index) => 43 + index * 9;

        internal FangView(BroodArt art, Transform parent, bool self, PlayerMiner miner)
        {
            local = self;
            figure = miner && miner.Body && (!self || miner.Arms != null) ? miner : null;
            side = self && figure ? OwnScale * miner.Arms.Scale : 1f;
            root = new GameObject("Venom").transform;
            root.SetParent(parent,false);
            if (self && !figure) art.Part(root,art.arm);
            for (int i = 0; i < marks.Length; i++) marks[i] = art.Part(root,art.tooth);
        }

        internal void Hide() => root.gameObject.SetActive(false);
        internal bool Shown(int slot) => root.gameObject.activeSelf && marks[slot].gameObject.activeSelf;
        internal void Show(bool show, Transform eye, Transform body)
        {
            root.gameObject.SetActive(show);
            if (!show) return;
            if (figure)
            {
                Settle(eye, body);
                return;
            }
            root.rotation = body.rotation;
            root.position = local ? eye.position + Vector3.down*.5f + body.forward*.24f : body.position;
        }

        // On the visible miner, and there is a place for that fang.
        internal bool OnMiner(int slot) => figure && spots[slot].Found;

        private void Settle(Transform eye, Transform body)
        {
            var miner = local ? figure.Arms.Miner : figure.Body;
            if (local) figure.HoldForearm = true;
            if (worn == figure.Outfits) return;
            // The places on the own arm are looked for from the eyes, so each fang is met at its angle.
            if (local && !figure.Arms.Raised || !local && !figure.Shown) return;
            worn = figure.Outfits;
            var skin = new MinerSkin(miner);
            var pose = miner.pose;
            if (local)
            {
                for (int i = 0; i < spots.Length; i++)
                    spots[i] = skin.Hit(eye.position, body.rotation * (Quaternion.Euler(Angle(i), 0, 0) * Vector3.forward), 1.2f * figure.Arms.Scale);
                return;
            }
            // 0 is the right side of the miner, 1 the left one.
            Vector3 left = -miner.transform.right * .09f, front = miner.transform.forward;
            var from = new[]
            {
                Vector3.Lerp(pose.sh[1].position, pose.ft[1].position, .4f), Vector3.Lerp(pose.th[0].position, pose.sh[0].position, .5f),
                pose.hips.position + left, Vector3.Lerp(pose.spine.position, pose.chest.position, .6f) - left, pose.chest.position + left
            };
            for (int i = 0; i < spots.Length; i++)
                spots[i] = skin.Hit(from[i] + front * .8f, -front, 1f, bone => !bone.IsChildOf(pose.ua[0]) && !bone.IsChildOf(pose.ua[1]));
        }

        internal Vector3 Position(int slot) => figure ? spots[slot].Found ? spots[slot].World : root.position : root.TransformPoint(0,.069f,.431f/Mathf.Tan(Angle(slot)*Mathf.Deg2Rad)-.24f);
        internal void Mark(int slot, Vector3 pos, bool active)
        {
            var tooth = marks[slot];
            if (figure)
            {
                active &= spots[slot].Found;
                tooth.gameObject.SetActive(active);
                if (!active) return;
                var way = spots[slot].Out;
                // Leaning a little to one side, each its own way.
                tooth.SetPositionAndRotation(spots[slot].World, Quaternion.FromToRotation(Vector3.up, way) * Quaternion.Euler(0, slot * 77, 8));
                tooth.localScale = Vector3.one * side;
                return;
            }
            tooth.gameObject.SetActive(active);
            tooth.position = pos;
            tooth.localRotation = local ? Quaternion.identity : Quaternion.Euler(68,0,0);
        }

        internal void Dispose() => Object.Destroy(root.gameObject);
    }
}
