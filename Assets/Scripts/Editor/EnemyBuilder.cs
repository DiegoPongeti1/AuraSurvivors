using System;
using System.IO;
using System.Linq;
using AuraSurvivors.Combat;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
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

        public static EnemyType[] Build()
        {
            Directory.CreateDirectory(MaterialFolder);
            Directory.CreateDirectory(PrefabFolder);
            AssetDatabase.Refresh();

            return new[]
            {
                new EnemyType { name = "Cinzento", health = 18f, speed = 3.1f, damage = 8f, radius = 0.38f, height = 1.3f, experience = 1, weight = 1f },
                new EnemyType { name = "Rastejante", health = 12f, speed = 4.6f, damage = 6f, radius = 0.46f, height = 0.8f, experience = 2, firstAppears = 35f, weight = 0.55f },
                new EnemyType { name = "Golem", health = 170f, speed = 2f, damage = 20f, radius = 0.85f, height = 2.4f, experience = 12, firstAppears = 80f, weight = 0.06f },
            }.Select(type =>
            {
                type.prefab = Prefab(type.name);
                return type;
            }).ToArray();
        }

        private static Color Hex(string html) =>
            ColorUtility.TryParseHtmlString(html, out Color color) ? color : Color.magenta;

        private static GameObject Prefab(string name)
        {
            var palette = JsonUtility.FromJson<Palette>(File.ReadAllText($"{ModelFolder}/inimigos.materiais.json"));
            var source = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelFolder}/{name}.fbx");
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
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.sharedMaterials = renderer.sharedMaterials.Select(slot =>
                    {
                        Entry entry = palette.materials.First(m => m.name == slot.name);
                        string path = $"{MaterialFolder}/{entry.name}.mat";
                        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                        if (material == null)
                        {
                            material = new Material(shader);
                            AssetDatabase.CreateAsset(material, path);
                        }
                        material.SetColor("_BaseColor", Hex(entry.color));
                        material.SetColor("_ShadeColor", Hex(entry.shade));
                        material.SetColor("_EmissionColor", Hex(entry.emission));
                        material.SetColor("_RimColor", new Color(0.35f, 0.14f, 0.05f));
                        material.SetFloat("_OutlineWidth", entry.name == "olho" ? 0f : 0.012f);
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
