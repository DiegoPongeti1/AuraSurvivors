using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AuraSurvivors.Characters;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Rendering;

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

        private void OnPreprocessTexture()
        {
            if (!IsCharacter) return;
            var importer = (TextureImporter)assetImporter;
            importer.wrapMode = TextureWrapMode.Clamp; // fora da frente do rosto é só pele
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.anisoLevel = 4;
        }

        // Guarda nas tangentes a normal média de cada ponto, usada pelo contorno liso do shader.
        private void OnPostprocessModel(GameObject root)
        {
            if (!IsCharacter) return;
            foreach (SkinnedMeshRenderer skin in root.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                Mesh mesh = skin.sharedMesh;
                Vector3[] vertices = mesh.vertices, normals = mesh.normals;
                var sums = new Dictionary<Vector3Int, Vector3>(vertices.Length);
                var keys = new Vector3Int[vertices.Length];
                for (int i = 0; i < vertices.Length; i++)
                {
                    keys[i] = Vector3Int.RoundToInt(vertices[i] * 10000f);
                    sums.TryGetValue(keys[i], out Vector3 sum);
                    sums[keys[i]] = sum + normals[i];
                }
                var tangents = new Vector4[vertices.Length];
                for (int i = 0; i < vertices.Length; i++)
                {
                    Vector3 n = sums[keys[i]].normalized;
                    tangents[i] = new Vector4(n.x, n.y, n.z, 1f);
                }
                mesh.tangents = tangents;
            }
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

        [Serializable] private class PaletteEntry
        {
            public string name, color, shade, emission;
            // Só dos modelos com acabamento fino; outline 0 usa o padrão e negativo tira o contorno.
            public string gloss, rim, texture;
            public float outline;
        }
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
                    Ability("Passo Relâmpago", "Correndo, deixa um rastro elétrico e solta arcos em quem estiver perto."),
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

            BuildCharacter("Bonk", new Color(1.00f, 0.80f, 0.18f), d =>
            {
                d.order = 2;
                d.displayName = "BONK";
                d.title = "O Pequeno Gigante da Arena";
                d.description = "Lutador mirim que nunca recusa um desafio. Soca, faz joinha e gira o bastão " +
                                "até a arena inteira ficar tonta.";
                d.vitality = 8; d.strength = 8; d.speed = 7; d.energy = 7;
                d.abilities = new[]
                {
                    Ability("Orbe Dourada", "Bola de energia que quica de um inimigo para outro."),
                    Ability("Giro do Bastão", "Roda o bastão em volta e joga todo mundo para longe."),
                    Ability("Onda Celeste", "Junta as mãos ao lado do corpo, carrega uma esfera de energia e solta " +
                                            "uma onda azul que atravessa todos à frente."),
                };
                d.transformations = new[]
                {
                    Form("Forma Base", 1), Form("Fôlego Dourado", 5),
                    Form("Punho Radiante", 10), Form("Lenda do Bastão", 20),
                };
            });

            BuildCharacter("Iris", new Color(0.55f, 0.85f, 1.00f), d =>
            {
                d.order = 3;
                d.displayName = "IRIS";
                d.title = "A Fúria das Neves";
                d.description = "Caçadora das montanhas geladas que trocou a lança por um tacape de pedra. " +
                                "Baixinha, emburrada e mais forte do que parece: cada pancada congela o chão.";
                d.vitality = 7; d.strength = 9; d.speed = 7; d.energy = 7;
                d.abilities = new[]
                {
                    Ability("Orbe de Gelo", "Floco de energia que estilhaça no alvo e espalha cristais."),
                    Ability("Pancada Glacial", "Bate o tacape no chão: onda de gelo que empurra e deixa o chão congelado."),
                    Ability("Nevasca", "Redemoinho de neve que gira em volta dela e corta quem chega perto."),
                };
                d.transformations = new[]
                {
                    Form("Forma Base", 1), Form("Geada Desperta", 5),
                    Form("Coração de Inverno", 10), Form("Rainha da Nevasca", 20),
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
            Shader orbShader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/Orb.shader");
            bool detailed = palette.materials.Any(m => !string.IsNullOrEmpty(m.texture));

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
                    bool halo = entry.name == "halo_mao";
                    if (halo || entry.name == "orbe_mao")
                    {
                        // A orbe na mão usa o mesmo brilho das orbes lançadas.
                        material.shader = orbShader;
                        material.SetColor("_Color", Hex(entry.color));
                        material.SetFloat("_Halo", halo ? 1f : 0f);
                        material.SetFloat("_DstBlend", (float)(halo ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
                    }
                    else
                    {
                        material.shader = shader;
                        material.SetColor("_BaseColor", Hex(entry.color));
                        material.SetColor("_ShadeColor", Hex(entry.shade));
                        material.SetColor("_EmissionColor", Hex(entry.emission));
                        material.SetColor("_RimColor", string.IsNullOrEmpty(entry.rim) ? aura * 0.45f : Hex(entry.rim));
                        material.SetColor("_GlossColor", string.IsNullOrEmpty(entry.gloss) ? Color.black : Hex(entry.gloss));
                        material.SetTexture("_BaseMap", string.IsNullOrEmpty(entry.texture)
                            ? null
                            : AssetDatabase.LoadAssetAtPath<Texture2D>($"{ModelFolder}/{entry.texture}"));
                        material.SetFloat("_VertexShade", detailed ? 1f : 0f);
                        material.SetFloat("_SmoothOutline", detailed ? 1f : 0f);
                        // Peças miúdas do rosto ficam sem contorno para não virarem manchas.
                        bool small = entry.name == "olho" || entry.name == "iris" || entry.name == "boca" ||
                                     entry.name == "sobrancelha";
                        float width = entry.outline > 0f ? entry.outline : entry.outline < 0f || small ? 0f : 0.007f;
                        material.SetFloat("_OutlineWidth", width);
                    }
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
            // Os estados de todo personagem e, depois, as animações próprias dele (ex.: "Wave" do Bonk).
            IEnumerable<string> names = States.Concat(clips.Select(c => c.name).Where(n => !States.Contains(n)).Distinct());
            foreach (string name in names)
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
