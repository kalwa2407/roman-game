using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace ImperialRome.EditorTools
{
    /// Builds Assets/ImperialRome/Scenes/Rome_Main.unity from the Blender exports:
    /// city + terrain (with mesh colliders), 15.8k scatter instances from IR_Instances_Layout.json,
    /// old-school painted backdrop cards, the hero (Humanoid + Idle/Walk/Run blend tree) and a
    /// third-person camera. Runs once automatically; menu: Imperial Rome > Rebuild Rome Scene.
    [InitializeOnLoad]
    public static class RomeSceneBuilder
    {
        const string Root = "Assets/ImperialRome";
        const string ScenePath = Root + "/Scenes/Rome_Main.unity";
        const string FbxDir = Root + "/Models/FBX";
        const string HeroFbx = Root + "/Characters/Hero/SK_Hero_Legatus.fbx";
        const string HeroController = Root + "/Characters/Hero/Hero_Locomotion.controller";
        const string LayoutJson = Root + "/Models/IR_Instances_Layout.json";
        const string BackdropDir = Root + "/Textures/Backdrops";
        static readonly Vector3 SpawnBlender = new Vector3(11.3f, 32.5f, 7.4f);   // forum plaza (Blender x, y, z)

        // bump to make every open editor rebuild Rome_Main once after the scripts change
        const int BuildVersion = 16;
        const string StarterDir = "Assets/Starter Assets/Runtime/ThirdPersonController";
        const string StarterPlayer = StarterDir + "/Prefabs/PlayerArmature.prefab";
        const string StarterFollowCam = StarterDir + "/Prefabs/PlayerFollowCamera.prefab";
        const string StarterMainCam = StarterDir + "/Prefabs/MainCamera.prefab";
        static bool StarterAvailable => File.Exists(StarterPlayer) && File.Exists(StarterFollowCam) && File.Exists(StarterMainCam);
        const string VersionKey = "IR_RomeMain_BuildVersion";

        static RomeSceneBuilder()
        {
            bool stale = !File.Exists(ScenePath) || EditorPrefs.GetInt(VersionKey, 1) < BuildVersion;
            if (!stale || SessionState.GetBool("IR_SceneBuildTried_" + BuildVersion, false)) return;
            SessionState.SetBool("IR_SceneBuildTried_" + BuildVersion, true);
            EditorApplication.delayCall += WaitAndBuild;
        }

        static void WaitAndBuild()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorApplication.delayCall += WaitAndBuild;
                return;
            }
            Build();
        }

        // Blender (Z up, right handed) -> Unity (Y up, left handed) as written by the FBX exporter
        public static Vector3 B2U(float x, float y, float z) => new Vector3(-x, z, -y);

        [MenuItem("Imperial Rome/Rebuild Rome Scene")]
        public static void Build()
        {
            try
            {
                EditorUtility.DisplayProgressBar("Imperial Rome", "Creating scene", 0f);
                Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
                var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

                RomeRealism.PrepareAssets();
                SetupLighting();
                var city = PlaceCity();
                EditorUtility.DisplayProgressBar("Imperial Rome", "Placing scatter instances", 0.3f);
                RomeCrowd.Begin(HeroMaterial());
                int inst = PlaceInstances();
                EditorUtility.DisplayProgressBar("Imperial Rome", "Backdrop cards", 0.8f);
                PlaceBackdrops();
                EditorUtility.DisplayProgressBar("Imperial Rome", "Hero + camera", 0.9f);
                GameObject hero = null;
                if (StarterAvailable) hero = PlaceStarterPlayer();
                if (hero == null)
                {
                    hero = PlaceHero();
                    SetupCamera(hero);
                }

                RomeRealism.SceneLighting();
                EditorSceneManager.SaveScene(scene, ScenePath);
                var list = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
                list.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
                EditorBuildSettings.scenes = list.ToArray();
                EditorPrefs.SetInt(VersionKey, BuildVersion);
                Debug.Log($"[ImperialRome] Rome_Main built: city={(city ? city.name : "MISSING")}, instances={inst}, animatedNPCs={RomeCrowd.Placed}, player={(hero ? hero.name : "MISSING")}. Press Play: WASD move, Shift run, Space jump, mouse look, Esc frees cursor.");
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }
            catch (System.Exception e)
            {
                Debug.LogError("[ImperialRome] Scene build failed: " + e);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        static void SetupLighting()
        {
            var sun = Object.FindFirstObjectByType<Light>();
            if (sun != null)
            {
                sun.name = "Sun";
                sun.type = LightType.Directional;
                sun.color = new Color(1f, 0.95f, 0.86f);
                sun.intensity = 1.6f;
                sun.shadows = LightShadows.Soft;
                sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
                RenderSettings.sun = sun;
            }
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.78f, 0.84f, 0.90f);
            RenderSettings.fogStartDistance = 400f;
            RenderSettings.fogEndDistance = 30000f;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.72f, 0.85f);
            RenderSettings.ambientEquatorColor = new Color(0.60f, 0.62f, 0.58f);
            RenderSettings.ambientGroundColor = new Color(0.30f, 0.28f, 0.22f);
        }

        static GameObject PlaceCity()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(FbxDir + "/IR_City_Static.fbx");
            if (prefab == null) { Debug.LogError("[ImperialRome] IR_City_Static.fbx not found"); return null; }
            var city = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            city.name = "IR_City_Static";
            foreach (var mf in city.GetComponentsInChildren<MeshFilter>())
            {
                var go = mf.gameObject;
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic |
                                                           StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);
                if (go.name.StartsWith("SM_Water") || go.name.StartsWith("SM_Seabed") || go.name.StartsWith("SM_Sky") || go.name.Contains("Cloud") || mf.sharedMesh == null) continue;
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
            }
            return city;
        }

        // ------------------------------------------------------------------ scatter instances
        static Dictionary<string, Transform> LoadKitParts()
        {
            var map = new Dictionary<string, Transform>();
            foreach (var kit in new[] { "IR_Kit_Vegetation", "IR_Kit_Props", "IR_Kit_Characters", "IR_Kit_Animals", "IR_Kit_Architecture" })
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>($"{FbxDir}/{kit}.fbx");
                if (go == null) continue;
                foreach (var t in go.GetComponentsInChildren<Transform>(true))
                    if (t.GetComponent<MeshFilter>() != null && !map.ContainsKey(t.name)) map[t.name] = t;
            }
            return map;
        }

        static int PlaceInstances()
        {
            if (!File.Exists(LayoutJson)) { Debug.LogWarning("[ImperialRome] instance layout missing"); return 0; }
            string json = File.ReadAllText(LayoutJson);
            var parts = LoadKitParts();
            var rootGo = new GameObject("IR_Instances");
            var groupRx = new Regex("\"name\"\\s*:\\s*\"([^\"]+)\"\\s*,\\s*\"asset\"\\s*:\\s*\"([^\"]+)\".*?\"points\"\\s*:\\s*\\[(.*?)\\]\\s*\\]", RegexOptions.Singleline);
            var ptRx = new Regex("\\[([^\\[\\]]+)\\]");
            int n = 0, missing = 0;
            var missingNames = new HashSet<string>();
            foreach (Match g in groupRx.Matches(json))
            {
                string group = g.Groups[1].Value, asset = g.Groups[2].Value;
                if (!parts.TryGetValue(asset, out var src)) { missing++; missingNames.Add(asset); continue; }
                bool isChar = asset.StartsWith("SM_Char") || asset.StartsWith("SM_Animal") || asset.StartsWith("SM_Bird");
                var parent = new GameObject(group).transform;
                parent.SetParent(rootGo.transform, false);
                foreach (Match p in ptRx.Matches(g.Groups[3].Value + "]"))
                {
                    var v = p.Groups[1].Value.Split(',').Select(s => float.Parse(s.Trim(), CultureInfo.InvariantCulture)).ToArray();
                    if (v.Length < 5) continue;
                    if ((asset.StartsWith("SM_Char") || asset.StartsWith("SM_Animal")) && RomeCrowd.TryPlace(asset, B2U(v[0], v[1], v[2]), -v[3] * Mathf.Rad2Deg, v[4], parent)) { n++; continue; }
                    var go = Object.Instantiate(src.gameObject, parent);
                    go.name = asset;
                    go.transform.SetPositionAndRotation(B2U(v[0], v[1], v[2]), Quaternion.Euler(0f, -v[3] * Mathf.Rad2Deg, 0f) * src.rotation);
                    go.transform.localScale = src.lossyScale * v[4];
                    for (int i = go.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(go.transform.GetChild(i).gameObject);
                    if (!isChar) GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
                    n++;
                }
            }
            if (missing > 0) Debug.LogWarning($"[ImperialRome] {missing} scatter groups had no kit mesh: {string.Join(", ", missingNames)}");
            return n;
        }

        // ------------------------------------------------------------------ backdrop cards
        static Material BackdropMaterial(string tex)
        {
            string matPath = $"{BackdropDir}/MAT_{tex}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                var sh = Shader.Find("Universal Render Pipeline/Unlit");
                mat = new Material(sh);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>($"{BackdropDir}/{tex}.png");
            if (t != null)
            {
                var ti = (TextureImporter)AssetImporter.GetAtPath($"{BackdropDir}/{tex}.png");
                if (ti != null && (ti.wrapMode != TextureWrapMode.Clamp || !ti.alphaIsTransparency))
                {
                    ti.wrapMode = TextureWrapMode.Clamp;
                    ti.alphaIsTransparency = true;
                    ti.mipmapEnabled = true;
                    ti.maxTextureSize = 4096;
                    ti.SaveAndReimport();
                    t = AssetDatabase.LoadAssetAtPath<Texture2D>($"{BackdropDir}/{tex}.png");
                }
                mat.SetTexture("_BaseMap", t);
            }
            mat.SetFloat("_AlphaClip", 1f);
            mat.SetFloat("_Cutoff", 0.5f);
            mat.EnableKeyword("_ALPHATEST_ON");
            mat.SetFloat("_Cull", 0f);
            mat.renderQueue = (int)RenderQueue.AlphaTest;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static void ArcCard(Transform parent, string name, string tex, float radius, float a0, float a1, float z0, float height, int segs)
        {
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int i = 0; i <= segs; i++)
            {
                float u = i / (float)segs;
                float a = Mathf.Deg2Rad * Mathf.Lerp(a0, a1, u);
                float x = radius * Mathf.Cos(a), y = radius * Mathf.Sin(a);
                verts.Add(B2U(x, y, z0));
                verts.Add(B2U(x, y, z0 + height));
                uvs.Add(new Vector2(u, 0));
                uvs.Add(new Vector2(u, 1));
                if (i < segs)
                {
                    int b = i * 2;
                    tris.AddRange(new[] { b, b + 1, b + 2, b + 1, b + 3, b + 2 });
                }
            }
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt16 };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            string meshPath = $"{BackdropDir}/{name}.asset";
            AssetDatabase.DeleteAsset(meshPath);
            AssetDatabase.CreateAsset(mesh, meshPath);
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = BackdropMaterial(tex);
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        }

        static void PlaceBackdrops()
        {
            var root = new GameObject("IR_Backdrops").transform;
            // same placement as scripts/rome_env_backdrop.py in the Blender project
            ArcCard(root, "BG_Backdrop_Land_Far", "T_Backdrop_Land_Far", 12000f, -75f, 128f, -60f, 2600f, 128);
            ArcCard(root, "BG_Backdrop_Land_Near", "T_Backdrop_Land_Near", 10400f, -69f, 124f, -40f, 1500f, 128);
            ArcCard(root, "BG_Backdrop_Sea_Islands", "T_Backdrop_Sea_Islands", 5800f, 112f, 300f, -8f, 420f, 128);
        }

        // ------------------------------------------------------------------ hero
        static AnimatorController BuildController()
        {
            var clips = AssetDatabase.LoadAllAssetsAtPath(HeroFbx).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")).ToList();
            AnimationClip Find(string n) => clips.FirstOrDefault(c => c.name == n) ?? clips.FirstOrDefault(c => c.name.Contains(n));
            var idle = Find("Idle");
            var walk = Find("Walk");
            var run = Find("Run");
            if (idle == null || walk == null || run == null)
            {
                Debug.LogWarning("[ImperialRome] Hero clips not found (" + string.Join(", ", clips.Select(c => c.name)) + "). Animator left empty.");
                return null;
            }
            AssetDatabase.DeleteAsset(HeroController);
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(HeroController);
            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ctrl.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
            tree.blendParameter = "Speed";
            tree.useAutomaticThresholds = false;
            tree.AddChild(idle, 0f);
            tree.AddChild(walk, 1.6f);
            tree.AddChild(run, 4.5f);
            return ctrl;
        }

        static GameObject PlaceHero()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(HeroFbx);
            if (prefab == null) { Debug.LogError("[ImperialRome] hero FBX not found"); return null; }
            var hero = new GameObject("Hero_Legatus");
            var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab, hero.transform);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;

            Physics.SyncTransforms();
            Vector3 spawn = B2U(SpawnBlender.x, SpawnBlender.y, SpawnBlender.z + 30f);
            if (Physics.Raycast(spawn, Vector3.down, out RaycastHit hit, 200f)) spawn = hit.point + Vector3.up * 0.05f;
            else spawn = B2U(SpawnBlender.x, SpawnBlender.y, SpawnBlender.z + 0.3f);
            hero.transform.position = spawn;

            var cc = hero.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.3f;
            cc.center = new Vector3(0f, 0.92f, 0f);
            cc.stepOffset = 0.45f;
            cc.slopeLimit = 50f;
            hero.AddComponent<ImperialRome.ThirdPersonHero>();

            var anim = model.GetComponent<Animator>() ?? model.AddComponent<Animator>();
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var ctrl = BuildController();
            if (ctrl != null) anim.runtimeAnimatorController = ctrl;
            return hero;
        }

        // ------------------------------------------------------------------ Starter Assets player
        // Unity's Starter Assets Third Person controller (its Idle/Walk/Run/Jump/Land clips are Humanoid),
        // with the Kyle robot body swapped for the Legatus, and a Cinemachine over-the-shoulder camera.
        // first clear, flat spot on a spiral around the forum centre (not in the fountain, not in water)
        static Vector3 SpawnPoint()
        {
            Physics.SyncTransforms();
            for (int i = 0; i < 80; i++)
            {
                float r = i == 0 ? 0f : 4f + i * 0.6f;
                float a = i * 2.4f;
                Vector3 b = new Vector3(SpawnBlender.x + r * Mathf.Cos(a), SpawnBlender.y + r * Mathf.Sin(a), SpawnBlender.z + 30f);
                Vector3 top = B2U(b.x, b.y, b.z);
                if (!Physics.Raycast(top, Vector3.down, out RaycastHit hit, 200f)) continue;
                string n = hit.collider.name;
                if (n.Contains("Fountain") || n.Contains("Water") || n.Contains("Basin") || hit.normal.y < 0.95f) continue;
                Vector3 feet = hit.point + Vector3.up * 0.05f;
                if (Physics.CheckCapsule(feet + Vector3.up * 0.7f, feet + Vector3.up * 1.6f, 0.4f)) continue;
                Debug.Log($"[ImperialRome] spawn on {n} at {feet} (try {i})");
                return feet;
            }
            Debug.LogWarning("[ImperialRome] spawn search failed, using fallback");
            return B2U(SpawnBlender.x, SpawnBlender.y, SpawnBlender.z + 0.3f);
        }

        static void SetProp(Object target, string path, System.Action<SerializedProperty> set)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(path);
            if (p == null) { Debug.LogWarning($"[ImperialRome] {target.GetType().Name}.{path} not found"); return; }
            set(p);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static Component FindComponent(GameObject go, string typeName) =>
            go.GetComponentsInChildren<Component>(true).FirstOrDefault(c => c != null && c.GetType().Name == typeName);

        // URP Lit material from the textures extracted out of the Tripo GLB (the FBX's embedded ones came in white)
        // glTF metal/rough (G = roughness, B = metal) -> URP mask (R = metal, A = smoothness)
        static Texture2D HeroMask(string dir)
        {
            string outPath = dir + "/T_Hero_MetalSmooth_URP.png";
            var done = AssetDatabase.LoadAssetAtPath<Texture2D>(outPath);
            if (done != null) return done;
            string src = dir + "/T_Hero_MetallicRoughness.png";
            var ti = AssetImporter.GetAtPath(src) as TextureImporter;
            if (ti == null) return null;
            if (!ti.isReadable) { ti.isReadable = true; ti.SaveAndReimport(); }
            var mr = AssetDatabase.LoadAssetAtPath<Texture2D>(src);
            var px = mr.GetPixels32();
            var o = new Color32[px.Length];
            for (int i = 0; i < px.Length; i++)
                o[i] = new Color32(px[i].b, 255, 0, (byte)(255 - px[i].g));
            var t = new Texture2D(mr.width, mr.height, TextureFormat.RGBA32, true, true);
            t.SetPixels32(o); t.Apply();
            File.WriteAllBytes(outPath, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(outPath);
            var oi = (TextureImporter)AssetImporter.GetAtPath(outPath);
            oi.sRGBTexture = false; oi.maxTextureSize = 4096; oi.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(outPath);
        }

        static Material HeroMaterial()
        {
            const string dir = Root + "/Characters/Hero/Textures";
            var bc = AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "/T_Hero_BaseColor.jpg");
            if (bc == null) return null;
            string path = Root + "/Characters/Hero/MAT_Hero_Legatus.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetTexture("_BaseMap", bc);
            mat.SetColor("_BaseColor", Color.white);
            var nrm = AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "/T_Hero_Normal.jpg");
            if (nrm != null)
            {
                mat.SetTexture("_BumpMap", nrm);
                mat.SetFloat("_BumpScale", 1f);
                mat.EnableKeyword("_NORMALMAP");
            }
            var mask = HeroMask(dir);
            if (mask != null)
            {
                // real armour response: metal plates reflect, leather/cloth stay matte
                mat.SetTexture("_MetallicGlossMap", mask);
                mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                mat.SetFloat("_Metallic", 1f);
                mat.SetFloat("_Smoothness", 0.95f);
                mat.SetFloat("_SmoothnessTextureChannel", 0);
            }
            else
            {
                mat.SetFloat("_Metallic", 0.15f);
                mat.SetFloat("_Smoothness", 0.35f);
            }
            mat.SetFloat("_Cull", 0f);
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            return mat;
        }

        static GameObject PlaceStarterPlayer()
        {
            var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(StarterPlayer);
            var heroPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HeroFbx);
            var avatar = AssetDatabase.LoadAllAssetsAtPath(HeroFbx).OfType<Avatar>().FirstOrDefault();
            if (playerPrefab == null || heroPrefab == null || avatar == null || !avatar.isHuman)
            {
                Debug.LogWarning("[ImperialRome] Starter Assets or hero avatar missing - using the built-in controller instead.");
                return null;
            }

            // player: Starter prefab, Kyle body removed, Legatus body added
            var player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
            PrefabUtility.UnpackPrefabInstance(player, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            player.name = "Player_Legatus";
            foreach (var n in new[] { "Geometry", "Skeleton" })
            {
                var t = player.transform.Find(n);
                if (t != null) Object.DestroyImmediate(t.gameObject);
            }
            var body = (GameObject)PrefabUtility.InstantiatePrefab(heroPrefab, player.transform);
            PrefabUtility.UnpackPrefabInstance(body, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            body.name = "Legatus_Body";
            body.transform.localPosition = Vector3.zero;
            body.transform.localRotation = Quaternion.identity;
            var bodyAnim = body.GetComponent<Animator>();
            if (bodyAnim != null) Object.DestroyImmediate(bodyAnim);
            var heroMat = HeroMaterial();
            foreach (var r in body.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                r.updateWhenOffscreen = true;
                if (heroMat != null) r.sharedMaterials = Enumerable.Repeat(heroMat, r.sharedMaterials.Length).ToArray();
            }

            var anim = player.GetComponent<Animator>();
            anim.avatar = avatar;
            anim.applyRootMotion = false;
            anim.Rebind();
            player.transform.position = SpawnPoint();

            // cameras: replace the default camera with the Starter brain camera + follow camera
            var oldCam = Camera.main;
            if (oldCam != null) Object.DestroyImmediate(oldCam.gameObject);
            var mainCam = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(StarterMainCam));
            mainCam.name = "MainCamera";
            var cam = mainCam.GetComponent<Camera>();
            cam.farClipPlane = 20000f;
            if (mainCam.GetComponent<AudioListener>() == null) mainCam.AddComponent<AudioListener>();

            var follow = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(StarterFollowCam));
            follow.name = "PlayerFollowCamera_OverShoulder";
            var camRoot = player.transform.Find("PlayerCameraRoot");
            var vcam = FindComponent(follow, "CinemachineCamera");
            var tpf = FindComponent(follow, "CinemachineThirdPersonFollow");
            if (vcam != null)
            {
                SetProp(vcam, "Target.TrackingTarget", p => p.objectReferenceValue = camRoot);
                SetProp(vcam, "Lens.FieldOfView", p => p.floatValue = 50f);
                SetProp(vcam, "Lens.FarClipPlane", p => p.floatValue = 20000f);
                SetProp(vcam, "Lens.NearClipPlane", p => p.floatValue = 0.1f);
            }
            if (tpf != null)
            {
                // God-of-War style: close, right shoulder, hero on the left third of the screen
                SetProp(tpf, "ShoulderOffset", p => p.vector3Value = new Vector3(0.75f, 0.1f, 0f));
                SetProp(tpf, "VerticalArmLength", p => p.floatValue = 0.25f);
                SetProp(tpf, "CameraSide", p => p.floatValue = 1f);
                SetProp(tpf, "CameraDistance", p => p.floatValue = 2.4f);
                SetProp(tpf, "Damping", p => p.vector3Value = new Vector3(0.1f, 0.3f, 0.3f));
            }
            var noise = FindComponent(follow, "CinemachineBasicMultiChannelPerlin");
            if (noise != null) SetProp(noise, "AmplitudeGain", p => p.floatValue = 0.25f);

            var tpc = FindComponent(player, "ThirdPersonController");
            if (tpc != null)
            {
                SetProp(tpc, "MoveSpeed", p => p.floatValue = 2.0f);
                SetProp(tpc, "SprintSpeed", p => p.floatValue = 5.3f);
            }
            if (camRoot != null) camRoot.localPosition = new Vector3(0f, 1.5f, 0f);
            return player;
        }

        static void SetupCamera(GameObject hero)
        {
            var cam = Camera.main;
            if (cam == null) return;
            cam.farClipPlane = 20000f;
            cam.nearClipPlane = 0.1f;
            cam.fieldOfView = 50f;
            if (cam.GetComponent<AudioListener>() == null) cam.gameObject.AddComponent<AudioListener>();
            var tpc = cam.gameObject.AddComponent<ImperialRome.ThirdPersonCamera>();
            // over-the-shoulder action framing
            tpc.pivotHeight = 1.55f;
            tpc.shoulderOffset = 0.6f;
            tpc.distance = 2.6f;
            tpc.minDistance = 1.2f;
            tpc.maxDistance = 6f;
            tpc.fieldOfView = 50f;
            if (hero != null)
            {
                tpc.target = hero.transform;
                hero.GetComponent<ImperialRome.ThirdPersonHero>().cameraTransform = cam.transform;
                Vector3 back = -hero.transform.forward;
                cam.transform.position = hero.transform.position + Vector3.up * 1.7f + back * 2.6f + hero.transform.right * 0.6f;
                cam.transform.LookAt(hero.transform.position + Vector3.up * 1.5f + hero.transform.right * 0.6f);
            }
        }
    }
}
