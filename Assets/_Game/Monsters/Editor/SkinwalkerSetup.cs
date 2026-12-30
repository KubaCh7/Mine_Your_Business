using System;
using MineYourBusiness.Core;
using MineYourBusiness.Player.Fakes;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;
using Phase = MineYourBusiness.Monsters.SkinwalkerMind.Phase;
using Facts = MineYourBusiness.Monsters.SkinwalkerMind.Facts;

namespace MineYourBusiness.Monsters.Editor
{
    internal sealed class GauntImporter : AssetPostprocessor
    {
        public override uint GetVersion() => 2;

        private void OnPreprocessModel()
        {
            if (assetPath != "Assets/_Game/Monsters/Resources/Gaunt.fbx") return;
            var model = (ModelImporter)assetImporter;
            model.bakeAxisConversion = true;
            model.materialImportMode = ModelImporterMaterialImportMode.None;
            model.importAnimation = false;
            model.isReadable = false;
        }

        private void OnPostprocessModel(GameObject root)
        {
            if (assetPath != "Assets/_Game/Monsters/Resources/Gaunt.fbx") return;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
            {
                bool neck=filter.name is "Back" or "Back_Far";
                if (!neck && filter.name is not ("Cranium" or "Cranium_Far")) continue;
                var mesh=filter.sharedMesh;
                var vertices=mesh.vertices;
                var weights=new BoneWeight[vertices.Length];
                for(int i=0; i<vertices.Length; i++)
                {
                    Vector3 p=vertices[i];
                    float lower=Mathf.InverseLerp(.094f,.141f,-p.y-.11f*p.x);
                    float influence=neck
                        ? Mathf.SmoothStep(0,1,Mathf.InverseLerp(.32f,.712f,p.z))*Mathf.InverseLerp(.92f,1.05f,p.y)
                        : Mathf.SmoothStep(0,1,lower)*Mathf.InverseLerp(-.04f,.035f,p.z);
                    weights[i]=new BoneWeight { boneIndex0=0, weight0=1-influence,
                        boneIndex1=1, weight1=influence };
                }
                mesh.bindposes=new[] { Matrix4x4.identity, neck ? Matrix4x4.identity : Matrix4x4.Translate(-Skinwalker.JawHinge) };
                mesh.boneWeights=weights;
            }
        }
    }

    [InitializeOnLoad]
    public static class SkinwalkerSetup
    {
        private const string Root = "Assets/_Game/Monsters/";
        private const string Key = "MYB.SkinwalkerTest";
        private static int checks, errors;
        private static double deadline;
        private static bool host;
        private static float started;
        private static Vector3 initial;
        static SkinwalkerSetup()
        {
            if (SessionState.GetBool(Key, false)) Hook();
        }

