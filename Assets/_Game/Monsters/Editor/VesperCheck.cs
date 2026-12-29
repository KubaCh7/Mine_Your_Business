using System.Collections;
using System.IO;
using System.Linq;
using MineYourBusiness.Core;
using Unity.Netcode;
using Unity.Netcode.Transports.SinglePlayer;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace MineYourBusiness.Monsters.EditorTools
{
    // Batch-only visual regression fixture. The play-mode scene is never saved.
    [InitializeOnLoad]
    public static class VesperCheck
    {
        const string Key = "MYB.VesperCheck";
        static bool started;
        static int errors;
        static double deadline;
        static Camera camera;
        static Transform root;
        static Light key, edge, fill;
        static string prefix;

        static VesperCheck()
        {
            if (SessionState.GetBool(Key, false)) Hook();
        }

        public static void AssembleAndRun()
        {
            VesperRig.Assemble();
            Run();
        }

        public static void Run()
        {
            if (!Application.isBatchMode) throw new System.InvalidOperationException("Run in batch mode only.");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SessionState.SetBool(Key,true);
            Hook();
            EditorApplication.EnterPlaymode();
        }

        static void Hook()
        {
            deadline = EditorApplication.timeSinceStartup + 120;
            Application.logMessageReceived += (m,s,t) =>
            {
                if (t == LogType.Exception || t == LogType.Error || t == LogType.Assert) errors++;
            };
            EditorApplication.update += Tick;
        }

        static void Tick()
        {
            if (EditorApplication.timeSinceStartup > deadline || errors > 0) { Finish(false); return; }
            if (!EditorApplication.isPlaying || started || !Application.isPlaying) return;
            started = true;
            var host = new GameObject("Local host");
            host.SetActive(false);
            var net = host.AddComponent<NetworkManager>();
            net.NetworkConfig = new NetworkConfig { NetworkTransport = host.AddComponent<SinglePlayerTransport>(),
                EnableSceneManagement = false };
            host.SetActive(true);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Game/Monsters/Prefabs/Monster.prefab");
            net.AddNetworkPrefab(prefab);
            net.StartHost();
            net.StartCoroutine(Check(prefab));
        }

        static void Finish(bool pass)
        {
            EditorApplication.update -= Tick;
            SessionState.EraseBool(Key);
            Debug.Log($"VESPER END passed={pass} errors={errors}");
            EditorApplication.Exit(pass ? 0 : 1);
        }

        static Light Lamp(string name, Vector3 direction, Color tint, float power)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = tint;
            light.intensity = power;
            light.transform.rotation = Quaternion.LookRotation(direction);
            return light;
        }

        static void Photo(string label, Vector3 target, Vector3 offset, float angle, int w=1280, int h=1120)
        {
            camera.transform.position = target + offset;
            camera.transform.LookAt(target);
            camera.fieldOfView = angle;
            var old = RenderTexture.active;
            var rt = RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB,4);
            camera.targetTexture = rt;
            camera.Render();
            RenderTexture.active = rt;
            var data = new Texture2D(w,h,TextureFormat.RGB24,false);
            data.ReadPixels(new Rect(0,0,w,h),0,0);
            data.Apply();
            File.WriteAllBytes(prefix + label + ".png",data.EncodeToPNG());
            camera.targetTexture = null;
            RenderTexture.active = old;
            RenderTexture.ReleaseTemporary(rt);
            Object.Destroy(data);
            Debug.Log("VESPER photo " + label);
        }

        // Optional turntable and sound response captured from the actual prefab, at a fixed timestep.
        static IEnumerator Film(GameObject prefab, GameObject floor, Light lamp)
        {
            deadline = EditorApplication.timeSinceStartup + 180;
            string folder = Path.GetFullPath("Logs/VesperFrames");
            Directory.CreateDirectory(folder);
            root.GetComponent<NetworkObject>().Despawn();
            yield return null;
            floor.transform.position = Vector3.down*.5f;
            var ground = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            ground.color = new Color(.047f,.051f,.059f);
            ground.SetFloat("_SpecularHighlights", 0);
            ground.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            ground.SetFloat("_Smoothness",.17f);
            floor.GetComponent<Renderer>().sharedMaterial = ground;
            RenderSettings.reflectionIntensity = .1f;
            Physics.SyncTransforms();
            camera.backgroundColor = new Color(.033f,.046f,.059f);
            key.intensity = 1.25f;
            fill.intensity = .32f;
            fill.transform.rotation = Quaternion.LookRotation(new Vector3(-1,.11f,-.41f));
            edge.intensity = 5.3f;
            edge.transform.rotation = Quaternion.LookRotation(new Vector3(-.72f,-.18f,1));
            lamp.enabled = true;
            lamp.range = 10;
            lamp.spotAngle = 65;
            lamp.innerSpotAngle = 27;
            lamp.intensity = 12;
            const int w = 1600, h = 900;
            Time.captureFramerate = 30;
            var rt = RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB,4);
            var data = new Texture2D(w,h,TextureFormat.RGB24,false);
            var old = RenderTexture.active;
            camera.enabled = false;
            camera.targetTexture = rt;
            try
            {
                for (int shot = 0; shot < 2; shot++)
                {
                    bool close = shot == 1;
                    root = Object.Instantiate(prefab, Vector3.up*.46f, Quaternion.identity).transform;
                    root.GetComponent<NetworkObject>().Spawn(true);
                    var skull = root.Find("Spine/Skull");
                    var brain = root.GetComponent<MonsterAI>();
                    // Hold the opening mark until the scripted noise releases the patrol.
                    brain.enabled = false;
                    var tracking = root.rotation;
                    for (int i = 0; i < 22; i++) yield return null;
                    var target = close ? skull.position + skull.forward*.19f : new Vector3(0,1.67f,0);
                    for (int i = 0; i < 135; i++)
                    {
                        if (i == (close ? 81 : 59))
                        {
                            brain.enabled = true;
                            GameEvents.RaiseNoiseMade(new NoiseInfo { Kind = NoiseKind.Mining, Radius = close ? 17 : 10,
                                Position = root.TransformPoint(close ? -.31f : .91f, .19f, 1.45f) });
                        }
                        yield return null;
                        float t = i / 134f;
                        float a = close ? Mathf.Lerp(.42f,-.23f,t) : Mathf.Lerp(-.73f,.37f,t);
                        tracking = Quaternion.Slerp(tracking,root.rotation, close ? .28f : .135f);
                        var aim = close ? skull.position + skull.forward*.19f :
                            root.position + Vector3.up*1.17f;
                        target = Vector3.Lerp(target,aim, close ? .63f : .09f);
                        var offset = new Vector3(Mathf.Sin(a),close ? -.073f : .039f - t*.115f,Mathf.Cos(a));
                        camera.transform.position = target + tracking * offset * (close ? 1.67f + .24f*t : 6.46f-.55f*t);
                        camera.transform.LookAt(target);
                        camera.fieldOfView = close ? 36 : 39;
                        lamp.transform.position = target + tracking * new Vector3(-1.22f+.78f*t,.32f-.68f*t,3.8f);
                        lamp.transform.LookAt(skull.position);
                        camera.Render();
                        RenderTexture.active = rt;
                        data.ReadPixels(new Rect(0,0,w,h),0,0,false);
                        RenderTexture.active = old;
                        int index = i + shot * 135;
                        File.WriteAllBytes(Path.Combine(folder, $"{index:0000}.jpg"),data.EncodeToJPG(97));
                        if (i % 45 == 0) Debug.Log($"VESPER shot {shot} frame {index} target {target}");
                    }
                    root.GetComponent<NetworkObject>().Despawn();
                    yield return null;
                }
            }
            finally
            {
                Time.captureFramerate = 0;
                camera.targetTexture = null;
                RenderTexture.active = old;
                RenderTexture.ReleaseTemporary(rt);
                Object.Destroy(data);
                Object.Destroy(ground);
            }
        }

        // For the optional Blender workspace, save a pose, not a second copy of the geometry.
        [System.Serializable]
        class PartPose
        {
            public string name, mesh;
            public Matrix4x4 world;
            public Matrix4x4[] joints;
        }

        static void SavePose(LODGroup lod)
        {
            using var file = new StreamWriter(prefix + "pose.jsonl");
            foreach (var renderer in lod.GetLODs()[0].renderers)
            {
                var skin = renderer as SkinnedMeshRenderer;
                var mesh = skin ? skin.sharedMesh : renderer.GetComponent<MeshFilter>().sharedMesh;
                if (AssetDatabase.GetAssetPath(mesh) != VesperRig.Model) continue;
                var part = new PartPose { name = renderer.name, mesh = mesh.name, world = renderer.localToWorldMatrix };
                if (skin)
                {
                    var bind = mesh.bindposes;
                    part.joints = skin.bones.Select((bone,i) =>
                        part.world.inverse * bone.localToWorldMatrix * bind[i]).ToArray();
                }
                file.WriteLine(JsonUtility.ToJson(part));
            }
        }

        static void CheckEyes(Transform skull, bool settled)
        {
            for (int i = 0; i < 2; i++)
            {
                var fibre = skull.Find("Optic " + i);
                var eye = skull.Find("Eye " + i);
                var drop = eye.position - fibre.position;
                var end = fibre.TransformPoint(Vector3.down * .14f);
                Debug.Assert((end - eye.position).sqrMagnitude < 1e-7f, "Detached eye");
                Debug.Assert(drop.magnitude / skull.lossyScale.y is > .13f and < .15f, "Nerve length");
                if (!settled) continue;
                Debug.Log($"VESPER eye {i} drop {drop} down {Vector3.Dot(drop.normalized, Vector3.down)}");
                Debug.Assert(drop.y < -.06f, "Eye must hang with gravity");
            }
        }

        static IEnumerator Check(GameObject prefab)
        {
            yield return null;
            prefix = Path.GetFullPath("Logs/Vesper-");
            camera = new GameObject("Lens") { tag = "MainCamera" }.AddComponent<Camera>();
            camera.nearClipPlane = .03f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.088f,.1f,.112f);
            camera.transform.position = new Vector3(0,1.7f,5);
            camera.gameObject.AddComponent<AudioListener>();
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.32f,.35f,.4f);
            key = Lamp("Warm",new Vector3(.65f,-.79f,-1),new Color(1,.9f,.83f),2.1f);
            edge = Lamp("Edge",new Vector3(-.6f,-.4f,1),new Color(.59f,.79f,1),3.7f);
            fill = Lamp("Fill",new Vector3(-.6f,.2f,-1),new Color(.67f,.78f,1),.68f);
            RenderSettings.sun = key;
            key.shadows = LightShadows.Soft;
            var plane = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plane.transform.position = Vector3.down*.5f;
            plane.transform.localScale = new Vector3(24,1,24);
            plane.GetComponent<Renderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Game/Monsters/Prefabs/Shale.mat");
            Physics.SyncTransforms();
            root = Object.Instantiate(prefab,Vector3.up*.46f,Quaternion.identity).transform;
            root.GetComponent<NetworkObject>().Spawn(true);
            var brain = root.GetComponent<MonsterAI>();
            var skull = root.Find("Spine/Skull");
            var auricles = root.GetComponentsInChildren<Transform>().Where(t => t.name.StartsWith("Auricle ")).ToArray();
            Debug.Assert(auricles.Length == 32 && root.Find("claw11") && skull);
            yield return new WaitForSeconds(.63f);
            var ears = auricles.Select(t => t.up).ToArray();
            var lod = root.GetComponent<LODGroup>();
            if (System.Environment.GetCommandLineArgs().Contains("-vesperPose")) SavePose(lod);
            int[] triangles = lod.GetLODs().Select(level => level.renderers.Sum(r =>
            {
                Mesh mesh = r is SkinnedMeshRenderer skin ? skin.sharedMesh : r.GetComponent<MeshFilter>().sharedMesh;
                return (int)mesh.GetIndexCount(0) / 3;
            })).ToArray();
            Debug.Log($"VESPER triangles {triangles[0]} near, {triangles[1]} distant");
            Debug.Assert(triangles[1] > 0 && triangles[1] < triangles[0] / 3);
            var elbow = root.Find("upper1");
            var finger = root.Find("claw1/Knuckle 2");
            var eye = skull.Find("Eye 0");
            CheckEyes(skull, true);
            var fingerRest = finger.localRotation;
            var eyeRest = eye.localPosition;
            Debug.Assert(root.Find("claw1").GetComponent<SkinnedMeshRenderer>().sharedMesh.bindposeCount == 6);
            Debug.Assert(skull.Find("Cheeks").GetComponent<SkinnedMeshRenderer>().sharedMesh.bindposeCount == 2);
            float length = elbow.localScale.y;
            var idle = skull.position;
            Debug.Log("VESPER idle skull " + idle + " ears " + ears.Count(v => v.y < 0));
            Photo("portrait",idle + new Vector3(0,.01f,.09f),new Vector3(.22f,-.076f,1.79f),36,1250,1250);
            Photo("idle",new Vector3(0,1.65f,0),new Vector3(1.05f,.02f,6.1f),39);
            Photo("profile",new Vector3(0,1.67f,0),new Vector3(5.2f,.47f,3.8f),34);
            Debug.Assert(skull.Find("Gullet").GetComponent<Renderer>().bounds.extents.x < .19f);
            lod.ForceLOD(1);
            Photo("far",new Vector3(0,1.67f,0),new Vector3(2,.1f,8),36,700,600);
            lod.ForceLOD(-1);
            // A second lighting setup with cold backlight and a handheld light below eye level.
            camera.backgroundColor = new Color(.029f,.04f,.048f);
            plane.GetComponent<Renderer>().material.color = new Color(.033f,.037f,.043f);
            key.transform.rotation = Quaternion.LookRotation(new Vector3(1,-.28f,-.37f));
            key.intensity = .57f;
            edge.intensity = 4;
            fill.intensity = .065f;
            var lamp = new GameObject("Inspection light").AddComponent<Light>();
            lamp.type = LightType.Spot;
            lamp.range = 12;
            lamp.intensity = 9;
            lamp.spotAngle = 65;
            lamp.innerSpotAngle = 18;
            lamp.shadows = LightShadows.Soft;
            lamp.transform.position = new Vector3(-1.3f,1.74f,3.8f);
            lamp.transform.LookAt(idle);
            Photo("watch",idle+Vector3.up*.235f,new Vector3(-.69f,-.26f,3.12f),40,1600,1440);
            Photo("form",new Vector3(0,1.61f,0),new Vector3(-1.52f,-.29f,5.75f),40,1520,1460);
            key.intensity = 1.28f;
            fill.intensity = .35f;
            lamp.enabled = false;
            // Rendering several large photos can consume a whole server second. Flush that
            // frame before measuring the short response to two separate acoustic peaks.
            yield return null;
            yield return null;
            GameEvents.RaiseNoiseMade(new NoiseInfo { Kind=NoiseKind.Mining, Position=root.position+new Vector3(1,.05f,1), Radius=4 });
            yield return new WaitForSeconds(.23f);
            float soft = brain.Bleeding;
            Debug.Assert(soft > 0 && soft < .35f);
            GameEvents.RaiseNoiseMade(new NoiseInfo { Kind=NoiseKind.Mining, Position=root.position+new Vector3(1,.05f,1), Radius=17 });
            // Measure the excursion over the reaction, even if a joint has returned to rest by the last frame.
            float flex = 0, swing = 0, extension = 0;
            float until = Time.time + .24f;
            do
            {
                yield return null;
                flex = Mathf.Max(flex, Quaternion.Angle(fingerRest, finger.localRotation));
                swing = Mathf.Max(swing, Vector3.Distance(eyeRest, eye.localPosition));
                CheckEyes(skull, false);
                extension = Mathf.Max(extension, Mathf.Abs(elbow.localScale.y - length));
            }
            while (Time.time < until);
            float loud = brain.Bleeding;
            Debug.Log($"VESPER finger {flex} eye excursion {swing}");
            Debug.Assert(flex > .25f && swing > .005f);
            int lifted = auricles.Where((t,i)=>Vector3.Angle(t.up,ears[i])>30).Count();
            Debug.Log($"VESPER stress soft={soft} loud={loud} moved={lifted}");
            Debug.Assert(loud > soft && lifted >= 5);
            Debug.Assert(auricles.Any(t => t.GetComponent<Renderer>().HasPropertyBlock()));
            Debug.Log($"VESPER arm starting length {length}, change {extension}");
            Debug.Assert(extension > .005f);
            Debug.Assert(Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).Any(r => r.name == "Blood bead"));
            Photo("alert",skull.position+Vector3.up*.39f,new Vector3(1.38f,.04f,3.15f),42);
            Photo("listen",new Vector3(0,1.67f,0),new Vector3(-2,.4f,6),39);
            Photo("snarl",skull.position+Vector3.up*.03f,new Vector3(1.16f,-.19f,1.64f),32,1280,950);
            brain.enabled=false;
            plane.transform.position = Vector3.up*4.5f;
            root.SetPositionAndRotation(new Vector3(0,3.54f,0),Quaternion.Euler(0,0,180));
            Physics.SyncTransforms();
            // The replicated peak decays on the unscaled host clock.
            double settled = brain.NetworkManager.ServerTime.Time + 3;
            while (brain.NetworkManager.ServerTime.Time < settled) yield return null;
            CheckEyes(skull, true);
            Debug.Log($"VESPER residual bleeding {brain.Bleeding}");
            Debug.Log("VESPER ceiling downward ears " + auricles.Count(t => t.up.y < 0));
            Debug.Assert(auricles.Count(t => t.up.y < 0) > 16);
            Debug.Assert(brain.Bleeding < .01f);
            Debug.Assert(auricles.All(t => !t.GetComponent<Renderer>().HasPropertyBlock()));
            fill.intensity = 2.45f;
            fill.transform.rotation = Quaternion.LookRotation(new Vector3(.3f,1,-1));
            Photo("inverted", skull.position, skull.forward * 1.94f + skull.right * .24f, 37, 960, 830);
            Photo("ceiling",new Vector3(0,3,0),new Vector3(-2,-2.5f,4.4f),36);
            yield return null;
            if (System.Environment.GetCommandLineArgs().Contains("-vesperClip"))
                yield return Film(prefab, plane, lamp);
            Finish(errors == 0);
        }
    }
}
