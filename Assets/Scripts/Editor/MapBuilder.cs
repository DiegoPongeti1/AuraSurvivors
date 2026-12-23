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
    /// <summary>As peças do cenário precisam ser legíveis para juntar a vegetação em poucas malhas.</summary>
    public sealed class EnvironmentModelPostprocessor : AssetPostprocessor
    {
        private void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(MapBuilder.ModelFolder + "/", StringComparison.Ordinal) &&
                !assetPath.StartsWith(NatalMapBuilder.ModelFolder + "/", StringComparison.Ordinal)) return;
            var importer = (ModelImporter)assetImporter;
            importer.isReadable = true;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importAnimation = false;
        }
    }

    /// <summary>Monta o mapa "Vale da Brasa". Usa sempre a mesma semente, então o resultado se repete.</summary>
    public static class MapBuilder
    {
        public const string ModelFolder = "Assets/Models/Environment";
        public const string ScenePath = "Assets/Scenes/ValeDaBrasa.unity";
        private const string MaterialFolder = "Assets/Materials/Environment";
        private const string MapFolder = "Assets/Models/Maps";

        private const float ArenaRadius = ArenaGround.Radius + 1f;
        private const float HalfSize = 210f;
        private const int Cells = 320;
        private const float WaterLevel = -0.35f;
        private const float LakeReach = 24f;

        [Serializable] private class Entry { public string name, color, shade, emission; public float wind; public bool twoSided; }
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

        private static readonly Area Circle = new Area("CÍRCULO DAS RUNAS", 0f, 0f, 22f);
        private static readonly Area Ruins = new Area("RUÍNAS DO TEMPLO", -58f, 22f, 23f);
        private static readonly Area Lake = new Area("LAGO SERENO", 52f, -34f, 24f);
        private static readonly Area Grove = new Area("BOSQUE DOURADO", 48f, 50f, 23f);
        private static readonly Area Crystals = new Area("CAMPO DE CRISTAIS", -52f, -48f, 22f);
        private static readonly Area Guardian = new Area("CABEÇA DO GUARDIÃO", 2f, -76f, 18f);
        private static readonly Area Burnt = new Area("TERRA QUEIMADA", -4f, 70f, 28f);
        private static readonly Area Elder = new Area("ÁRVORE ANCIÃ", 72f, 8f, 17f);
        private static readonly Area[] Areas = { Circle, Ruins, Lake, Grove, Crystals, Guardian, Burnt, Elder };

        [MenuItem("Aura Survivors/Gerar mapa")]
        public static void Build()
        {
            Directory.CreateDirectory(MaterialFolder);
            Directory.CreateDirectory(MapFolder);
            AssetDatabase.Refresh();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            _materials = BuildMaterials();

            var world = new GameObject("Mapa").transform;
            world.gameObject.AddComponent<MapRegions>().Configure(Areas
                .Select(a => new MapRegions.Region { name = a.Name, center = a.Center, radius = a.Radius }).ToArray());
            BuildTerrain(world);
            BuildBoundary(world);
            Physics.SyncTransforms();

            var random = new Random(12);
            var parent = new GameObject("Solidos").transform;
            parent.SetParent(world, false);
            var planter = new Planter(new GameObject("Vegetacao").transform);
            planter.Root.SetParent(world, false);
            var taken = new List<Vector3>();

            BuildLandmarks(parent, planter, random, taken);
            BuildOpenField(parent, random, taken);
            BuildForest(planter, random, taken);
            BuildVegetation(planter, random);
            planter.Root.gameObject.AddComponent<VegetationField>().Configure(planter.Models.ToArray(), planter.Plants.ToArray());

            BuildWater(world);
            BuildVolcano(world);
            BuildAtmosphere(world);
            BuildSession(world);

            // Arquivo antigo, do tempo em que a vegetação era gravada já unida.
            AssetDatabase.DeleteAsset($"{MapFolder}/ValeDaBrasa_Vegetacao.asset");
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"MAPA gerado: raio {ArenaRadius:0} m, {planter.Plants.Count} plantas e enfeites");
        }

        // ------------------------------------------------------------ terreno

        private static float Smooth(float from, float to, float value) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, value));

        private static float Mound(float x, float z, float cx, float cz, float radius, float height) =>
            height * (1f - Smooth(0f, radius, Vector2.Distance(new Vector2(x, z), new Vector2(cx, cz))));

        private static float Flatten(float height, float x, float z, Area area, float inner, float outer, float level) =>
            Mathf.Lerp(level, height, Smooth(inner, outer, area.Distance(x, z)));

        /// <summary>Distância até o centro do lago, ondulada para a margem não ser um círculo perfeito.</summary>
        private static float LakeDistance(float x, float z) =>
            Lake.Distance(x, z) * (1f + (Mathf.PerlinNoise(x * 0.11f + 2f, z * 0.11f + 7f) - 0.5f) * 0.34f);

        public static float Height(float x, float z)
        {
            float r = Mathf.Sqrt(x * x + z * z);
            float height = (Mathf.PerlinNoise(x * 0.045f + 9f, z * 0.045f + 3f) - 0.5f) * 1.8f * Smooth(4f, 16f, r);
            height += (Mathf.PerlinNoise(x * 0.018f + 31f, z * 0.018f + 17f) - 0.5f) * 3.6f * Smooth(24f, 50f, r);

            // Morrotes dentro da arena, para sentir as encostas.
            height += Mound(x, z, 31f, 22f, 12f, 2.4f);
            height += Mound(x, z, -28f, -12f, 14f, 3.4f);
            height += Mound(x, z, 8f, -36f, 10f, 2.0f);
            height += Mound(x, z, -30f, 46f, 16f, 3.6f);
            height += Mound(x, z, 26f, -72f, 14f, 3.0f);
            height += Mound(x, z, -82f, -12f, 14f, 3.8f);
            height += Mound(x, z, 30f, 82f, 15f, 3.2f);
            height += Mound(x, z, Elder.Center.x, Elder.Center.y, 22f, 2.6f);

            height = Flatten(height, x, z, Ruins, 19f, 31f, 0.3f);
            height = Flatten(height, x, z, Guardian, 9f, 20f, 0.2f);
            height = Flatten(height, x, z, Lake, 23f, 35f, 0f);
            height -= 1.25f * (1f - Smooth(10f, 22.5f, LakeDistance(x, z)));

            // Serra em volta, mais baixa na direção do vulcão para não escondê-lo.
            float north = r > 1f ? Smooth(0.55f, 0.95f, z / r) : 0f;
            float rim = Smooth(ArenaRadius - 1f, ArenaRadius + 36f, r);
            height += rim * (8f + 15f * Mathf.PerlinNoise(x * 0.025f, z * 0.025f)) * (1f - 0.8f * north);
            return height;
        }

        /// <summary>Distância até a trilha mais próxima: elas ligam o centro a cada lugar.</summary>
        private static float PathDistance(float x, float z)
        {
            var point = new Vector2(
                x + (Mathf.PerlinNoise(x * 0.05f + 5f, z * 0.05f + 1f) - 0.5f) * 9f,
                z + (Mathf.PerlinNoise(x * 0.05f + 11f, z * 0.05f + 8f) - 0.5f) * 9f);
            float best = float.MaxValue;
            foreach (Area area in Areas)
            {
                if (area == Circle) continue;
                Vector2 end = area.Center;
                float t = Mathf.Clamp01(Vector2.Dot(point, end) / end.sqrMagnitude);
                best = Mathf.Min(best, Vector2.Distance(point, end * t));
            }
            return best;
        }

        private static Color GroundColor(float x, float z, float height)
        {
            var grassA = new Color(0.27f, 0.42f, 0.19f);
            var grassB = new Color(0.42f, 0.50f, 0.20f);
            var dirt = new Color(0.47f, 0.32f, 0.22f);
            var rock = new Color(0.36f, 0.30f, 0.34f);
            var ash = new Color(0.20f, 0.15f, 0.18f);
            float grain = Mathf.PerlinNoise(x * 0.13f, z * 0.13f);

            Color color = Color.Lerp(grassA, grassB, Smooth(0.35f, 0.65f, Mathf.PerlinNoise(x * 0.09f, z * 0.09f)));

            void Tint(Area area, Color with, float inner, float outer) => color = Color.Lerp(with, color,
                Smooth(inner, outer, area.Distance(x, z) + (grain - 0.5f) * 7f));

            Tint(Grove, new Color(0.55f, 0.45f, 0.15f), 16f, 27f);
            Tint(Elder, new Color(0.19f, 0.38f, 0.15f), 10f, 20f);
            Tint(Crystals, new Color(0.23f, 0.19f, 0.36f), 15f, 26f);
            Tint(Burnt, ash, 22f, 36f);
            Tint(Guardian, new Color(0.40f, 0.35f, 0.35f), 7f, 17f);
            Tint(Ruins, new Color(0.47f, 0.41f, 0.33f), 14f, 23f);

            color = Color.Lerp(dirt, color, Smooth(1.3f, 3.4f, PathDistance(x, z) + (grain - 0.5f) * 1.5f));
            float ring = Mathf.Abs(Circle.Distance(x, z) - 19f);
            color = Color.Lerp(dirt, color, Smooth(0.8f, 2.6f, ring + (grain - 0.5f) * 2f));

            color = Color.Lerp(color, rock, Smooth(4.5f, 11f, height));
            color = Color.Lerp(color, ash, Smooth(78f, 150f, z + 14f * grain));

            // Areia na margem e fundo escuro dentro do lago.
            float shore = 1f - Smooth(20f, 25f, Lake.Distance(x, z));
            color = Color.Lerp(color, new Color(0.60f, 0.49f, 0.31f), shore * (1f - Smooth(WaterLevel + 0.05f, WaterLevel + 0.3f, height)));
            color = Color.Lerp(color, new Color(0.20f, 0.27f, 0.24f), shore * Smooth(0.1f, 0.6f, WaterLevel - height));

            return color * (0.92f + 0.16f * Mathf.PerlinNoise(x * 0.45f, z * 0.45f));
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
            SaveAsset(mesh, $"{MapFolder}/ValeDaBrasa_Terreno.asset");

            Material ground = Material("chao", Color.white, new Color(0.46f, 0.42f, 0.62f));
            ground.SetFloat("_UseVertexColor", 1f);

            var terrain = new GameObject("Terreno", typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider));
            terrain.transform.SetParent(world, false);
            terrain.GetComponent<MeshFilter>().sharedMesh = mesh;
            terrain.GetComponent<MeshRenderer>().sharedMaterial = ground;
            terrain.GetComponent<MeshCollider>().sharedMesh = mesh;
            GameObjectUtility.SetStaticEditorFlags(terrain, StaticEditorFlags.BatchingStatic);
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
                float angle = 360f * i / count;
                var wall = new GameObject("Parede").AddComponent<BoxCollider>();
                wall.transform.SetParent(parent, false);
                wall.transform.rotation = Quaternion.Euler(0f, angle, 0f);
                wall.transform.position = wall.transform.forward * (ArenaRadius + 1f);
                wall.size = new Vector3(width, 50f, 2f);
                wall.center = new Vector3(0f, 14f, 0f);
                wall.gameObject.layer = 2; // Ignore Raycast: a câmera atravessa
            }
        }

        // ------------------------------------------------------------ materiais

        private static Material Material(string name, Color color, Color shade)
        {
            string path = $"{MaterialFolder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/Nature.shader");
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = shader;
            material.SetColor("_BaseColor", color);
            material.SetColor("_ShadeColor", shade);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Color Hex(string html) =>
            ColorUtility.TryParseHtmlString(html, out Color color) ? color : Color.magenta;

        private static Dictionary<string, Material> BuildMaterials()
        {
            var palette = JsonUtility.FromJson<Palette>(File.ReadAllText($"{ModelFolder}/cenario.materiais.json"));
            var result = new Dictionary<string, Material>();
            foreach (Entry entry in palette.materials)
            {
                Material material = Material(entry.name, Hex(entry.color), Hex(entry.shade));
                material.SetColor("_EmissionColor", Hex(entry.emission));
                material.SetFloat("_Wind", entry.wind);
                material.SetFloat("_Cull", entry.twoSided ? 0f : 2f);
                bool volcano = entry.name.StartsWith("basalto", StringComparison.Ordinal) || entry.name == "lava";
                material.SetFloat("_FogAmount", volcano ? 0.35f : 1f);
                bool glows = entry.name == "runa" || entry.name.StartsWith("cristal_", StringComparison.Ordinal);
                material.SetFloat("_Pulse", entry.name == "lava" ? 0.28f : glows ? 0.22f : 0f);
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

        /// <summary>Peças miúdas e distantes: guardadas como posições e unidas quando o mapa carrega.</summary>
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
                point = OnGround(x, z);
                Vector3 candidate = point;
                if (taken.All(p => (new Vector2(p.x - candidate.x, p.z - candidate.z)).sqrMagnitude > spacing * spacing))
                {
                    taken.Add(point);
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

        private static GameObject Prop(Transform parent, string model, Vector3 position, float yaw, float scale)
        {
            GameObject prop = Spawn(model, parent, position, yaw, scale);
            Static(prop);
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
            block.height = height;
            block.center = new Vector3(0f, height * 0.5f - 0.2f, 0f);
        }

        private static void Tree(Transform parent, string model, Vector3 position, float yaw, float scale)
        {
            Prop(parent, model, position, yaw, scale);
            Block(parent, position, 0.34f * scale, 4f * scale, "Obstaculo_Arvore");
        }

        private static void Rock(Transform parent, string model, Vector3 position, float yaw, float scale)
        {
            GameObject rock = Prop(parent, model, position, yaw, scale);
            foreach (MeshFilter filter in rock.GetComponentsInChildren<MeshFilter>())
            {
                var collider = filter.gameObject.AddComponent<MeshCollider>();
                collider.sharedMesh = filter.sharedMesh;
                collider.convex = true;
            }
        }

        /// <summary>Ponto deslocado no eixo da largura de uma peça girada.</summary>
        private static Vector3 Beside(Vector3 origin, float yaw, float distance) =>
            origin + Quaternion.Euler(0f, yaw, 0f) * new Vector3(distance, 0f, 0f);

        // ------------------------------------------------------------ pontos de referência

        private static void BuildLandmarks(Transform world, Planter planter, Random random, List<Vector3> taken)
        {
            Transform Group(string name)
            {
                var group = new GameObject(name).transform;
                group.SetParent(world, false);
                return group;
            }

            BuildCircle(Group("CirculoDasRunas"), random, taken);
            BuildRuins(Group("Ruinas"), planter, random, taken);
            BuildLake(Group("Lago"), planter, random, taken);
            BuildGrove(Group("Bosque"), planter, random, taken);
            BuildCrystals(Group("Cristais"), random, taken);
            BuildGuardian(Group("Guardiao"), random, taken);
            BuildBurnt(Group("TerraQueimada"), random, taken);
            BuildElder(Group("ArvoreAncia"), planter, random, taken);
        }

        private static void BuildCircle(Transform parent, Random random, List<Vector3> taken)
        {
            // Os vãos ficam nos quatro lados, para a saída ficar livre.
            for (int i = 0; i < 8; i++)
            {
                float angle = (22.5f + 45f * i) * Mathf.Deg2Rad;
                Vector3 p = OnGround(Mathf.Cos(angle) * 19f, Mathf.Sin(angle) * 19f);
                float yaw = Mathf.Atan2(-p.x, -p.z) * Mathf.Rad2Deg;
                Prop(parent, "Monolito", p, yaw, Range(random, 0.9f, 1.15f));
                Block(parent, p, 0.6f, 3.5f);
                taken.Add(p);
            }
        }

        private static void BuildRuins(Transform parent, Planter planter, Random random, List<Vector3> taken)
        {
            Vector2 c = Ruins.Center;

            // Piso de lajes, com falhas.
            for (int ix = -8; ix <= 8; ix++)
                for (int iz = -8; iz <= 8; iz++)
                {
                    float x = c.x + ix * 1.85f, z = c.y + iz * 1.85f;
                    if (Ruins.Distance(x, z) > 15f || random.NextDouble() < 0.2) continue;
                    planter.Add("Laje", OnGround(x, z, 0.02f), Range(random, -5f, 5f), Range(random, 0.94f, 1.04f));
                }

            void Column(float x, float z, bool broken)
            {
                Vector3 p = OnGround(x, z);
                Prop(parent, broken ? "ColunaQuebrada" : "Coluna", p, Range(random, -8f, 8f), 1.05f);
                Block(parent, p, 0.62f, 5f);
                taken.Add(p);
            }

            // Duas fileiras de colunas formam a nave do templo.
            for (int i = -2; i <= 2; i++)
            {
                Column(c.x + i * 5.5f, c.y + 8.5f, i == -1 || i == 2);
                Column(c.x + i * 5.5f, c.y - 8.5f, i == 0 || i == -2);
            }

            // Arco de entrada, virado para o centro do mapa.
            Vector3 gate = OnGround(c.x + 17f, c.y);
            Prop(parent, "Arco", gate, 90f, 1.1f);
            for (int side = -1; side <= 1; side += 2) Block(parent, Beside(gate, 90f, side * 2.31f), 0.65f, 5f);
            taken.Add(gate);

            void Wall(float x, float z, float yaw)
            {
                Vector3 p = OnGround(x, z);
                Prop(parent, "Muro", p, yaw, 1.15f);
                Block(parent, Beside(p, yaw, -0.75f), 0.55f, 2.2f);
                Block(parent, Beside(p, yaw, 0.55f), 0.55f, 2.2f);
                taken.Add(p);
            }

            foreach (float dz in new[] { -8.5f, -4.8f, 3.2f, 7f }) Wall(c.x - 16.5f, c.y + dz, 90f);
            foreach (float dx in new[] { -9f, -3f, 6f })
            {
                Wall(c.x + dx, c.y + 14.5f, 0f);
                Wall(c.x - dx, c.y - 14.5f, 180f);
            }

            // Altar no fundo.
            Vector3 altar = OnGround(c.x - 10f, c.y);
            Prop(parent, "Monolito", altar, 90f, 1.6f);
            Block(parent, altar, 0.95f, 5.5f);
            taken.Add(altar);

            for (int i = 0; i < 9; i++)
            {
                if (!Find(random, taken, c, 9f, 22f, 3f, out Vector3 p)) continue;
                Rock(parent, "RochaMedia", p, Range(random, 0f, 360f), Range(random, 0.35f, 0.6f));
            }
        }

        private static void BuildLake(Transform parent, Planter planter, Random random, List<Vector3> taken)
        {
            Vector2 c = Lake.Center;

            // Onde a água encontra a terra em cada direção.
            Vector2 Shore(float angle, float beyond)
            {
                var way = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                float d = 6f;
                while (d < LakeReach && Height(c.x + way.x * d, c.y + way.y * d) < WaterLevel - 0.06f) d += 0.25f;
                return c + way * (d + beyond);
            }

            for (int i = 0; i < 130; i++)
            {
                float angle = Range(random, 0f, Mathf.PI * 2f);
                if (Mathf.PerlinNoise(angle * 2.2f, 0.4f) < 0.42f) continue; // praias abertas entre os juncos
                Vector2 s = Shore(angle, Range(random, -0.9f, 0.5f));
                planter.Add("Junco", OnGround(s.x, s.y), Range(random, 0f, 360f), Range(random, 0.7f, 1.2f));
            }

            var pads = new List<Vector3>();
            for (int i = 0; i < 26; i++)
            {
                if (!Find(random, pads, c, 2f, 17f, 3f, out Vector3 p, (x, z) => Height(x, z) < WaterLevel - 0.35f)) continue;
                p.y = WaterLevel + 0.012f;
                planter.Add("Nenufar", p, Range(random, 0f, 360f), Range(random, 0.7f, 1.2f));
            }

            for (int i = 0; i < 12; i++)
            {
                Vector2 s = Shore(Range(random, 0f, Mathf.PI * 2f), Range(random, 0.4f, 1.6f));
                Vector3 p = OnGround(s.x, s.y);
                Rock(parent, i % 3 == 0 ? "RochaGrande" : "RochaMedia", p, Range(random, 0f, 360f),
                    Range(random, 0.45f, 0.85f));
                taken.Add(p);
            }

            for (int i = 0; i < 12; i++)
            {
                if (!Find(random, taken, c, 21f, 27f, 6f, out Vector3 p, (x, z) => Height(x, z) > WaterLevel + 0.1f &&
                        PathDistance(x, z) > 3f)) continue;
                Tree(parent, i % 2 == 0 ? "Palmeira" : "ArvoreDourada", p, Range(random, 0f, 360f), Range(random, 0.85f, 1.2f));
            }
        }

        private static void BuildGrove(Transform parent, Planter planter, Random random, List<Vector3> taken)
        {
            Vector2 c = Grove.Center;
            for (int i = 0; i < 30; i++)
            {
                if (!Find(random, taken, c, 4f, 22f, 6f, out Vector3 p, (x, z) => PathDistance(x, z) > 2.5f)) continue;
                Tree(parent, "ArvoreDourada", p, Range(random, 0f, 360f), Range(random, 0.9f, 1.4f));
            }
            for (int i = 0; i < 6; i++)
            {
                if (!Find(random, taken, c, 3f, 18f, 4.5f, out Vector3 p)) continue;
                float yaw = Range(random, 0f, 360f);
                Prop(parent, "TroncoCaido", p, yaw, 1.1f);
                for (int k = -1; k <= 1; k++)
                {
                    Vector3 q = Beside(p, yaw, k * 1.55f);
                    Block(parent, OnGround(q.x, q.z), 0.5f, 1.1f);
                }
            }
            for (int i = 0; i < 55; i++)
            {
                Vector2 q = c + Disc(random, 22f);
                planter.Add("Cogumelos", OnGround(q.x, q.y), Range(random, 0f, 360f), Range(random, 0.7f, 1.6f), true);
            }
        }

        private static void BuildCrystals(Transform parent, Random random, List<Vector3> taken)
        {
            Vector2 c = Crystals.Center;
            Vector3 heart = OnGround(c.x, c.y);
            Prop(parent, "CristalGigante", heart, 20f, 1.25f);
            Block(parent, heart, 2.1f, 7f);
            taken.Add(heart);

            for (int i = 0; i < 24; i++)
            {
                if (!Find(random, taken, c, 5f, 21f, 4.6f, out Vector3 p, (x, z) => PathDistance(x, z) > 2f)) continue;
                float scale = Range(random, 0.7f, 1.45f);
                Prop(parent, i % 2 == 0 ? "CristalAzul" : "CristalRoxo", p, Range(random, 0f, 360f), scale);
                Block(parent, p, 0.62f * scale, 3f * scale);
            }
        }

        private static void BuildGuardian(Transform parent, Random random, List<Vector3> taken)
        {
            Vector2 c = Guardian.Center;
            Vector3 head = OnGround(c.x, c.y - 2f, -0.5f);
            Prop(parent, "CabecaGuardiao", head, 0f, 1.75f); // olhando para o centro do mapa
            Block(parent, head, 3.4f, 9f);
            taken.Add(head);

            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 stone = OnGround(c.x + side * 8f, c.y + 3f);
                Prop(parent, "Monolito", stone, 0f, 1.35f);
                Block(parent, stone, 0.8f, 4.5f);
                taken.Add(stone);

                for (int i = 0; i < 2; i++)
                {
                    Vector3 p = OnGround(c.x + side * (6f + i * 1.5f), c.y + 9f + i * 5f);
                    Prop(parent, "ColunaQuebrada", p, Range(random, 0f, 360f), 0.95f);
                    Block(parent, p, 0.6f, 3f);
                    taken.Add(p);
                }
            }
        }

        private static void BuildBurnt(Transform parent, Random random, List<Vector3> taken)
        {
            Vector2 c = Burnt.Center;
            Func<float, float, bool> offPath = (x, z) => PathDistance(x, z) > 2.5f;
            Material smoke = ParticleMaterial("fumaca", false, 0.9f);

            for (int i = 0; i < 7; i++)
            {
                if (!Find(random, taken, c, 6f, 24f, 8f, out Vector3 p, offPath)) continue;
                float scale = Range(random, 0.9f, 1.5f);
                Prop(parent, "Fumarola", p, Range(random, 0f, 360f), scale);
                Block(parent, p, 1.1f * scale, 1.2f);

                ParticleSystem steam = Particles("Vapor", parent, p + Vector3.up * 0.4f, smoke, 4f,
                    new Vector2(1.1f, 2.2f), new Vector2(0.9f, 2f), 3f, 24);
                Fade(steam, new Color(0.55f, 0.36f, 0.30f), new Color(0.22f, 0.18f, 0.20f), 0.5f);
                var shape = steam.shape;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 8f;
                shape.radius = 0.4f * scale;
                shape.rotation = new Vector3(-90f, 0f, 0f);
            }
            for (int i = 0; i < 18; i++)
            {
                if (!Find(random, taken, c, 6f, 28f, 5.5f, out Vector3 p, offPath)) continue;
                float scale = Range(random, 0.75f, 1.35f);
                Prop(parent, "Obsidiana", p, Range(random, 0f, 360f), scale);
                Block(parent, p, 0.95f * scale, 3.5f * scale);
            }
            for (int i = 0; i < 36; i++)
            {
                if (!Find(random, taken, c, 3f, 29f, 4.2f, out Vector3 p, offPath)) continue;
                float scale = Range(random, 0.8f, 1.3f);
                Prop(parent, "TroncoQueimado", p, Range(random, 0f, 360f), scale);
                Block(parent, p, 0.3f * scale, 3f * scale);
            }
        }

        private static void BuildElder(Transform parent, Planter planter, Random random, List<Vector3> taken)
        {
            Vector2 c = Elder.Center;
            Vector3 root = OnGround(c.x, c.y);
            Prop(parent, "ArvoreAnciana", root, 25f, 1.3f);
            Block(parent, root, 2.1f, 9f, "Obstaculo_Anciã");
            taken.Add(root);

            for (int i = 0; i < 22; i++)
            {
                Vector2 q = c + Disc(random, 7f, 3.5f);
                planter.Add("Cogumelos", OnGround(q.x, q.y), Range(random, 0f, 360f), Range(random, 1f, 2.2f), true);
            }
            for (int i = 0; i < 70; i++)
            {
                Vector2 q = c + Disc(random, 14f, 4f);
                planter.Add("Flores", OnGround(q.x, q.y, -0.03f), Range(random, 0f, 360f), Range(random, 0.9f, 1.4f), true);
            }
            for (int i = 0; i < 8; i++)
            {
                if (!Find(random, taken, c, 9f, 16f, 5f, out Vector3 p, (x, z) => PathDistance(x, z) > 3f)) continue;
                Rock(parent, "RochaMedia", p, Range(random, 0f, 360f), Range(random, 0.6f, 1f));
            }
        }

        private static Vector2 Disc(Random random, float max, float min = 0f)
        {
            float angle = Range(random, 0f, Mathf.PI * 2f);
            float radius = Mathf.Sqrt(Range(random, min * min, max * max));
            return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }

        // ------------------------------------------------------------ campo aberto e floresta

        private static void BuildOpenField(Transform world, Random random, List<Vector3> taken)
        {
            var parent = new GameObject("Campo").transform;
            parent.SetParent(world, false);
            string[] trees = { "ArvoreFrondosa", "ArvoreFrondosa", "Pinheiro", "Palmeira" };

            // Fora do anel de runas e sem tampar trilhas nem lugares.
            bool Free(float x, float z, float path) => PathDistance(x, z) > path &&
                Areas.All(a => a == Circle || a.Distance(x, z) > a.Radius - 2f);

            for (int i = 0; i < 170; i++)
            {
                if (!Find(random, taken, Vector2.zero, 25f, ArenaRadius - 3f, 6.5f, out Vector3 p,
                        (x, z) => Free(x, z, 3.5f))) continue;
                Tree(parent, trees[random.Next(trees.Length)], p, Range(random, 0f, 360f), Range(random, 0.85f, 1.35f));
            }
            for (int i = 0; i < 95; i++)
            {
                if (!Find(random, taken, Vector2.zero, 24f, ArenaRadius - 2f, 4.5f, out Vector3 p,
                        (x, z) => Free(x, z, 2.5f))) continue;
                string model = random.NextDouble() < 0.4 ? "RochaGrande" : "RochaMedia";
                Rock(parent, model, p, Range(random, 0f, 360f), Range(random, 0.7f, 1.45f));
            }

            // Pedregulhos soltos: corpos físicos que rolam e podem ser empurrados.
            for (int i = 0; i < 42; i++)
            {
                if (!Find(random, taken, Vector2.zero, 5f, 80f, 3.5f, out Vector3 p,
                        (x, z) => Lake.Distance(x, z) > Lake.Radius && Ruins.Distance(x, z) > 16f)) continue;
                float scale = Range(random, 0.75f, 1.15f);
                var boulder = new GameObject("PedregulhoSolto");
                boulder.transform.SetParent(parent, false);
                boulder.transform.position = p + Vector3.up * (0.55f * scale);
                var sphere = boulder.AddComponent<SphereCollider>();
                sphere.radius = 0.53f * scale;
                var body = boulder.AddComponent<Rigidbody>();
                body.mass = 45f * scale * scale * scale;
                body.linearDamping = 0.15f;
                body.angularDamping = 0.8f;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                Spawn("Pedregulho", boulder.transform, boulder.transform.position, Range(random, 0f, 360f), scale);
            }
        }

        /// <summary>
        /// Floresta fora da arena: só visual. Fica afastada para não tampar a câmera,
        /// que passa além da borda quando o personagem está encostado nela.
        /// </summary>
        private static void BuildForest(Planter planter, Random random, List<Vector3> taken)
        {
            bool Allowed(float x, float z) =>
                Mathf.Abs(x) < HalfSize - 4f && Mathf.Abs(z) < HalfSize - 4f &&
                Vector2.Distance(new Vector2(x, z), new Vector2(VolcanoPosition.x, VolcanoPosition.z)) > 108f;

            for (int i = 0; i < 900; i++)
            {
                if (!Find(random, taken, Vector2.zero, ArenaRadius + 12f, HalfSize + 40f, 4.4f, out Vector3 p, Allowed)) continue;
                if (p.z > 80f && Mathf.Abs(p.x) < p.z * 0.5f && random.NextDouble() < 0.85) continue; // vista do vulcão
                string model = random.NextDouble() < 0.65 ? "Pinheiro" : "ArvoreFrondosa";
                planter.Add(model, p, Range(random, 0f, 360f), Range(random, 1f, 1.8f));
            }
        }

        /// <summary>Capim, arbustos, samambaias e flores; cada lugar tem mais ou menos verde.</summary>
        private static void BuildVegetation(Planter planter, Random random)
        {
            float Cover(float x, float z)
            {
                if (LakeDistance(x, z) < 26f && Height(x, z) < WaterLevel + 0.08f) return 0f;
                float cover = 1f;
                if (PathDistance(x, z) < 2.4f) cover = 0.07f;
                if (Ruins.Distance(x, z) < 16f) cover = 0.12f;
                if (Crystals.Distance(x, z) < 20f) cover = 0.2f;
                if (Burnt.Distance(x, z) < 30f) cover = 0.08f;
                if (Guardian.Distance(x, z) < 9f) cover = 0.25f;
                if (z > 92f) cover = Mathf.Min(cover, 0.2f); // solo de cinzas
                return cover;
            }

            void Scatter(string model, int count, float min, float max, float minScale, float maxScale)
            {
                for (int i = 0; i < count; i++)
                {
                    Vector2 q = Disc(random, max, min);
                    if (random.NextDouble() >= Cover(q.x, q.y)) continue;
                    planter.Add(model, OnGround(q.x, q.y, -0.03f), Range(random, 0f, 360f),
                        Range(random, minScale, maxScale), true);
                }
            }

            Scatter("Capim", 11000, 2f, 134f, 0.8f, 1.35f);
            Scatter("Arbusto", 620, 24f, 138f, 0.6f, 1.15f);
            Scatter("Samambaia", 520, 20f, 118f, 0.7f, 1.2f);
            Scatter("Flores", 520, 4f, 104f, 0.8f, 1.2f);
        }

        // ------------------------------------------------------------ água

        private static void BuildWater(Transform world)
        {
            const float step = 0.75f;
            int count = Mathf.CeilToInt(LakeReach * 2f / step);
            int side = count + 1;
            var vertices = new Vector3[side * side];
            var depth = new Vector2[side * side];
            for (int z = 0; z < side; z++)
                for (int x = 0; x < side; x++)
                {
                    float wx = Lake.Center.x - LakeReach + x * step, wz = Lake.Center.y - LakeReach + z * step;
                    vertices[z * side + x] = new Vector3(wx, WaterLevel, wz);
                    depth[z * side + x] = new Vector2(WaterLevel - Height(wx, wz), 0f);
                }

            var triangles = new List<int>();
            for (int z = 0; z < count; z++)
                for (int x = 0; x < count; x++)
                {
                    int i = z * side + x;
                    if (Mathf.Max(depth[i].x, depth[i + 1].x, depth[i + side].x, depth[i + side + 1].x) <= 0f) continue;
                    triangles.AddRange(new[] { i, i + side, i + side + 1, i, i + side + 1, i + 1 });
                }

            var mesh = new Mesh { name = "Agua", indexFormat = IndexFormat.UInt32 };
            mesh.vertices = vertices;
            mesh.uv = depth;
            mesh.triangles = triangles.ToArray();
            mesh.RecalculateBounds();
            SaveAsset(mesh, $"{MapFolder}/ValeDaBrasa_Agua.asset");

            string path = $"{MaterialFolder}/agua.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/Water.shader"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_Shallow", new Color(0.16f, 0.56f, 0.62f));
            material.SetColor("_Deep", new Color(0.03f, 0.20f, 0.40f));
            material.SetColor("_Sky", new Color(0.45f, 0.46f, 0.78f));
            EditorUtility.SetDirty(material);

            var water = new GameObject("Agua", typeof(MeshFilter), typeof(MeshRenderer));
            water.transform.SetParent(world, false);
            water.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = water.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            water.AddComponent<WaterZone>().Configure(new Vector3(Lake.Center.x, WaterLevel, Lake.Center.y), LakeReach,
                ParticleMaterial("respingo", false, 1.2f));
        }

        internal static void SaveAsset(Object asset, string path)
        {
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(asset, path);
        }

        // ------------------------------------------------------------ vulcão e atmosfera

        // Atrás da serra e grande o bastante para dominar o horizonte de qualquer ponto do vale.
        private const float VolcanoScale = 1.15f;
        private static readonly Vector3 VolcanoPosition = new Vector3(0f, -2f, 300f);

        private static void BuildVolcano(Transform world)
        {
            // Girado 180°: os rios de lava ficam virados para a arena.
            GameObject volcano = Spawn("Vulcao", world, VolcanoPosition, 180f, VolcanoScale);
            foreach (Renderer renderer in volcano.GetComponentsInChildren<Renderer>())
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            Static(volcano);
        }

        internal static Material ParticleMaterial(string name, bool additive, float softness)
        {
            string path = $"{MaterialFolder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/Particle.shader"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetFloat("_Softness", softness);
            material.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material BeamMaterial()
        {
            string path = $"{MaterialFolder}/onda_celeste.mat";
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/Beam.shader");
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = shader;
            material.SetColor("_Core", Color.white);
            material.SetColor("_Color", new Color(0.35f, 0.72f, 1f));
            material.SetColor("_Edge", new Color(0.10f, 0.32f, 1f));
            EditorUtility.SetDirty(material);
            return material;
        }

        internal static ParticleSystem Particles(string name, Transform parent, Vector3 position, Material material,
            float lifetime, Vector2 speed, Vector2 size, float rate, int max)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            var system = go.AddComponent<ParticleSystem>();
            var main = system.main;
            main.startLifetime = lifetime;
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y);
            main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = max;
            main.prewarm = true;
            var emission = system.emission;
            emission.rateOverTime = rate;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.maxParticleSize = 2f;
            return system;
        }

        internal static void Fade(ParticleSystem system, Color start, Color end, float alpha)
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(start, 0f), new GradientColorKey(end, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(alpha, 0.15f), new GradientAlphaKey(0f, 1f) });
            var color = system.colorOverLifetime;
            color.enabled = true;
            color.color = gradient;
        }

        /// <summary>Pontos de luz que sobem devagar sobre um lugar.</summary>
        private static void Motes(Transform world, Area area, Material glow, Color start, Color end, float rate)
        {
            Vector3 position = OnGround(area.Center.x, area.Center.y, 1.2f);
            ParticleSystem motes = Particles("Luzes", world, position, glow, 6f, Vector2.zero,
                new Vector2(0.09f, 0.22f), rate, Mathf.CeilToInt(rate * 7f));
            Fade(motes, start, end, 0.95f);
            var shape = motes.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(area.Radius * 1.5f, 2.4f, area.Radius * 1.5f);
            var rise = motes.velocityOverLifetime;
            rise.enabled = true;
            rise.space = ParticleSystemSimulationSpace.World;
            rise.x = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);
            rise.y = new ParticleSystem.MinMaxCurve(0.05f, 0.45f);
            rise.z = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);
        }

        private static void BuildAtmosphere(Transform world)
        {
            var sun = new GameObject("Sol").AddComponent<Light>();
            sun.transform.SetParent(world, false);
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.82f, 0.66f);
            sun.intensity = 1.25f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.9f;
            sun.transform.rotation = Quaternion.Euler(40f, -38f, 0f);
            RenderSettings.sun = sun;

            string skyPath = $"{MaterialFolder}/ceu.mat";
            var sky = AssetDatabase.LoadAssetAtPath<Material>(skyPath);
            if (sky == null)
            {
                sky = new Material(AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/Sky.shader"));
                AssetDatabase.CreateAsset(sky, skyPath);
            }
            RenderSettings.skybox = sky;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 60f;
            RenderSettings.fogEndDistance = 480f;
            RenderSettings.fogColor = new Color(0.55f, 0.27f, 0.28f);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.45f, 0.35f, 0.45f);

            Vector3 crater = VolcanoPosition + Vector3.up * (60f * VolcanoScale);
            Material smoke = ParticleMaterial("fumaca", false, 0.9f);
            Material glow = ParticleMaterial("brasa", true, 1.4f);

            ParticleSystem plume = Particles("Fumaca", world, crater, smoke, 18f,
                new Vector2(3.6f, 6.5f), new Vector2(16f, 30f), 5f, 130);
            Fade(plume, new Color(0.45f, 0.18f, 0.12f), new Color(0.12f, 0.10f, 0.14f), 0.75f);
            var shape = plume.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 9f;
            shape.radius = 9f;
            shape.rotation = new Vector3(-90f, 0f, 0f);
            var grow = plume.sizeOverLifetime;
            grow.enabled = true;
            grow.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.5f, 1f, 2.1f));
            var wind = plume.velocityOverLifetime;
            wind.enabled = true;
            wind.space = ParticleSystemSimulationSpace.World;
            wind.x = new ParticleSystem.MinMaxCurve(2.3f);
            wind.y = new ParticleSystem.MinMaxCurve(0f);
            wind.z = new ParticleSystem.MinMaxCurve(0f);

            ParticleSystem eruption = Particles("Lava_Jorrando", world, crater + Vector3.down * 6f, glow, 4f,
                new Vector2(14f, 27f), new Vector2(1.3f, 3.5f), 26f, 140);
            Fade(eruption, new Color(1f, 0.75f, 0.2f), new Color(0.9f, 0.15f, 0.02f), 1f);
            var spray = eruption.shape;
            spray.shapeType = ParticleSystemShapeType.Cone;
            spray.angle = 28f;
            spray.radius = 6f;
            spray.rotation = new Vector3(-90f, 0f, 0f);
            var fall = eruption.main;
            fall.gravityModifier = 1.3f;

            // As brasas acompanham o jogador durante a partida.
            ParticleSystem embers = Particles("Brasas_No_Ar", world, new Vector3(0f, 1f, 0f), glow, 7f,
                new Vector2(0f, 0f), new Vector2(0.07f, 0.17f), 45f, 340);
            new GameObject("Erupcao").AddComponent<VolcanoEruption>().Configure(sun, plume, eruption, embers, crater);
            Fade(embers, new Color(1f, 0.62f, 0.18f), new Color(1f, 0.25f, 0.05f), 0.9f);
            var area = embers.shape;
            area.shapeType = ParticleSystemShapeType.Box;
            area.scale = new Vector3(90f, 3f, 90f);
            var rise = embers.velocityOverLifetime;
            rise.enabled = true;
            rise.space = ParticleSystemSimulationSpace.World;
            rise.x = new ParticleSystem.MinMaxCurve(0.2f, 0.9f);
            rise.y = new ParticleSystem.MinMaxCurve(0.3f, 1.0f);
            rise.z = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);

            Motes(world, Crystals, glow, new Color(0.45f, 0.8f, 1f), new Color(0.6f, 0.3f, 1f), 16f);
            Motes(world, Grove, glow, new Color(1f, 0.85f, 0.35f), new Color(1f, 0.55f, 0.1f), 12f);
            Motes(world, Lake, glow, new Color(0.6f, 1f, 0.7f), new Color(0.3f, 0.8f, 0.9f), 9f);
        }

        private static Material OrbMaterial(string name, bool halo)
        {
            string path = $"{MaterialFolder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/Orb.shader"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetFloat("_Halo", halo ? 1f : 0f);
            material.SetFloat("_DstBlend", halo ? 1f : 10f);
            material.renderQueue = halo ? 3001 : 3000;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material LavaMaterial()
        {
            string path = $"{MaterialFolder}/lava_chao.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/Lava.shader"));
                AssetDatabase.CreateAsset(material, path);
            }
            return material;
        }

        private static void BuildSession(Transform world) =>
            BuildSession(new Vector3(0f, Height(0f, 0f) + 0.2f, 0f), _materials["rocha_escura"]);

        /// <summary>
        /// Câmera e partida; <paramref name="rock"/> é o material das lascas de pedra dos golpes e
        /// <paramref name="snow"/> troca os inimigos do vulcão pelos do gelo.
        /// </summary>
        internal static void BuildSession(Vector3 start, Material rock, bool snow = false)
        {
            var camera = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.Skybox;
            camera.nearClipPlane = 0.2f;
            camera.farClipPlane = 800f;
            camera.gameObject.AddComponent<AudioListener>();
            var follow = camera.gameObject.AddComponent<FollowCamera>();

            var session = new GameObject("Partida").AddComponent<GameSession>();
            string crackPath = $"{MaterialFolder}/rachadura.mat";
            var crack = AssetDatabase.LoadAssetAtPath<Material>(crackPath);
            if (crack == null)
            {
                crack = new Material(AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/Crack.shader"));
                AssetDatabase.CreateAsset(crack, crackPath);
            }
            crack.SetColor("_Dark", new Color(0.16f, 0.09f, 0.055f));
            EditorUtility.SetDirty(crack);
            var effects = new TransformationAssets
            {
                crack = crack,
                aura = ParticleMaterial("aura", true, 1.3f),
                rock = rock,
                bolt = ParticleMaterial("raio", true, 0.2f)
            };

            Material gem = Material("cristal", new Color(0.3f, 0.85f, 1f), new Color(0.6f, 0.6f, 0.9f));
            gem.SetColor("_EmissionColor", new Color(0.05f, 0.35f, 0.5f));
            var combat = new CombatAssets
            {
                enemies = EnemyBuilder.Build(snow),
                glow = ParticleMaterial("brilho", true, 1.1f),
                bolt = ParticleMaterial("raio", true, 0.2f),
                gem = gem,
                orbCore = OrbMaterial("orbe_miolo", false),
                orbHalo = OrbMaterial("orbe_halo", true),
                rock = rock,
                lava = LavaMaterial(),
                beam = BeamMaterial()
            };
            session.Configure(start, follow, effects, combat);
        }
    }
}
