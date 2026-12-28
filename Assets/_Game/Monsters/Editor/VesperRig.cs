using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace MineYourBusiness.Monsters.EditorTools
{
    // Keep the FBX in metres, with its pivots in the same space as the procedural animation.
    internal sealed class VesperImport : AssetPostprocessor
    {
        private void OnPreprocessModel()
        {
            if (assetPath != VesperRig.Model) return;
            var model = (ModelImporter)assetImporter;
            model.bakeAxisConversion = true;
            model.materialImportMode = ModelImporterMaterialImportMode.None;
            model.importAnimation = false;
            model.isReadable = false;
        }

        private void OnPostprocessModel(GameObject root)
        {
            if (assetPath != VesperRig.Model) return;
            var parts = root.GetComponentsInChildren<MeshFilter>().ToDictionary(f => f.name, f => f.sharedMesh);
            Bind(parts["Commissure"], new[] { Vector3.zero, VesperRig.Hinge }, false);
            var joints = new Vector3[6];
            for (int i = 1; i < joints.Length; i++) joints[i] = VesperRig.Knuckle(i-1);
            Bind(parts["Hand"], joints, true);
            parts["Satellite"].uv = parts["Satellite"].vertices.Select(p => new Vector2(p.x, p.y)).ToArray();
            BindEar(parts["Pinna"]);
            BindEar(parts["Notched"]);
        }

        static void BindEar(Mesh mesh)
        {
            var points = mesh.vertices;
            var weights = new BoneWeight[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                float y = points[i].y;
                float baseWeight = 1 - Mathf.InverseLerp(.21f, .57f, y);
                float tipWeight = Mathf.InverseLerp(.59f, .96f, y);
                weights[i] = new BoneWeight { boneIndex0 = 0, boneIndex1 = 1, boneIndex2 = 2,
                    weight0 = baseWeight, weight1 = 1 - baseWeight - tipWeight, weight2 = tipWeight };
            }
            mesh.bindposes = new[] { Matrix4x4.identity, Matrix4x4.Translate(Vector3.down * .39f),
                Matrix4x4.Translate(Vector3.down * .78f) };
            mesh.boneWeights = weights;
            mesh.uv = points.Select(p => new Vector2(p.x, p.y)).ToArray();
        }

        // The sculpt stores a joint index and its influence in the mesh UV channel.
        static void Bind(Mesh mesh, Vector3[] offsets, bool hand)
        {
            mesh.bindposes = offsets.Select(p => Matrix4x4.Translate(-p)).ToArray();
            mesh.boneWeights = mesh.uv.Select(v =>
            {
                float influence = Mathf.Clamp01(hand ? v.y : v.x);
                return new BoneWeight { boneIndex0 = 0, weight0 = 1 - influence,
                    boneIndex1 = hand ? Mathf.RoundToInt(v.x * 8) : 1, weight1 = influence };
            }).ToArray();
        }
    }

    public static class VesperRig
    {
        const string Art = "Assets/_Game/Monsters/Vesper/";
        internal const string Model = Art + "Vesper.fbx";
        const string Prefabs = "Assets/_Game/Monsters/Prefabs/";
        const string Target = Prefabs + "Monster.prefab";

        internal static readonly Vector3 Hinge = new(0, -.105f, .039f);
        internal static Vector3 Knuckle(int i) => i == 4 ? new Vector3(-.057f,-.061f,-.012f) :
            new Vector3(-.056f+.037f*i, -.135f+.006f*(i-1)*(i-1), 0);

        static void Skin(Transform pivot, Mesh mesh, Material material, Transform[] bones, Bounds bounds)
        {
            var skin = pivot.gameObject.AddComponent<SkinnedMeshRenderer>();
            skin.sharedMesh = mesh;
            skin.sharedMaterial = material;
            skin.rootBone = bones[0];
            skin.bones = bones;
            skin.localBounds = bounds;
            skin.shadowCastingMode = ShadowCastingMode.TwoSided;
        }

        private static Transform Node(Transform parent, string name, Vector3 position = default)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = position;
            return t;
        }

        private static void Render(Transform pivot, Mesh mesh, Material material)
        {
            pivot.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = pivot.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.TwoSided;
        }

        private static void SetDistanceMeshes(GameObject root, Dictionary<string, Mesh> meshes, Material material)
        {
            var near = root.GetComponentsInChildren<Renderer>(true);
            var far = new List<Renderer>();
            foreach (var renderer in near)
            {
                var pivot = renderer.transform;
                var mesh = renderer is SkinnedMeshRenderer ear ? ear.sharedMesh : pivot.GetComponent<MeshFilter>().sharedMesh;
                if (!meshes.TryGetValue(mesh.name + "_Far", out var simplified)) continue;
                var distant = Node(pivot, "Distant " + pivot.name);
                Render(distant, simplified, material);
                far.Add(distant.GetComponent<Renderer>());
            }
            if (!root.TryGetComponent<LODGroup>(out var lod)) lod = root.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(.135f, near), new LOD(.018f, far.ToArray()) });
            lod.localReferencePoint = Vector3.up * 1.05f;
            lod.size = 4;
            Debug.Log($"VESPER LOD renderer counts: {near.Length}/{far.Count}");
        }

        public static void Assemble()
        {
            AssetDatabase.ImportAsset(Model, ImportAssetOptions.ForceUpdate);
            var meshes = AssetDatabase.LoadAllAssetsAtPath(Model).OfType<Mesh>().ToDictionary(m => m.name);
            if (meshes["Mandible"].bounds.center.z < 0 || meshes["Pinna"].bindposeCount != 3)
                throw new System.InvalidOperationException("Vesper FBX orientation or ear weights invalid");
            var shader = Shader.Find("Mine Your Business/Vesper");
            if (!shader || ShaderUtil.ShaderHasError(shader)) throw new System.Exception("Vesper shader missing or invalid");
            var material = AssetDatabase.LoadAssetAtPath<Material>(Art + "Vesper.mat");
            if (!material)
            {
                material = new Material(shader) { enableInstancing = true };
                AssetDatabase.CreateAsset(material, Art + "Vesper.mat");
            }
            var root = PrefabUtility.LoadPrefabContents(Target);
            try
            {
                var motion = new SerializedObject(root.GetComponent<MonsterMotion>());
                var bleeding = new SerializedObject(root.GetComponent<EarBleeding>());
                var limbs = motion.FindProperty("limbs");
                var ears = motion.FindProperty("ears");
                var small = motion.FindProperty("bodyEars");
                var tips = bleeding.FindProperty("tips");
                // Only replace the previous visual pivots. Preserve the network root and its file ID.
                var old = new List<Transform> { (Transform)motion.FindProperty("spine").objectReferenceValue };
                for (int i = 0; i < limbs.arraySize; i++)
                    foreach (string part in new[] { "upper", "lower", "claw" })
                        old.Add((Transform)limbs.GetArrayElementAtIndex(i).FindPropertyRelative(part).objectReferenceValue);
                foreach (var t in old)
                    if (t && t.parent == root.transform) Object.DestroyImmediate(t.gameObject);

                var spine = Node(root.transform, "Spine", new Vector3(0, .18f, 0));
                spine.localScale = Vector3.one * 1.24f;
                var head = Node(spine, "Skull", new Vector3(0, .26f, .415f));
                var jaw = Node(head, "Jaw", Hinge);
                Render(spine, meshes["Thorax"], material);
                Render(head, meshes["Mask"], material);
                Render(jaw, meshes["Mandible"], material);
                Skin(Node(head, "Cheeks"), meshes["Commissure"], material, new[] { head, jaw },
                    new Bounds(new Vector3(0,-.134f,.1f), Vector3.one*.64f));
                var eyes = motion.FindProperty("eyes");
                eyes.arraySize = 2;
                motion.FindProperty("spine").objectReferenceValue = spine;
                motion.FindProperty("head").objectReferenceValue = head;
                motion.FindProperty("jaw").objectReferenceValue = jaw;
                var palate = Node(head, "Gullet", new Vector3(0, -.124f, .132f));
                palate.localScale = new Vector3(.127f, .047f, .061f);
                Render(palate, Resources.GetBuiltinResource<Mesh>("Sphere.fbx"),
                    AssetDatabase.LoadAssetAtPath<Material>(Prefabs + "Gullet.mat"));

                for (int i = 0; i < 2; i++)
                {
                    int s = 2*i - 1;
                    var socket = new Vector3(.115f*s,.068f+.003f*s,.163f);
                    var anchor = socket + new Vector3(0,-.004f,.069f);
                    var nerve = Node(head, "Optic " + i, anchor);
                    Render(nerve, meshes["Optic"], material);
                    var eye = Node(head, "Eye " + i, anchor + new Vector3(0,-.136f,.033f));
                    nerve.localRotation = Quaternion.FromToRotation(Vector3.down, eye.localPosition - anchor);
                    var lid = Node(head, "Lid " + i, socket);
                    Render(eye, meshes["Gaze"], material);
                    Render(lid, meshes["Blink"], material);
                    var sight = eyes.GetArrayElementAtIndex(i);
                    sight.FindPropertyRelative("eye").objectReferenceValue = eye;
                    sight.FindPropertyRelative("nerve").objectReferenceValue = nerve;
                    sight.FindPropertyRelative("lid").objectReferenceValue = lid;
                    var ear = ears.GetArrayElementAtIndex(i);
                    var baseEar = Node(head, i == 0 ? "Left pinna" : "Right pinna", new Vector3(s*.183f,.193f,-.044f));
                    baseEar.localRotation = Quaternion.Euler(-14, s*15, -s*19);
                    baseEar.localScale = new Vector3(s,1,1);
                    var fold = Node(baseEar, "Cartilage", Vector3.up*.39f);
                    var tip = Node(fold, "Apex", Vector3.up*.39f);
                    var shell = baseEar.gameObject.AddComponent<SkinnedMeshRenderer>();
                    shell.sharedMesh = meshes[i == 0 ? "Notched" : "Pinna"];
                    shell.sharedMaterial = material;
                    shell.rootBone = baseEar;
                    shell.bones = new[] { baseEar,fold,tip };
                    shell.localBounds = new Bounds(Vector3.up*.48f, Vector3.one*1.65f);
                    ear.FindPropertyRelative("shell").objectReferenceValue = shell;
                    var drop = Node(tip, "Droplet", new Vector3(.084f,.22f,-.086f));
                    var bead = Node(drop, "Blood");
                    bead.localScale = new Vector3(.006f,.012f,.006f);
                    Render(bead, Resources.GetBuiltinResource<Mesh>("Sphere.fbx"),
                        AssetDatabase.LoadAssetAtPath<Material>(Prefabs + "BloodFluid.mat"));
                    drop.gameObject.SetActive(false);
                    ear.FindPropertyRelative("root").objectReferenceValue = baseEar;
                    ear.FindPropertyRelative("fold").objectReferenceValue = fold;
                    ear.FindPropertyRelative("tip").objectReferenceValue = tip;
                    ear.FindPropertyRelative("drop").objectReferenceValue = drop;
                    tips.GetArrayElementAtIndex(i).objectReferenceValue = drop;
                }

                small.arraySize = 32;
                for (int i = 0; i < small.arraySize; i++)
                {
                    var ear = small.GetArrayElementAtIndex(i);
                    int row = i / 8;
                    float a = (i % 8 + .5f + row*.32f) * Mathf.PI/4;
                    float r = new[] { .303f, .298f, .219f, .208f }[row];
                    var p = new Vector3(Mathf.Sin(a)*r, Mathf.Cos(a)*r*.94f+.083f-.02f*row, .267f-row*.228f);
                    var rootEar = Node(spine, "Auricle " + i, p);
                    rootEar.localRotation = Quaternion.Euler(135, a*Mathf.Rad2Deg, 0);
                    rootEar.localScale = new Vector3(.46f,.28f,.33f) * (.92f+.17f*Mathf.Cos(i*4.2f));
                    Render(rootEar, meshes["Satellite"], material);
                    ear.FindPropertyRelative("shell").objectReferenceValue = rootEar.GetComponent<MeshRenderer>();
                    ear.FindPropertyRelative("root").objectReferenceValue = rootEar;
                    ear.FindPropertyRelative("angle").floatValue = Mathf.Atan2(p.x,p.z - .09f*Mathf.Cos(a))*Mathf.Rad2Deg;
                }

                limbs.arraySize = 12;
                for (int i = 0; i < limbs.arraySize; i++)
                {
                    var limb = limbs.GetArrayElementAtIndex(i);
                    float side = i%2 == 0 ? -1 : 1;
                    float z = .96f - .38f*(i/2);
                    var hip = new Vector3(.28f*side,.23f,z*.56f);
                    var elbow = new Vector3(1.03f*side,.87f,z);
                    var foot = new Vector3(1.24f*side,-.46f,z*1.52f);
                    void Section(string key, string mesh, Vector3 start, Vector3 end)
                    {
                        var pivot = Node(root.transform, key+i, start);
                        Render(pivot, meshes[mesh], material);
                        var dir = end-start;
                        pivot.localRotation = Quaternion.FromToRotation(Vector3.up,dir);
                        if (key != "claw") pivot.localScale = new Vector3(1,dir.magnitude,1);
                        limb.FindPropertyRelative(key).objectReferenceValue = pivot;
                    }
                    Section("upper","Humerus",hip,elbow);
                    var fingers = limb.FindPropertyRelative("fingers");
                    fingers.arraySize = i < 4 ? 5 : 0;
                    if (i >= 4)
                    {
                        Section("lower","Radius",elbow,foot);
                        Section("claw","Talons",foot,elbow);
                        continue;
                    }
                    var wrist = Node(root.transform, "claw"+i, foot + Vector3.up*.39f);
                    wrist.localScale = new Vector3(side,1,1);
                    limb.FindPropertyRelative("claw").objectReferenceValue = wrist;
                    Section("lower","Radius",elbow,wrist.localPosition);
                    var joints = new Transform[6];
                    joints[0] = wrist;
                    for (int j = 0; j < 5; j++)
                    {
                        var knuckle = Node(wrist, "Knuckle " + j, Knuckle(j));
                        fingers.GetArrayElementAtIndex(j).objectReferenceValue = knuckle;
                        joints[j+1] = knuckle;
                    }
                    Skin(wrist, meshes["Hand"], material, joints, new Bounds(Vector3.down*.166f, Vector3.one*.67f));
                }
                SetDistanceMeshes(root, meshes, material);
                motion.ApplyModifiedPropertiesWithoutUndo();
                bleeding.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, Target, out bool ok);
                if (!ok) throw new System.Exception("Cannot save Vesper rig");
                Debug.Log("VESPER assembled " + root.GetComponentsInChildren<Renderer>(true).Length + " renderers");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
    }
}
