using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace ImperialRome
{
    /// Screen-space light shafts: radial blur of bright sky pixels towards the sun, added back over the frame
    /// before post-processing (so bloom + grading treat the rays like real light).
    public class GodRaysFeature : ScriptableRendererFeature
    {
        public Shader shader;
        [Range(0f, 4f)] public float intensity = 1.4f;
        public Color tint = new Color(1f, 0.86f, 0.66f);
        [Range(0.9f, 1f)] public float decay = 0.968f;
        [Range(0.2f, 1.5f)] public float density = 0.95f;

        /// 0..1, driven by DayNightCycle (stronger at golden hour, off at night)
        public static float Strength = 1f;

        Material mat;
        RaysPass pass;

        public override void Create()
        {
            if (shader == null) shader = Shader.Find("Hidden/ImperialRome/GodRays");
            if (shader == null) return;
            mat = CoreUtils.CreateEngineMaterial(shader);
            pass = new RaysPass(this, mat);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (pass == null) return;
            var type = renderingData.cameraData.cameraType;
            if (type == CameraType.Preview || type == CameraType.Reflection) return;
            renderer.EnqueuePass(pass);
        }

        protected override void Dispose(bool disposing) => CoreUtils.Destroy(mat);

        class PassData { public TextureHandle src; public Material mat; }

        class RaysPass : ScriptableRenderPass
        {
            readonly GodRaysFeature f; readonly Material mat;

            public RaysPass(GodRaysFeature f, Material m)
            {
                this.f = f; mat = m;
                renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
                requiresIntermediateTexture = true;
                ConfigureInput(ScriptableRenderPassInput.Depth);
            }

            public override void RecordRenderGraph(RenderGraph rg, ContextContainer frame)
            {
                var res = frame.Get<UniversalResourceData>();
                var camData = frame.Get<UniversalCameraData>();
                if (res.isActiveTargetBackBuffer || Strength <= 0.01f) return;
                var sun = RenderSettings.sun;
                if (sun == null || !sun.isActiveAndEnabled || sun.type != LightType.Directional) return;

                var cam = camData.camera;
                Vector3 sp = cam.WorldToViewportPoint(cam.transform.position - sun.transform.forward * 1000f);
                float vis = sp.z > 0f ? Mathf.Clamp01(1.6f - 2f * Mathf.Max(Mathf.Abs(sp.x - 0.5f), Mathf.Abs(sp.y - 0.5f))) : 0f;
                if (vis <= 0.001f) return;

                mat.SetVector("_SunScreen", new Vector4(sp.x, sp.y, vis * Strength, 0f));
                mat.SetVector("_RayTint", new Vector4(f.tint.r, f.tint.g, f.tint.b, f.intensity));
                mat.SetFloat("_RayDecay", f.decay);
                mat.SetFloat("_RayDensity", f.density);

                var desc = rg.GetTextureDesc(res.activeColorTexture);
                desc.name = "_GodRaysHalf";
                desc.width = Mathf.Max(1, desc.width / 2);
                desc.height = Mathf.Max(1, desc.height / 2);
                desc.clearBuffer = false;
                var half = rg.CreateTexture(desc);

                using (var b = rg.AddRasterRenderPass<PassData>("GodRays Rays", out var pd))
                {
                    pd.src = res.activeColorTexture; pd.mat = mat;
                    b.UseTexture(pd.src);
                    if (res.cameraDepthTexture.IsValid()) b.UseTexture(res.cameraDepthTexture);
                    b.UseAllGlobalTextures(true);
                    b.SetRenderAttachment(half, 0);
                    b.SetRenderFunc((PassData d, RasterGraphContext ctx) => Blitter.BlitTexture(ctx.cmd, d.src, new Vector4(1, 1, 0, 0), d.mat, 0));
                }
                using (var b = rg.AddRasterRenderPass<PassData>("GodRays Composite", out var pd))
                {
                    pd.src = half; pd.mat = mat;
                    b.UseTexture(half);
                    b.SetRenderAttachment(res.activeColorTexture, 0, AccessFlags.ReadWrite);   // keep the frame, add rays on top
                    b.SetRenderFunc((PassData d, RasterGraphContext ctx) => Blitter.BlitTexture(ctx.cmd, d.src, new Vector4(1, 1, 0, 0), d.mat, 1));
                }
            }
        }
    }
}
