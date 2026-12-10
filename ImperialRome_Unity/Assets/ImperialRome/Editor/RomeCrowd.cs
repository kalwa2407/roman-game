using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace ImperialRome.EditorTools
{
    /// Replaces the static low-poly crowd figures with animated, rigged humanoids.
    /// Models: Assets/ImperialRome/Characters/Crowd/<Role>*.fbx (Humanoid; several files per role = variants).
    /// A role with no model keeps its old static figure, except legionaries which fall back to the hero model.
    public static class RomeCrowd
    {
        const string Root = "Assets/ImperialRome";
        const string CrowdDir = Root + "/Characters/Crowd";
        const string HeroFbx = Root + "/Characters/Hero/SK_Hero_Legatus.fbx";
        const string AnimDir = "Assets/Starter Assets/Runtime/ThirdPersonController/Character/Animations";

        // SM_Char_<asset> prefix -> role folder key
        static readonly (string prefix, string role)[] Roles =
        {
            ("SM_Char_Senator_Toga", "Senator"),
            ("SM_Char_Legionary",    "Legionary"),
            ("SM_Char_Priest",       "Priest"),
            ("SM_Char_Merchant_F",   "Citizen_F"),
            ("SM_Char_Merchant",     "Merchant"),
            ("SM_Char_Citizen_F",    "Citizen_F"),
            ("SM_Char_Woman_WaterJar","Citizen_F"),
            ("SM_Char_Citizen_M",    "Citizen_M"),
            ("SM_Char_Worker",       "Worker"),
            ("SM_Char_Farmer",       "Worker"),
            ("SM_Char_Fisherman",    "Worker"),
        };

        static Dictionary<string, List<GameObject>> models;
        static RuntimeAnimatorController idleCtrl, walkCtrl;
        static Material heroMat;
        public static int Placed;

        public static void Begin(Material heroMaterial)
        {
            heroMat = heroMaterial;
            Placed = 0;
            models = new Dictionary<string, List<GameObject>>();
            foreach (var r in Roles.Select(x => x.role).Distinct())
            {
                var list = Directory.Exists(CrowdDir)
                    ? Directory.GetFiles(CrowdDir, r + "*.fbx").Select(p => AssetDatabase.LoadAssetAtPath<GameObject>(p.Replace('\\', '/'))).Where(g => g != null).ToList()
                    : new List<GameObject>();
                if (list.Count == 0 && r == "Legionary")
                {
                    var hero = AssetDatabase.LoadAssetAtPath<GameObject>(HeroFbx);
                    if (hero != null) list.Add(hero);
                }
                models[r] = list;
            }
            idleCtrl = Controller("Crowd_Idle", "Stand--Idle.anim.fbx");
            walkCtrl = Controller("Crowd_Walk", "Locomotion--Walk_N.anim.fbx");
        }

        static RuntimeAnimatorController Controller(string name, string clipFile)
        {
            string path = $"{Root}/Characters/{name}.controller";
            var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (existing != null) return existing;
            var clip = AssetDatabase.LoadAllAssetsAtPath($"{AnimDir}/{clipFile}").OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview"));
            if (clip == null) return null;
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
            var st = ctrl.layers[0].stateMachine.AddState(name.Replace("Crowd_", ""));
            st.motion = clip;
            ctrl.layers[0].stateMachine.defaultState = st;
            return ctrl;
        }

        /// true when an animated character was placed (caller then skips the static figure)
        public static bool TryPlace(string asset, Vector3 pos, float yawDeg, float scale, Transform parent)
        {
            if (models == null || idleCtrl == null || walkCtrl == null) return false;
            var role = Roles.FirstOrDefault(r => asset.StartsWith(r.prefix)).role;
            if (role == null || !models.TryGetValue(role, out var list) || list.Count == 0) return false;

            bool walker = asset.Contains("_Walk") || asset.Contains("_March");
            var src = list[Random.Range(0, list.Count)];
            var go = (GameObject)PrefabUtility.InstantiatePrefab(src, parent);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            go.name = $"NPC_{role}";
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yawDeg, 0f));
            go.transform.localScale = Vector3.one * Mathf.Clamp(scale, 0.92f, 1.08f);

            var anim = go.GetComponent<Animator>();
            if (anim == null) anim = go.AddComponent<Animator>();
            if (anim.avatar == null)
                anim.avatar = AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(src)).OfType<Avatar>().FirstOrDefault();
            anim.runtimeAnimatorController = walker ? walkCtrl : idleCtrl;
            anim.applyRootMotion = false;

            foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (src.name.StartsWith("SK_Hero") && heroMat != null)
                    r.sharedMaterials = Enumerable.Repeat(heroMat, r.sharedMaterials.Length).ToArray();
                r.updateWhenOffscreen = false;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            var agent = go.AddComponent<ImperialRome.CrowdAgent>();
            agent.walker = walker;
            agent.speed = asset.Contains("_March") ? 1.5f : Random.Range(1.0f, 1.4f);
            Placed++;
            return true;
        }
    }
}
