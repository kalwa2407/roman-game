using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace ImperialRome.EditorTools
{
    /// Replaces the static crowd / animal figures from the instance layout with animated rigged characters.
    /// Priority per role: Characters/Crowd/<Role>*.fbx (realistic Humanoid, if added later)
    /// -> our own rigged Blender exports (Models/FBX/Rigged, Generic rig with baked takes).
    public static class RomeCrowd
    {
        const string Root = "Assets/ImperialRome";
        const string CrowdDir = Root + "/Characters/Crowd";
        const string RigDir = Root + "/Models/FBX/Rigged";
        const string HeroFbx = Root + "/Characters/Hero/SK_Hero_Legatus.fbx";
        const string CtrlDir = Root + "/Characters/Controllers";
        const string StarterAnims = "Assets/Starter Assets/Runtime/ThirdPersonController/Character/Animations";
        const string ChickenPrefab = "Assets/ithappy/Animals_FREE/Prefabs/Chicken_001.prefab";
        const string IthappyDir = "Assets/ithappy/Animals_FREE";
        const string AADir = "Assets/AA_UniversalCharacter/Prefabs";
        const string AAHelmet = "Assets/AA_UniversalCharacter/Prefabs/Props/Helmet_AA_001.prefab";
        const string KevinDir = "Assets/Kevin Iglesias/Human Animations/Animations";
        const string DialogueDir = "Assets/DoubleL/FBX Unity/NPC/Dialogue";
        static readonly HashSet<string> FemaleRigs = new HashSet<string> { "IR_Char_CitizenF", "IR_Char_MerchantF", "IR_Char_WomanJar" };
        // ithappy animals: rig key -> (prefab name, target height m)
        static readonly Dictionary<string, (string prefab, float height)> Ithappy = new Dictionary<string, (string, float)>
        {
            { "ithappy:horse", ("Horse_001", 2.25f) },
            { "ithappy:dog",   ("Dog_001",   0.65f) },
            { "ithappy:chicken", ("Chicken_001", 0.38f) },
        };

        struct Spec
        {
            public string prefix, role, rig, clip, alt; public bool walker; public float speed, leash;
            public Spec(string p, string role, string rig, string clip, bool walk = false, float speed = 1.2f, float leash = 14f, string alt = null)
            { prefix = p; this.role = role; this.rig = rig; this.clip = clip; walker = walk; this.speed = speed; this.leash = leash; this.alt = alt; }
        }

        // longest prefix first
        static readonly Spec[] Specs =
        {
            new Spec("SM_Char_Senator_Toga_Gesture", "Senator",   "IR_Char_Senator",      "Talk"),
            new Spec("SM_Char_Senator_Toga_Stand",   "Senator",   "IR_Char_Senator",      "Idle", alt: "Talk"),
            new Spec("SM_Char_Senator_Toga_Walk",    "Senator",   "IR_Char_Senator",      "Walk", true, 1.1f),
            new Spec("SM_Char_Legionary_Guard",      "Legionary", "IR_Char_Legionary",    "Guard"),
            new Spec("SM_Char_Legionary_March",      "Legionary", "IR_Char_Legionary",    "March", true, 1.5f, 20f),
            new Spec("SM_Char_Legionary_Train",      "Legionary", "IR_Char_Legionary",    "Train"),
            new Spec("SM_Char_Priest_Stand",         "Priest",    "IR_Char_Priest",       "Idle", alt: "Talk"),
            new Spec("SM_Char_Merchant_F_Stand",     "Citizen_F", "IR_Char_MerchantF",    "Idle", alt: "Talk"),
            new Spec("SM_Char_Merchant_Gesture",     "Merchant",  "IR_Char_Merchant",     "Talk"),
            new Spec("SM_Char_Citizen_F_Stand",      "Citizen_F", "IR_Char_CitizenF",     "Idle", alt: "Talk"),
            new Spec("SM_Char_Citizen_F_Walk",       "Citizen_F", "IR_Char_CitizenF",     "Walk", true),
            new Spec("SM_Char_Citizen_F_Sit",        "Citizen_F", "IR_Char_CitizenF",     "Sit"),
            new Spec("SM_Char_Citizen_M_Gesture",    "Citizen_M", "IR_Char_CitizenM",     "Talk"),
            new Spec("SM_Char_Citizen_M_Stand",      "Citizen_M", "IR_Char_CitizenM",     "Idle", alt: "Talk"),
            new Spec("SM_Char_Citizen_M_Walk",       "Citizen_M", "IR_Char_CitizenM",     "Walk", true),
            new Spec("SM_Char_Citizen_M_Sit",        "Citizen_M", "IR_Char_CitizenM",     "Sit"),
            new Spec("SM_Char_Farmer_Hoe",           "Worker",    "IR_Char_Farmer",       "Work"),
            new Spec("SM_Char_Fisherman_Rod",        "Worker",    "IR_Char_Fisherman",    "Fish"),
            new Spec("SM_Char_Woman_WaterJar_Walk",  "Citizen_F", "IR_Char_WomanJar",     "CarryHead", true, 1.0f),
            new Spec("SM_Char_Worker_Amphora_Walk",  "Worker",    "IR_Char_WorkerAmphora","CarryShoulder", true, 1.0f),
            new Spec("SM_Char_Worker_Basket_Walk",   "Worker",    "IR_Char_WorkerBasket", "CarryHead", true, 1.0f),
            new Spec("SM_Animal_Horse_Harnessed",    null,        "IR_Animal_HorseHarness","Idle", alt: "Graze"),
            new Spec("SM_Animal_Horse",              null,        "ithappy:horse",        "Graze", alt: "Walk*"),
            new Spec("SM_Animal_Donkey",             null,        "IR_Animal_Donkey",     "Graze", alt: "Walk*"),
            new Spec("SM_Animal_Ox",                 null,        "IR_Animal_Ox",         "Graze", alt: "Idle"),
            new Spec("SM_Animal_Sheep",              null,        "IR_Animal_Sheep",      "Graze", alt: "Walk*"),
            new Spec("SM_Animal_Goat",               null,        "IR_Animal_Goat",       "Graze", alt: "Walk*"),
            new Spec("SM_Animal_Dog",                null,        "ithappy:dog",          "Idle", alt: "Walk*"),
            new Spec("SM_Animal_Chicken",            null,        "ithappy:chicken",      "Idle", true, 0.4f, 5f),
        };

        static readonly Dictionary<string, RuntimeAnimatorController> ctrlCache = new Dictionary<string, RuntimeAnimatorController>();
        static Dictionary<string, List<GameObject>> realistic;
        static Material heroMat;
        public static int Placed;

        public static void Begin(Material heroMaterial)
        {
            heroMat = heroMaterial;
            RemapRiggedMaterials();
            Placed = 0;
            ctrlCache.Clear();
            Directory.CreateDirectory(CtrlDir);
            realistic = new Dictionary<string, List<GameObject>>();
            foreach (var role in Specs.Select(s => s.role).Where(r => r != null).Distinct())
            {
                var list = Directory.Exists(CrowdDir)
                    ? Directory.GetFiles(CrowdDir, role + "*.fbx").Select(p => AssetDatabase.LoadAssetAtPath<GameObject>(p.Replace('\\', '/'))).Where(g => g != null).ToList()
                    : new List<GameObject>();
                realistic[role] = list;
            }
        }

        /// The rigged exports carry untextured material slots; point them at the textured kit materials of the same name.
        public static void RemapRiggedMaterials()
        {
            var kitMats = new Dictionary<string, Material>();
            foreach (var kit in new[] { "IR_Kit_Characters", "IR_Kit_Animals", "IR_Kit_Props" })
                foreach (var m in AssetDatabase.LoadAllAssetsAtPath($"{Root}/Models/FBX/{kit}.fbx").OfType<Material>())
                    if (!kitMats.ContainsKey(m.name)) kitMats[m.name] = m;
            foreach (var path in Directory.GetFiles(RigDir, "*.fbx").Select(p => p.Replace('\\', '/')))
            {
                var imp = AssetImporter.GetAtPath(path) as ModelImporter;
                if (imp == null) continue;
                var names = new HashSet<string>(AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>().Select(m => m.name));
                foreach (var kv in imp.GetExternalObjectMap()) if (kv.Key.type == typeof(Material)) names.Add(kv.Key.name);
                bool changed = false;
                foreach (var n in names)
                {
                    string key = n.Split('.')[0];
                    if (!kitMats.TryGetValue(key, out var km)) continue;
                    var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), n);
                    if (imp.GetExternalObjectMap().TryGetValue(id, out var cur) && cur == km) continue;
                    imp.AddRemap(id, km); changed = true;
                }
                if (changed) imp.SaveAndReimport();
            }
        }

        static RuntimeAnimatorController ControllerFor(string modelPath, string clipKey, bool humanoidStarter)
        {
            string key = modelPath + "|" + clipKey;
            if (ctrlCache.TryGetValue(key, out var c)) return c;
            AnimationClip clip;
            if (humanoidStarter)
            {
                string f = clipKey == "Walk" || clipKey == "March" || clipKey.StartsWith("Carry") ? "Locomotion--Walk_N.anim.fbx" : "Stand--Idle.anim.fbx";
                clip = AssetDatabase.LoadAllAssetsAtPath($"{StarterAnims}/{f}").OfType<AnimationClip>().FirstOrDefault(x => !x.name.StartsWith("__preview"));
            }
            else
                clip = AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<AnimationClip>()
                    .FirstOrDefault(x => !x.name.StartsWith("__preview") && x.name.EndsWith("_" + clipKey));
            if (clip == null) { ctrlCache[key] = null; return null; }

            string name = Path.GetFileNameWithoutExtension(modelPath) + "_" + clipKey + (humanoidStarter ? "_H" : "");
            string path = $"{CtrlDir}/{name}.controller";
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (ctrl == null)
            {
                ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
                var st = ctrl.layers[0].stateMachine.AddState(clipKey);
                st.motion = clip;
                ctrl.layers[0].stateMachine.defaultState = st;
            }
            ctrlCache[key] = ctrl;
            return ctrl;
        }

        static RuntimeAnimatorController ControllerForClips(string name, IEnumerable<string> clipPaths)
        {
            string key = "clip|" + name;
            if (ctrlCache.TryGetValue(key, out var c)) return c;
            var clip = clipPaths.Select(p => AssetDatabase.LoadAllAssetsAtPath(p).OfType<AnimationClip>().FirstOrDefault(x => !x.name.StartsWith("__preview")))
                                .FirstOrDefault(x => x != null);
            if (clip == null) { ctrlCache[key] = null; return null; }
            string path = $"{CtrlDir}/{name}.controller";
            AssetDatabase.DeleteAsset(path);
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
            var sm = ctrl.layers[0].stateMachine;
            var st = sm.AddState("Play");
            st.motion = clip;
            sm.defaultState = st;
            if (!clip.isLooping)
            {
                var t = st.AddTransition(st);
                t.hasExitTime = true; t.exitTime = 0.97f; t.duration = 0.15f;
            }
            ctrlCache[key] = ctrl;
            return ctrl;
        }

        /// Humanoid clip per behaviour, from packs already in the project (Kevin Iglesias, DoubleL, Starter Assets).
        static RuntimeAnimatorController HumanController(string clipKey, bool female)
        {
            string g = female ? "Female" : "Male", h = female ? "HumanF" : "HumanM";
            string idle = $"{KevinDir}/{g}/Idles/{h}@Idle01.fbx";
            switch (clipKey)
            {
                case "Walk": case "March": case "CarryHead": case "CarryShoulder":
                    return ControllerForClips("AA_Walk", new[] { $"{StarterAnims}/Locomotion--Walk_N.anim.fbx" });
                case "Talk":
                    int i = Random.Range(1, 6);
                    return ControllerForClips($"AA_Talk{i}", new[] { $"{DialogueDir}/Dialogue_{i}.fbx", idle });
                case "Guard":
                    return ControllerForClips($"AA_{h}_Guard", new[] { $"{KevinDir}/{g}/Combat/1H/{h}@CombatIdle1H01.fbx", idle });
                case "Train":
                    bool shield = Random.value < 0.5f;
                    return ControllerForClips($"AA_{h}_Train{(shield ? "S" : "A")}", new[] { shield ? $"{KevinDir}/{g}/Combat/Shield/{h}@AttackShield01.fbx" : $"{KevinDir}/{g}/Combat/1H/{h}@Attack1H01_R.fbx", idle });
                default:
                    return ControllerForClips($"AA_{h}_Idle", new[] { idle });
            }
        }

        static void StripForeignComponents(GameObject go)
        {
            foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true)) Object.DestroyImmediate(mb);
            foreach (var cc in go.GetComponentsInChildren<CharacterController>(true)) Object.DestroyImmediate(cc);
            foreach (var rb in go.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(rb);
            foreach (var col in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(col);
        }

        static void FitHeight(GameObject go, float height)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return;
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            if (b.size.y > 0.01f) go.transform.localScale *= height / b.size.y;
        }

        static GameObject Spawn(GameObject src, string asset, Vector3 pos, float yawDeg, Transform parent)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(src, parent);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            go.name = asset.Replace("SM_", "NPC_");
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yawDeg, 0f) * src.transform.rotation);
            return go;
        }

        static void Finish(GameObject go, Spec spec, bool walker)
        {
            foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>()) r.updateWhenOffscreen = false;
            var agent = go.AddComponent<ImperialRome.CrowdAgent>();
            agent.walker = walker;
            agent.speed = walker ? spec.speed * Random.Range(0.9f, 1.1f) : 0f;
            agent.leash = spec.leash;
            Placed++;
        }

        /// AA Universal Character (modular, Humanoid): 2 male + 2 female outfits, armour only on soldiers.
        static bool PlaceAA(Spec spec, string asset, string clipKey, bool walker, Vector3 pos, float yawDeg, float scale, Transform parent)
        {
            bool female = FemaleRigs.Contains(spec.rig);
            string set = Random.value < 0.5f ? "001" : "002";
            var src = AssetDatabase.LoadAssetAtPath<GameObject>($"{AADir}/{(female ? "F" : "M")}_AA_{set}.prefab");
            if (src == null) return false;
            var go = Spawn(src, asset, pos, yawDeg, parent);
            StripForeignComponents(go);

            bool soldier = spec.role == "Legionary";
            bool robed = spec.role == "Senator" || spec.role == "Priest";
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name;
                if (!soldier && (n.StartsWith("Pauldron") || n.StartsWith("Elbow_") || n.StartsWith("Knee_"))) t.gameObject.SetActive(false);
                if (!soldier && !robed && n.StartsWith("Cape")) t.gameObject.SetActive(Random.value < 0.15f);
                if (n.StartsWith("Facial_Hair")) t.gameObject.SetActive(!female && Random.value < (robed ? 0.8f : 0.5f));
            }
            go.transform.localScale = Vector3.one;
            FitHeight(go, (female ? 1.66f : 1.78f) * Mathf.Clamp(scale, 0.94f, 1.06f) * Random.Range(0.96f, 1.04f));

            var anim = go.GetComponent<Animator>(); if (anim == null) anim = go.AddComponent<Animator>();
            var ctrl = HumanController(clipKey, female) ?? HumanController("Idle", female);
            if (ctrl == null) { Object.DestroyImmediate(go); return false; }
            anim.runtimeAnimatorController = ctrl;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.CullCompletely;

            if (soldier)
            {
                var helmetSrc = AssetDatabase.LoadAssetAtPath<GameObject>(AAHelmet);
                var head = anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
                if (helmetSrc != null && head != null)
                {
                    var helm = (GameObject)PrefabUtility.InstantiatePrefab(helmetSrc, go.transform);
                    PrefabUtility.UnpackPrefabInstance(helm, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                    helm.transform.localPosition = Vector3.zero; helm.transform.localRotation = Quaternion.identity; helm.transform.localScale = Vector3.one;
                    var hb = helm.GetComponentInChildren<Renderer>().bounds;
                    // modelled at origin -> sit it on the head bone; modelled in place -> keep
                    if (hb.center.y - go.transform.position.y < 0.5f * go.transform.lossyScale.y)
                        helm.transform.position = head.position + (helm.transform.position - hb.center) + Vector3.up * 0.08f * go.transform.lossyScale.y;
                    helm.transform.SetParent(head, true);
                    foreach (var col in helm.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(col);
                }
            }
            Finish(go, spec, walker);
            return true;
        }

        /// ithappy animals (Generic rig, .anim clips): idle / eat / walk
        static bool PlaceIthappy(Spec spec, string asset, string clipKey, bool walker, Vector3 pos, float yawDeg, Transform parent)
        {
            var (prefab, height) = Ithappy[spec.rig];
            var src = AssetDatabase.LoadAssetAtPath<GameObject>($"{IthappyDir}/Prefabs/{prefab}.prefab");
            if (src == null) return false;
            var go = Spawn(src, asset, pos, yawDeg, parent);
            StripForeignComponents(go);
            go.transform.localScale = Vector3.one;
            FitHeight(go, height * Random.Range(0.92f, 1.06f));

            string clipDir = $"{IthappyDir}/Animations/Other_Animations";
            string animal = prefab.Split('_')[0];
            var walkClip = Directory.GetFiles(clipDir, animal + "_*walk.anim").Select(p => p.Replace('\\', '/')).FirstOrDefault();
            var idleClip = Directory.GetFiles(clipDir, animal + "_*idle.anim").Select(p => p.Replace('\\', '/')).FirstOrDefault();
            var eatClip  = Directory.GetFiles(clipDir, animal + "_*eat.anim").Select(p => p.Replace('\\', '/')).FirstOrDefault();
            string pick = walker ? walkClip : clipKey == "Graze" && eatClip != null ? eatClip : idleClip;
            var anim = go.GetComponentInChildren<Animator>(); if (anim == null) anim = go.AddComponent<Animator>();
            var ctrl = pick != null ? ControllerForClips($"ithappy_{Path.GetFileNameWithoutExtension(pick)}", new[] { pick }) : null;
            if (ctrl == null) { Object.DestroyImmediate(go); return false; }
            anim.runtimeAnimatorController = ctrl;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.CullCompletely;
            Finish(go, spec, walker);
            return true;
        }

        /// true when an animated character/animal was placed (caller then skips the static figure)
        public static bool TryPlace(string asset, Vector3 pos, float yawDeg, float scale, Transform parent)
        {
            if (realistic == null) return false;
            var specs = Specs.Where(s => asset.StartsWith(s.prefix)).OrderByDescending(s => s.prefix.Length);
            if (!specs.Any()) return false;
            var spec = specs.First();

            // pick behaviour: alt clip for ~35 % of idlers; "Walk*" alt makes that share wander
            string clipKey = spec.clip; bool walker = spec.walker;
            if (spec.alt != null && Random.value < 0.35f)
            {
                clipKey = spec.alt.TrimEnd('*');
                if (spec.alt.EndsWith("*")) walker = true;
            }

            if (Ithappy.ContainsKey(spec.rig)) return PlaceIthappy(spec, asset, clipKey, walker, pos, yawDeg, parent);
            bool hasRealistic = spec.role != null && realistic.TryGetValue(spec.role, out var rl) && rl.Count > 0;
            if (spec.role != null && !hasRealistic && PlaceAA(spec, asset, clipKey, walker, pos, yawDeg, scale, parent)) return true;

            GameObject src; string modelPath; bool humanoid = false, isHero = false;
            if (spec.rig == "ithappy:chicken")
            {
                src = AssetDatabase.LoadAssetAtPath<GameObject>(ChickenPrefab);
                modelPath = ChickenPrefab;
            }
            else if (spec.role != null && realistic.TryGetValue(spec.role, out var list) && list.Count > 0)
            {
                src = list[Random.Range(0, list.Count)]; modelPath = AssetDatabase.GetAssetPath(src); humanoid = true;
            }
            else
            {
                modelPath = $"{RigDir}/{spec.rig}.fbx";
                src = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            }
            if (src == null) return false;

            var go = (GameObject)PrefabUtility.InstantiatePrefab(src, parent);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            go.name = asset.Replace("SM_", "NPC_");
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yawDeg, 0f) * src.transform.rotation);
            go.transform.localScale = src.transform.localScale * (spec.rig == "ithappy:chicken" ? 1f : Mathf.Clamp(scale, 0.9f, 1.1f));

            var anim = go.GetComponentInChildren<Animator>();
            if (anim == null) anim = go.AddComponent<Animator>();
            if (spec.rig != "ithappy:chicken")
            {
                if (anim.avatar == null)
                    anim.avatar = AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<Avatar>().FirstOrDefault();
                var ctrl = ControllerFor(modelPath, clipKey, humanoid);
                if (ctrl == null) ctrl = ControllerFor(modelPath, spec.clip, humanoid);
                if (ctrl == null) { Object.DestroyImmediate(go); return false; }
                anim.runtimeAnimatorController = ctrl;
            }
            anim.applyRootMotion = false;

            foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (isHero && heroMat != null) r.sharedMaterials = Enumerable.Repeat(heroMat, r.sharedMaterials.Length).ToArray();
                r.updateWhenOffscreen = false;
            }
            foreach (var col in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(col);
            var agent = go.AddComponent<ImperialRome.CrowdAgent>();
            agent.walker = walker;
            agent.speed = walker ? spec.speed * Random.Range(0.9f, 1.1f) : 0f;
            agent.leash = spec.leash;
            Placed++;
            return true;
        }
    }
}
