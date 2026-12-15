using System;
using System.IO;
using System.Linq;
using AuraSurvivors.Characters;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace AuraSurvivors.EditorTools
{
    /// <summary>Ajusta a importação dos FBX de personagem: rig genérico e nomes/loop dos clipes.</summary>
    public sealed class CharacterModelPostprocessor : AssetPostprocessor
    {
        private bool IsCharacter => assetPath.StartsWith(CharacterBuilder.ModelFolder + "/", StringComparison.Ordinal);

        private void OnPreprocessModel()
        {
            if (!IsCharacter) return;
            var importer = (ModelImporter)assetImporter;
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        }

        private void OnPreprocessAnimation()
        {
            if (!IsCharacter) return;
            var importer = (ModelImporter)assetImporter;
            ModelImporterClipAnimation[] clips = importer.defaultClipAnimations;
            foreach (ModelImporterClipAnimation clip in clips)
            {
                // O Blender exporta como "Rig|Nome"; fica só o nome.
                clip.name = clip.takeName.Substring(clip.takeName.LastIndexOf('|') + 1);
                clip.loopTime = clip.name == "Idle" || clip.name == "Walk" || clip.name == "Run";
            }
            importer.clipAnimations = clips;
        }
    }

    /// <summary>Gera materiais, Animator, prefab e dados de cada personagem a partir do FBX.</summary>
    public static class CharacterBuilder
    {
        public const string ModelFolder = "Assets/Models/Characters";
        private const string MaterialFolder = "Assets/Materials/Characters";
        private const string AnimationFolder = "Assets/Animations/Characters";
        private const string PrefabFolder = "Assets/Prefabs/Characters";
        private const string DataFolder = "Assets/ScriptableObjects/Resources/Characters";

        public static readonly string[] States = { "Idle", "Walk", "Run", "Attack", "Special", "Hurt", "Transform" };

        [Serializable] private class PaletteEntry { public string name, color, shade, emission; }
        [Serializable] private class Palette { public PaletteEntry[] materials; }

        [MenuItem("Aura Survivors/Gerar personagens")]
        public static void Build()
        {
            foreach (string folder in new[] { MaterialFolder, AnimationFolder, PrefabFolder, DataFolder })
                Directory.CreateDirectory(folder);
            AssetDatabase.Refresh();

            BuildCharacter("Kael", new Color(0.15f, 0.95f, 0.80f), d =>
            {
                d.order = 0;
                d.displayName = "KAEL";
                d.title = "O Punho do Trovão";
                d.description = "Lutador errante que canaliza relâmpagos pelo corpo. Vence pela velocidade: " +
                                "entra, golpeia e some antes da resposta.";
                d.vitality = 6; d.strength = 7; d.speed = 9; d.energy = 8;
                d.abilities = new[]
                {
                    Ability("Orbe do Trovão", "Esfera elétrica que persegue o alvo e solta arcos no caminho."),
                    Ability("Passo Relâmpago", "Correndo, deixa um rastro elétrico que fulmina quem vem atrás."),
                    Ability("Céu em Fúria", "Chuva de relâmpagos em área ao redor."),
                };
                d.transformations = new[]
                {
                    Form("Forma Base", 1), Form("Desperto Trovejante", 5),
                    Form("Tempestade Viva", 10), Form("Céu Partido", 20),
                };
            });

            BuildCharacter("Vargo", new Color(1.00f, 0.42f, 0.08f), d =>
            {
                d.order = 1;
                d.displayName = "VARGO";
                d.title = "O Coração do Vulcão";
                d.description = "Ferreiro de uma montanha em chamas, luta com manoplas de pedra viva. " +
                                "Lento para começar, impossível de parar.";
                d.vitality = 10; d.strength = 9; d.speed = 4; d.energy = 6;
                d.abilities = new[]
                {
                    Ability("Orbe de Magma", "Núcleo derretido, lento e pesado, que estoura em área."),
                    Ability("Jorro de Magma", "Cone de rocha derretida que deixa o solo ardendo."),
                    Ability("Couraça Ígnea", "Endurece o corpo e queima quem se aproxima."),
                };
                d.transformations = new[]
                {
                    Form("Forma Base", 1), Form("Brasa Viva", 5),
                    Form("Coração de Magma", 10), Form("Vulcão Ancestral", 20),
                };
            });

            AssetDatabase.SaveAssets();
            Debug.Log("PERSONAGENS gerados");
        }

        private static AbilityInfo Ability(string name, string description) =>
            new AbilityInfo { name = name, description = description };

        private static TransformationInfo Form(string name, int level) =>
            new TransformationInfo { name = name, masteryLevel = level };

        private static void BuildCharacter(string id, Color aura, Action<CharacterDefinition> fill)
        {
            string modelPath = $"{ModelFolder}/{id}.fbx";
            AssetDatabase.ImportAsset(modelPath, ImportAssetOptions.ForceUpdate);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (model == null) throw new InvalidOperationException("Modelo não encontrado: " + modelPath);

            var instance = UnityEngine.Object.Instantiate(model);
            instance.name = id;
            try
            {
                ApplyMaterials(id, instance, aura);

                var animator = instance.GetComponent<Animator>();
                if (animator == null) animator = instance.AddComponent<Animator>();
                animator.runtimeAnimatorController = BuildController(id, modelPath);
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

                foreach (SkinnedMeshRenderer skin in instance.GetComponentsInChildren<SkinnedMeshRenderer>())
                    skin.updateWhenOffscreen = true;

                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(instance, $"{PrefabFolder}/{id}.prefab");

                string dataPath = $"{DataFolder}/{id}.asset";
                var data = AssetDatabase.LoadAssetAtPath<CharacterDefinition>(dataPath);
                if (data == null)
                {
                    data = ScriptableObject.CreateInstance<CharacterDefinition>();
                    AssetDatabase.CreateAsset(data, dataPath);
                }
                data.id = id;
                data.auraColor = aura;
                data.prefab = prefab;
                fill(data);
                EditorUtility.SetDirty(data);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }
        }

        private static void ApplyMaterials(string id, GameObject instance, Color aura)
        {
            var palette = JsonUtility.FromJson<Palette>(File.ReadAllText($"{ModelFolder}/{id}.materiais.json"));
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/Toon.shader");

            foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>())
            {
                Material[] slots = renderer.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                {
                    PaletteEntry entry = palette.materials.FirstOrDefault(m => slots[i] != null && slots[i].name == m.name);
                    if (entry == null)
                        throw new InvalidOperationException($"{id}: material sem cor definida no slot {i}");

                    string path = $"{MaterialFolder}/{id}_{entry.name}.mat";
                    var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (material == null)
                    {
                        material = new Material(shader);
                        AssetDatabase.CreateAsset(material, path);
                    }
                    material.shader = shader;
                    material.SetColor("_BaseColor", Hex(entry.color));
                    material.SetColor("_ShadeColor", Hex(entry.shade));
                    material.SetColor("_EmissionColor", Hex(entry.emission));
                    material.SetColor("_RimColor", aura * 0.45f);
                    // Peças miúdas do rosto ficam sem contorno para não virarem manchas.
                    bool small = entry.name == "olho" || entry.name == "iris" || entry.name == "boca" || entry.name == "sobrancelha";
                    material.SetFloat("_OutlineWidth", small ? 0f : 0.007f);
                    EditorUtility.SetDirty(material);
                    slots[i] = material;
                }
                renderer.sharedMaterials = slots;
            }
        }

        private static Color Hex(string html) =>
            ColorUtility.TryParseHtmlString(html, out Color color) ? color : Color.magenta;

        private static AnimatorController BuildController(string id, string modelPath)
        {
            AnimationClip[] clips = AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__", StringComparison.Ordinal)).ToArray();

            string path = $"{AnimationFolder}/{id}.controller";
            AssetDatabase.DeleteAsset(path);
            AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            AnimatorStateMachine machine = controller.layers[0].stateMachine;

            // Permite tocar o passo ao contrário quando o personagem anda de ré.
            controller.AddParameter(new AnimatorControllerParameter
                { name = "Ritmo", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });

            AnimatorState idle = null;
            foreach (string name in States)
            {
                AnimationClip clip = clips.FirstOrDefault(c => c.name == name);
                if (clip == null)
                    throw new InvalidOperationException(
                        $"{id}: animação '{name}' ausente. Encontradas: {string.Join(", ", clips.Select(c => c.name))}");

                AnimatorState state = machine.AddState(name);
                state.motion = clip;
                if (name == "Walk")
                {
                    state.speedParameter = "Ritmo";
                    state.speedParameterActive = true;
                }
                if (name == "Idle")
                {
                    idle = state;
                    machine.defaultState = state;
                }
                else if (!clip.isLooping)
                {
                    AnimatorStateTransition back = state.AddTransition(idle);
                    back.hasExitTime = true;
                    back.exitTime = 0.92f;
                    back.duration = 0.1f;
                }
            }
            return controller;
        }
    }
}
