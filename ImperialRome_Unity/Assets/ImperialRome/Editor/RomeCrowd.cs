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
            new Spec("SM_Animal_Horse",              null,        "IR_Animal_Horse",      "Graze", alt: "Walk*"),
            new Spec("SM_Animal_Donkey",             null,        "IR_Animal_Donkey",     "Graze", alt: "Walk*"),
            new Spec("SM_Animal_Ox",                 null,        "IR_Animal_Ox",         "Graze", alt: "Idle"),
            new Spec("SM_Animal_Sheep",              null,        "IR_Animal_Sheep",      "Graze", alt: "Walk*"),
            new Spec("SM_Animal_Goat",               null,        "IR_Animal_Goat",       "Graze", alt: "Walk*"),
            new Spec("SM_Animal_Dog",                null,        "IR_Animal_Dog",        "Idle", alt: "Walk*"),
            new Spec("SM_Animal_Chicken",            null,        "ithappy:chicken",      "", true, 0.4f, 5f),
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
