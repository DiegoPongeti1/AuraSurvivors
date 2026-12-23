using System;
using AuraSurvivors.UI;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace AuraSurvivors.Game
{
    /// <summary>Opções do jogador (vídeo, áudio e controles), guardadas neste computador e aplicadas na hora.</summary>
    public static class GameSettings
    {
        public const string Key = "configuracoes";
        public static readonly int[] FpsLimits = { 0, 60, 120, 144, 165 };
        private static readonly float[] ShadowDistances = { 0f, 45f, 75f };
        private static readonly int[] Samples = { 1, 2, 4 };
        private static readonly float[] Densities = { 0.35f, 0.65f, 1f };

        [Serializable]
        public sealed class Data
        {
            public float master = 1f, music = 1f, effects = 1f, voices = 1f;
            public bool fullscreen;
            public int width, height; // 0: o jogador ainda não escolheu
            public bool vsync = true;
            public int fpsLimit;      // 0: sem limite (só vale sem V-Sync)
            public int shadows = 2;   // 0 desligadas, 1 curtas, 2 completas
            public int antialias = 2; // 0 desligada, 1 2x, 2 4x
            public int vegetation = 2;
            public bool showFps;
            public float turn = 1f;   // sensibilidade ao virar
            public float shake = 1f;  // tremor da câmera
            public bool glow = true;  // brilho, cor e vinheta de cinema
            public bool damageNumbers = true;
            public bool endlessAura;  // transformado sem gastar a barra (para testar as formas)
        }

        private static Data _data;
        private static (bool fullscreen, int width, int height)? _screen;

        public static Data Current => _data ??= Read();
        public static event Action Changed;
        public static float VegetationDensity => Densities[Mathf.Clamp(Current.vegetation, 0, 2)];

        private static Data Read()
        {
            var data = new Data();
            string saved = PlayerPrefs.GetString(Key, "");
            if (saved.Length > 0) JsonUtility.FromJsonOverwrite(saved, data);
            return data;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Startup()
        {
            _data = null;
            _screen = null;
            // Sem escolha salva, a janela fica como o jogador a deixou.
            if (!PlayerPrefs.HasKey(Key)) _screen = (Current.fullscreen, Current.width, Current.height);
            Apply();
            FpsOverlay.Create();
        }

        /// <summary>Guarda as opções atuais e aplica o que mudou.</summary>
        public static void Commit()
        {
            PlayerPrefs.SetString(Key, JsonUtility.ToJson(Current));
            Apply();
            Changed?.Invoke();
        }

        public static void Reset()
        {
            _data = new Data();
            Commit();
        }

        public static void Apply()
        {
            Data data = Current;
            QualitySettings.vSyncCount = data.vsync ? 1 : 0;
            Application.targetFrameRate = !data.vsync && data.fpsLimit > 0 ? data.fpsLimit : -1;
            ApplyScreen(data);

            // No Editor isto alteraria o arquivo do pipeline dentro do projeto.
            if (!Application.isEditor && GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                urp.shadowDistance = ShadowDistances[Mathf.Clamp(data.shadows, 0, 2)];
                urp.msaaSampleCount = Samples[Mathf.Clamp(data.antialias, 0, 2)];
            }
        }

        // Só mexe na janela quando a opção muda, para não desfazer um redimensionamento manual.
        private static void ApplyScreen(Data data)
        {
            var wanted = (data.fullscreen, data.width, data.height);
            if (_screen == wanted) return;
            _screen = wanted;

            bool chosen = data.width > 0 && data.height > 0;
            if (!chosen && data.fullscreen == Screen.fullScreen) return;
            int width = chosen ? data.width : data.fullscreen ? Display.main.systemWidth : 1600;
            int height = chosen ? data.height : data.fullscreen ? Display.main.systemHeight : 900;
            Screen.SetResolution(width, height,
                data.fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
        }
    }
}
