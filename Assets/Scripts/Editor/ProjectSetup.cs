using System.IO;
using AuraSurvivors.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace AuraSurvivors.EditorTools
{
    /// <summary>Configura URP, opções do jogo e a cena inicial. Pode ser executado de novo sem duplicar nada.</summary>
    public static class ProjectSetup
    {
        public const string ScenePath = "Assets/Scenes/MainMenu.unity";
        private const string RendererPath = "Assets/Settings/URP_Renderer.asset";
        private const string PipelinePath = "Assets/Settings/URP_Pipeline.asset";

        [MenuItem("Aura Survivors/Configurar projeto")]
        public static void Configure()
        {
            ConfigurePipeline();
            ConfigurePlayer();
            CharacterBuilder.Build();
            MapBuilder.Build();
            CreateMenuScene();
            AssetDatabase.SaveAssets();
            Debug.Log("CONFIGURACAO concluida");
        }

        private static void ConfigurePipeline()
        {
            Directory.CreateDirectory("Assets/Settings");
            AssetDatabase.Refresh();

            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            if (pipeline == null)
            {
                var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(renderer, RendererPath);
                ResourceReloader.ReloadAllNullIn(renderer, UniversalRenderPipelineAsset.packagePath);
                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                pipeline.msaaSampleCount = 4;
                pipeline.supportsHDR = true;
                pipeline.shadowDistance = 60f;
                AssetDatabase.CreateAsset(pipeline, PipelinePath);
            }

            EnablePostProcessing();
            var serialized = new SerializedObject(pipeline);
            serialized.FindProperty("m_SoftShadowsSupported").boolValue = true;
            serialized.FindProperty("m_ShadowDistance").floatValue = 75f;
            serialized.FindProperty("m_ShadowCascadeCount").intValue = 2;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            GraphicsSettings.defaultRenderPipeline = pipeline;
            int current = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = pipeline;
            }
            QualitySettings.SetQualityLevel(current, false);
        }

        /// <summary>Sem estes dados no renderizador, o URP ignora bloom, cores e vinheta sem avisar.</summary>
        [MenuItem("Aura Survivors/Ligar o pós-processamento")]
        public static void EnablePostProcessing()
        {
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            if (renderer == null || renderer.postProcessData != null) return;
            renderer.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>(
                "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");
            EditorUtility.SetDirty(renderer);
            AssetDatabase.SaveAssets();
        }

        private static void ConfigurePlayer()
        {
            PlayerSettings.companyName = "AuraSurvivors";
            PlayerSettings.productName = "Aura Survivors";
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1600;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;
            PlayerSettings.SplashScreen.show = false;

            // 1 = somente o Input System novo. Vale a partir da próxima abertura do Editor.
            Object settings = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0];
            var serialized = new SerializedObject(settings);
            SerializedProperty handler = serialized.FindProperty("activeInputHandler");
            handler.intValue = 1;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void CreateMenuScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camera = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.gameObject.AddComponent<AudioListener>();

            new GameObject("MainMenu").AddComponent<MainMenu>();

            Directory.CreateDirectory("Assets/Scenes");
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(ScenePath, true),
                new EditorBuildSettingsScene(MapBuilder.ScenePath, true),
                new EditorBuildSettingsScene(NatalMapBuilder.ScenePath, true)
            };
        }
    }
}
