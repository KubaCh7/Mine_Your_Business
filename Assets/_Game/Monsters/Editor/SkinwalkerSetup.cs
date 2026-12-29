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
            Check(b.State == Phase.Beckon, "hunter moving is not victim following");
            g.approach = 3;
            b.Tick(9,g);
            Check(b.State == Phase.Reveal, "reveal");
            g.distance = 3;
            b.Tick(10,g);
            Check(b.State == Phase.Retreat && !b.Kill, "escape");
            for (int i=0; i<5; ++i)
            {
                b = Begin();
                g = f;
                g.distance = 1.4f; g.approach = 3;
                b.Tick(6,g);
                b.Tick(7,g);
                Check(b.State == Phase.Seize,"hold");
                g.holding = true;
                g.witness = i == 0;
                g.unsafePair = i == 1;
                g.tracked = i != 2;
                g.clearReach = i != 3;
                b.Tick(8.5f,g);
                Check(b.Kill == (i == 4), "last frame veto "+i);
                b.Tick(9,g);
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