        private static Material Paint(string name, Color c, bool glow = false)
        {
            string path = Root + "Prefabs/Skinwalker" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat) return mat;
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = c };
            mat.SetFloat("_Smoothness",.19f);
            if (glow) { mat.EnableKeyword("_EMISSION"); mat.SetColor("_EmissionColor",Color.white*5); }
            AssetDatabase.CreateAsset(mat,path);
            return mat;
        }

        public static void Build()
        {
            string data = Root + "Data/SkinwalkerSettings.asset";
            var settings = AssetDatabase.LoadAssetAtPath<SkinwalkerSettings>(data);
            if (!settings)
            {
                settings = ScriptableObject.CreateInstance<SkinwalkerSettings>();
                AssetDatabase.CreateAsset(settings,data);
            }
            if (!AssetDatabase.IsValidFolder(Root+"Resources"))
                AssetDatabase.CreateFolder(Root.TrimEnd('/'),"Resources");
            string path = Root+"Resources/Skinwalker.prefab";
            if (!AssetDatabase.LoadAssetAtPath<GameObject>(path))
            {
                var obj = new GameObject("Skinwalker");
                obj.AddComponent<NetworkObject>();
                obj.AddComponent<NetworkTransform>();
                var walker = obj.AddComponent<Skinwalker>();
                walker.rules = settings;
                walker.skin = Paint("Skin",new Color(.83f,.84f,.79f));
                walker.eye = Paint("Eyes",Color.white,true);
                walker.hollow = Paint("Hollow",new Color(.065f,.035f,.055f));
                PrefabUtility.SaveAsPrefabAsset(obj,path);
                Object.DestroyImmediate(obj);
            }
            var saved = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            EditorUtility.SetDirty(saved.GetComponent<NetworkObject>());
            AssetDatabase.SaveAssetIfDirty(saved);
            Debug.Log("SKINWALKER HASH "+saved.GetComponent<NetworkObject>().PrefabIdHash);
            AssetDatabase.SaveAssets();
            Verify();
        }

        static void Check(bool success, string why)
        {
            if (!success) throw new Exception("Skinwalker failed: " + why);
            checks++;
        }

        [MenuItem("Mine Your Business/Skinwalker/Sprawdź decyzje")]
        public static void Verify()
        {
            checks = 0;
            const string materialPath = Root+"Resources/GauntSkin.mat";
            if (!AssetDatabase.LoadAssetAtPath<Material>(materialPath))
                AssetDatabase.CreateAsset(new Material(Shader.Find("Mine Your Business/Vesper")),materialPath);
            var gaunt=Resources.Load<GameObject>("Gaunt");
            Check(gaunt && gaunt.GetComponentsInChildren<MeshFilter>().Length==24, "anatomy");
            var jaw=gaunt.transform.Find("Jaw").GetComponent<MeshFilter>().sharedMesh;
            Check(jaw.bounds.center.z>0 && jaw.bounds.center.y<0, "jaw pivot axes");
            foreach (string part in new[] { "Cranium","Cranium_Far","Back","Back_Far" })
                Check(gaunt.transform.Find(part).GetComponent<MeshFilter>().sharedMesh.bindposeCount==2, part+" skin binding");
            var prefab = Resources.Load<GameObject>("Skinwalker");
            Check(prefab && prefab.GetComponent<NetworkObject>() && prefab.GetComponent<NetworkTransform>(), "prefab");
            var rules = ScriptableObject.CreateInstance<SkinwalkerSettings>();
            var f = new Facts { tracked = true, studied = true, hidden = true, atCover = true,
                plausible = true, distance = 6, hasCall = true, clearReach = true };
            SkinwalkerMind Begin()
            {
                var mind = new SkinwalkerMind(rules);
                mind.Tick(0, f);
                mind.Tick(3.1f, f);
                Check(mind.State == Phase.Change, "isolation");
                mind.Tick(5.5f, f);
                Check(mind.State == Phase.Beckon && !mind.Call, "wait for transformation");
                return mind;
            }
            Check(SkinwalkerTrust.Contradiction(3,18,false,8,13), "friend alongside");
            Check(SkinwalkerTrust.Contradiction(18,18,true,8,13), "real one visible");
            Check(SkinwalkerTrust.Contradiction(19,5,false,8,13), "real one hears double");
            Check(!SkinwalkerTrust.Contradiction(19,17,false,8,13), "separated");
            Check(!SkinwalkerTrust.CouldArrive(Vector3.zero,Vector3.right*16,1,5), "impossible route");
            Check(SkinwalkerTrust.CouldArrive(Vector3.zero,Vector3.right*16,4,5), "plausible route");
            Check(SkinwalkerTrust.Invitation("Chodź tu"), "invitation");
            Check(!SkinwalkerTrust.Invitation("Nie chodź tu"), "negative");
            Check(!SkinwalkerTrust.Invitation("tam jest potwór"), "unrelated");
            Check(!SkinwalkerTrust.Invitation("chodź tu albo nie"), "fragment");
            Check(!SkinwalkerTrust.Fits(SkinwalkerTrust.Intent("pomocy"),true,false,true), "unmotivated help");
            Check(!SkinwalkerTrust.Fits(SkinwalkerTrust.Intent("tu jestem"),false,true,true), "no conversation");
            Check(!SkinwalkerTrust.Fits(SkinwalkerTrust.Intent("chodź zobacz"),true,true,false), "nothing to show");
            Check(SkinwalkerTrust.Fits(SkinwalkerTrust.Intent("pomóż mi"),false,true,false), "help after impact");
            Check(SkinwalkerTrust.Fits(SkinwalkerTrust.Intent("chodź tu"),false,false,false), "neutral invitation");
            var b = Begin();
            var g = f;
            g.speaking = true;
            b.Tick(7.5f,g);
            Check(!b.Call && !b.CanSpeak, "voice overlap");
            b.Tick(8,f);
            Check(b.Call, "single call");
            b.Tick(9,f);
            Check(!b.Call, "no repeat");
            g = f;
            g.movingCloser = true;
            b = Begin();
            b.Tick(8,g);
            Check(!b.Call, "already following");
            g = f;
            g.distance = 1.4f;
            b.Tick(8.5f,g);
            Check(b.State == Phase.Beckon, "cannot reveal behind victim");
            g.facing = true;
            b.Tick(9,g);
            Check(b.State == Phase.Beckon,"glance is not sustained attention");
            b.Tick(9.8f,g);
            Check(b.State == Phase.Seize, "grab after recognition");
            g.distance = 3;
            b.Tick(10,g);
            Check(b.State == Phase.Retreat && !b.Kill, "lost grip");
            b = Begin();
            g = f;
            g.distance = 1.4f;
            b.Tick(8,g);
            b.Tick(8 + rules.waitInReach,g);
            Check(b.State == Phase.Seize, "idle victim looking away");
            b = Begin();
            b.Tick(8,g);
            g.movingAway = true;
            g.distance = 2.4f;
            b.Tick(8.2f,g);
            Check(b.Pursuing && b.State == Phase.Beckon,"chase without remote grab");
            g.distance = 1.4f;
            g.clearReach = false;
            b.Tick(8.4f,g);
            Check(b.State == Phase.Beckon,"no grab through wall");
            g.clearReach = true;
            b.Tick(8.6f,g);
            Check(b.State == Phase.Seize,"catch fleeing victim");
            for (int i=0; i<5; ++i)
            {
                b = Begin();
                g = f;
                g.distance = 1.4f; g.facing = true;
                b.Tick(6,g);
                b.Tick(7,g);
                Check(b.State == Phase.Beckon,"wait in disguise");
                b.Tick(9,g);
                Check(b.State == Phase.Seize,"hold");
                g.holding = true;
                g.witness = i == 0;
                g.unsafePair = i == 1;
                g.tracked = i != 2;
                g.clearReach = i != 3;
                b.Tick(9.01f + rules.slamSeconds,g);
                Check(b.Kill == (i == 4), "last frame veto "+i);
                b.Tick(10 + rules.slamSeconds,g);
                Check(!b.Kill, "single death");
            }
            b = new SkinwalkerMind(rules);
            g = f;
            g.unsafePair = true;
            b.Tick(0,g); b.Tick(100,g); b.Tick(101,f);
            Check(b.State == Phase.Watch, "fresh isolation window");
            b.Tick(105,f);
            g = f; g.hidden = false;
            b.Tick(106,g);
            Check(b.State == Phase.Retreat, "observed transformation");
            b = new SkinwalkerMind(rules);
            g = f; g.solo = true;
            b.Tick(0,g); b.Tick(10,g);
            Check(!b.Call && b.State == Phase.Watch, "no fake self");
            g.distance = 1; b.Tick(11,g);
            Check(b.State == Phase.Reveal, "solo ambush");
            Object.DestroyImmediate(rules);
            Debug.Log("SKINWALKER CHECKS PASS " + checks);
        }

        public static void Local()
        {
            Build();
            Check(PolishCallReader.CheckVoice("Logs"), "Polish speech");
            Play();
        }

        public static void Windows()
        {
            Build();
            if (!Application.isBatchMode) throw new InvalidOperationException();
            // The test scene deliberately marks its manager and test fixtures EditorOnly.
            // Export an isolated copy for the standalone test. Never save the source scene.
            string temp = AssetDatabase.GenerateUniqueAssetPath("Assets/_Game/Scenes/Test_Antek/SkinwalkerTrial.unity");
            try
            {
                var scene = EditorSceneManager.OpenScene("Assets/_Game/Scenes/Test_Antek.unity");
                foreach (var root in scene.GetRootGameObjects())
                    foreach (var t in root.GetComponentsInChildren<Transform>(true))
                        if (t.CompareTag("EditorOnly")) t.tag = "Untagged";
                if (!EditorSceneManager.SaveScene(scene, temp, true)) throw new Exception("Could not export arena");
                EditorSceneManager.OpenScene("Assets/_Game/Scenes/Test_Antek.unity");
                var build = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { temp },
                    locationPathName = "Builds/Skinwalker/Skinwalker.exe",
                    target = BuildTarget.StandaloneWindows64,
                    options = BuildOptions.None
                });
                if (build.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                    throw new Exception("Skinwalker build failed");
            }
            finally
            {
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(temp)) AssetDatabase.DeleteAsset(temp);
            }
        }

        public static void Play()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException();
            Verify();
            EditorSceneManager.OpenScene("Assets/_Game/Scenes/Test_Antek.unity");
            // Let the editor finish loading the project search index before reloading the domain.
            EditorApplication.delayCall += () =>
            {
                SessionState.SetBool(Key,true);
                Hook();
                EditorApplication.EnterPlaymode();
            };
        }
        private static int stage;
        private static float stageTime;
        private static void Capture(Skinwalker m,string label,Vector3 centre,Vector3 offset,float angle)
        {
            var lens=new GameObject("Study").AddComponent<Camera>();
            lens.enabled=false;
            lens.transform.position=m.transform.TransformPoint(centre+offset);
            lens.transform.LookAt(m.transform.TransformPoint(centre));
            lens.fieldOfView=angle;
            lens.nearClipPlane=.04f;
            lens.clearFlags=CameraClearFlags.SolidColor;
            lens.backgroundColor=new Color(.07f,.085f,.115f);
            var light=new GameObject("Key").AddComponent<Light>();
            light.type=LightType.Directional;
            light.transform.rotation=m.transform.rotation*Quaternion.Euler(34,-150,0);
            light.intensity=1.6f;
            // Keep the arena visible in the gameplay shot. Isolate only the portrait.
            bool portrait=label is "portrait" or "face" or "jaw";
            var parts=m.GetComponentsInChildren<Renderer>(true);
            var layers=new int[parts.Length];
            if (portrait)
            {
                for (int j=0;j<parts.Length;j++)
                {
                    layers[j]=parts[j].gameObject.layer;
                    parts[j].gameObject.layer=30;
                }
                lens.cullingMask=1<<30;
                light.transform.rotation=m.transform.rotation*Quaternion.Euler(49,118,0);
                light.intensity=1.15f;
                light.color=new Color(.79f,.89f,1);
            }
            var old=RenderTexture.active;
            var rt=RenderTexture.GetTemporary(760,900,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB,4);
            var image=new Texture2D(760,900,TextureFormat.RGB24,false);
            try
            {
                lens.targetTexture=rt;
                lens.Render();
                RenderTexture.active=rt;
                image.ReadPixels(new Rect(0,0,760,900),0,0);
                image.Apply();
                System.IO.File.WriteAllBytes("Logs/"+label+".png",image.EncodeToPNG());
            }
            finally
            {
                if (portrait)
                    for (int j=0;j<parts.Length;j++) parts[j].gameObject.layer=layers[j];
                lens.targetTexture=null;
                RenderTexture.active=old;
                RenderTexture.ReleaseTemporary(rt);
                Object.Destroy(image);
                Object.Destroy(lens.gameObject);
                Object.Destroy(light.gameObject);
            }
        }

        // A second manual Camera.Render in the same frame can reuse the skin
        // from the idle pose. Bake this exact pose for close-up inspection.
        private static void CheckJaw(Skinwalker m,Transform head,Transform hinge,Vector3 centre)
        {
            var rest=hinge.localRotation;
            var skin=head.Find("Cranium").GetComponent<SkinnedMeshRenderer>();
            var sample=new Mesh();
            var preview=new GameObject("Jaw study");
            preview.transform.SetParent(head,false);
            try
            {
                skin.BakeMesh(sample);
                float bottom=sample.bounds.min.y;
                hinge.localRotation=Quaternion.Euler(22,0,5);
                skin.BakeMesh(sample);
                float drop=bottom-sample.bounds.min.y;
                Check(drop>.009f && drop<.07f,"jaw movement "+drop);
                Debug.Log($"SKINWALKER JAW PASS {drop:F4} m");
                preview.AddComponent<MeshFilter>().sharedMesh=sample;
                preview.AddComponent<MeshRenderer>().sharedMaterial=skin.sharedMaterial;
                skin.enabled=false;
                Capture(m,"jaw",centre,new Vector3(.28f,-.094f,.781f),39);
            }
            finally
            {
                preview.SetActive(false);
                skin.enabled=true;
                hinge.localRotation=rest;
                Object.Destroy(preview);
                Object.Destroy(sample);
            }
        }

        private static Camera observer;
        private static float focusSince;
        private static bool InspectPeek(Skinwalker m,string label)
        {
            Check(m.TestBodyBlocked(m.TestFrom),label+" shoulders or limbs exposed");
            if (Array.IndexOf(Environment.GetCommandLineArgs(),"-study")<0) return true;
            if (!observer)
            {
                observer=new GameObject("Observer").AddComponent<Camera>();
                observer.transform.position=m.TestFrom;
                observer.transform.LookAt(m.TestEyes);
                observer.fieldOfView=Mathf.Clamp(106/Vector3.Distance(m.TestFrom,m.TestEyes),6,23);
                observer.nearClipPlane=.04f;
                observer.useOcclusionCulling=false;
                observer.clearFlags=CameraClearFlags.SolidColor;
                observer.backgroundColor=new Color(.07f,.085f,.115f);
                observer.targetTexture=RenderTexture.GetTemporary(760,900,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB,4);
                focusSince=Time.time;
                return false;
            }
            if (Time.time-focusSince<.19f) return false;
            var old=RenderTexture.active;
            var rt=observer.targetTexture;
            var image=new Texture2D(760,900,TextureFormat.RGB24,false);
            try
            {
                RenderTexture.active=rt;
                image.ReadPixels(new Rect(0,0,760,900),0,0);
                image.Apply();
                System.IO.File.WriteAllBytes("Logs/"+label+".png",image.EncodeToPNG());
            }
            finally
            {
                observer.enabled=false;
                observer.targetTexture=null;
                RenderTexture.active=old;
                RenderTexture.ReleaseTemporary(rt);
                Object.Destroy(image);
                Object.Destroy(observer.gameObject);
                observer=null;
            }
            return true;
        }

        private static void CheckCover(Skinwalker m)
        {
            if (Time.time-started < 1) return;
            if (stage==0)
            {
                if (stageTime==0)
                {
                    if (Array.IndexOf(Environment.GetCommandLineArgs(),"-study")>=0)
                    {
                        Capture(m,"profile",new Vector3(0,1.44f,.24f),new Vector3(-3.85f,0,.32f),47);
                        Capture(m,"portrait",new Vector3(0,2.273f,.56f),new Vector3(.38f,.06f,1.48f),46);
                        var head=m.transform.Find("Pale/Spine/Head");
                        var centre=m.transform.InverseTransformPoint(head.position);
                        Capture(m,"face",centre,new Vector3(.012f,-.044f,.85f),37);
                        var hinge=head.Find("Hinge");
                        CheckJaw(m,head,hinge,centre);
                        Capture(m,"details",new Vector3(0,2.24f,.45f),new Vector3(-.84f,-.35f,1.83f),42);
                    }
                    PlayerRegistry.All[0].ServerTeleport(new Vector3(3,.05f,-3),Quaternion.Euler(0,180,0));
                    stageTime=Time.time;
                    return;
                }
                if (Time.time-stageTime < .45f) return;
                var miner=PlayerRegistry.All[0].Body;
                var camera=miner.GetComponentInChildren<Camera>();
                Check(camera,"player camera");
                Vector3 ahead=camera.transform.position+camera.transform.forward*.45f;
                Check(m.TestCamera(ahead) && !m.TestCamera(camera.transform.position-camera.transform.forward),"front/back");
                Check(m.TestCamera(camera.ViewportToWorldPoint(new Vector3(.965f,.82f,.42f))),"corner of viewport");
                Check(!m.TestCamera(camera.ViewportToWorldPoint(new Vector3(1.13f,.5f,.42f))),"outside viewport");
                Check(m.TestRouteBlocked(miner.position+miner.forward*2.7f),"reject a path into the camera");
                Check(m.TestHide(false),"find a valid wall edge");
                stageTime=Time.time;
                stage=1;
            }
            var p=m.Posture;
            if (Time.time-stageTime>24) throw new Exception($"Cover stage {stage} timed out at {m.transform.position} pose {p}, sight {m.TestSight}");
            if (stage==1 && Mathf.Abs(p.x)>.98f && m.TestSight)
            {
                if (!InspectPeek(m,"edge")) return;
                Debug.Log($"SKINWALKER EDGE PASS {m.transform.position}, pose {p}");
                var miner=PlayerRegistry.All[0];
                var to=Vector3.ProjectOnPlane(m.TestEyes-miner.Body.position,Vector3.up);
                miner.ServerTeleport(miner.Body.position+Vector3.up*.015f,Quaternion.LookRotation(to));
                stage=2;
                stageTime=Time.time;
            }
            if (stage==2 && !m.TestBusy)
            {
                Check(Time.time-stageTime<1.6f,"pull back when watched");
                Debug.Log("SKINWALKER DUCK PASS");
                var miner=PlayerRegistry.All[0];
                miner.ServerTeleport(miner.Body.position+Vector3.up*.015f,Quaternion.Euler(0,180,0));
                stageTime=Time.time;
                stage=3;
            }
            if (stage==3 && Time.time-stageTime>.48f)
            {
                Check(m.TestHide(false,true),"find over-wall position");
                stageTime=Time.time;
                stage=4;
            }
            if (stage==4 && m.TestOver && m.TestSight)
            {
                if (!InspectPeek(m,"over")) return;
                Debug.Log($"SKINWALKER OVER PASS {m.transform.position}, pose {p}, eyes {m.TestEyes}");
                stageTime=Time.time;
                stage=5;
            }
            if (stage==5 && !m.TestBusy)
            {
                Check(m.TestHide(true),"find high corner");
                stage=6;
                stageTime=Time.time;
            }
            if (stage==6 && p.y>1.75f && m.TestSight)
            {
                Debug.Log($"SKINWALKER HIGH PASS {m.transform.position}, pose {p}");
                stage=7;
                stageTime=Time.time;
            }
            if (stage==7 && !m.TestBusy && p.y < .01f)
            {
                Check(errors==0,"cover runtime errors "+errors);
                Debug.Log("SKINWALKER COVER PASS");
                Finish(0);
            }
        }

        static void Hook()
        {
            deadline = EditorApplication.timeSinceStartup + 100;
            EditorApplication.update += Tick;
            Application.logMessageReceived += Count;
        }
        static void Count(string text,string stack,LogType type)
        {
            if (type is LogType.Exception or LogType.Error or LogType.Assert) errors++;
        }
        static void Tick()
        {
            try
            {
                if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException();
                if (!EditorApplication.isPlaying || Time.time < .8f) return;
                if (!host)
                {
                    var fake = Object.FindFirstObjectByType<FakeNetworkManager>();
                    if (!fake) return;
                    fake.BeginHunt();
                    started = Time.time;
                    host = true;
                    return;
                }
                var walker = Object.FindFirstObjectByType<Skinwalker>();
                if (!walker || !walker.IsSpawned || PlayerRegistry.All.Count == 0) return;
                if (Array.IndexOf(Environment.GetCommandLineArgs(),"-cover")>=0)
                {
                    CheckCover(walker);
                    return;
                }
                if (initial == Vector3.zero) initial = walker.transform.position;
                if (Time.time-started < 9) return;
                var nav = walker.GetComponent<NavMeshAgent>();
                Check(nav && nav.isOnNavMesh, "NavMesh");
                Check(walker.transform.Find("Pale/Spine/Head"), "body");
                Check(Vector3.Distance(initial,walker.transform.position) > .3f, "motion");
                Check(errors == 0, "play errors "+errors);
                Debug.Log("SKINWALKER PLAY PASS "+initial+" -> "+walker.transform.position);
                Finish(0);
            }
            catch(Exception e) { Debug.LogException(e); Finish(1); }
        }
        static void Finish(int code)
        {
            SessionState.EraseBool(Key);
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= Count;
            EditorApplication.Exit(code);
        }
    }
}
