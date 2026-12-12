using UnityEngine;

namespace Voxelheim.World.MenuCamp
{
    /// <summary>
    /// Evening mood of the menu camp: sets the _MC_* shader globals (dusk sky gradient, hemisphere ambient,
    /// haze, the campfire light) every frame while the camp is shown, flickers the fire, sways the hanging
    /// lantern. One warm "light" through shader globals instead of a realtime point light (cheap on Android).
    /// Colours are sRGB in the inspector and converted to linear here.
    /// </summary>
    [ExecuteAlways]
    public sealed class MenuCampAtmosphere : MonoBehaviour
    {
        [Header("Sky")]
        [SerializeField] private Color skyTop = new Color32(0x22, 0x1C, 0x52, 0xFF);
        [SerializeField] private Color skyMid = new Color32(0x74, 0x4C, 0x96, 0xFF);
        [SerializeField] private Color skyHorizon = new Color32(0xF4, 0x9C, 0x72, 0xFF);
        [SerializeField] private Color skyBottom = new Color32(0x3A, 0x2A, 0x44, 0xFF);
        [SerializeField] private Color sunGlow = new Color32(0xFF, 0xB8, 0x6A, 0xFF);
        [SerializeField, Range(0f, 3f)] private float sunGlowStrength = 1.1f;
        [SerializeField, Tooltip("Direction towards the low sun (camp-local).")] private Vector3 sunDirection = new Vector3(0.38f, 0.07f, 1f);

        [Header("Ambient (hemisphere)")]
        [SerializeField] private Color ambientSky = new Color32(0x6A, 0x74, 0xC8, 0xFF);
        [SerializeField] private Color ambientEquator = new Color32(0x86, 0x72, 0xA4, 0xFF);
        [SerializeField] private Color ambientGround = new Color32(0x4A, 0x44, 0x52, 0xFF);
        [SerializeField, Range(0f, 2f)] private float ambientIntensity = 0.78f;

        [Header("Haze")]
        [SerializeField] private float fogStart = 12f;
        [SerializeField] private float fogEnd = 260f;
        [SerializeField, Range(0f, 1f)] private float fogMax = 0.72f;
        [SerializeField, Tooltip("Haze thins out with height above the camp (1/m).")] private float fogHeightFade = 0.0035f;
        [SerializeField, Tooltip("Dusty violet haze; alpha = its share against the sky colour behind.")]
        private Color fogColour = new Color32(0x6C, 0x5E, 0xA0, 0x99);

        [Header("Campfire")]
        [SerializeField] private Transform fire;
        [SerializeField] private Color fireColour = new Color32(0xFF, 0x8E, 0x48, 0xFF);
        [SerializeField, Range(0f, 8f)] private float fireIntensity = 1.9f;
        [SerializeField] private float fireRange = 5.6f;
        [SerializeField, Range(0f, 0.5f)] private float flicker = 0.16f;
        [SerializeField, Range(0f, 6f)] private float glowStrength = 2.4f;

        [Header("Hanging lantern")]
        [SerializeField] private Transform hangingLantern;
        [SerializeField] private float swayDegrees = 4f;

        private static readonly int AmbSkyId = Shader.PropertyToID("_MC_AmbSky");
        private static readonly int AmbEquatorId = Shader.PropertyToID("_MC_AmbEquator");
        private static readonly int AmbGroundId = Shader.PropertyToID("_MC_AmbGround");
        private static readonly int SkyTopId = Shader.PropertyToID("_MC_SkyTop");
        private static readonly int SkyMidId = Shader.PropertyToID("_MC_SkyMid");
        private static readonly int SkyHorizonId = Shader.PropertyToID("_MC_SkyHorizon");
        private static readonly int SkyBottomId = Shader.PropertyToID("_MC_SkyBottom");
        private static readonly int SunColorId = Shader.PropertyToID("_MC_SunColor");
        private static readonly int SunDirId = Shader.PropertyToID("_MC_SunDir");
        private static readonly int FireColorId = Shader.PropertyToID("_MC_FireColor");
        private static readonly int FirePosId = Shader.PropertyToID("_MC_FirePos");
        private static readonly int FogParamsId = Shader.PropertyToID("_MC_FogParams");
        private static readonly int FogColorId = Shader.PropertyToID("_MC_FogColor");
        private static readonly int GlowId = Shader.PropertyToID("_MC_GlowStrength");
        private static readonly int FlickerId = Shader.PropertyToID("_MC_FireFlicker");

