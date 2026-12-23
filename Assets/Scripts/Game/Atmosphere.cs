using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace AuraSurvivors.Game
{
    /// <summary>
    /// Acabamento de cinema da imagem: brilho em volta do que é incandescente, tons ajustados e
    /// vinheta. Cada mapa tem o seu clima; a opção "Brilho e cores" das configurações desliga tudo.
    /// </summary>
    public sealed class Atmosphere : MonoBehaviour
    {
        private static readonly int Eruption = Shader.PropertyToID("_Eruption");

        private UniversalAdditionalCameraData _camera;
        private VolumeProfile _profile;
        private Bloom _bloom;
        private ColorAdjustments _color;
        private Vignette _vignette;
        private bool _snow;
        private float _danger;

        /// <summary>De 0 a 1: escurece as bordas em vermelho quando a vida está no fim.</summary>
        public float Danger { get; set; }

        public static Atmosphere Create(Camera camera, bool snow)
        {
            var atmosphere = new GameObject("Atmosfera").AddComponent<Atmosphere>();
            atmosphere.Build(camera, snow);
            return atmosphere;
        }

        private void Build(Camera camera, bool snow)
        {
            _snow = snow;
            _camera = camera.GetUniversalAdditionalCameraData();
            _profile = ScriptableObject.CreateInstance<VolumeProfile>();

            _bloom = _profile.Add<Bloom>(true);
            // A neve já é quase branca: ali só o que tem luz própria pode brilhar.
            _bloom.threshold.Override(snow ? 1.15f : 1.0f);
            _bloom.intensity.Override(snow ? 0.55f : 0.65f);
            _bloom.scatter.Override(0.62f);
            _bloom.highQualityFiltering.Override(true);
            _bloom.clamp.Override(12f);

            var tone = _profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.Neutral);

            _color = _profile.Add<ColorAdjustments>(true);
            _color.postExposure.Override(snow ? 0.02f : 0.16f);
            _color.contrast.Override(snow ? 12f : 14f);
            _color.saturation.Override(snow ? 14f : 16f);

            var tint = _profile.Add<SplitToning>(true);
            tint.shadows.Override(snow ? new Color(0.40f, 0.48f, 0.66f) : new Color(0.46f, 0.40f, 0.58f));
            tint.highlights.Override(snow ? new Color(0.52f, 0.51f, 0.49f) : new Color(0.58f, 0.52f, 0.44f));
            tint.balance.Override(0f);

            _vignette = _profile.Add<Vignette>(true);
            _vignette.color.Override(snow ? new Color(0.05f, 0.09f, 0.22f) : new Color(0.10f, 0.02f, 0.06f));
            _vignette.intensity.Override(0.24f);
            _vignette.smoothness.Override(0.55f);

            var volume = gameObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 10f;
            volume.sharedProfile = _profile;

            GameSettings.Changed += Apply;
            Apply();
        }

        private void Apply()
        {
            if (_camera == null) return;
            _camera.renderPostProcessing = GameSettings.Current.glow;
            _camera.dithering = true;
        }

        private void Update()
        {
            _danger = Mathf.MoveTowards(_danger, Danger, Time.unscaledDeltaTime * 2f);
            float beat = _danger * (0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 5f));
            _vignette.intensity.value = Mathf.Lerp(0.24f, 0.46f, beat);
            _vignette.color.value = Color.Lerp(_snow ? new Color(0.05f, 0.09f, 0.22f) : new Color(0.10f, 0.02f, 0.06f),
                new Color(0.55f, 0.02f, 0.03f), beat);
            // Com o vulcão em fúria já há luz demais na tela.
            float fury = Shader.GetGlobalFloat(Eruption);
            _bloom.intensity.value = Mathf.Lerp(_snow ? 0.55f : 0.65f, 0.42f, fury);
        }

        private void OnDestroy()
        {
            GameSettings.Changed -= Apply;
            if (_profile != null) Destroy(_profile);
        }
    }
}
