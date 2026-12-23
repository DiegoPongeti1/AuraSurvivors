using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AuraSurvivors.Combat;
using AuraSurvivors.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace AuraSurvivors.EditorTools
{
    /// <summary>Cria materiais e prefabs dos inimigos e define os atributos de cada um.</summary>
    public static class EnemyBuilder
    {
        private const string ModelFolder = "Assets/Models/Enemies";
        private const string MaterialFolder = "Assets/Materials/Enemies";
        private const string PrefabFolder = "Assets/Prefabs/Enemies";

        [Serializable] private class Entry { public string name, color, shade, emission; }
        [Serializable] private class Palette { public Entry[] materials; }

        // Os diabretes do gelo são os do vulcão com outras cores: material do modelo -> material novo.
        private static readonly Dictionary<string, string> Frozen = new Dictionary<string, string>
        {
            { "cinza", "gelido" }, { "chifre", "gelido_chifre" }, { "carapaca", "gelido_carapaca" }, { "brasa", "gelido_brasa" }
        };

        private static readonly Color Ember = new Color(1f, 0.45f, 0.15f), Snow = new Color(0.85f, 0.95f, 1f),
            IceBlue = new Color(0.45f, 0.85f, 1f);

        /// <summary>
        /// Inimigos do mapa. O primeiro é o soldado raso (faz os cercos e o reforço do chefe), o
        /// segundo o corredor; o último é o chefe. Números do modo Médio, no início da partida.
        /// </summary>
        public static EnemyType[] Build(bool snow)
        {
            Directory.CreateDirectory(MaterialFolder);
            Directory.CreateDirectory(PrefabFolder);
            AssetDatabase.Refresh();

            EnemyType[] roster = snow
                ? new[]
                {
                    new EnemyType { name = "Gelido", health = 17f, speed = 3.0f, damage = 6f, radius = 0.38f, height = 1.3f, experience = 1, weight = 1f, spark = IceBlue, cold = true },
                    new EnemyType { name = "RastejanteGelido", attack = EnemyAttack.Leap, health = 13f, speed = 4.1f, damage = 7f, radius = 0.46f, height = 0.8f, experience = 2, firstAppears = 40f, weight = 0.42f, limit = 45, spark = IceBlue, cold = true },
                    new EnemyType { name = "Espreitador", attack = EnemyAttack.Shoot, health = 34f, speed = 3.1f, damage = 8f, radius = 0.42f, height = 2.2f, experience = 4, firstAppears = 70f, weight = 0.15f, limit = 7, spark = Snow, cold = true },
                    new EnemyType { name = "Bruto", attack = EnemyAttack.Slam, health = 190f, speed = 2.1f, damage = 20f, radius = 0.85f, height = 2.7f, experience = 12, firstAppears = 110f, weight = 0.055f, limit = 8, spark = Snow, cold = true },
                    new EnemyType { name = "DemonioDeGelo", title = "DEMÔNIO DE GELO", attack = EnemyAttack.Boss, health = 2600f, speed = 2.7f, damage = 18f, radius = 1.35f, height = 4.6f, scale = 1.12f, experience = 72, firstAppears = 1e9f, weight = 0f, spark = IceBlue, cold = true },
                }
                : new[]
                {
                    new EnemyType { name = "Cinzento", health = 17f, speed = 3.0f, damage = 6f, radius = 0.38f, height = 1.3f, experience = 1, weight = 1f, spark = Ember },
                    new EnemyType { name = "Rastejante", attack = EnemyAttack.Leap, health = 12f, speed = 4.2f, damage = 7f, radius = 0.46f, height = 0.8f, experience = 2, firstAppears = 40f, weight = 0.42f, limit = 45, spark = Ember },
                    new EnemyType { name = "Cuspidor", attack = EnemyAttack.Lob, health = 38f, speed = 2.8f, damage = 12f, radius = 0.52f, height = 1.35f, experience = 4, firstAppears = 70f, weight = 0.15f, limit = 9, spark = Ember },
                    new EnemyType { name = "Golem", attack = EnemyAttack.Slam, health = 180f, speed = 2.1f, damage = 20f, radius = 0.85f, height = 2.4f, experience = 12, firstAppears = 110f, weight = 0.055f, limit = 8, spark = Ember },
                    new EnemyType { name = "Colosso", title = "COLOSSO DE BASALTO", attack = EnemyAttack.Boss, health = 2800f, speed = 2.5f, damage = 19f, radius = 1.5f, height = 4.4f, scale = 1.15f, experience = 72, firstAppears = 1e9f, weight = 0f, spark = Ember },
                };
            foreach (EnemyType type in roster)
            {
                bool recolored = type.name == "Gelido" || type.name == "RastejanteGelido";
                string model = type.name == "Gelido" ? "Cinzento" : type.name == "RastejanteGelido" ? "Rastejante" : type.name;
                bool large = type.attack == EnemyAttack.Slam || type.Boss;
                type.prefab = Prefab(type.name, model, recolored ? Frozen : null, large);
            }
            return roster;
        }

        /// <summary>
        /// Refaz os inimigos e materiais de combate nas cenas que já existem, sem gerar o cenário de novo.
        /// </summary>
        [MenuItem("Aura Survivors/Atualizar inimigos nos mapas")]
        public static void Refresh()
        {
            foreach (string path in new[] { MapBuilder.ScenePath, NatalMapBuilder.ScenePath })
            {
                Scene scene = EditorSceneManager.OpenScene(path);
                var session = new SerializedObject(Object.FindFirstObjectByType<GameSession>());
                Write(session.FindProperty("combatAssets.enemies"), Build(path == NatalMapBuilder.ScenePath));
                session.ApplyModifiedPropertiesWithoutUndo();
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                Debug.Log("INIMIGOS atualizados em " + path);
            }
            AssetDatabase.SaveAssets();
        }

        private static void Write(SerializedProperty list, EnemyType[] types)
        {
            list.arraySize = types.Length;
            for (int i = 0; i < types.Length; i++)
            {
                SerializedProperty item = list.GetArrayElementAtIndex(i);
                foreach (System.Reflection.FieldInfo field in typeof(EnemyType).GetFields())
                {
                    SerializedProperty property = item.FindPropertyRelative(field.Name);
                    object value = field.GetValue(types[i]);
                    if (value is float number) property.floatValue = number;
                    else if (value is int whole) property.intValue = whole;
                    else if (value is bool flag) property.boolValue = flag;
                    else if (value is Color color) property.colorValue = color;
                    else if (value is Enum option) property.intValue = Convert.ToInt32(option);
                    else if (value is GameObject prefab) property.objectReferenceValue = prefab;
                    else property.stringValue = (string)value ?? "";
                }
            }
        }

        private static bool Cold(string material) =>
            material.StartsWith("gel") || material.StartsWith("neve") || material.StartsWith("cachecol") || material == "madeira" ||
            material == "balde" || material == "galhada" || material == "cartola" || material == "metal";

        private static Color Hex(string html) =>
            ColorUtility.TryParseHtmlString(html, out Color color) ? color : Color.magenta;

        private static GameObject Prefab(string name, string model, Dictionary<string, string> swap, bool large)
        {
            var palette = JsonUtility.FromJson<Palette>(File.ReadAllText($"{ModelFolder}/inimigos.materiais.json"));
            var source = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelFolder}/{model}.fbx");
            if (source == null) throw new InvalidOperationException("Inimigo não encontrado: " + name);
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/Toon.shader");

            GameObject instance = Object.Instantiate(source);
            instance.name = name;
            try
            {
                if (instance.transform.Find("Corpo") == null)
                    throw new InvalidOperationException(name + ": peça 'Corpo' ausente");
                foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>())
                {
                    // Os pequenos têm só a mancha no chão (EnemyShadows); sombra de verdade é para os grandes.
                    renderer.shadowCastingMode = large ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    renderer.sharedMaterials = renderer.sharedMaterials.Select(slot =>
                    {
                        string wanted = swap != null && swap.TryGetValue(slot.name, out string other) ? other : slot.name;
                        Entry entry = palette.materials.First(m => m.name == wanted);
                        string path = $"{MaterialFolder}/{entry.name}.mat";
                        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                        if (material == null)
                        {
                            material = new Material(shader);
                            AssetDatabase.CreateAsset(material, path);
                        }
                        material.SetColor("_BaseColor", Hex(entry.color));
                        material.SetColor("_ShadeColor", Hex(entry.shade));
                        // Olhos e brasas passam do branco: é o que o bloom faz brilhar.
                        material.SetColor("_EmissionColor", Hex(entry.emission) * (entry.name.StartsWith("gelo") ? 1f : 1.9f));
                        material.SetColor("_RimColor", Cold(entry.name) ? new Color(0.10f, 0.20f, 0.34f) : new Color(0.35f, 0.14f, 0.05f));
                        material.SetFloat("_SeeThrough", 1f);
                        bool eye = entry.name.StartsWith("olho") || entry.name == "nucleo";
                        material.SetFloat("_OutlineWidth", eye ? 0f : large ? 0.02f : 0.012f);
                        EditorUtility.SetDirty(material);
                        return material;
                    }).ToArray();
                }
                return PrefabUtility.SaveAsPrefabAsset(instance, $"{PrefabFolder}/{name}.prefab");
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }
    }
}