        private Quaternion lanternRest;
        private bool lanternRestSet;

        /// <summary>0..2 flicker factor of the current frame (1 = steady).</summary>
        public float Flicker { get; private set; } = 1f;

        public Transform Fire => fire;

        public void Configure(Transform fireTransform, Transform lantern)
        {
            fire = fireTransform;
            hangingLantern = lantern;
        }

        private void OnEnable()
        {
            if (hangingLantern != null && !lanternRestSet)
            {
                lanternRest = hangingLantern.localRotation;
                lanternRestSet = true;
            }

            Apply(Application.isPlaying ? Time.time : 0f);
        }

        private void Update() => Apply(Application.isPlaying ? Time.time : 0f);

        private static Vector4 Lin(Color c, float k = 1f)
        {
            var l = c.linear;
            return new Vector4(l.r * k, l.g * k, l.b * k, 1f);
        }

        /// <summary>Layered sines: a calm base with quick small flickers (no per-frame allocation).</summary>
        public static float FlickerAt(float t)
        {
            var n = Mathf.Sin(t * 7.3f) * 0.45f + Mathf.Sin(t * 13.1f + 1.7f) * 0.3f + Mathf.Sin(t * 23.7f + 0.4f) * 0.15f + Mathf.Sin(t * 2.1f) * 0.25f;
            return n / 1.15f;
        }

        private void Apply(float t)
        {
            var f = 1f + FlickerAt(t) * flicker;
            Flicker = f;
            Shader.SetGlobalVector(AmbSkyId, Lin(ambientSky, ambientIntensity));
            Shader.SetGlobalVector(AmbEquatorId, Lin(ambientEquator, ambientIntensity));
            Shader.SetGlobalVector(AmbGroundId, Lin(ambientGround, ambientIntensity));
            Shader.SetGlobalVector(SkyTopId, Lin(skyTop));
            Shader.SetGlobalVector(SkyMidId, Lin(skyMid));
            Shader.SetGlobalVector(SkyHorizonId, Lin(skyHorizon));
            Shader.SetGlobalVector(SkyBottomId, Lin(skyBottom));
            var glow = Lin(sunGlow);
            glow.w = sunGlowStrength;
            Shader.SetGlobalVector(SunColorId, glow);
            var sd = transform.TransformDirection(sunDirection.normalized);
            Shader.SetGlobalVector(SunDirId, new Vector4(sd.x, sd.y, sd.z, 0f));
            Shader.SetGlobalVector(FogParamsId, new Vector4(fogStart, fogEnd, fogMax, fogHeightFade));
            var fogLin = Lin(fogColour);
            fogLin.w = fogColour.a;
            Shader.SetGlobalVector(FogColorId, fogLin);

            var firePos = fire != null ? fire.position : transform.position + MenuCampLayout.FirePosition;
            firePos += new Vector3(Mathf.Sin(t * 5.1f), 0f, Mathf.Sin(t * 4.3f + 1f)) * 0.04f;
            Shader.SetGlobalVector(FirePosId, new Vector4(firePos.x, firePos.y, firePos.z, fireRange * (0.97f + 0.03f * f)));
            Shader.SetGlobalVector(FireColorId, Lin(fireColour, fireIntensity * f));
            Shader.SetGlobalFloat(GlowId, glowStrength);
            Shader.SetGlobalFloat(FlickerId, f);

            if (hangingLantern != null && lanternRestSet)
            {
                var sway = Mathf.Sin(t * 1.3f) * swayDegrees + Mathf.Sin(t * 0.7f + 1f) * swayDegrees * 0.4f;
                hangingLantern.localRotation = lanternRest * Quaternion.Euler(sway * 0.4f, 0f, sway);
            }
        }
    }
}
