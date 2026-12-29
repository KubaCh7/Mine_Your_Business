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
        private bool scattered, slammed;
        private double began;
        private Vector3 front;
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

        internal void Draw(SpiderColony.Pit pit, double now, CaveEncounterSettings settings)
        {
            root.position = pit.Point;
            var cam = Camera.main;
            bool nearby = cam && (cam.transform.position - pit.Point).sqrMagnitude < 24*24;
            if (root.gameObject.activeSelf != nearby) root.gameObject.SetActive(nearby);
            if (!nearby) return;
            if (!swarm[0]) CreateSwarm();
            float age = pit.Active ? (float)(now - pit.Began) : -1;
            if (began != pit.Alert)
            {
                began = pit.Alert;
                front = Vector3.zero;
                scattered = slammed = false;
                if (pit.Chasing && rustle) { sound.pitch = 1.45f; sound.PlayOneShot(rustle,.68f); }
            }
            float pursuit = (float)(now - pit.Alert);
            if (pit.Alert > 0)
            {
                var goal = pit.Front - pit.Point;
                if (pit.Returning)
                {
                    float back = Mathf.Clamp01((float)(now-pit.Retreat)/pit.ReturnTime(settings));
                    front = goal * (1-back);
                }
                else front = Vector3.MoveTowards(front,goal,settings.chaseSpeed*Time.deltaTime*1.35f);
            }
            float recovery = pit.Timing.Recovery(age);
            age = pit.Timing.AnimationAge(age,settings.pullSeconds);
            float elapsed = age - settings.pullSeconds - settings.darknessSeconds - settings.ejectSeconds;
            if (elapsed >= 0 && !scattered)
            {
                scattered = true;
                Scatter(pit.Point);
                if (fall) { sound.pitch = .68f; sound.PlayOneShot(fall,.8f); }
                if (rustle) sound.PlayOneShot(rustle,.6f);
            }
            float collapse = Smooth(0,.52f,elapsed);
            // The colony hides below a small fissure until a miner disturbs it.
            float open = pit.Alert > 0 ? Smooth(0,settings.emergeSeconds,pursuit) : 0;
            if (pit.Returning)
                open *= 1-Smooth(.56f,1,(float)(now-pit.Retreat)/pit.ReturnTime(settings));
            open *= 1-recovery;
            float width = Mathf.Lerp(.49f,1,open);
            float lift = Mathf.Lerp(.19f,1,open);
            rim.localScale = new Vector3(width,lift,width)*(1-collapse);
            rim.localPosition = Vector3.up * (Mathf.Lerp(.003f,.025f,open) - .205f * collapse);
            float t = Time.time;
            var motion = new PitMotion(pit.From,pit.Point,age,settings.pullSeconds,settings.darknessSeconds,settings.ejectSeconds);
            if (!slammed && motion.Fall >= 1)
            {
                slammed = true;
                if (fall && motion.Beat < .49f)
                {
                    sound.pitch = .79f;
                    sound.PlayOneShot(fall,.72f);
                }
            }
            bool detail = (cam.transform.position - pit.Point).sqrMagnitude < 49 || pit.Alert > 0;

            for (int i = 0; i < Size; i++)
            {
                float phase = i * 2.4f + seed;
                float r = .695f * Mathf.Sqrt((i+.5f)/Size);
                float angle = phase + .34f*Mathf.Sin(t*2.7f + phase) + t*(i%2 == 0 ? 1 : -1);
                var dir = Radial(angle);
                float radius = r + .042f*Mathf.Sin(phase+t*8);
                var pos = dir*radius + Vector3.up*(.09f+.198f*Smooth(.335f,.593f,radius));
                pos = Vector3.Scale(pos,new Vector3(width,lift,width));
                var facing = Quaternion.LookRotation(Radial(angle + (i%2 == 0 ? 1.57f : -1.57f)));
                float size = (.44f + .33f*Hash(i)) * Mathf.Lerp(i%16 == 0 ? .56f : 0,1,open);
                if (swarm[i].gameObject.activeSelf != (size > .001f)) swarm[i].gameObject.SetActive(size > .001f);
                if (size <= .001f) continue;
                if (pit.Alert > 0 && i < 76)
                {
                    float cling = pit.Active ? Smooth(.21f,.31f,motion.Beat) : 0;
                    var ground = pos;
                    var direction = facing;
                    if (cling < 1)
                        Chase(i,pursuit,pit.Returning,ref ground,ref direction);
                    if (cling > 0 && motion.Beat < 1)
                        Hunt(i,pit,motion,ref pos,ref facing,ref size);
                    float grip = cling*(1-recovery);
                    pos = Vector3.Lerp(ground,pos,grip);
                    facing = Quaternion.Slerp(direction,facing,grip);
                }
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

        // A loose fan follows the replicated leading edge. The first spiders
        // reach contact distance while the rest trail behind in staggered waves.
        private void Chase(int i, float age, bool retreat, ref Vector3 pos, ref Quaternion facing)
        {
            var outward = Vector3.ProjectOnPlane(front, Vector3.up);
            float distance = outward.magnitude;
            if (distance < .001f) return;
            var axis = outward / distance;
            var side = Vector3.Cross(Vector3.up,axis);
            float lag = i < 5 ? .01f*i : .08f + .78f*Hash(i+59);
            float wave = Mathf.Sin(17*age+i*3.1f);
            float spread = (i%2 == 0 ? 1 : -1) * (.08f + Hash(i+16)*.46f) + .061f*wave;
            float radius = Mathf.Max(0,distance - lag*Mathf.Min(distance,2.25f));
            var route = axis*radius + side*(spread*Smooth(0,.8f,radius));
            float lip = Smooth(.26f,.49f,radius)*(1-Smooth(.61f,.93f,radius));
            route.y = Mathf.Lerp(.025f + front.y*radius/distance,.305f,lip) + .009f*Mathf.Abs(wave);
            float outOfPit = Smooth(0,.62f,radius);
            pos = Vector3.Lerp(pos,route,outOfPit);
            var heading = axis*(retreat ? -1 : 1) + side*(spread*.28f+.17f*wave);
            facing = Quaternion.Slerp(facing,Quaternion.LookRotation(heading),outOfPit);
        }

        // A leading pack grips the boots. A second wave climbs the prone
        // miner while the flanks mill around the body and retreat to the pit.
        private void Hunt(int i, SpiderColony.Pit pit, in PitMotion motion, ref Vector3 pos,
            ref Quaternion facing, ref float size)
        {
            float t = motion.Beat;
            float seedA = Hash(i+16), seedB = Hash(i+59);
            float side = i%2 == 0 ? 1 : -1;
            float wave = Mathf.Sin(77*t + i*5);
            var away = motion.Facing * Vector3.back;
            var right = motion.Facing * Vector3.right;
            var boots = motion.Feet - pit.Point;
            var route = boots + right * side*(.13f + seedB*.26f) + away * (.58f*Hash(i+8)-.25f);
            float floor = pit.From.y - pit.Point.y - .055f;
            route.y = floor + .024f;
            var going = Quaternion.LookRotation(away + right*.17f*wave);
            float arrival = .209f + .12f*seedA + .055f*seedB;
            float climb = Smooth(arrival-.018f,arrival+.073f,t);
            if (i < 48)
            {
                // In body space +Y runs from the boots to the collar.
                float up = Smooth(.33f+seedA*.11f,.51f+seedA*.13f,t);
                float y = .095f + .46f*seedB + .029f*wave;
                y = Mathf.Lerp(y, .12f + 1.18f*seedB,up);
                float x = side * (.143f + .092f*Mathf.Sin(31*t+i*2.39f));
                float z = .15f + .041f*Hash(i+5) + .038f*up;
                var onCloth = motion.At(x,y,z) - pit.Point;
                route = Vector3.Lerp(route,onCloth,climb);
                var crawl = motion.Body * Quaternion.LookRotation(new Vector3(.35f*wave,1,0), Vector3.forward);
                going = Quaternion.Slerp(going,crawl,climb);
            }
            else
            {
                float length = (.23f+1.31f*seedA) * Smooth(.3f,.5f,t);
                var flank = boots + away*(length+.08f*wave) + right*(side*(.29f+.20f*seedB));
                float reach = Mathf.Max(.1f,Vector3.Distance(pit.From,pit.Point));
                float ground = floor * Mathf.Clamp01(flank.magnitude/reach);
                flank.y = Mathf.Lerp(ground+.025f,.29f,1-Smooth(.56f,.92f,flank.magnitude));
                route = Vector3.Lerp(route,flank,climb);
                going = Quaternion.Slerp(going,Quaternion.LookRotation(-away - right*side*.38f),
                    Smooth(.43f,.55f,t));
            }
            float returnHome = Smooth(.71f + .121f*seedB,.9f+.084f*seedB,t);
            float active = 1-returnHome;
            pos = Vector3.Lerp(route,pos,returnHome);
            facing = Quaternion.Slerp(facing,going,active);
            size *= 1+.21f*active;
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
        private readonly FirstPersonRig firstPerson;
        private readonly CaveTest.MinerPose miner;

        internal FangView(BroodArt art, Transform parent, Core.IPlayer player, bool self)
        {
            root = new GameObject("Venom").transform;
            root.SetParent(parent,false);
            if (self && player is CaveEncounter cave && cave.Miner.body)
                miner = cave.Miner.body.miner.pose;
            if (self && player is PlayerHealth hp)
                firstPerson = hp.GetComponentInChildren<FirstPersonRig>(true);
            for (int i = 0; i < marks.Length; i++) marks[i] = art.Part(root,art.tooth);
        }

        internal void Hide() => root.gameObject.SetActive(false);
        internal void Show(bool show, Transform body)
        {
            root.gameObject.SetActive(show);
            if (!show) return;
            root.SetPositionAndRotation(body.position,body.rotation);
            if (firstPerson) firstPerson.InspectBites();
            if (miner == null) return;
            for (int i=0; i<2; i++)
            {
                float side = i == 0 ? 1 : -1;
                Aim(miner.ua[i],miner.la[i],new Vector3(.32f*side,-.66f,.55f));
                Aim(miner.la[i],miner.ha[i],new Vector3(-.32f*side,.02f,1));
                Aim(miner.th[i],miner.sh[i],new Vector3(.09f*side,-.39f,1));
                Aim(miner.sh[i],miner.ft[i],new Vector3(0,-1,-.28f));
            }
        }

        private void Aim(Transform start, Transform end, Vector3 local)
        {
            start.rotation = Quaternion.FromToRotation(end.position-start.position,root.rotation*local)*start.rotation;
        }

        internal Vector3 Position(int slot, float offset)
        {
            if (firstPerson) return firstPerson.InspectionPoint(slot,offset);
            if (miner == null) return root.TransformPoint(0,1.14f,.18f);
            int i = slot%2 == 0 ? 1 : 0;
            if (slot < 2)
                return Vector3.Lerp(miner.la[i].position,miner.ha[i].position,.58f+offset) + Vector3.up*.073f;
            if (slot < 4)
                return Vector3.Lerp(miner.sh[i].position,miner.th[i].position,.17f+offset) +
                    root.rotation*new Vector3(0,.099f,.07f);
            return miner.chest.position + root.rotation*new Vector3(offset*.36f,-.068f,.232f);
        }

        internal void Mark(int slot, Vector3 pos, bool active, bool self)
        {
            var tooth = marks[slot];
            tooth.gameObject.SetActive(active);
            tooth.position = pos;
            if (firstPerson && slot < 2) tooth.localScale = Vector3.one * firstPerson.SleeveScale;
            tooth.localRotation = Quaternion.Euler(!self ? 72 : slot == 4 ? 39 : slot < 2 ? 0 : 28,0,0);
        }

        internal void Dispose() => Object.Destroy(root.gameObject);
    }
}
