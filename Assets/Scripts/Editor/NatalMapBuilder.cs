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
using Object = UnityEngine.Object;
using Random = System.Random;

namespace AuraSurvivors.EditorTools
{
    /// <summary>
    /// Monta o mapa de Natal "Vale das Neves", seguindo Referencias/mapa.png: um lago congelado em cruz com a
    /// ilha das runas no meio, o navio preso no gelo, pontes nos canais, o castelo de gelo (noroeste), a caverna
    /// de cristal (nordeste), a vila (sudoeste), as fontes termais (sudeste) e a praça das luzes (leste).
    /// As peças vêm de Tools/blender/criar_natal.py. Usa sempre a mesma semente.
    /// </summary>
    public static class NatalMapBuilder
    {
        public const string ModelFolder = "Assets/Models/Natal";
        public const string ScenePath = "Assets/Scenes/ValeDasNeves.unity";
        private const string MaterialFolder = "Assets/Materials/Natal";
        private const string MapFolder = "Assets/Models/Maps";

        private const float ArenaRadius = ArenaGround.Radius + 1f;
        private const float HalfSize = 210f;
        private const int Cells = 320;
        private const float Land = 2.4f;        // altura da terra firme
        private const float IslandLevel = 0.5f; // a ilha das runas
        private const float IceBed = -0.03f;    // chão logo abaixo do gelo (o gelo fica em 0)

        [Serializable]
        private class Entry
        {
            public string name, color, shade, emission, rim;
            public float gloss, wind, pulse;
            public bool twoSided;
        }

        [Serializable] private class Palette { public Entry[] materials; }

        private static Dictionary<string, Material> _materials;

        // ------------------------------------------------------------ os lugares do mapa

        private sealed class Area
        {
            public readonly string Name;
            public readonly Vector2 Center;
            public readonly float Radius;

            public Area(string name, float x, float z, float radius)
            {
                Name = name;
                Center = new Vector2(x, z);
                Radius = radius;
            }

            public float Distance(float x, float z) => Vector2.Distance(new Vector2(x, z), Center);
        }

        private static readonly Area Circle = new Area("CÍRCULO DAS RUNAS", 0f, 0f, 15f);
        private static readonly Area Ship = new Area("LAGO CONGELADO", -21f, -16f, 12f);
        private static readonly Area Castle = new Area("RUÍNAS DO CASTELO DE GELO", -62f, 54f, 22f);
        private static readonly Area Cave = new Area("CAVERNA DE CRISTAL", 63f, 56f, 20f);
        private static readonly Area Village = new Area("VILA DO PINHEIRO", -60f, -50f, 23f);
        private static readonly Area Springs = new Area("FONTES TERMAIS", 60f, -52f, 20f);
        private static readonly Area Plaza = new Area("PRAÇA DAS LUZES", 78f, 2f, 14f);
        private static readonly Area[] Areas = { Circle, Ship, Castle, Cave, Village, Springs, Plaza };
        private static readonly Area[] Towns = { Castle, Cave, Village, Springs, Plaza };

        // As pontes cruzam os três canais do lago; a posição exata acompanha a curva do canal.
        private static readonly Vector2 NorthBridge = new Vector2(0f, 50f);
        private static readonly Vector2 SouthBridge = new Vector2(0f, -52f);
        private static readonly Vector2 WestBridge = new Vector2(-62f, 0f);
        private static readonly Vector2[] Bridges = { NorthBridge, SouthBridge, WestBridge };

        // Trilhas de neve pisada: um anel que liga os lugares, passando pelas pontes.
        private static readonly Vector2[][] Roads =
        {
            new[] { new Vector2(-60f, -50f), new Vector2(-61f, -30f), new Vector2(-62f, -9f) },
            new[] { new Vector2(-62f, 9f), new Vector2(-63f, 30f), new Vector2(-62f, 54f) },
            new[] { new Vector2(-62f, 54f), new Vector2(-40f, 55f), new Vector2(-10f, 50f) },
            new[] { new Vector2(10f, 50f), new Vector2(40f, 55f), new Vector2(63f, 56f) },
            new[] { new Vector2(63f, 56f), new Vector2(76f, 30f), new Vector2(78f, 2f), new Vector2(75f, -28f), new Vector2(60f, -52f) },
            new[] { new Vector2(60f, -52f), new Vector2(36f, -55f), new Vector2(10f, -52f) },
            new[] { new Vector2(-10f, -52f), new Vector2(-36f, -54f), new Vector2(-60f, -50f) },
        };

        [MenuItem("Aura Survivors/Gerar mapa de Natal")]
        public static void Build()
        {
            Directory.CreateDirectory(MaterialFolder);
            Directory.CreateDirectory(MapFolder);
            AssetDatabase.Refresh();
            PrepareModels();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            _materials = BuildMaterials();

            var world = new GameObject("Mapa").transform;
            world.gameObject.AddComponent<MapRegions>().Configure(Areas
                .Select(a => new MapRegions.Region { name = a.Name, center = a.Center, radius = a.Radius }).ToArray(),
                "VALE DAS NEVES");
            BuildTerrain(world);
            BuildIce(world);
            BuildBoundary(world);
            Physics.SyncTransforms();

            var random = new Random(25);
            var parent = new GameObject("Solidos").transform;
            parent.SetParent(world, false);
            var planter = new Planter(new GameObject("Decoracao").transform);
            planter.Root.SetParent(world, false);
            var taken = new List<Vector3>();

            Transform Group(string name)
            {
                var group = new GameObject(name).transform;
                group.SetParent(parent, false);
                return group;
            }

            BuildCircle(Group("CirculoDasRunas"), taken);
            BuildLake(Group("Lago"), planter, random, taken);
            BuildBridges(Group("Pontes"), taken);
            BuildCastle(Group("Castelo"), random, taken);
            BuildCave(Group("Caverna"), random, taken);
            BuildVillage(Group("Vila"), planter, random, taken);
            BuildSprings(Group("FontesTermais"), random, taken);
            BuildPlaza(Group("PracaDasLuzes"), random, taken);
            BuildShores(Group("Margens"), random, taken);
            BuildRoads(Group("Trilhas"), taken);
            BuildOpenField(Group("Campo"), random, taken);
            BuildForest(planter, random, taken);
            BuildDecoration(planter, random);
            planter.Root.gameObject.AddComponent<VegetationField>().Configure(planter.Models.ToArray(), planter.Plants.ToArray());

            BuildAtmosphere(world);
            var rock = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Environment/rocha_escura.mat");
            MapBuilder.BuildSession(OnGround(0f, -3f, 0.2f), rock != null ? rock : _materials["pedra"], true);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"MAPA DE NATAL gerado: {planter.Plants.Count} enfeites e plantas, {taken.Count} peças");
        }

