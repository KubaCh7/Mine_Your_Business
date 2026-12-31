#if MYB_BROOD_TEST
using System.Collections;
using MineYourBusiness.Core;
using MineYourBusiness.Monsters;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace MineYourBusiness.Monsters
{
    internal sealed partial class BriarRig
    {
        internal void Preview(BriarRing.Gnome g,Transform stage)
        {
            var camera=new GameObject("Attack camera").AddComponent<Camera>();
            camera.transform.SetParent(stage);
            camera.enabled=false;
            camera.fieldOfView=46;
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=new Color(.095f,.113f,.16f);
            var light=new GameObject("Key").AddComponent<Light>();
            light.transform.SetParent(stage);
            light.type=LightType.Point;
            light.range=10;
            light.intensity=13;
            var target=RenderTexture.GetTemporary(420,360,24);
            var old=RenderTexture.active;
            var sheet=new Texture2D(1260,1080,TextureFormat.RGB24,false);
            var start=g.feet;
            try
            {
                camera.targetTexture=target;
                for(int row=0;row<3;row++)
                {
                    g.phase=BriarRing.Phase.Slash;
                    g.attack=(BriarRing.Attack)row;
                    for(int col=0;col<3;col++)
                    {
                        float phase=row==2 ? (col==0?.24f:col==1?.46f:.66f) : (col==0?.39f:col==1?.58f:.73f);
                        g.feet=start;
                        Pose(g,g.start+phase*rules.Duration(g.attack),.12f);
                        camera.transform.position=start+new Vector3(3.95f,1.88f,3.54f);
                        camera.transform.LookAt(start+new Vector3(0,1.29f,.70f));
                        light.transform.position=start+new Vector3(2,3.8f,2.4f);
                        camera.Render();
                        RenderTexture.active=target;
                        sheet.ReadPixels(new Rect(0,0,420,360),420*col,360*(2-row));
                    }
                }
                System.IO.Directory.CreateDirectory("Logs");
                System.IO.File.WriteAllBytes("Logs/WolfAttacks.jpg",sheet.EncodeToJPG(93));
            }
            finally
            {
                camera.targetTexture=null;
                RenderTexture.active=old;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(sheet);
            }
        }

        internal float WallClearance(BriarRing.Gnome g,float distance)
        {
            var upper=muzzle.GetComponent<MeshFilter>().sharedMesh.vertices;
            var lower=jaw.GetComponent<MeshFilter>().sharedMesh.vertices;
            float clearance=10;
            var start=g.feet;
            void Check(Transform part,Vector3[] points)
            {
                var matrix=part.localToWorldMatrix;
                foreach(var point in points)
                {
                    var p=matrix.MultiplyPoint3x4(point)-start;
                    clearance=Mathf.Min(clearance,distance-Mathf.Max(p.z,p.x));
                }
            }
            // Test the actual deformed silhouettes, not the physics probe positions.
            for(int action=0;action<5;action++)
            {
                g.phase=action==0?BriarRing.Phase.Hunt:action==1?BriarRing.Phase.Search:BriarRing.Phase.Slash;
                g.attack=(BriarRing.Attack)Mathf.Max(0,action-2);
                for(int frame=0;frame<=40;frame++)
                {
                    float t=frame/40f;
                    g.feet=action<2 ? start-Vector3.forward*(1.9f*(1-t)) : start;
                    g.yaw=action<2?Mathf.Lerp(-90,140,t):(action-2)*45;
                    Pose(g,g.start+t*rules.Duration(g.attack),.033f);
                    Check(muzzle,upper);
                    Check(jaw,lower);
                }
            }
            return clearance;
        }
    }

    public sealed partial class BriarRing
    {
        internal bool CheckWalls()
        {
            var stage=new GameObject("Wolf wall regression");
            var point=new Vector3(80,10,80);
            void Box(Vector3 offset,Vector3 size)
            {
                var part=new GameObject("Rock").transform;
                part.SetParent(stage.transform);
                part.position=point+offset;
                part.gameObject.AddComponent<BoxCollider>().size=size;
            }
            Box(Vector3.down*.5f,new Vector3(15,1,15));
            Physics.SyncTransforms();
            var wolf=new Gnome { feet=point,seed=23 };
            var rig=new BriarRig(stage.transform,paint,rules,wolf);
            try
            {
                if(IsServer && System.Array.Exists(System.Environment.GetCommandLineArgs(),a=>a=="-briarPreview"))
                    rig.Preview(wolf,stage.transform);
                bool open=CanPounce(point,Vector3.forward,2.4f);
                bool Chooses(float range,Attack kind)
                {
                    var sample=wolf;
                    return TryStrike(ref sample,new Intent(),Vector3.forward*range,range,Now) && sample.attack==kind;
                }
                bool attacks=Chooses(1.17f,Attack.Bite) && Chooses(1.78f,Attack.Claw) && Chooses(3.8f,Attack.Leap);
                const float gap=.86f;
                Box(new Vector3(0,2,gap+.025f),new Vector3(10,4,.05f));
                Box(new Vector3(gap+.025f,2,0),new Vector3(.05f,4,10));
                Physics.SyncTransforms();
                bool closed=!CanPounce(point,Vector3.forward,2.4f);
                var brain=new Intent { takeoff=point };
                wolf.aim=point+Vector3.forward*2.4f;
                Leap(ref wolf,brain,rules.contact);
                bool stopped=brain.blocked && wolf.feet==point;
                float clearance=rig.WallClearance(wolf,gap);
                wolf.feet=point+new Vector3(.21f,0,.21f);
                clearance=Mathf.Min(clearance,rig.WallClearance(wolf,gap-.21f));
                wolf.feet=point-new Vector3(.65f,0,.65f);
                clearance=Mathf.Min(clearance,rig.WallClearance(wolf,gap+.65f));
                wolf.feet=point;
                bool pass=open && closed && stopped && clearance>=0 && attacks && !Chooses(1.78f,Attack.Claw);
                Debug.Log($"BRIAR WALL server={IsServer} open={open} closed={closed} stopped={stopped} clearance={clearance} attacks={attacks} pass={pass}");
                return pass;
            }
            finally
            {
                rig.Dispose();
                Destroy(stage);
            }
        }

        // Start on a flat lane outside melee range. The normal host logic
        // selects the attack, checks the flight path and applies damage.
        internal void StageApproach()
        {
            for(int i=0;i<Count;i++)
            {
                var wolf=pack[i];
                wolf.feet=new Vector3(i==0?-6:4+i,0,-11);
                wolf.yaw=0;
                Set(ref wolf,Phase.Search,Now);
                minds[i].hasClue=false;
                minds[i].leapReady=0;
                pack[i]=wolf;
            }
            nextSwing=Now;
        }

        internal bool CheckRoutes()
        {
            double now=Now;
            var scout=new Gnome { feet=new Vector3(-6,0,-7) };
            var first=new Intent();
            PickRoute(scout,first,now);
            var exit=first.patrol;
            var rival=new Intent();
            minds.Add(first);
            PickRoute(scout,rival,now);
            minds.RemoveAt(minds.Count-1);
            for(int j=1;j<=3;j++) Remember(scout.feet+exit*j,now);
            var next=new Intent();
            PickRoute(scout,next,now);
            var alarm=new Intent { seen=scout.feet+exit*3,hasClue=true };
            PickRoute(scout,alarm,now);
            var later=new Intent();
            PickRoute(scout,later,now+rules.revisitSeconds);
            markCount=markNext=0;
            bool divert=Vector3.Dot(next.patrol,exit)<.9f;
            bool split=Vector3.Dot(rival.patrol,exit)<.9f;
            bool noise=Vector3.Dot(alarm.patrol,exit)>.99f;
            bool revisit=Vector3.Dot(later.patrol,exit)>.99f;
            float radius=rules.stompRadius;
            var a=new Vector3(-.6f,0,.35f);
            var b=new Vector3(.6f,0,.35f);
            bool sweep=Crossed(a,b,Vector3.zero,radius) && !Crossed(a,b,Vector3.up,radius) &&
                !Crossed(a*4,b*4,Vector3.zero,radius) && !Crossed(a,b,Vector3.back,radius);
            Debug.Log($"BRIAR ROUTES divert={divert} split={split} noise={noise} revisit={revisit} sweep={sweep}");
            return divert && split && noise && revisit && sweep;
        }

        internal void StageStep(int index,Vector3 start)
        {
            var g=pack[index];
            g.feet=new Vector3(start.x,0,start.z+.75f);
            Debug.Log($"BRIAR setup index={index} walker={start} gnome={g.feet} phase={g.phase}");
            pack[index]=g;
            minds[index].next=Now+1;
            minds[index].offset=Vector3.zero;
        }
    }
}

