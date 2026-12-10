using UnityEngine;

namespace ImperialRome
{
    /// Runtime defaults for a smooth game feel: v-synced frame pacing, no frame cap, F11 fullscreen, Esc+Q quits a build.
    public class GameBootstrap : MonoBehaviour
    {
        void Awake()
        {
            QualitySettings.vSyncCount = 1;
            Application.targetFrameRate = -1;
            QualitySettings.shadowDistance = Mathf.Max(QualitySettings.shadowDistance, 150f);
        }

        void Update()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb == null) return;
            if (kb.f11Key.wasPressedThisFrame) Screen.fullScreen = !Screen.fullScreen;
            if (kb.escapeKey.isPressed && kb.qKey.wasPressedThisFrame) Application.Quit();
        }
    }
}
