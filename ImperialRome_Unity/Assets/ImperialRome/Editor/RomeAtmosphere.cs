using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ImperialRome.EditorTools
{
    /// Air and life in the frame: a realtime reflection probe (so armour and marble reflect the city, not just sky),
    /// smoke columns and embers over every fire/brazier, and drifting dust motes around the camera.
    public static class RomeAtmosphere
    {
        const string Dir = "Assets/ImperialRome/Materials/FX";

        public static void Apply()
        {
            Directory.CreateDirectory(Dir);
            var soft = SoftTexture();
            var smokeMat = ParticleMat("MAT_FX_Smoke", soft, new Color(0.32f, 0.30f, 0.28f, 0.55f), false);
            var emberMat = ParticleMat("MAT_FX_Ember", soft, new Color(1f, 0.55f, 0.18f, 1f), true);
            var dustMat  = ParticleMat("MAT_FX_Dust",  soft, new Color(0.95f, 0.88f, 0.75f, 0.35f), false);

            foreach (var old in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include).Where(t => t.name.StartsWith("FX_")).Select(t => t.gameObject).ToList())
                Object.DestroyImmediate(old);

            // reflection probe over the player area
            var player = GameObject.Find("Player_Legatus");
            Vector3 centre = player ? player.transform.position : Vector3.zero;
            var probeGo = new GameObject("FX_ReflectionProbe_Forum");
            probeGo.transform.position = centre + Vector3.up * 6f;
            var probe = probeGo.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
            probe.size = new Vector3(260f, 80f, 260f);
            probe.resolution = 256;
            probe.hdr = true;
            probe.farClipPlane = 1500f;

            // fires: smoke + embers
            int fires = 0;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
            {
                if (fires >= 60) break;
                if (!r.sharedMaterials.Any(m => m != null && m.name.StartsWith("MAT_Emissive_Fire"))) continue;
                var top = r.bounds.center + Vector3.up * r.bounds.extents.y;
                var fx = new GameObject("FX_Fire_Smoke");
                fx.transform.position = top;
                Smoke(fx, smokeMat);
                var em = new GameObject("FX_Fire_Embers");
                em.transform.SetParent(fx.transform, false);
                Embers(em, emberMat);
                fires++;
            }

            // dust motes that follow the camera
            var cam = Camera.main;
            if (cam != null)
            {
                var dust = new GameObject("FX_DustMotes");
                dust.transform.SetParent(cam.transform, false);
                dust.transform.localPosition = new Vector3(0f, 0f, 8f);
                Dust(dust, dustMat);
            }
            Debug.Log($"[ImperialRome] Atmosphere: reflection probe, {fires} fire smoke columns, camera dust.");
        }

        static Texture2D SoftTexture()
        {
            string path = Dir + "/T_FX_SoftPuff.png";
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (t != null) return t;
            const int N = 128;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
            var rnd = new System.Random(7);
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - d); a = a * a * (3f - 2f * a);
                    a *= 0.85f + 0.15f * (float)rnd.NextDouble();
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.alphaIsTransparency = true; ti.wrapMode = TextureWrapMode.Clamp; ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Material ParticleMat(string name, Texture2D tex, Color c, bool additive)
        {
            string path = $"{Dir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")); AssetDatabase.CreateAsset(m, path); }
            m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Surface", 1f);                       // transparent
            m.SetFloat("_Blend", additive ? 2f : 0f);         // additive / alpha
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_SoftParticlesEnabled", 1f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.EnableKeyword("_SOFTPARTICLES_ON");
            m.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(m);
            return m;
        }

        static ParticleSystem NewPS(GameObject go, Material mat, int max)
        {
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.maxParticles = max;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.playOnAwake = true;
            main.prewarm = true;
            main.loop = true;
            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = mat;
            pr.shadowCastingMode = ShadowCastingMode.Off;
            pr.receiveShadows = false;
            return ps;
        }

        static void Smoke(GameObject go, Material mat)
        {
            var ps = NewPS(go, mat, 60);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            var em = ps.emission; em.rateOverTime = 6f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 8f; sh.radius = 0.25f;
            sh.rotation = new Vector3(-90f, 0f, 0f);
            var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 4f));
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(0.35f, 0.33f, 0.30f), 0f), new GradientColorKey(new Color(0.55f, 0.55f, 0.55f), 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.55f, 0.15f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0.25f, 0.6f); vel.y = new ParticleSystem.MinMaxCurve(0f, 0f); vel.z = new ParticleSystem.MinMaxCurve(0.1f, 0.3f);
            var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-0.3f, 0.3f);
        }

        static void Embers(GameObject go, Material mat)
        {
            var ps = NewPS(go, mat, 40);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 2.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.07f);
            var em = ps.emission; em.rateOverTime = 10f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 20f; sh.radius = 0.2f;
            sh.rotation = new Vector3(-90f, 0f, 0f);
            var noise = ps.noise; noise.enabled = true; noise.strength = 0.6f; noise.frequency = 0.8f;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.7f, 0.3f), 0f), new GradientColorKey(new Color(1f, 0.3f, 0.05f), 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
        }

        static void Dust(GameObject go, Material mat)
        {
            var ps = NewPS(go, mat, 400);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 10f);
            main.startSpeed = 0.05f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.015f, 0.045f);
            var em = ps.emission; em.rateOverTime = 45f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(24f, 8f, 24f);
            var noise = ps.noise; noise.enabled = true; noise.strength = 0.15f; noise.frequency = 0.25f;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.6f, 0.3f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
        }
    }
}
