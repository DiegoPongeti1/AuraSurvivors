using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace AuraSurvivors.EditorTools
{
    /// <summary>Gera Build/AuraSurvivors.exe (Windows 64 bits).</summary>
    public static class BuildGame
    {
        private const string OutputPath = "Build/AuraSurvivors.exe";

        [MenuItem("Aura Survivors/Gerar executável")]
        public static void BuildWindows()
        {
            // Carimbo de data exibido no rodapé do menu, para saber qual versão está aberta.
            Directory.CreateDirectory("Assets/Generated/Resources");
            File.WriteAllText("Assets/Generated/Resources/build_info.txt", DateTime.Now.ToString("dd/MM HH:mm"));
            AssetDatabase.Refresh();

            var options = new BuildPlayerOptions
            {
                scenes = new[] { ProjectSetup.ScenePath, MapBuilder.ScenePath, NatalMapBuilder.ScenePath },
                // AURA_SAIDA permite gerar em outra pasta com o jogo aberto.
                locationPathName = Environment.GetEnvironmentVariable("AURA_SAIDA") ?? OutputPath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };
            BuildSummary summary = BuildPipeline.BuildPlayer(options).summary;
            Debug.Log($"BUILD {summary.result} erros={summary.totalErrors} avisos={summary.totalWarnings}");

            if (Application.isBatchMode)
                EditorApplication.Exit(summary.result == BuildResult.Succeeded ? 0 : 1);
        }
    }
}
