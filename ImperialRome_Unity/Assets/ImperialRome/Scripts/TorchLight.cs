using UnityEngine;

namespace ImperialRome
{
    /// Fire light: flickers, dim by day, full at night (DayNightCycle.NightAmount).
    [RequireComponent(typeof(Light))]
    public class TorchLight : MonoBehaviour
    {
        public float nightIntensity = 3f;
        public float dayIntensity = 0.4f;
        Light l; float seed;

        void Awake() { l = GetComponent<Light>(); seed = Random.value * 100f; }

        void Update()
        {
            float n = DayNightCycle.NightAmount;
            float flick = 0.85f + 0.15f * Mathf.PerlinNoise(seed, Time.time * 6f) + 0.05f * Mathf.Sin(Time.time * 23f + seed);
            l.intensity = Mathf.Lerp(dayIntensity, nightIntensity, n) * flick;
            l.enabled = l.intensity > 0.05f;
        }
    }
}
