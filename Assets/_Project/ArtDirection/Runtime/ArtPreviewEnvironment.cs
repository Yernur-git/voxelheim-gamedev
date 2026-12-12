using UnityEngine;

namespace Voxelheim.ArtDirection
{
    /// <summary>
    /// Art Direction v1: pushes the hemisphere ambient used by the Voxelheim/ArtDirection shaders.
    /// Sky light from above, warm bounce from the horizon, green-brown bounce from the ground.
    /// Runs in edit mode too so the scene and editor screenshots match Play mode.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class ArtPreviewEnvironment : MonoBehaviour
    {
        private static readonly int SkyId = Shader.PropertyToID("_AD_AmbientSky");
        private static readonly int EquatorId = Shader.PropertyToID("_AD_AmbientEquator");
        private static readonly int GroundId = Shader.PropertyToID("_AD_AmbientGround");

        [SerializeField] private Color sky = new Color(0.56f, 0.70f, 0.90f);
        [SerializeField] private Color equator = new Color(0.78f, 0.76f, 0.70f);
        [SerializeField] private Color ground = new Color(0.46f, 0.50f, 0.34f);
        [SerializeField, Range(0f, 2f)] private float intensity = 0.62f;

        public void Configure(Color skyColour, Color equatorColour, Color groundColour, float ambientIntensity)
        {
            sky = skyColour;
            equator = equatorColour;
            ground = groundColour;
            intensity = ambientIntensity;
            Apply();
        }

        private void OnEnable() => Apply();

        private void OnValidate() => Apply();

        private void Update()
        {
            if (!Application.isPlaying) Apply();
        }

        public void Apply()
        {
            Shader.SetGlobalColor(SkyId, sky * intensity);
            Shader.SetGlobalColor(EquatorId, equator * intensity);
            Shader.SetGlobalColor(GroundId, ground * intensity);
        }
    }
}