namespace MineYourBusiness.Player.Fakes
{
    // Included only in the two-process localhost test build.
    [DefaultExecutionOrder(350)]
    internal sealed class BroodPreview : MonoBehaviour
    {
        internal BroodNetworkCheck check;
        private void LateUpdate() => check.Inspect();
    }

    [DefaultExecutionOrder(100)]
    public sealed class BroodNetworkCheck : MonoBehaviour
    {
        private bool host;
        private SpiderColony colony;
        private float deadline;
        private Keyboard keyboard;
        private int initial;
        private bool aiming, helping, savedOnce;
        private int inspectionPitch;
        private Vector3 rescuePoint;
        private Quaternion rescueTurn;
        private int slot;
        private bool preview, sawFall, sawDrag, escaped;
        private Vector3 runner;
        private Quaternion startTurn;
        private int frame, site = -1;
        private float before;
        private RenderTexture target;
        private Texture2D pixels;
        private string folder;

        [RuntimeInitializeOnLoadMethod]
        private static void Attach()
        {
            var fake = FindAnyObjectByType<FakeNetworkManager>();
            if (fake) fake.gameObject.AddComponent<BroodNetworkCheck>();
            else { Debug.LogError("BROOD arena missing"); Application.Quit(1); }
        }

        private IEnumerator Start()
        {
            gameObject.AddComponent<BroodPreview>().check = this;
            Application.runInBackground = true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            Application.targetFrameRate = 50;
            deadline = Time.realtimeSinceStartup + 75;
            host = System.Array.Exists(System.Environment.GetCommandLineArgs(), a => a == "-broodHost");
            preview = System.Array.Exists(System.Environment.GetCommandLineArgs(), a => a == "-broodPreview");
            Debug.Log($"BROOD start host={host}");
            yield return null;
            var fake = GetComponent<FakeNetworkManager>();
            if (System.Array.Exists(System.Environment.GetCommandLineArgs(), a => a == "-briarCoop"))
            {
                yield return CheckBriars(fake);
                yield break;
            }
            if (host) fake.BeginSpiders();
            else fake.Begin(false);
            while (PlayerRegistry.All.Count < 2) yield return null;
            colony = FindAnyObjectByType<SpiderColony>();
            while (!colony || colony.Count < 3) { yield return null; colony = FindAnyObjectByType<SpiderColony>(); }
            Debug.Log($"BROOD sites={colony.Count} deposits={FindObjectsByType<OreDeposit>(FindObjectsSortMode.None).Length}");
            if (host)
            {
                yield return new WaitForSeconds(.8f);
                // Some burrows face a wall, try every site before rejecting the arena.
                for (site = 0; site < colony.Count; site++)
                    if (PlacePair(colony.At(site).Point)) break;
                if (site == colony.Count)
                {
                    Debug.LogError("BROOD no clear run and observation point");
                    Application.Quit(1);
                    yield break;
                }
            }
            // Run backwards with the real input actions after the spiders leave the lip.
            var rules = Resources.Load<CaveEncounterSettings>("CaveEncounterSettings");
            while (true)
            {
                if (!colony || !colony.IsSpawned)
                {
                    Debug.LogError("BROOD lost host during setup");
                    Application.Quit(1);
                    yield break;
                }
                if (!host && site < 0)
                    for (int j = 0; j < colony.Count; j++)
                        if (colony.At(j).Chasing && colony.At(j).Victim == 0) { site = j; break; }
                if (site >= 0 && colony.At(site).Chasing) break;
                yield return null;
            }
            var p = colony.At(site).Point;
            Debug.Log($"BROOD selected site={site} point={p}");
            var alert = colony.At(site).Alert;
            if (host)
            {
                var self = NetworkManager.Singleton.LocalClient.PlayerObject;
                var hp = self.GetComponent<PlayerHealth>();
                var motor = self.GetComponent<CharacterController>();
                keyboard = InputSystem.AddDevice<Keyboard>();
                InputSystem.EnableDevice(keyboard);
                while (colony.At(site).Chasing && Vector3.Distance(colony.At(site).Front,p)<.85f) yield return null;
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.S,Key.LeftShift));
                while (colony.At(site).Chasing) yield return null;
                InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                float distance = Vector3.Distance(self.transform.position,p);
                Debug.Log($"BROOD escape distance={distance:F2} grabbed={hp.Grabbed} retreat={colony.At(site).Returning}");
                if (!motor.enabled || hp.Grabbed || !colony.At(site).Returning || distance < rules.chaseRadius)
                {
                    Debug.LogError("BROOD sprint did not break pursuit");
                    Application.Quit(1);
                    yield break;
                }
            }
            while (colony.At(site).Alert == alert) yield return null;
            if (colony.At(site).Point != p || colony.Wounds(0).Count != 0)
            {
                Debug.LogError("BROOD pit moved or bit an escaping player");
                Application.Quit(1);
                yield break;
            }
            escaped = true;
            frame = 0;
            if (host)
            {
                yield return new WaitForSeconds(.5f);
                foreach (var miner in PlayerRegistry.All)
                    if (miner.ClientId == 0) miner.ServerTeleport(runner,startTurn);
            }
            while (!colony.At(site).Active) yield return null;
            var caught = colony.At(site);
            if (Vector3.Distance(caught.From,caught.Front)>rules.contactRadius ||
                caught.Began-caught.Alert < rules.emergeSeconds)
            {
                Debug.LogError("BROOD caught before contact");
                Application.Quit(1);
                yield break;
            }
            Debug.Log($"BROOD catch distance={Vector3.Distance(caught.From,caught.Front):F2}");
            // A short, cancelled hold must not complete the rescue.
            if (host)
            {
                foreach (var miner in PlayerRegistry.All)
                    if (miner.ClientId != 0) miner.ServerTeleport(rescuePoint,rescueTurn);
            }
            else
            {
                keyboard = InputSystem.AddDevice<Keyboard>();
                InputSystem.EnableDevice(keyboard);
                helping = true;
                while (colony.Focused != 5 && !colony.At(site).Done) yield return null;
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.T));
                yield return new WaitForSeconds(.21f);
                InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                yield return new WaitForSeconds(.18f);
                if (colony.At(site).Timing.Saved || colony.Pulling)
                {
                    Debug.LogError("BROOD interrupted rescue still active");
                    Application.Quit(1);
                    yield break;
                }
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.T));
            }
            while (colony.At(site).Active && !colony.At(site).Timing.Saved && !colony.At(site).Done) yield return null;
            var rescue = colony.At(site);
            if (!rescue.Timing.Saved || rescue.Timing.SavedAt < .95f+rules.rescueSeconds)
            {
                Debug.LogError($"BROOD rescue failed or completed early age={rescue.Timing.SavedAt}");
                Application.Quit(1);
                yield break;
            }
            Debug.Log($"BROOD rescue accepted after {rescue.Timing.SavedAt:F2}s");
            if (!host)
            {
                InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                helping = false;
            }
            while (colony.At(site).Active) yield return null;
            yield return new WaitForSeconds(.4f);
            Transform victim = null;
            foreach (var miner in PlayerRegistry.All)
                if (miner.ClientId == 0) victim = miner.Body;
            if (colony.At(site).Alert != 0 || colony.At(site).Point != p || colony.Wounds(0).Count != 0 ||
                victim.GetComponent<PlayerHealth>().Grabbed || (host && !victim.GetComponent<CharacterController>().enabled) ||
                Vector3.Distance(victim.transform.position,caught.From) > .35f)
            {
                Debug.LogError("BROOD rescue failed to release victim or reset pit");
                Application.Quit(1);
                yield break;
            }
            Debug.Log("BROOD RESCUE PASS");
            savedOnce = true;
            frame = 0;
            sawDrag = sawFall = false;
            // Both players stay beside this pit until the grace period expires.
            while (!colony.At(site).Active) yield return null;
            if (colony.At(site).Victim != 0)
            {
                Debug.LogError("BROOD unexpected second victim");
                Application.Quit(1);
                yield break;
            }
            if (!host)
            {
                helping = true;
                while (colony.NetworkManager.ServerTime.Time-colony.At(site).Began <
                    rules.pullSeconds*.76f + rules.extraDragSeconds) yield return null;
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.T));
                yield return new WaitForSeconds(rules.rescueSeconds+.22f);
                InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                helping = false;
                if (colony.At(site).Timing.Saved || colony.Pulling)
                {
                    Debug.LogError("BROOD rescue accepted after submersion");
                    Application.Quit(1);
                    yield break;
                }
                Debug.Log("BROOD LATE ATTEMPT REJECTED");
            }
            while (colony.Wounds(0).Count == 0) yield return null;
            if (!sawFall || !sawDrag)
            {
                Debug.LogError($"BROOD missing fall={sawFall} drag={sawDrag}");
                Application.Quit(1);
                yield break;
            }
            initial = colony.Wounds(0).Count;
            Debug.Log($"BROOD initial={initial}");
            if (host)
            {
                if (preview)
                {
                    foreach (int pitch in new[] { 53, 65, 84 })
                    {
                        inspectionPitch = pitch;
                        yield return new WaitForSeconds(.15f);
                        yield return new WaitForEndOfFrame();
                        Capture(Camera.main,1000+pitch);
                    }
                    inspectionPitch = 0;
                }
                yield return new WaitForSeconds(2.5f);
                foreach (var miner in PlayerRegistry.All)
                    miner.ServerTeleport(new Vector3(-6,.04f,miner.ClientId == 0 ? -10.5f : -9),
                        Quaternion.Euler(0,miner.ClientId == 0 ? 0 : 180,0));
            }
            else
            {
                while (Vector3.Distance(NetworkManager.Singleton.LocalClient.PlayerObject.transform.position,new Vector3(-6,0,-9)) > .3f) yield return null;
                yield return new WaitForSeconds(.45f);
                for (slot = 0; slot < 5; slot++)
                {
                    if (colony.Wounds(0).At(slot) == 0) continue;
                    aiming = true;
                    InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.T));
                    float started = Time.time;
                    while (colony.Wounds(0).At(slot) != 0 && Time.time-started < 2) yield return null;
                    Debug.Log($"BROOD helper slot={slot} seconds={Time.time-started:F2} remaining={colony.Wounds(0).Count}");
                    aiming = false;
                    InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                    yield return new WaitForSeconds(.18f);
                }
            }
            while (colony.Wounds(0).Count > 0) yield return null;
            Debug.Log("BROOD COOP PASS");
            yield return new WaitForSeconds(host ? 2 : .5f);
            Application.Quit(0);
        }

        // A random deposit can sit between the two cameras or block the run.
        private bool PlacePair(Vector3 pit)
        {
            bool Open(Vector3 pos)
            {
                if (Physics.CheckCapsule(pos+Vector3.up*.39f,pos+Vector3.up*1.52f,.34f) ||
                    !Physics.Raycast(pos+Vector3.up*.22f,Vector3.down,.38f)) return false;
                for (int j = 0; j < colony.Count; j++)
                    if (j != site && Vector3.Distance(colony.At(j).Point,pos) < 3.1f) return false;
                return true;
            }

            for (int i = 0; i < 64; i++)
            {
                var turn = Quaternion.Euler(0,(i/2)*11.25f,0);
                var outwards = turn * Vector3.back;
                var start = pit + outwards*2.56f;
                var watcher = pit + turn * new Vector3(i%2==0 ? 3.7f : -3.7f,0,-1.45f);
                var eye = watcher + Vector3.up*1.6f;
                var helper = pit+turn*new Vector3(i%2==0 ? 1.35f : -1.35f,0,-2.58f);
                if (!Open(helper) || Physics.Linecast(helper+Vector3.up*1.5f,start+Vector3.up*.39f)) continue;
                rescuePoint = helper + Vector3.up*.04f;
                rescueTurn = Quaternion.LookRotation(start-helper);
                if (!Open(start) || !Open(watcher) || !Open(pit+outwards*4.6f) || !Open(pit+outwards*6.9f) ||
                    Physics.CheckCapsule(start+Vector3.up*.48f,pit+outwards*7.1f+Vector3.up*.48f,.38f) ||
                    Physics.CheckCapsule(pit+Vector3.up*.38f,pit+outwards*3.5f+Vector3.up*.38f,.31f) ||
                    Physics.Linecast(eye,pit+Vector3.up*.28f) ||
                    Physics.Linecast(eye,start+Vector3.up*.32f) ||
                    Physics.Linecast(eye,pit+outwards*1.4f+Vector3.up*.3f)) continue;
                runner = start + Vector3.up*.08f;
                startTurn = turn;
                foreach (var miner in PlayerRegistry.All)
                {
                    if (miner.ClientId == 0) miner.ServerTeleport(runner,turn);
                    else miner.ServerTeleport(watcher+Vector3.up*.08f, Quaternion.LookRotation(pit+outwards*1.5f-watcher));
                }
                return true;
            }
            return false;
        }

        // Drive the normal owner movement with a keyboard. Only the starting
        // positions are staged. Both peers must observe the same two contacts.
        private IEnumerator CheckBoots(BriarRing ring,PlayerHealth walker,PlayerHealth other)
        {
            bool pass=!host || ring.CheckRoutes();
            if(host)
            {
                ring.rules=Instantiate(ring.rules);
                ring.rules.helperChance=0;
                ring.rules.minWait=ring.rules.maxWait=9;
                walker.ServerTeleport(new Vector3(-6,.04f,-7),Quaternion.identity);
                other.ServerTeleport(new Vector3(6,.04f,-7),Quaternion.identity);
                keyboard=InputSystem.AddDevice<Keyboard>();
                InputSystem.EnableDevice(keyboard);
                yield return new WaitForSeconds(.45f);
                ring.StageStep(0,walker.Body.position);
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.W));
            }
            for(int index=0;index<2;index++)
            {
                float until=Time.time+4;
                while(ring.At(index).flinch==0 && Time.time<until) yield return null;
                if(host) InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                var contact=ring.At(index);
                pass &= contact.flinch>0 && ring.At(0).phase==BriarRing.Phase.Grudge;
                Debug.Log($"BRIAR STEP host={host} index={index} at={contact.flinch} walker={walker.Body.position} gnome={contact.feet} phase={ring.At(0).phase} pass={pass}");
                if(host && index==0)
                {
                    yield return new WaitForSeconds(.55f);
                    pass &= ring.At(0).flinch==contact.flinch;
                    ring.StageStep(1,walker.Body.position);
                    InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.W,Key.LeftShift));
                }
            }
            double second=ring.At(1).flinch;
            float deadlineRise=Time.time+7;
            while(ring.At(0).phase!=BriarRing.Phase.Rise && Time.time<deadlineRise) yield return null;
            for(int i=0;i<ring.Count;i++)
                pass &= ring.At(i).phase==BriarRing.Phase.Rise && ring.At(i).start==ring.At(0).start;
            pass &= second>ring.At(0).flinch && ring.At(0).start-ring.At(0).flinch<9;
            Debug.Log($"BRIAR BOOTS host={host} riseAfterSecond={ring.At(0).start-second} pass={pass}");
            yield return new WaitForSeconds(host?1:.2f);
            Application.Quit(pass?0:1);
        }

        private IEnumerator CheckBriars(FakeNetworkManager fake)
        {
            GetComponent<Unity.Netcode.Transports.UTP.UnityTransport>().SetConnectionData("127.0.0.1",17839,"127.0.0.1");
            if (host) fake.BeginBriars();
            else fake.Begin(false);
            while (PlayerRegistry.All.Count<2) yield return null;
            var ring = FindAnyObjectByType<BriarRing>();
            while (!ring || ring.Count<4) { yield return null; ring=FindAnyObjectByType<BriarRing>(); }
            if(System.Array.Exists(System.Environment.GetCommandLineArgs(),a=>a=="-briarWall"))
            {
                bool clear=ring.CheckWalls();
                yield return new WaitForSeconds(host?1.5f:.2f);
                Application.Quit(clear?0:1);
                yield break;
            }
            PlayerHealth victim=null, witness=null;
            foreach (var p in PlayerRegistry.All)
                if (p.ClientId==0) witness=(PlayerHealth)p;
                else victim=(PlayerHealth)p;
            if(System.Array.Exists(System.Environment.GetCommandLineArgs(),a=>a=="-briarBoot"))
            {
                yield return CheckBoots(ring,witness,victim);
                yield break;
            }
            int hp=victim.Health, safe=witness.Health;
            bool rescue=System.Array.Exists(System.Environment.GetCommandLineArgs(),a=>a=="-briarHelper");
            if (host)
            {
                ring.rules=Instantiate(ring.rules);
                ring.rules.helperChance=rescue?1:0;
                victim.ServerTeleport(new Vector3(-6,.04f,-7),Quaternion.identity);
                yield return new WaitForSeconds(.7f);
                GameEvents.RaiseNoiseMade(new NoiseInfo { Kind=NoiseKind.ItemDrop,
                    SourceClientId=victim.ClientId, Position=ring.At(0).feet });
            }
            bool rise=false, slash=false, distracted=false, dead=false, protectedMiner=true, thrown=false, caught=false;
            int helper=-1;
            Vector3 from=default;
            float run=0;
            int expectedDamage=0;
            var phase=BriarRing.Phase.Tease;
            bool returned=false;
            while (victim.Health==hp && witness.Health==safe)
            {
                var g=ring.At(0);
                if (phase!=g.phase)
                {
                    phase=g.phase;
                    Debug.Log($"BRIAR phase={phase} current={g.feet} target={victim.Body.position}");
                }
                int wolves=0;
                for (int i=0;i<ring.Count;i++)
                {
                    var member=ring.At(i);
                    if (member.phase==BriarRing.Phase.Rise && member.start==g.start && member.target==victim.ClientId) wolves++;
                    if (member.phase==BriarRing.Phase.Slash)
                    {
                        slash=true;
                        if(!member.feeding) expectedDamage=ring.rules.Damage(member.attack);
                    }
                    if (member.phase==BriarRing.Phase.Guard) { helper=i; from=member.feet; }
                    if (member.phase==BriarRing.Phase.Throw && i==helper)
                        thrown=member.thrown>0 && member.rockTo.y>member.rockFrom.y;
                    if (member.phase==BriarRing.Phase.Caught && i==helper) caught=true;
                    if (member.phase==BriarRing.Phase.Lure && i==helper)
                    {
                        distracted=true;
                        run=Mathf.Max(run,Vector3.Distance(from,member.feet));
                        if (slash) protectedMiner=false;
                    }
                    if (member.phase==BriarRing.Phase.Dead && i==helper) dead=true;
                }
                if (wolves==ring.Count-(rescue?1:0)) rise=true;
                // Once the feast ends the nearest visible miner can be either player.
                // Step back into the pack's sight if both escaped detection.
                if (host && dead && !returned &&
                    ring.NetworkManager.ServerTime.Time-ring.At(helper).start>ring.rules.feastSeconds+.25f)
                {
                    var wolf=ring.At(0);
                    var forward=Quaternion.Euler(0,wolf.yaw,0)*Vector3.forward;
                    victim.ServerTeleport(wolf.feet+forward*1.7f+Vector3.up*.04f,Quaternion.LookRotation(-forward));
                    returned=true;
                }
                yield return null;
            }
            bool afterFeast=dead && ring.NetworkManager.ServerTime.Time-ring.At(helper).start>=ring.rules.feastSeconds;
            bool hit=expectedDamage>0 && hp-victim.Health+safe-witness.Health==expectedDamage;
            bool ok=ring.Count==4 && rise && slash && hit &&
                (rescue ? thrown && distracted && caught && afterFeast && protectedMiner && run>1 &&
                    ring.At(helper).phase==BriarRing.Phase.Dead : helper<0 && witness.Health==safe);
            Debug.Log($"BRIAR stone={thrown} caught={caught}");
            Debug.Log($"BRIAR pack={ring.Count} synchronized={rise} helper={helper} dead={dead} distraction={run} protected={protectedMiner}");
            Debug.Log($"BRIAR COOP host={host} seed={ring.At(0).seed} hp={victim.Health} witness={witness.Health} pass={ok}");
            bool tactics=System.Array.Exists(System.Environment.GetCommandLineArgs(),a=>a=="-briarTactics");
            if(tactics)
            {
                deadline=Time.realtimeSinceStartup+100;
                // Force the casualty-safe player positions before exercising real server hit validation.
                if(host)
                {
                    victim.ServerTeleport(new Vector3(-6,.04f,-11),Quaternion.Euler(0,180,0));
                    witness.ServerTeleport(new Vector3(6,.04f,-11),Quaternion.identity);
                    yield return new WaitForSeconds(.4f);
                    var head=ring.Head(0);
                    bool slow=ring.ServerProjectile(head,head,1,victim.ClientId,.1f);
                    bool body=ring.ServerProjectile(head-Vector3.up*1.5f,head-Vector3.up*1.5f,8,victim.ClientId,.1f);
                    var carrier=witness.GetComponent<PlayerCarry>();
                    foreach(var item in FindObjectsByType<NoiseLure>(FindObjectsSortMode.None))
                    {
                        if(item.ItemKind!=NoiseLure.Kind.Lure || !item.Available) continue;
                        item.GetComponent<Unity.Netcode.Components.NetworkTransform>().Teleport(
                            witness.Body.position+Vector3.up,Quaternion.identity,Vector3.one);
                        item.ServerInteract(witness.ClientId);
                        if(carrier.Lure!=item) continue;
                        // Standard server throw at a fixed distance from the animated head.
                        item.Throw(carrier,head-Vector3.forward*.75f,Vector3.forward);
                        break;
                    }
                    ok &= !slow && !body;
                }
                float until=Time.time+5;
                while(ring.At(0).phase!=BriarRing.Phase.Stunned && Time.time<until) yield return null;
                ok &= ring.At(0).phase==BriarRing.Phase.Stunned;
                double began=ring.At(0).start;
                yield return new WaitForSeconds(2.4f);
                ok &= ring.At(0).phase==BriarRing.Phase.Stunned;
                while(ring.At(0).phase==BriarRing.Phase.Stunned && Time.time<until+4) yield return null;
                ok &= ring.NetworkManager.ServerTime.Time-began>=2.95;
                Debug.Log($"BRIAR TACTICS host={host} stunDuration={ring.NetworkManager.ServerTime.Time-began} phase={ring.At(0).phase} pass={ok}");
                if(host)
                {
                    victim.ServerTeleport(new Vector3(45,.04f,-11),Quaternion.identity);
                    witness.ServerTeleport(new Vector3(48,.04f,-11),Quaternion.identity);
                }
                yield return new WaitForSeconds(ring.rules.memorySeconds+1);
                bool searching=ring.At(0).phase==BriarRing.Phase.Search;
                var before=ring.At(0).feet;
                yield return new WaitForSeconds(1.3f);
                ok &= searching && Vector3.Distance(before,ring.At(0).feet)>.1f;
                if(host)
                {
                    double now=ring.NetworkManager.ServerTime.Time;
                    bool remembered=ring.Recent(before,now)>0;
                    bool expired=ring.Recent(before,now+ring.rules.revisitSeconds+.1f)==0;
                    ok &= remembered && expired;
                    Debug.Log($"BRIAR MEMORY remembered={remembered} expired={expired}");
                }
                Debug.Log($"BRIAR SEARCH host={host} searching={searching} moved={Vector3.Distance(before,ring.At(0).feet)} pass={ok}");
                if(host)
                {
                    victim.ServerRevive(new Vector3(-6,.04f,-7));
                    yield return new WaitForSeconds(.3f);
                    ring.StageApproach();
                }
                var kinds=new System.Collections.Generic.HashSet<BriarRing.Attack>();
                float combatUntil=Time.time+35;
                while(Time.time<combatUntil && kinds.Count<3)
                {
                    for(int i=0;i<ring.Count;i++)
                        if(ring.At(i).phase==BriarRing.Phase.Slash) kinds.Add(ring.At(i).attack);
                    if(host && victim.Health<55) victim.ServerRevive(victim.Body.position);
                    yield return null;
                }
                ok &= kinds.Count==3;
                Debug.Log($"BRIAR ATTACKS host={host} kinds={string.Join(",",kinds)} pass={ok}");
            }
            yield return new WaitForSeconds(host?1:.2f);
            Application.Quit(ok?0:1);
        }

        internal void Inspect()
        {
            if (!colony || !colony.IsSpawned || site < 0 || site >= colony.Count || colony.At(site).Alert == 0 || colony.At(site).Done) return;
            foreach (var player in PlayerRegistry.All)
            {
                if (player.ClientId != 0 || player is not PlayerHealth hp) continue;
                if (!colony.At(site).Active || !hp.Grabbed)
                {
                    if (!host) Camera.main.transform.LookAt(Vector3.Lerp(colony.At(site).Point,player.Body.position,.56f)+Vector3.up*.2f);
                    if (preview)
                    {
                        float elapsed = (float)(colony.NetworkManager.ServerTime.Time-colony.At(site).Alert);
                        if (elapsed*30 >= frame)
                        {
                            frame = Mathf.FloorToInt(elapsed*30);
                            Capture(Camera.main,frame++);
                        }
                    }
                    return;
                }
                var motion = hp.SwarmMotion;
                var pit = colony.At(site);
                var camera = Camera.main;
                var body = player.Body.Find("Miner");
                if (!host && !helping) camera.transform.LookAt(Vector3.Lerp(pit.Point,pit.From,.56f)+Vector3.up*.19f);
                before = Vector3.Distance(pit.Point,pit.From);
                if (motion.Beat > .43f && motion.Beat < .57f)
                {
                    bool tipped = host ? camera.transform.position.y < pit.Point.y+.83f :
                        body.gameObject.activeInHierarchy && Mathf.Abs(body.up.y)<.22f &&
                        Vector3.Distance(body.position,motion.At(0,0,0)) < .1f;
                    sawFall |= tipped;
                }
                if (motion.Beat > .66f && motion.Beat < .78f)
                    sawDrag |= before > 2 && Vector3.Distance(pit.Point,host ? player.Body.position : body.position) < 1;
                float elapsedGrip = (float)(colony.NetworkManager.ServerTime.Time-pit.Alert);
                if (preview && motion.Beat < .93f && elapsedGrip*30 >= frame)
                {
                    frame = Mathf.FloorToInt(elapsedGrip*30);
                    Capture(camera,frame++);
                }
            }
        }

        private void Capture(Camera camera, int number)
        {
            if (!target)
            {
                target = new RenderTexture(960,600,24);
                pixels = new Texture2D(960,600,TextureFormat.RGB24,false);
            }
            var old = RenderTexture.active;
            var prior = camera.targetTexture;
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            pixels.ReadPixels(new Rect(0,0,960,600),0,0);
            camera.targetTexture = prior;
            RenderTexture.active = old;
            string name = host ? "victim" : "witness";
            if (!escaped) name += "-escape";
            else if (!savedOnce) name += "-rescue";
            if (folder == null)
            {
                folder = "Logs/Swarm-" + System.DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + name;
                System.IO.Directory.CreateDirectory(folder);
            }
            System.IO.File.WriteAllBytes($"{folder}/rush-{name}-{number:D3}.jpg",pixels.EncodeToJPG(94));
        }

        private void OnDestroy()
        {
            if (target) Destroy(target);
            if (pixels) Destroy(pixels);
        }

        private void LateUpdate()
        {
            if (deadline > 0 && Time.realtimeSinceStartup > deadline)
            {
                Debug.LogError("BROOD COOP timed out");
                Application.Quit(1);
            }
            if (helping)
            {
                foreach (var miner in PlayerRegistry.All)
                    if (miner.ClientId == 0 && miner is PlayerHealth hp && hp.Grabbed)
                        Camera.main.transform.LookAt(hp.SwarmMotion.At(0,1.08f,.16f));
            }
            if (inspectionPitch > 0) Camera.main.transform.localRotation = Quaternion.Euler(inspectionPitch,0,0);
            if (!aiming) return;
            foreach (var miner in PlayerRegistry.All)
                if (miner.ClientId == 0)
                    Camera.main.transform.LookAt(SpiderColony.FangPoint(miner,slot,colony.Wounds(0).Offset(slot)));
        }
    }
}
#endif
