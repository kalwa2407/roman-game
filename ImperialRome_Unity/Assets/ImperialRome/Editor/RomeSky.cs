using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ImperialRome.EditorTools
{
    /// Environment system: day/night controller (sun + moon), drifting cloud layer, low ground mist that follows
    /// the camera, torch lights on every fire, god-ray renderer feature, Forward+ (many torch lights) and depth texture.
    public static class RomeSky
    {
        const string Dir = "Assets/ImperialRome/Materials/FX";
        const string RendererPath = "Assets/Settings/PC_Renderer.asset";
        const string RpPath = "Assets/Settings/PC_RPAsset.asset";

        public static void Apply()
        {
            Directory.CreateDirectory(Dir);
            ConfigureRenderer();

            var sun = RenderSettings.sun != null ? RenderSettings.sun : Object.FindObjectsByType<Light>(FindObjectsInactive.Include).FirstOrDefault(l => l.type == LightType.Directional);
            var moonGo = GameObject.Find("Moon");
            if (moonGo == null) moonGo = new GameObject("Moon");
            var moon = moonGo.GetComponent<Light>();
            if (moon == null) moon = moonGo.AddComponent<Light>();
            moon.type = LightType.Directional;
            moon.shadows = LightShadows.Soft;
            moon.intensity = 0f;

            // cloud layer: huge unlit plane at 1.8 km, fog fades it into the horizon
            var cloudMat = CloudMaterial();
            var clouds = GameObject.Find("FX_CloudLayer");
            if (clouds == null)
            {
                clouds = GameObject.CreatePrimitive(PrimitiveType.Plane);
                clouds.name = "FX_CloudLayer";
                Object.DestroyImmediate(clouds.GetComponent<Collider>());
            }
            var cam = Camera.main;
            Vector3 c = cam ? cam.transform.position : Vector3.zero;
            clouds.transform.SetPositionAndRotation(new Vector3(c.x, 1800f, c.z), Quaternion.Euler(180f, 0f, 0f));   // face down
            clouds.transform.localScale = new Vector3(3000f, 1f, 3000f);   // 30 km
            var cr = clouds.GetComponent<MeshRenderer>();
            cr.sharedMaterial = cloudMat;
            cr.shadowCastingMode = ShadowCastingMode.Off;
            cr.receiveShadows = false;

            // ground mist sheets around the camera
            var mistMat = MistMaterial();
            if (cam != null)
            {
                var old = cam.transform.Find("FX_GroundMist");
                if (old) Object.DestroyImmediate(old.gameObject);
                var mist = new GameObject("FX_GroundMist");
                mist.transform.SetParent(cam.transform, false);
                mist.transform.localPosition = new Vector3(0f, -4f, 60f);
                Mist(mist, mistMat);
            }

            // torches on every fire smoke column
            int torches = 0;
            foreach (var fx in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude).Where(t => t.name == "FX_Fire_Smoke"))
            {
                var lg = new GameObject("FX_TorchLight");
                lg.transform.SetParent(fx, false);
                lg.transform.localPosition = new Vector3(0f, 0.3f, 0f);
                var l = lg.AddComponent<Light>();
                l.type = LightType.Point; l.range = 11f; l.color = new Color(1f, 0.55f, 0.25f); l.shadows = LightShadows.None;
                lg.AddComponent<ImperialRome.TorchLight>();
                torches++;
            }

            var probe = Object.FindFirstObjectByType<ReflectionProbe>();
            if (probe != null) { probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting; }

            var dn = Object.FindFirstObjectByType<ImperialRome.DayNightCycle>();
            if (dn == null) dn = new GameObject("DayNightCycle").AddComponent<ImperialRome.DayNightCycle>();
            dn.sun = sun; dn.moon = moon;
            dn.skybox = RenderSettings.skybox; dn.clouds = cloudMat; dn.mist = mistMat;
            dn.volume = Object.FindObjectsByType<Volume>(FindObjectsInactive.Include).FirstOrDefault(v => v.isGlobal);
            dn.probe = probe;
            dn.timeOfDay = 8.5f;
            dn.enabled = false; dn.enabled = true;   // apply once in the editor
            Debug.Log($"[ImperialRome] Sky: day/night cycle, clouds, ground mist, {torches} torch lights, god rays.");
        }

        static void ConfigureRenderer()
        {
            var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            if (data != null)
            {
                var so = new SerializedObject(data);
                var mode = so.FindProperty("m_RenderingMode");
                if (mode != null) mode.intValue = 2;   // Forward+ : no 8-lights-per-object limit for torches
                so.ApplyModifiedPropertiesWithoutUndo();

                if (!data.rendererFeatures.Any(f => f is ImperialRome.GodRaysFeature))
                {
                    var feat = ScriptableObject.CreateInstance<ImperialRome.GodRaysFeature>();
                    feat.name = "GodRays";
                    feat.shader = Shader.Find("Hidden/ImperialRome/GodRays");
                    AssetDatabase.AddObjectToAsset(feat, data);
                    AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feat, out _, out long id);
                    so.Update();
                    var list = so.FindProperty("m_RendererFeatures");
                    list.arraySize++; list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = feat;
                    var map = so.FindProperty("m_RendererFeatureMap");
                    map.arraySize++; map.GetArrayElementAtIndex(map.arraySize - 1).longValue = id;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
                EditorUtility.SetDirty(data);
            }
            var rp = AssetDatabase.LoadAssetAtPath<ScriptableObject>(RpPath);
            if (rp != null)
            {
                var so = new SerializedObject(rp);
                var d = so.FindProperty("m_RequireDepthTexture"); if (d != null) d.intValue = 1;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            AssetDatabase.SaveAssets();
        }

        // tileable fBm cloud texture (alpha = coverage)
        static Material CloudMaterial()
        {
            string tp = Dir + "/T_FX_Clouds.png";
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(tp) == null)
            {
                const int N = 1024;
                var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
                var px = new Color32[N * N];
                for (int y = 0; y < N; y++)
                    for (int x = 0; x < N; x++)
                    {
                        float v = 0f, amp = 0.55f; int freq = 4;
                        for (int o = 0; o < 6; o++) { v += amp * TileNoise(x * freq / (float)N, y * freq / (float)N, freq, o * 17); amp *= 0.5f; freq *= 2; }
                        float a = Mathf.Clamp01((v - 0.48f) / 0.28f); a = a * a * (3f - 2f * a);
                        byte shade = (byte)(200 + 55 * Mathf.Clamp01(v));
                        px[y * N + x] = new Color32(shade, shade, shade, (byte)(a * 255));
                    }
                tex.SetPixels32(px); tex.Apply();
                File.WriteAllBytes(tp, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(tp);
                var ti = (TextureImporter)AssetImporter.GetAtPath(tp);
                ti.alphaIsTransparency = true; ti.wrapMode = TextureWrapMode.Repeat; ti.anisoLevel = 4; ti.SaveAndReimport();
            }
            var m = Unlit("MAT_FX_Clouds", AssetDatabase.LoadAssetAtPath<Texture2D>(tp));
            m.SetTextureScale("_BaseMap", new Vector2(6f, 6f));
            return m;
        }

        static Material MistMaterial()
        {
            var soft = AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/T_FX_SoftPuff.png");
            var m = AssetDatabase.LoadAssetAtPath<Material>(Dir + "/MAT_FX_Mist.mat");
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")); AssetDatabase.CreateAsset(m, Dir + "/MAT_FX_Mist.mat"); }
            m.SetTexture("_BaseMap", soft);
            m.SetColor("_BaseColor", new Color(0.7f, 0.73f, 0.76f, 0.12f));
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f); m.SetFloat("_SoftParticlesEnabled", 1f);
            m.SetVector("_SoftParticleFadeParams", new Vector4(0f, 1f / 6f, 0f, 0f));
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.EnableKeyword("_SOFTPARTICLES_ON");
            m.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material Unlit(string name, Texture2D tex)
        {
            string path = $"{Dir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Unlit")); AssetDatabase.CreateAsset(m, path); }
            m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", new Color(1f, 1f, 1f, 0.9f));
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f); m.SetFloat("_Cull", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent - 50;
            EditorUtility.SetDirty(m);
            return m;
        }

        static void Mist(GameObject go, Material mat)
        {
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.maxParticles = 220;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.prewarm = true; main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(30f, 45f);
            main.startSpeed = 0.15f;
            main.startSize = new ParticleSystem.MinMaxCurve(18f, 34f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            var em = ps.emission; em.rateOverTime = 6f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(220f, 3f, 160f);
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(1f, 0.75f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = mat;
            pr.shadowCastingMode = ShadowCastingMode.Off; pr.receiveShadows = false;
            pr.sortingFudge = 10f;
        }

        // periodic value noise
        static float TileNoise(float x, float y, int period, int seed)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float fx = x - xi, fy = y - yi;
            float H(int a, int b) { a = ((a % period) + period) % period; b = ((b % period) + period) % period; uint h = (uint)(a * 374761393 + b * 668265263 + seed * 1442695041); h = (h ^ (h >> 13)) * 1274126177u; return (h & 0xffff) / 65535f; }
            float u = fx * fx * (3f - 2f * fx), v = fy * fy * (3f - 2f * fy);
            return Mathf.Lerp(Mathf.Lerp(H(xi, yi), H(xi + 1, yi), u), Mathf.Lerp(H(xi, yi + 1), H(xi + 1, yi + 1), u), v);
        }
    }
}