        /// <summary>As peças precisam ser legíveis (a decoração é unida em poucas malhas) e não têm animação.</summary>
        private static void PrepareModels()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { ModelFolder }))
            {
                var importer = (ModelImporter)AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid));
                if (importer.isReadable && importer.animationType == ModelImporterAnimationType.None) continue;
                importer.isReadable = true;
                importer.animationType = ModelImporterAnimationType.None;
                importer.importAnimation = false;
                importer.SaveAndReimport();
            }
        }

        // ------------------------------------------------------------ terreno

        private static float Smooth(float from, float to, float value) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, value));

        private static float Noise(float x, float z, float scale, float seed) =>
            Mathf.PerlinNoise(x * scale + seed, z * scale + seed * 1.7f) - 0.5f;

        private static float Flatten(float height, float x, float z, Area area, float inner, float outer, float level) =>
            Mathf.Lerp(level, height, Smooth(inner, outer, area.Distance(x, z)));

        /// <summary>Um canal do lago: positivo dentro dele, em metros até a margem.</summary>
        private static float Arm(float along, float across, float seed)
        {
            if (along < 0f) return -999f;
            float half = 5.5f + 1.5f * Noise(along, seed, 0.06f, seed);
            return half - Mathf.Abs(across + 3f * Noise(along, seed, 0.025f, seed + 1f));
        }

        /// <summary>Positivo dentro do lago congelado (metros até a margem), negativo em terra.</summary>
        private static float LakeValue(float x, float z)
        {
            float r = Mathf.Sqrt(x * x + z * z);
            float value = 34f * (1f + 0.3f * Noise(x, z, 0.045f, 3f)) - r;
            value = Mathf.Max(value, Arm(z, x, 11f));   // canal norte
            value = Mathf.Max(value, Arm(-z, x, 23f));  // canal sul
            value = Mathf.Max(value, Arm(-x, z, 37f));  // canal oeste
            // A ilha do círculo das runas.
            return Mathf.Min(value, r - (15.5f + 1.4f * Noise(x, z, 0.12f, 5f)));
        }

        /// <summary>Largura da encosta da margem: curta (barranco) junto das pontes e da ilha.</summary>
        private static float BankWidth(float x, float z)
        {
            var point = new Vector2(x, z);
            float near = Bridges.Min(b => Vector2.Distance(point, b));
            float bank = Mathf.Lerp(1.4f, 6.5f, Smooth(9f, 18f, near));
            return Mathf.Lerp(2.6f, bank, Smooth(17f, 24f, point.magnitude));
        }

        private static float LakeMask(float x, float z) => Smooth(-BankWidth(x, z), 0.25f, LakeValue(x, z));

        public static float Height(float x, float z)
        {
            float r = Mathf.Sqrt(x * x + z * z);
            float land = Land + 1.2f * Noise(x, z, 0.03f, 11f) + 0.45f * Noise(x, z, 0.09f, 17f);
            land = Flatten(land, x, z, Village, 17f, 27f, Land);
            land = Flatten(land, x, z, Castle, 18f, 28f, Land + 0.3f);
            land = Flatten(land, x, z, Cave, 11f, 19f, Land + 0.2f);
            land = Flatten(land, x, z, Springs, 13f, 21f, Land - 0.2f);
            land = Flatten(land, x, z, Plaza, 10f, 17f, Land);
            foreach (Vector2 bridge in Bridges)
                land = Mathf.Lerp(Land, land, Smooth(11f, 20f, Vector2.Distance(new Vector2(x, z), bridge)));

            float island = IslandLevel + 0.25f * Noise(x, z, 0.1f, 2f) * Smooth(9.5f, 13f, r);
            land = Mathf.Lerp(island, land, Smooth(16f, 26f, r));

            float height = Mathf.Lerp(land, IceBed, LakeMask(x, z));

            // Serra em volta da arena, com os canais subindo para dentro dela.
            float rim = Smooth(ArenaRadius - 1f, ArenaRadius + 36f, r);
            return height + rim * (9f + 16f * Mathf.PerlinNoise(x * 0.025f + 40f, z * 0.025f + 40f));
        }

        private static float PathDistance(float x, float z)
        {
            var point = new Vector2(
                x + (Mathf.PerlinNoise(x * 0.05f + 5f, z * 0.05f + 1f) - 0.5f) * 7f,
                z + (Mathf.PerlinNoise(x * 0.05f + 11f, z * 0.05f + 8f) - 0.5f) * 7f);
            float best = float.MaxValue;
            foreach (Vector2[] road in Roads)
                for (int i = 0; i + 1 < road.Length; i++)
                {
                    Vector2 a = road[i], b = road[i + 1];
                    float t = Mathf.Clamp01(Vector2.Dot(point - a, b - a) / (b - a).sqrMagnitude);
                    best = Mathf.Min(best, Vector2.Distance(point, a + (b - a) * t));
                }
            return best;
        }

        private static Color GroundColor(float x, float z, float height)
        {
            float grain = Mathf.PerlinNoise(x * 0.13f + 3f, z * 0.13f + 9f);
            Color color = Color.Lerp(new Color(0.95f, 0.97f, 1f), new Color(0.83f, 0.89f, 0.98f),
                Smooth(0.3f, 0.75f, Mathf.PerlinNoise(x * 0.06f + 1f, z * 0.06f + 4f)));

            void Tint(Area area, Color with, float inner, float outer) => color = Color.Lerp(with, color,
                Smooth(inner, outer, area.Distance(x, z) + (grain - 0.5f) * 7f));

            Tint(Village, new Color(0.76f, 0.70f, 0.66f), 9f, 17f);
            Tint(Castle, new Color(0.70f, 0.75f, 0.84f), 12f, 18f);
            Tint(Springs, new Color(0.47f, 0.51f, 0.56f), 8f, 16f);
            Tint(Cave, new Color(0.72f, 0.86f, 0.99f), 8f, 16f);
            Tint(Plaza, new Color(0.90f, 0.87f, 0.93f), 6f, 12f);

            // Anel de lajes em volta do círculo das runas.
            float ring = Mathf.Abs(Circle.Distance(x, z) - 10f);
            color = Color.Lerp(new Color(0.70f, 0.74f, 0.82f), color, Smooth(1.2f, 2.6f, ring + (grain - 0.5f) * 1.5f));

            // Trilhas de neve pisada, com terra aparecendo aqui e ali.
            Color trodden = Color.Lerp(new Color(0.74f, 0.75f, 0.82f), new Color(0.58f, 0.50f, 0.46f),
                Smooth(0.42f, 0.72f, Mathf.PerlinNoise(x * 0.3f, z * 0.3f)));
            color = Color.Lerp(trodden, color, Smooth(1.2f, 3.0f, PathDistance(x, z) + (grain - 0.5f) * 1.6f));

            // Encosta azulada nas margens e fundo escuro debaixo do gelo.
            float lake = LakeValue(x, z);
            color = Color.Lerp(color, new Color(0.76f, 0.85f, 0.97f), Smooth(-7f, -1f, lake) * (1f - Smooth(-0.5f, 0.5f, lake)));
            color = Color.Lerp(color, new Color(0.30f, 0.45f, 0.60f), Smooth(-0.3f, 0.6f, lake));

            // Serra: rocha nas encostas, neve no alto.
            float rock = Smooth(5f, 10f, height) * (1f - Smooth(17f, 22f, height + grain * 4f));
            color = Color.Lerp(color, new Color(0.50f, 0.56f, 0.68f),
                rock * Smooth(0.38f, 0.62f, Mathf.PerlinNoise(x * 0.08f + 7f, z * 0.08f)));
            return color * (0.95f + 0.08f * Mathf.PerlinNoise(x * 0.45f, z * 0.45f));
        }

        private static void BuildTerrain(Transform world)
        {
            int side = Cells + 1;
            var vertices = new Vector3[side * side];
            var colors = new Color[side * side];
            for (int z = 0; z < side; z++)
                for (int x = 0; x < side; x++)
                {
                    float wx = Mathf.Lerp(-HalfSize, HalfSize, (float)x / Cells);
                    float wz = Mathf.Lerp(-HalfSize, HalfSize, (float)z / Cells);
                    float h = Height(wx, wz);
                    int i = z * side + x;
                    vertices[i] = new Vector3(wx, h, wz);
                    colors[i] = GroundColor(wx, wz, h).linear;
                }

            var triangles = new int[Cells * Cells * 6];
            int t = 0;
            for (int z = 0; z < Cells; z++)
                for (int x = 0; x < Cells; x++)
                {
                    int i = z * side + x;
                    triangles[t++] = i; triangles[t++] = i + side; triangles[t++] = i + side + 1;
                    triangles[t++] = i; triangles[t++] = i + side + 1; triangles[t++] = i + 1;
                }

            var mesh = new Mesh { name = "Terreno", indexFormat = IndexFormat.UInt32 };
            mesh.vertices = vertices;
            mesh.colors = colors;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            MapBuilder.SaveAsset(mesh, $"{MapFolder}/ValeDasNeves_Terreno.asset");

            Material ground = ShaderMaterial("chao_neve", "Snow");
            ground.SetColor("_BaseColor", Color.white);
            ground.SetColor("_ShadeColor", new Color(0.58f, 0.66f, 0.90f));
            ground.SetColor("_SkyColor", new Color(0.80f, 0.88f, 1f));
            ground.SetColor("_RockColor", new Color(0.38f, 0.42f, 0.54f));
            ground.SetColor("_RockLight", new Color(0.60f, 0.64f, 0.75f));
            ground.SetFloat("_Relief", 1f);
            ground.SetFloat("_Sparkle", 1.3f);
            ground.SetVector("_WindDir", new Vector4(0.8f, 0f, 0.6f, 0f));

            var terrain = new GameObject("Terreno", typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider));
            terrain.transform.SetParent(world, false);
            terrain.GetComponent<MeshFilter>().sharedMesh = mesh;
            terrain.GetComponent<MeshRenderer>().sharedMaterial = ground;
            terrain.GetComponent<MeshCollider>().sharedMesh = mesh;
            GameObjectUtility.SetStaticEditorFlags(terrain, StaticEditorFlags.BatchingStatic);
        }

        /// <summary>A placa de gelo do lago: só visual, o chão de verdade fica 3 cm abaixo.</summary>
        private static void BuildIce(Transform world)
        {
            const float step = 1f;
            const float reach = 132f;
            int count = Mathf.CeilToInt(reach * 2f / step);
            int side = count + 1;
            var vertices = new Vector3[side * side];
            var below = new bool[side * side];
            for (int z = 0; z < side; z++)
                for (int x = 0; x < side; x++)
                {
                    float wx = -reach + x * step, wz = -reach + z * step;
                    vertices[z * side + x] = new Vector3(wx, 0f, wz);
                    below[z * side + x] = Height(wx, wz) < -0.005f;
                }

            var triangles = new List<int>();
            for (int z = 0; z < count; z++)
                for (int x = 0; x < count; x++)
                {
                    int i = z * side + x;
                    if (!(below[i] || below[i + 1] || below[i + side] || below[i + side + 1])) continue;
                    triangles.AddRange(new[] { i, i + side, i + side + 1, i, i + side + 1, i + 1 });
                }

            var mesh = new Mesh { name = "Gelo", indexFormat = IndexFormat.UInt32 };
            mesh.vertices = vertices;
            mesh.triangles = triangles.ToArray();
            var normals = new Vector3[vertices.Length];
            for (int i = 0; i < normals.Length; i++) normals[i] = Vector3.up;
            mesh.normals = normals;
            mesh.RecalculateBounds();
            MapBuilder.SaveAsset(mesh, $"{MapFolder}/ValeDasNeves_Gelo.asset");

            Material ice = ShaderMaterial("gelo_lago", "Ice");
            ice.SetColor("_Light", new Color(0.74f, 0.91f, 0.98f));
            ice.SetColor("_Deep", new Color(0.18f, 0.46f, 0.70f));
            ice.SetColor("_Crack", new Color(0.94f, 0.98f, 1f));
            ice.SetColor("_Sky", new Color(0.80f, 0.88f, 1f));
            ice.SetFloat("_Scale", 7f);

            var lake = new GameObject("Gelo", typeof(MeshFilter), typeof(MeshRenderer));
            lake.transform.SetParent(world, false);
            lake.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = lake.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = ice;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            GameObjectUtility.SetStaticEditorFlags(lake, StaticEditorFlags.BatchingStatic);
        }

        /// <summary>Paredes invisíveis em círculo: ninguém sai da arena.</summary>
        private static void BuildBoundary(Transform world)
        {
            var parent = new GameObject("Limite").transform;
            parent.SetParent(world, false);
            const int count = 120;
            float width = 2f * Mathf.PI * ArenaRadius / count * 1.15f;
            for (int i = 0; i < count; i++)
            {
                var wall = new GameObject("Parede").AddComponent<BoxCollider>();
                wall.transform.SetParent(parent, false);
                wall.transform.rotation = Quaternion.Euler(0f, 360f * i / count, 0f);
                wall.transform.position = wall.transform.forward * (ArenaRadius + 1f);
                wall.size = new Vector3(width, 50f, 2f);
                wall.center = new Vector3(0f, 14f, 0f);
                wall.gameObject.layer = 2; // Ignore Raycast: a câmera atravessa
            }
        }

        // ------------------------------------------------------------ materiais

        private static Material ShaderMaterial(string name, string shader)
        {
            string path = $"{MaterialFolder}/{name}.mat";
            Shader source = AssetDatabase.LoadAssetAtPath<Shader>($"Assets/Shaders/{shader}.shader");
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(source);
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = source;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Color Hex(string html) =>
            !string.IsNullOrEmpty(html) && ColorUtility.TryParseHtmlString(html, out Color color) ? color : Color.black;

        /// <summary>Textura procedural de cada material: 1 pedra, 2 madeira, 3 neve, 4 gelo.</summary>
        private static (float kind, float strength) DetailOf(string name)
        {
            switch (name)
            {
                case "pedra": case "pedra_piso": case "pedra_runa": case "pedra_castelo": return (1f, 1f);
                case "pedra_caverna": return (1f, 0.8f);
                case "tora": case "madeira": case "madeira_escura": case "madeira_clara": case "telhado":
                case "casca": case "casca_fria": case "galho_seco": return (2f, 1f);
                case "madeira_vermelha": return (2f, 0.45f);
                case "corte_tora": return (2f, 0.6f);
                case "neve": case "crosta": return (3f, 1f);
                case "gelo": case "gelo_bloco": case "gelo_penhasco": case "gelo_cascata": return (4f, 1f);
                case "cristal_gelo": case "cristal_gelo_claro": return (4f, 0.5f);
                default: return (0f, 0f);
            }
        }

        private static Dictionary<string, Material> BuildMaterials()
        {
            var palette = JsonUtility.FromJson<Palette>(File.ReadAllText($"{ModelFolder}/natal.materiais.json"));
            var result = new Dictionary<string, Material>();
            foreach (Entry entry in palette.materials)
            {
                Material material = ShaderMaterial(entry.name, "Festive");
                material.SetColor("_BaseColor", Hex(entry.color));
                material.SetColor("_ShadeColor", Hex(entry.shade));
                material.SetColor("_EmissionColor", Hex(entry.emission));
                material.SetColor("_RimColor", Hex(entry.rim));
                material.SetFloat("_Gloss", entry.gloss);
                material.SetFloat("_Wind", entry.wind);
                material.SetFloat("_Pulse", entry.pulse);
                material.SetFloat("_Cull", entry.twoSided ? 0f : 2f);
                material.SetFloat("_FogAmount", 1f);
                var (detail, strength) = DetailOf(entry.name);
                material.SetFloat("_Detail", detail);
                material.SetFloat("_DetailStrength", strength);
                result[entry.name] = material;
            }
            return result;
        }

        // ------------------------------------------------------------ peças

        private static GameObject Spawn(string model, Transform parent, Vector3 position, float yaw, float scale)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelFolder}/{model}.fbx");
            if (source == null) throw new InvalidOperationException("Peça não encontrada: " + model);
            GameObject instance = Object.Instantiate(source, parent);
            instance.name = model;
            instance.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f) * source.transform.rotation);
            instance.transform.localScale = source.transform.localScale * scale;
            foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>())
                renderer.sharedMaterials = renderer.sharedMaterials
                    .Select(m => _materials.TryGetValue(m.name, out Material found)
                        ? found : throw new InvalidOperationException($"{model}: material sem cor: {m.name}"))
                    .ToArray();
            return instance;
        }

        /// <summary>Peças miúdas e repetidas: guardadas como posições e unidas quando o mapa carrega.</summary>
        private sealed class Planter
        {
            public readonly Transform Root;
            public readonly List<VegetationField.Model> Models = new List<VegetationField.Model>();
            public readonly List<VegetationField.Plant> Plants = new List<VegetationField.Plant>();
            private readonly Dictionary<string, int> _index = new Dictionary<string, int>();

            public Planter(Transform root) => Root = root;

            public void Add(string model, Vector3 position, float yaw, float scale, bool thinnable = false)
            {
                if (!_index.TryGetValue(model, out int index))
                {
                    GameObject template = Spawn(model, Root, Vector3.zero, 0f, 1f);
                    var filter = template.GetComponentInChildren<MeshFilter>();
                    index = Models.Count;
                    Models.Add(new VegetationField.Model
                    {
                        name = model,
                        mesh = filter.sharedMesh,
                        materials = filter.GetComponent<MeshRenderer>().sharedMaterials,
                        local = filter.transform.localToWorldMatrix,
                        thinnable = thinnable
                    });
                    _index[model] = index;
                    Object.DestroyImmediate(template);
                }
                Plants.Add(new VegetationField.Plant { position = position, yaw = yaw, scale = scale, model = index });
            }
        }

        private static float Range(Random random, float min, float max) => min + (max - min) * (float)random.NextDouble();

        private static Vector3 OnGround(float x, float z, float lift = 0f) => new Vector3(x, Height(x, z) + lift, z);

        private static Vector3 OnGround(Vector3 p, float lift = 0f) => OnGround(p.x, p.z, lift);

        /// <summary>Ângulo para a frente de uma peça (+Z) olhar de <paramref name="from"/> para <paramref name="to"/>.</summary>
        private static float Face(Vector3 from, Vector3 to) => Mathf.Atan2(to.x - from.x, to.z - from.z) * Mathf.Rad2Deg;

        /// <summary>Ponto no chão, dado em coordenadas locais de um lugar (direita, frente) girado em <paramref name="yaw"/>.</summary>
        private static Vector3 Local(Area area, float yaw, float right, float forward, float lift = 0f)
        {
            Vector3 p = new Vector3(area.Center.x, 0f, area.Center.y) +
                        Quaternion.Euler(0f, yaw, 0f) * new Vector3(right, 0f, forward);
            return OnGround(p, lift);
        }

        /// <summary>Sorteia um ponto num anel em volta de <paramref name="center"/>, longe dos já ocupados.</summary>
        private static bool Find(Random random, List<Vector3> taken, Vector2 center, float min, float max, float spacing,
            out Vector3 point, Func<float, float, bool> allowed = null)
        {
            for (int attempt = 0; attempt < 60; attempt++)
            {
                float angle = Range(random, 0f, Mathf.PI * 2f);
                float radius = Mathf.Sqrt(Range(random, min * min, max * max));
                float x = center.x + Mathf.Cos(angle) * radius, z = center.y + Mathf.Sin(angle) * radius;
                if (allowed != null && !allowed(x, z)) continue;
                Vector3 candidate = OnGround(x, z);
                if (taken.All(p => new Vector2(p.x - candidate.x, p.z - candidate.z).sqrMagnitude > spacing * spacing))
                {
                    taken.Add(candidate);
                    point = candidate;
                    return true;
                }
            }
            point = Vector3.zero;
            return false;
        }

        private static void Static(GameObject root)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>())
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
        }

        private static GameObject Prop(Transform parent, string model, Vector3 position, float yaw, float scale,
            List<Vector3> taken = null)
        {
            GameObject prop = Spawn(model, parent, position, yaw, scale);
            Static(prop);
            taken?.Add(position);
            return prop;
        }

        /// <summary>Cilindro sólido: o jogador bate nele e a horda contorna.</summary>
        private static void Block(Transform parent, Vector3 position, float radius, float height,
            string name = "Obstaculo_Peca")
        {
            var block = new GameObject(name).AddComponent<CapsuleCollider>();
            block.transform.SetParent(parent, false);
            block.transform.position = position;
            block.radius = radius;
            block.height = Mathf.Max(height, radius * 2f);
            block.center = new Vector3(0f, block.height * 0.5f - 0.2f, 0f);
        }

        /// <summary>Fileira de cilindros de <paramref name="a"/> a <paramref name="b"/>: muros, cercas, paredes.</summary>
        private static void Wall(Transform parent, Vector3 a, Vector3 b, float radius, float height, string name = "Obstaculo_Muro")
        {
            int count = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(a, b) / (radius * 1.5f)));
            for (int i = 0; i <= count; i++)
                Block(parent, OnGround(Vector3.Lerp(a, b, (float)i / count)), radius, height, name);
        }

        /// <summary>Contorno sólido de um retângulo (casas): centro, ângulo, largura (x) e fundo (z).</summary>
        private static void Footprint(Transform parent, Vector3 center, float yaw, float width, float depth, float height)
        {
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
            Vector3 Corner(float x, float z) => center + turn * new Vector3(x * width * 0.5f, 0f, z * depth * 0.5f);
            Vector3 a = Corner(-1f, -1f), b = Corner(1f, -1f), c = Corner(1f, 1f), d = Corner(-1f, 1f);
            Wall(parent, a, b, 0.7f, height, "Obstaculo_Casa");
            Wall(parent, b, c, 0.7f, height, "Obstaculo_Casa");
            Wall(parent, c, d, 0.7f, height, "Obstaculo_Casa");
            Wall(parent, d, a, 0.7f, height, "Obstaculo_Casa");
        }

        private static void Tree(Transform parent, string model, Vector3 position, float yaw, float scale, float radius,
            List<Vector3> taken = null)
        {
            Prop(parent, model, position, yaw, scale, taken);
            Block(parent, position, radius, 5f * scale, "Obstaculo_Arvore");
        }

        /// <summary>Pedra ou penhasco com colisor convexo (a horda também desvia).</summary>
        private static void Rock(Transform parent, string model, Vector3 position, float yaw, float scale,
            List<Vector3> taken = null)
        {
            GameObject rock = Prop(parent, model, position, yaw, scale, taken);
            foreach (MeshFilter filter in rock.GetComponentsInChildren<MeshFilter>())
            {
                var collider = filter.gameObject.AddComponent<MeshCollider>();
                collider.sharedMesh = filter.sharedMesh;
                collider.convex = true;
            }
        }

        /// <summary>Colisor com a forma exata (pontes e caverna): dá para andar em cima e por dentro.</summary>
        private static void Solid(GameObject piece)
        {
            foreach (MeshFilter filter in piece.GetComponentsInChildren<MeshFilter>())
                filter.gameObject.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
        }

        // ------------------------------------------------------------ ilha, lago e pontes

        private static void BuildCircle(Transform parent, List<Vector3> taken)
        {
            Vector3 center = OnGround(0f, 0f, -0.04f);
            Prop(parent, "PisoDasRunas", center, 0f, 1.15f, taken);
            for (int i = 0; i < 6; i++)
            {
                float angle = (30f + 60f * i) * Mathf.Deg2Rad;
                Vector3 p = OnGround(Mathf.Sin(angle) * 10.4f, Mathf.Cos(angle) * 10.4f, -0.1f);
                Prop(parent, i % 2 == 0 ? "PedraRuna" : "PedraRuna2", p, Face(p, center), 1.25f, taken);
                Block(parent, p, 0.75f, 3.6f, "Obstaculo_Runa");
            }
            // Braseiros azuis nas entradas norte e sul da ilha.
            foreach (float z in new[] { 12.6f, -12.6f })
            {
                Vector3 p = OnGround(3.2f, z);
                Prop(parent, "Braseiro", p, 0f, 1.1f, taken);
                Block(parent, p, 0.45f, 1.6f);
            }
        }

        private static void BuildLake(Transform parent, Planter planter, Random random, List<Vector3> taken)
        {
            // O navio preso no gelo, adernado, com o casco virado para a ilha.
            Vector3 ship = new Vector3(Ship.Center.x, 0f, Ship.Center.y);
            const float shipYaw = 32f, shipScale = 1.25f;
            Prop(parent, "NavioCongelado", ship, shipYaw, shipScale, taken);
            Vector3 along = Quaternion.Euler(0f, shipYaw, 0f) * Vector3.right;
            for (float t = -4.5f; t <= 4.51f; t += 1.5f)
                Block(parent, ship + along * (t * shipScale), 1.35f, 3f, "Obstaculo_Navio");

            // Pedras de travessia da ilha até a margem sudeste.
            var direction = new Vector2(0.68f, -0.73f).normalized;
            for (float r = 16.5f; r < 34f; r += 2.2f)
            {
                Vector2 q = direction * r + new Vector2(Range(random, -0.5f, 0.5f), Range(random, -0.5f, 0.5f));
                if (Height(q.x, q.y) > 0.2f) continue;
                planter.Add("PedraDeTravessia", new Vector3(q.x, 0.02f, q.y), Range(random, 0f, 360f), Range(random, 0.85f, 1.15f));
            }

            // Placas de gelo soltas pelo lago.
            int placed = 0;
            for (int attempt = 0; attempt < 600 && placed < 70; attempt++)
            {
                float x = Range(random, -100f, 100f), z = Range(random, -100f, 100f);
                if (LakeValue(x, z) < 1.5f || Height(x, z) > -0.01f || new Vector2(x, z).magnitude > ArenaRadius - 2f) continue;
                if (Vector2.Distance(new Vector2(x, z), Ship.Center) < 8f) continue;
                if (Bridges.Any(b => Vector2.Distance(new Vector2(x, z), b) < 10f)) continue;
                if (Mathf.Abs(Vector2.Angle(new Vector2(x, z), direction)) < 12f && new Vector2(x, z).magnitude < 36f) continue;
                planter.Add(random.NextDouble() < 0.5 ? "BlocoDeGelo" : "BlocoDeGelo2", new Vector3(x, 0.01f, z),
                    Range(random, 0f, 360f), Range(random, 0.7f, 1.6f), true);
                placed++;
            }
        }

        /// <summary>Meio do canal na altura da ponte: varre a travessia procurando as duas margens.</summary>
        private static Vector3 ChannelCenter(Vector2 approx, Vector2 across)
        {
            float first = float.NaN, last = float.NaN;
            for (float t = -24f; t <= 24f; t += 0.25f)
            {
                Vector2 p = approx + across * t;
                if (LakeValue(p.x, p.y) <= 0f) continue;
                if (float.IsNaN(first)) first = t;
                last = t;
            }
            Vector2 center = float.IsNaN(first) ? approx : approx + across * ((first + last) * 0.5f);
            return new Vector3(center.x, Land, center.y);
        }

        private static void BuildBridges(Transform parent, List<Vector3> taken)
        {
            // Ponte de pedra em arco no canal norte; as de madeira no sul e no oeste.
            Vector3 north = ChannelCenter(NorthBridge, Vector2.right);
            GameObject stone = Prop(parent, "PonteDePedra", north + Vector3.down * 0.05f, 0f, 1.8f, taken);
            Solid(stone);
            foreach (float side in new[] { -1f, 1f })
            {
                // Os pilares fora do arco ficam sólidos para quem anda no gelo; abaixo do tabuleiro.
                Wall(parent, north + new Vector3(side * 5.8f, 0f, 0f), north + new Vector3(side * 9f, 0f, 0f), 1.2f, 1.8f,
                    "Obstaculo_Ponte");
                Prop(parent, "Tocha", OnGround(north.x + side * 10.2f, north.z - 3.4f), 0f, 1f, taken);
                Prop(parent, "Tocha", OnGround(north.x + side * 10.2f, north.z + 3.4f), 0f, 1f, taken);
            }

            void Wooden(Vector3 center, float yaw)
            {
                GameObject bridge = Prop(parent, "PonteDeMadeira", center + Vector3.down * 0.04f, yaw, 1.9f, taken);
                Solid(bridge);
                Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
                for (int k = 0; k <= 4; k++)
                    foreach (float side in new[] { -1f, 1f })
                    {
                        Vector3 post = center + turn * new Vector3((-4f + 2f * k) * 1.9f, 0f, side * 1.35f * 1.9f);
                        if (Height(post.x, post.z) < Land - 0.8f)
                            Block(parent, new Vector3(post.x, Height(post.x, post.z), post.z), 0.35f, 1.6f, "Obstaculo_Ponte");
                    }
                foreach (float end in new[] { -1f, 1f })
                    foreach (float side in new[] { -1f, 1f })
                        Prop(parent, "Tocha", OnGround(center + turn * new Vector3(end * 9.2f, 0f, side * 3.4f)), 0f, 1f, taken);
            }

            Wooden(ChannelCenter(SouthBridge, Vector2.right), 0f);
            Wooden(ChannelCenter(WestBridge, Vector2.up), 90f);

            // Cachoeira congelada no fim do canal norte, já na serra.
            Vector3 fall = ChannelCenter(new Vector2(0f, 98f), Vector2.right);
            Prop(parent, "CascataCongelada", OnGround(fall.x, 101f, -0.3f), 180f, 1.7f);
            Prop(parent, "PenhascoDeGeloAlto", OnGround(fall.x - 8.5f, 101f), 20f, 1.4f);
            Prop(parent, "PenhascoDeGeloAlto", OnGround(fall.x + 8.5f, 102f), 200f, 1.5f);
        }

        // ------------------------------------------------------------ os lugares

        private static void BuildCastle(Transform parent, Random random, List<Vector3> taken)
        {
            Area area = Castle;
            float yaw = Face(new Vector3(area.Center.x, 0f, area.Center.y), Vector3.zero);
            const float s = 1.2f;
            Vector3 P(float right, float forward, float lift = 0f) => Local(area, yaw, right, forward, lift);

            // Portão virado para o lago, com as muralhas e as torres dos cantos.
            Vector3 gate = P(0f, 11f);
            Prop(parent, "PortaoDoCastelo", gate, yaw, s, taken);
            foreach (float side in new[] { -1f, 1f })
                Block(parent, P(side * 3.1f, 11f), 1.1f, 7f, "Obstaculo_Muro");

            void Segment(float right, float forward, float turn)
            {
                Vector3 c = P(right, forward);
                Prop(parent, "MuroDoCastelo", c, yaw + turn, s, taken);
                Vector3 half = Quaternion.Euler(0f, yaw + turn, 0f) * new Vector3(3.6f, 0f, 0f);
                Wall(parent, c - half, c + half, 0.75f, 5f);
            }

            foreach (float side in new[] { -1f, 1f })
            {
                Segment(side * 7.6f, 11f, 0f);
                Segment(side * 14.8f, 11f, 0f);
            }
            // Laterais: a da esquerda tem um vão desmoronado.
            Segment(19.5f, 5f, 90f);
            Segment(19.5f, -2.2f, 90f);
            Segment(19.5f, -9.4f, 90f);
            Segment(-19.5f, 5f, -90f);
            Segment(-19.5f, -9.4f, -90f);
            for (int i = 0; i < 4; i++)
                Rock(parent, "RochaNevada", P(-19.5f + Range(random, -1.5f, 1.5f), -2.2f + Range(random, -3f, 3f)),
                    Range(random, 0f, 360f), Range(random, 0.6f, 0.9f));
            // Fundo: a muralha resta em pedaços, com a escadaria subindo para o adarve.
            Segment(-14.8f, -12.5f, 180f);
            Segment(-7.6f, -12.5f, 180f);
            Segment(14.8f, -12.5f, 180f);
            Prop(parent, "EscadaDePedra", P(7.6f, -10.2f), yaw, 1.3f, taken); // no vão da direita: não tapa a árvore
            Block(parent, P(7.6f, -11.6f), 1.6f, 2f);

            foreach (var (right, forward, scale) in new[] { (19.5f, 11f, 1.25f), (-19.5f, 11f, 1.25f), (-19.5f, -12.5f, 1.15f) })
            {
                Vector3 c = P(right, forward);
                Prop(parent, "TorreDoCastelo", c, Range(random, 0f, 360f), scale, taken);
                Block(parent, c, 2.3f * scale, 8f, "Obstaculo_Torre");
            }

            // A árvore gelada no meio do pátio.
            Tree(parent, "ArvoreGelada", P(0f, -0.5f), yaw + 180f, 1.65f, 2.6f, taken);

            // Braseiros de fogo azul e cristais.
            foreach (var (right, forward) in new[] { (-5.6f, 13.6f), (5.6f, 13.6f), (-12f, 6f), (12f, 6f), (-12f, -8f), (12f, -8f) })
            {
                Vector3 c = P(right, forward);
                Prop(parent, "Braseiro", c, 0f, 1.15f, taken);
                Block(parent, c, 0.5f, 1.6f);
            }
            foreach (var (right, forward, scale) in new[] { (23f, 15f, 1.1f), (-23f, 14f, 1.2f), (-9f, -9.5f, 0.7f), (9f, -9f, 0.6f), (16f, -4f, 0.55f) })
            {
                Vector3 c = P(right, forward);
                Rock(parent, "CristaisDeGeloGrandes", c, Range(random, 0f, 360f), scale, taken);
            }
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = P(Range(random, -16f, 16f), Range(random, -9f, 8f));
                if (Vector3.Distance(c, P(0f, -0.5f)) < 4.5f) continue;
                Prop(parent, "CristaisDeGelo", c, Range(random, 0f, 360f), Range(random, 0.6f, 1.1f), taken);
            }

            // Penhascos de gelo atrás do castelo, já na beira da arena.
            foreach (var (right, forward, scale) in new[] { (-14f, -19f, 1.3f), (2f, -20f, 1.6f), (16f, -18f, 1.4f) })
                Prop(parent, "PenhascoDeGeloAlto", P(right, forward), Range(random, 0f, 360f), scale, taken);
        }

        private static void BuildCave(Transform parent, Random random, List<Vector3> taken)
        {
            Area area = Cave;
            float yaw = Face(new Vector3(area.Center.x, 0f, area.Center.y), Vector3.zero);
            const float s = 1.35f;
            Vector3 P(float right, float forward, float lift = 0f) => Local(area, yaw, right, forward, lift);

            // A boca abre para o lago; a gruta entra 9 m para trás.
            GameObject cave = Prop(parent, "BocaDaCaverna", P(0f, 3f, -0.25f), yaw, s, taken);
            Solid(cave);
            foreach (float side in new[] { -1f, 1f })
                Wall(parent, P(side * 8.4f, 3f), P(side * 7.6f, -6f), 1.4f, 6f, "Obstaculo_Caverna");
            Wall(parent, P(-6.5f, -6.8f), P(6.5f, -6.8f), 1.4f, 6f, "Obstaculo_Caverna");

            // Paredão de gelo em volta da entrada.
            foreach (var (model, right, forward, scale) in new[]
                     {
                         ("PenhascoDeGeloAlto", -12.5f, -1f, 1.45f), ("PenhascoDeGeloAlto", 12.5f, -2f, 1.5f),
                         ("PenhascoDeGelo", -9.5f, -9.5f, 1.6f), ("PenhascoDeGelo", 9.5f, -10f, 1.7f),
                         ("PenhascoDeGeloAlto", 0f, -13f, 1.7f), ("PenhascoDeRocha", -17f, 4f, 1.0f),
                         ("PenhascoDeRocha", 17f, 3f, 1.1f)
                     })
                Rock(parent, model, P(right, forward), Range(random, 0f, 360f), scale, taken);

            // Cristais dentro e na porta da caverna.
            Prop(parent, "CristaisDeGeloGrandes", P(-3f, -3.5f), 20f, 0.8f, taken);
            Prop(parent, "CristaisDeGeloGrandes", P(3.4f, -4.5f), 140f, 0.7f, taken);
            foreach (var (right, forward, scale) in new[] { (-7.5f, 8f, 0.9f), (8f, 7.5f, 1.0f), (-12f, 9.5f, 0.8f), (12.5f, 10f, 0.6f) })
                Rock(parent, "CristaisDeGeloGrandes", P(right, forward), Range(random, 0f, 360f), scale, taken);
            for (int i = 0; i < 6; i++)
                Prop(parent, "CristaisDeGelo", P(Range(random, -5f, 5f), Range(random, -5.5f, 1.5f)), Range(random, 0f, 360f),
                    Range(random, 0.5f, 0.9f), taken);
            foreach (float side in new[] { -1f, 1f })
            {
                Prop(parent, "Tocha", P(side * 5.2f, 8.5f), 0f, 1f, taken);
                Prop(parent, "CercaRustica", P(side * 9.5f, 12f), yaw + side * 25f, 1f, taken);
            }
            Prop(parent, "Caixotes", P(-6f, 12f), yaw + 30f, 0.9f, taken);
            Block(parent, P(-6f, 12f), 1.1f, 1.5f);
        }

        private static void BuildVillage(Transform parent, Planter planter, Random random, List<Vector3> taken)
        {
            Area area = Village;
            float yaw = Face(new Vector3(area.Center.x, 0f, area.Center.y), Vector3.zero);
            Vector3 P(float right, float forward, float lift = 0f) => Local(area, yaw, right, forward, lift);
            Vector3 plaza = P(0f, 0f);

            // A árvore de Natal tradicional no meio da praça, com a fogueira na frente.
            Tree(parent, "ArvoreTradicional", P(0f, -3f), yaw, 1.55f, 2.3f, taken);
            Prop(parent, "PilhaDePresentes", P(3.8f, -6.2f), yaw + 20f, 0.95f, taken);
            Prop(parent, "PilhaDePresentes", P(-3.9f, -5.6f), yaw - 40f, 0.85f, taken);
            Prop(parent, "Fogueira", P(0f, 6.5f), yaw, 1.1f, taken);
            Block(parent, P(0f, 6.5f), 0.9f, 1.2f);
            Prop(parent, "BonecoDeNeve", P(-6.5f, 9f), yaw + 15f, 1.15f, taken);
            Block(parent, P(-6.5f, 9f), 0.55f, 2f);
            Prop(parent, "Treno", P(6.5f, -8f), yaw - 120f, 1.1f, taken);
            Block(parent, P(6.5f, -8f), 1.2f, 1.5f);

            // Três cabanas viradas para a praça.
            foreach (var (right, forward) in new[] { (-13.5f, 1f), (13.5f, -1.5f), (-1f, -16.5f) })
            {
                Vector3 c = P(right, forward);
                float turn = Face(c, plaza);
                Prop(parent, "Cabana", c, turn, 1.05f, taken);
                Footprint(parent, c, turn, 6.2f, 5f, 4f);
            }

            // Torres de vigia na entrada e caixotes.
            foreach (float side in new[] { -1f, 1f })
            {
                Vector3 c = P(side * 10.5f, 13.5f);
                Prop(parent, "TorreDeVigia", c, yaw + (side > 0 ? 0f : 180f), 1f, taken);
                Block(parent, c, 1.45f, 6f, "Obstaculo_Torre");
                Prop(parent, "Tocha", P(side * 3.2f, 16f), 0f, 1f, taken);
                Prop(parent, "Tocha", P(side * 3.2f, 10.5f), 0f, 1f, taken);
                Prop(parent, "BengalaDoce", P(side * 2.4f, 19.5f), yaw + side * 90f, 1.6f, taken);
            }
            foreach (var (right, forward, turn) in new[] { (-9.5f, -7f, 30f), (9f, 6.5f, -50f), (-6f, -12.5f, 80f), (8.5f, -12f, 10f) })
            {
                Vector3 c = P(right, forward);
                Prop(parent, "Caixotes", c, yaw + turn, 0.95f, taken);
                Block(parent, c, 1.1f, 1.5f);
            }
            for (int i = 0; i < 4; i++)
            {
                float angle = (45f + 90f * i) * Mathf.Deg2Rad;
                Prop(parent, "BengalaDoce", P(Mathf.Sin(angle) * 4.8f, -3f + Mathf.Cos(angle) * 4.8f), yaw + 90f * i, 1.2f, taken);
            }

            // Paliçada em volta dos fundos; cerca nos lados da entrada.
            const float fence = 21.5f;
            for (float angle = 98f; angle <= 262f; angle += 10.6f)
            {
                float a = angle * Mathf.Deg2Rad;
                Vector3 c = P(Mathf.Sin(a) * fence, Mathf.Cos(a) * fence);
                float turn = yaw + angle + 90f;
                Prop(parent, "Palicada", c, turn, 1f, taken);
                Vector3 half = Quaternion.Euler(0f, turn, 0f) * new Vector3(2f, 0f, 0f);
                Wall(parent, c - half, c + half, 0.45f, 3f, "Obstaculo_Cerca");
            }
            foreach (float side in new[] { -1f, 1f })
                for (float angle = 55f; angle <= 80f; angle += 12.5f)
                {
                    float a = side * angle * Mathf.Deg2Rad;
                    Vector3 c = P(Mathf.Sin(a) * fence, Mathf.Cos(a) * fence);
                    float turn = yaw + side * angle + 90f;
                    Prop(parent, "CercaRustica", c, turn, 1f, taken);
                    Vector3 half = Quaternion.Euler(0f, turn, 0f) * new Vector3(2f, 0f, 0f);
                    Wall(parent, c - half, c + half, 0.35f, 1.5f, "Obstaculo_Cerca");
                }

            // Pegadas e montes de neve pela vila.
            for (int i = 0; i < 14; i++)
            {
                Vector3 c = P(Range(random, -18f, 18f), Range(random, -18f, 18f));
                if (Vector3.Distance(c, plaza) < 9f) continue;
                planter.Add(random.NextDouble() < 0.5 ? "MonteDeNeve" : "MonteDeNeve2", c + Vector3.down * 0.05f,
                    Range(random, 0f, 360f), Range(random, 0.6f, 1.1f));
            }
        }

        private static void BuildSprings(Transform parent, Random random, List<Vector3> taken)
        {
            Area area = Springs;
            float yaw = Face(new Vector3(area.Center.x, 0f, area.Center.y), Vector3.zero);
            Vector3 P(float right, float forward, float lift = 0f) => Local(area, yaw, right, forward, lift);

            foreach (var (right, forward, scale) in new[] { (-5f, 2f, 1.3f), (6.5f, -4f, 1.0f), (-2f, -9.5f, 0.85f) })
                Prop(parent, "FonteTermal", P(right, forward, -0.08f), Range(random, 0f, 360f), scale, taken);
            foreach (var (right, forward, scale) in new[] { (9.5f, 6f, 1.0f), (-11f, -5f, 0.8f) })
            {
                Prop(parent, "Geiser", P(right, forward, -0.1f), 0f, scale, taken);
                Block(parent, P(right, forward), 0.9f * scale, 1.2f);
            }
            // Cascatas congeladas descendo o paredão do fundo.
            Prop(parent, "CascataCongelada", P(-5f, -15.5f, -0.2f), yaw, 1.25f, taken);
            Prop(parent, "CascataCongelada", P(6.5f, -16.5f, -0.2f), yaw, 1.1f, taken);
            Wall(parent, P(-9f, -15f), P(10f, -16f), 1.2f, 6f, "Obstaculo_Cascata");
            foreach (var (model, right, forward, scale) in new[]
                     {
                         ("PenhascoDeGeloAlto", -12f, -19f, 1.4f), ("PenhascoDeGeloAlto", 1f, -21f, 1.5f),
                         ("PenhascoDeGeloAlto", 13f, -19.5f, 1.3f), ("PenhascoDeRocha", -15.5f, -10f, 0.9f),
                         ("PenhascoDeRocha", 16f, -9f, 0.95f)
                     })
                Rock(parent, model, P(right, forward), Range(random, 0f, 360f), scale, taken);
            foreach (var (right, forward) in new[] { (-13f, 4f), (13.5f, 2f), (2f, 9f) })
                Rock(parent, "RochaNevadaGrande", P(right, forward), Range(random, 0f, 360f), Range(random, 0.6f, 0.85f), taken);
            foreach (float side in new[] { -1f, 1f })
                Prop(parent, "Tocha", P(side * 4f, 12f), 0f, 1f, taken);
        }

        private static void BuildPlaza(Transform parent, Random random, List<Vector3> taken)
        {
            Area area = Plaza;
            float yaw = Face(new Vector3(area.Center.x, 0f, area.Center.y), Vector3.zero);
            Vector3 P(float right, float forward, float lift = 0f) => Local(area, yaw, right, forward, lift);

            // A árvore moderna de neon no meio, cercada de bengalas e presentes.
            Tree(parent, "ArvoreModerna", P(0f, -1f), yaw, 1.9f, 2.6f, taken);
            for (int i = 0; i < 8; i++)
            {
                float angle = (22.5f + 45f * i) * Mathf.Deg2Rad;
                Vector3 c = P(Mathf.Sin(angle) * 7.2f, -1f + Mathf.Cos(angle) * 7.2f);
                Prop(parent, "BengalaDoce", c, Face(c, P(0f, -1f)) + 90f, 1.5f, taken);
                Block(parent, c, 0.25f, 2f);
            }
            for (int i = 0; i < 3; i++)
            {
                float angle = (60f + 120f * i) * Mathf.Deg2Rad;
                Prop(parent, "PilhaDePresentes", P(Mathf.Sin(angle) * 4.4f, -1f + Mathf.Cos(angle) * 4.4f),
                    Range(random, 0f, 360f), 1f, taken);
            }
            foreach (float side in new[] { -1f, 1f })
            {
                Vector3 c = P(side * 5.5f, 6f);
                Prop(parent, "BonecoDeNeve", c, yaw + side * 20f, 1.2f, taken);
                Block(parent, c, 0.55f, 2f);
                Prop(parent, "Tocha", P(side * 3f, 10f), 0f, 1f, taken);
            }
            Prop(parent, "Treno", P(-0.5f, -9.5f), yaw + 90f, 1.2f, taken);
            Block(parent, P(-0.5f, -9.5f), 1.3f, 1.5f);
        }

        // ------------------------------------------------------------ margens, trilhas, campo e floresta

        private static bool NearTown(float x, float z, float margin) => Towns.Any(a => a.Distance(x, z) < a.Radius + margin);

        private static bool NearBridge(float x, float z, float distance) =>
            Bridges.Any(b => Vector2.Distance(new Vector2(x, z), b) < distance);

        /// <summary>Barrancos de gelo na beira do lago, como os da referência.</summary>
        private static void BuildShores(Transform parent, Random random, List<Vector3> taken)
        {
            string[] models = { "PenhascoDeGelo", "PenhascoDeGelo", "PenhascoDeGelo", "PenhascoDeRocha", "PenhascoDeGeloAlto" };
            int placed = 0;
            for (int attempt = 0; attempt < 900 && placed < 40; attempt++)
            {
                float x = Range(random, -100f, 100f), z = Range(random, -100f, 100f);
                float r = Mathf.Sqrt(x * x + z * z);
                if (r < 22f || r > ArenaRadius - 4f) continue;
                float lake = LakeValue(x, z), bank = BankWidth(x, z);
                if (lake < -bank * 0.95f || lake > -bank * 0.35f) continue;
                if (NearBridge(x, z, 15f) || NearTown(x, z, 2f) || PathDistance(x, z) < 4.5f) continue;
                Vector3 p = OnGround(x, z, -0.4f);
                if (taken.Any(q => new Vector2(q.x - x, q.z - z).sqrMagnitude < 11f * 11f)) continue;
                Rock(parent, models[random.Next(models.Length)], p, Range(random, 0f, 360f), Range(random, 0.5f, 0.85f), taken);
                placed++;
            }
        }

        /// <summary>Tochas ao longo das trilhas, alternando os lados.</summary>
        private static void BuildRoads(Transform parent, List<Vector3> taken)
        {
            int index = 0;
            foreach (Vector2[] road in Roads)
                for (int i = 0; i + 1 < road.Length; i++)
                {
                    Vector2 a = road[i], b = road[i + 1];
                    float length = Vector2.Distance(a, b);
                    Vector2 side = new Vector2(-(b - a).y, (b - a).x).normalized;
                    for (float t = 8f; t < length - 6f; t += 16f)
                    {
                        Vector2 p = a + (b - a) * (t / length) + side * (index++ % 2 == 0 ? 3.4f : -3.4f);
                        if (NearTown(p.x, p.y, 0f) || NearBridge(p.x, p.y, 12f) || LakeValue(p.x, p.y) > -2f) continue;
                        Prop(parent, "Tocha", OnGround(p.x, p.y), 0f, 1f, taken);
                    }
                }
        }

        private static void BuildOpenField(Transform parent, Random random, List<Vector3> taken)
        {
            bool Free(float x, float z, float path) =>
                PathDistance(x, z) > path && !NearTown(x, z, 1f) && !NearBridge(x, z, 13f) &&
                LakeValue(x, z) < -BankWidth(x, z) - 1f && new Vector2(x, z).magnitude > 19f;

            string[] pines = { "PinheiroNevado", "PinheiroNevado", "PinheiroNevadoAlto", "PinheiroNevadoBaixo" };
            for (int i = 0; i < 170; i++)
            {
                if (!Find(random, taken, Vector2.zero, 30f, ArenaRadius - 3f, 6.5f, out Vector3 p, (x, z) => Free(x, z, 3.5f)))
                    continue;
                float scale = Range(random, 0.8f, 1.3f);
                Tree(parent, pines[random.Next(pines.Length)], p + Vector3.down * 0.15f, Range(random, 0f, 360f), scale,
                    0.42f * scale);
            }
            for (int i = 0; i < 70; i++)
            {
                if (!Find(random, taken, Vector2.zero, 24f, ArenaRadius - 2f, 5f, out Vector3 p, (x, z) => Free(x, z, 2.5f)))
                    continue;
                string model = random.NextDouble() < 0.35 ? "RochaNevadaGrande" : "RochaNevada";
                Rock(parent, model, p + Vector3.down * 0.1f, Range(random, 0f, 360f), Range(random, 0.7f, 1.3f));
            }

            // Árvores de Natal menores guardando as pontes, uma de cada estilo da referência.
            foreach (var (model, x, z, scale) in new[]
                     {
                         ("ArvoreModerna", -12f, 44f, 1.05f), ("ArvoreModerna", 12f, 44f, 1.05f),
                         ("ArvoreGelada", -12f, -46f, 0.95f), ("ArvoreGelada", 12f, -46f, 0.95f),
                         ("ArvoreTradicional", -56f, 11.5f, 1.0f), ("ArvoreTradicional", -56f, -11.5f, 1.0f)
                     })
            {
                Vector3 p = OnGround(x, z);
                Tree(parent, model, p, Face(p, Vector3.zero), scale, 1.4f * scale, taken);
            }
        }

        /// <summary>Floresta fora da arena: só visual, afastada para não tampar a câmera.</summary>
        private static void BuildForest(Planter planter, Random random, List<Vector3> taken)
        {
            bool Allowed(float x, float z) => Mathf.Abs(x) < HalfSize - 4f && Mathf.Abs(z) < HalfSize - 4f;
            string[] pines = { "PinheiroNevado", "PinheiroNevadoAlto", "PinheiroNevadoAlto", "PinheiroNevadoBaixo" };
            for (int i = 0; i < 950; i++)
            {
                if (!Find(random, taken, Vector2.zero, ArenaRadius + 11f, HalfSize + 40f, 4.6f, out Vector3 p, Allowed)) continue;
                planter.Add(pines[random.Next(pines.Length)], p + Vector3.down * 0.2f, Range(random, 0f, 360f),
                    Range(random, 1.1f, 1.9f));
            }
        }

        /// <summary>Montes de neve, moitas secas e cristais miúdos espalhados.</summary>
        private static void BuildDecoration(Planter planter, Random random)
        {
            void Scatter(string model, int count, float min, float max, float minScale, float maxScale, bool island)
            {
                for (int i = 0; i < count; i++)
                {
                    float angle = Range(random, 0f, Mathf.PI * 2f);
                    float radius = Mathf.Sqrt(Range(random, min * min, max * max));
                    float x = Mathf.Cos(angle) * radius, z = Mathf.Sin(angle) * radius;
                    if (LakeValue(x, z) > -BankWidth(x, z) * 0.6f) continue;
                    if (!island && radius < 20f) continue;
                    if (island && radius < 12.5f) continue;
                    if (PathDistance(x, z) < 2.2f || NearTown(x, z, -6f)) continue;
                    planter.Add(model, OnGround(x, z, -0.06f), Range(random, 0f, 360f), Range(random, minScale, maxScale), true);
                }
            }

            Scatter("MonteDeNeve", 260, 12f, 130f, 0.6f, 1.4f, true);
            Scatter("MonteDeNeve2", 260, 12f, 130f, 0.6f, 1.4f, true);
            Scatter("ArbustoSeco", 380, 20f, 118f, 0.7f, 1.3f, false);
            Scatter("CristaisDeGelo", 45, 22f, 100f, 0.35f, 0.6f, false);
        }

        // ------------------------------------------------------------ atmosfera

        /// <summary>Pegadas da personagem na neve, com um punhadinho de neve que levanta a cada passo.</summary>
        private static void BuildTrails(Transform world, Material flake)
        {
            Material print = ShaderMaterial("pegada", "SnowPrint");
            print.SetColor("_Tint", new Color(0.62f, 0.72f, 0.96f));
            print.SetFloat("_Depth", 1f);

            ParticleSystem puff = MapBuilder.Particles("Neve_Dos_Passos", world, Vector3.zero, flake, 0.7f,
                new Vector2(0.4f, 1.1f), new Vector2(0.04f, 0.1f), 0f, 200);
            var main = puff.main;
            main.prewarm = false;
            main.gravityModifier = 0.9f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.8f);
            var shape = puff.shape;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 0.08f;
            shape.rotation = new Vector3(-90f, 0f, 0f);
            MapBuilder.Fade(puff, Color.white, new Color(0.86f, 0.92f, 1f), 0.9f);

            var trails = new GameObject("Pegadas").AddComponent<SnowTrails>();
            trails.transform.SetParent(world, false);
            var serialized = new SerializedObject(trails);
            serialized.FindProperty("material").objectReferenceValue = print;
            serialized.FindProperty("puff").objectReferenceValue = puff;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BuildAtmosphere(Transform world)
        {
            var sun = new GameObject("Sol").AddComponent<Light>();
            sun.transform.SetParent(world, false);
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.93f, 0.84f);
            sun.intensity = 1.15f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.8f;
            sun.transform.rotation = Quaternion.Euler(36f, -32f, 0f);
            RenderSettings.sun = sun;

            Material sky = ShaderMaterial("ceu_neve", "Sky");
            sky.SetColor("_Horizon", new Color(0.97f, 0.86f, 0.84f));
            sky.SetColor("_Middle", new Color(0.60f, 0.73f, 0.92f));
            sky.SetColor("_Top", new Color(0.24f, 0.40f, 0.72f));
            sky.SetColor("_Glow", Color.black);
            RenderSettings.skybox = sky;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 45f;
            RenderSettings.fogEndDistance = 380f;
            RenderSettings.fogColor = new Color(0.78f, 0.85f, 0.95f);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.52f, 0.58f, 0.74f);

            Material flake = MapBuilder.ParticleMaterial("floco_de_neve", false, 1.5f);
            Material glow = MapBuilder.ParticleMaterial("brasa", true, 1.4f);
            Material steam = MapBuilder.ParticleMaterial("fumaca", false, 0.9f);

            // Neve caindo em volta da câmera.
            ParticleSystem snow = MapBuilder.Particles("Neve_Caindo", world, new Vector3(0f, 16f, 0f), flake, 10f,
                Vector2.zero, new Vector2(0.06f, 0.16f), 300f, 3200);
            MapBuilder.Fade(snow, Color.white, new Color(0.86f, 0.92f, 1f), 0.95f);
            var area = snow.shape;
            area.shapeType = ParticleSystemShapeType.Box;
            area.scale = new Vector3(90f, 1f, 90f);
            var fall = snow.velocityOverLifetime;
            fall.enabled = true;
            fall.space = ParticleSystemSimulationSpace.World;
            fall.x = new ParticleSystem.MinMaxCurve(0.3f, 1.1f);
            fall.y = new ParticleSystem.MinMaxCurve(-2.2f, -1.3f);
            fall.z = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);
            var drift = snow.noise;
            drift.enabled = true;
            drift.strength = 0.45f;
            drift.frequency = 0.35f;
            snow.gameObject.AddComponent<SnowFall>();
            BuildTrails(world, flake);

            void Motes(Area place, Color start, Color end, float rate, float spread)
            {
                ParticleSystem motes = MapBuilder.Particles("Luzes", world, OnGround(place.Center.x, place.Center.y, 1.2f), glow, 6f,
                    Vector2.zero, new Vector2(0.08f, 0.2f), rate, Mathf.CeilToInt(rate * 7f));
                MapBuilder.Fade(motes, start, end, 0.95f);
                var shape = motes.shape;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(place.Radius * spread, 2.4f, place.Radius * spread);
                var rise = motes.velocityOverLifetime;
                rise.enabled = true;
                rise.space = ParticleSystemSimulationSpace.World;
                rise.x = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);
                rise.y = new ParticleSystem.MinMaxCurve(0.05f, 0.45f);
                rise.z = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);
            }

            Motes(Circle, new Color(0.5f, 0.95f, 1f), new Color(0.3f, 0.6f, 1f), 14f, 1.1f);
            Motes(Cave, new Color(0.45f, 0.85f, 1f), new Color(0.6f, 0.4f, 1f), 16f, 1.2f);
            Motes(Castle, new Color(0.55f, 0.85f, 1f), new Color(0.75f, 0.9f, 1f), 12f, 1.3f);
            Motes(Plaza, new Color(1f, 0.85f, 0.4f), new Color(1f, 0.3f, 0.5f), 10f, 1.3f);

            // Vapor das fontes e jatos periódicos dos gêiseres.
            float yaw = Face(new Vector3(Springs.Center.x, 0f, Springs.Center.y), Vector3.zero);
            Vector3 S(float right, float forward, float lift) => Local(Springs, yaw, right, forward, lift);
            foreach (var (right, forward, size) in new[] { (-5f, 2f, 1.3f), (6.5f, -4f, 1f), (-2f, -9.5f, 0.85f) })
            {
                ParticleSystem vapor = MapBuilder.Particles("Vapor", world, S(right, forward, 0.2f), steam, 5.5f,
                    new Vector2(0.4f, 1.0f), new Vector2(1.4f * size, 2.8f * size), 5f, 40);
                MapBuilder.Fade(vapor, new Color(1f, 1f, 1f), new Color(0.85f, 0.92f, 1f), 0.42f);
                var shape = vapor.shape;
                shape.shapeType = ParticleSystemShapeType.Circle;
                shape.radius = 1.8f * size;
                shape.rotation = new Vector3(-90f, 0f, 0f);
                var grow = vapor.sizeOverLifetime;
                grow.enabled = true;
                grow.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 1.8f));
            }
            foreach (var (right, forward, size) in new[] { (9.5f, 6f, 1f), (-11f, -5f, 0.8f) })
            {
                ParticleSystem jet = MapBuilder.Particles("Geiser", world, S(right, forward, 0.9f * size), steam, 2.6f,
                    new Vector2(8f * size, 12f * size), new Vector2(0.5f, 1.3f), 0f, 260);
                MapBuilder.Fade(jet, new Color(0.9f, 1f, 1f), new Color(1f, 1f, 1f), 0.75f);
                var main = jet.main;
                main.duration = 7f + right * 0.1f;
                main.gravityModifier = 0.85f;
                var emission = jet.emission;
                emission.SetBursts(new[] { new ParticleSystem.Burst(0.5f, 12, 18, 22, 0.07f) });
                var shape = jet.shape;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 7f;
                shape.radius = 0.18f;
                shape.rotation = new Vector3(-90f, 0f, 0f);
                var grow = jet.sizeOverLifetime;
                grow.enabled = true;
                grow.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 2.4f));
            }

            // Fagulhas da fogueira da vila.
            float villageYaw = Face(new Vector3(Village.Center.x, 0f, Village.Center.y), Vector3.zero);
            ParticleSystem sparks = MapBuilder.Particles("Fagulhas", world, Local(Village, villageYaw, 0f, 6.5f, 0.6f), glow, 2.2f,
                new Vector2(0.6f, 1.6f), new Vector2(0.05f, 0.12f), 14f, 50);
            MapBuilder.Fade(sparks, new Color(1f, 0.8f, 0.3f), new Color(1f, 0.3f, 0.05f), 1f);
            var cone = sparks.shape;
            cone.shapeType = ParticleSystemShapeType.Cone;
            cone.angle = 18f;
            cone.radius = 0.35f;
            cone.rotation = new Vector3(-90f, 0f, 0f);
        }
    }
}
