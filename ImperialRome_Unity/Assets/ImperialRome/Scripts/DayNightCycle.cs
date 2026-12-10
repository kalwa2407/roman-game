using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ImperialRome
{
    /// Full day/night cycle: sun + moon arcs, procedural sky exposure, ambient, fog colour/density (morning mist),
    /// cloud tint + drift, ground-mist tint, torch lights at dusk, exposure/white-balance shift at night,
    /// reflection probe refresh and god-ray strength.
    /// Keys (play mode): T = fast time x60 on/off, P = pause, [ / ] = -1 h / +1 h.
    [ExecuteAlways]
    public class DayNightCycle : MonoBehaviour
    {
        [Range(0f, 24f)] public float timeOfDay = 9.5f;
        public float minutesPerDay = 20f;
        public bool paused;
        public float sunAzimuth = -40f;

        public Light sun, moon;
        public Material skybox, clouds, mist;
        public Volume volume;
        public ReflectionProbe probe;
        public Vector2 cloudWind = new Vector2(0.004f, 0.0015f);

        bool fast;
        float probeTimer;
        ColorAdjustments ca; WhiteBalance wb;

        public static float NightAmount { get; private set; }

        void OnEnable()
        {
            if (Application.isPlaying && volume != null)
            {
                var p = volume.profile;   // runtime instance, asset stays untouched
                p.TryGet(out ca); p.TryGet(out wb);
            }
            Apply();
        }

        void OnValidate() => Apply();

        void Update()
        {
            if (Application.isPlaying)
            {
                var kb = UnityEngine.InputSystem.Keyboard.current;
                if (kb != null)
                {
                    if (kb.tKey.wasPressedThisFrame) fast = !fast;
                    if (kb.pKey.wasPressedThisFrame) paused = !paused;
                    if (kb.leftBracketKey.wasPressedThisFrame) timeOfDay -= 1f;
                    if (kb.rightBracketKey.wasPressedThisFrame) timeOfDay += 1f;
                }
                if (!paused) timeOfDay += Time.deltaTime * (24f / Mathf.Max(0.1f, minutesPerDay * 60f)) * (fast ? 60f : 1f);
                timeOfDay = Mathf.Repeat(timeOfDay, 24f);
                if (clouds != null) clouds.SetTextureOffset("_BaseMap", clouds.GetTextureOffset("_BaseMap") + cloudWind * Time.deltaTime);

                probeTimer -= Time.deltaTime;
                if (probe != null && probeTimer <= 0f) { probe.RenderProbe(); probeTimer = fast ? 1f : 6f; }
                Apply();
            }
        }

        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }

        void Apply()
        {
            float t = timeOfDay / 24f;
            float sunPitch = t * 360f - 90f;                       // 06:00 horizon, 12:00 zenith
            float elev = Mathf.Sin(sunPitch * Mathf.Deg2Rad);       // -1..1
            float day = Smooth(-0.08f, 0.22f, elev);
            float golden = Smooth(-0.1f, 0.05f, elev) * (1f - Smooth(0.08f, 0.45f, elev));   // sunrise/sunset band
            NightAmount = 1f - day;
            GodRaysStrength(day * (0.6f + 0.8f * golden));

            if (sun != null)
            {
                sun.transform.rotation = Quaternion.Euler(sunPitch, sunAzimuth, 0f);
                Color noon = new Color(1f, 0.93f, 0.82f), dusk = new Color(1f, 0.52f, 0.26f);
                sun.color = Color.Lerp(noon, dusk, golden);
                sun.intensity = 2.4f * day;
                sun.enabled = day > 0.01f;
                sun.shadowStrength = Mathf.Lerp(0.6f, 1f, day);
            }
            if (moon != null)
            {
                moon.transform.rotation = Quaternion.Euler(sunPitch + 180f, sunAzimuth + 25f, 0f);
                moon.intensity = 0.35f * (1f - day);
                moon.color = new Color(0.62f, 0.72f, 1f);
                moon.enabled = day < 0.99f;
            }
            RenderSettings.sun = day > 0.05f || moon == null ? sun : moon;

            // ambient (trilight is cheap and fully controllable at runtime)
            RenderSettings.ambientMode = AmbientMode.Trilight;
            Color skyDay = new Color(0.52f, 0.60f, 0.72f), skyNight = new Color(0.035f, 0.05f, 0.10f);
            Color eqDay = new Color(0.50f, 0.49f, 0.46f), eqNight = new Color(0.03f, 0.035f, 0.06f), eqDusk = new Color(0.62f, 0.42f, 0.32f);
            RenderSettings.ambientSkyColor = Color.Lerp(skyNight, skyDay, day);
            RenderSettings.ambientEquatorColor = Color.Lerp(Color.Lerp(eqNight, eqDay, day), eqDusk, golden * 0.7f);
            RenderSettings.ambientGroundColor = Color.Lerp(new Color(0.02f, 0.02f, 0.03f), new Color(0.26f, 0.23f, 0.19f), day);

            // fog: blue night, amber at golden hour, grey-blue haze by day; thicker mist around dawn
            Color fogDay = new Color(0.64f, 0.68f, 0.72f), fogNight = new Color(0.05f, 0.065f, 0.10f), fogDusk = new Color(0.78f, 0.56f, 0.42f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = Color.Lerp(Color.Lerp(fogNight, fogDay, day), fogDusk, golden * 0.8f);
            float dawn = Smooth(4.5f, 6.5f, timeOfDay) * (1f - Smooth(7.5f, 10f, timeOfDay));
            RenderSettings.fogDensity = Mathf.Lerp(0.00026f, 0.0002f, day) + dawn * 0.00035f;

            if (skybox != null)
            {
                skybox.SetFloat("_Exposure", Mathf.Lerp(0.12f, 1.05f, day));
                skybox.SetFloat("_AtmosphereThickness", Mathf.Lerp(1.0f, 1.25f, day) + golden * 0.35f);
            }
            if (clouds != null)
            {
                Color cDay = new Color(0.97f, 0.97f, 0.98f, 0.9f), cNight = new Color(0.06f, 0.07f, 0.10f, 0.8f), cDusk = new Color(1f, 0.62f, 0.45f, 0.95f);
                clouds.SetColor("_BaseColor", Color.Lerp(Color.Lerp(cNight, cDay, day), cDusk, golden));
            }
            if (mist != null)
            {
                Color m = RenderSettings.fogColor; m.a = 0.10f + dawn * 0.18f + (1f - day) * 0.04f;
                mist.SetColor("_BaseColor", m);
            }
            if (ca != null) ca.postExposure.value = Mathf.Lerp(0.9f, 0.05f, day);
            if (wb != null) wb.temperature.value = Mathf.Lerp(-22f, -4f, day) + golden * 18f;
        }

        static void GodRaysStrength(float s) => GodRaysFeature.Strength = s;
    }
}
