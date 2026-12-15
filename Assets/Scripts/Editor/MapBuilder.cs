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
            if (!assetPath.StartsWith(MapBuilder.ModelFolder + "/", StringComparison.Ordinal)) return;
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

        private const float ArenaRadius = 55f;
        private const float HalfSize = 130f;
        private const int Cells = 210;

        [Serializable] private class Entry { public string name, color, shade, emission; public float wind; public bool twoSided; }
        [Serializable] private class Palette { public Entry[] materials; }

        private static Dictionary<string, Material> _materials;

        [MenuItem("Aura Survivors/Gerar mapa")]
        public static void Build()
        {
            Directory.CreateDirectory(MaterialFolder);
            Directory.CreateDirectory(MapFolder);
            AssetDatabase.Refresh();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            _materials = BuildMaterials();

            var world = new GameObject("Mapa").transform;
            BuildTerrain(world);
            BuildBoundary(world);
            Physics.SyncTransforms();
            var random = new Random(12);
            BuildSolidProps(world, random);
            BuildVegetation(world, random);
            BuildVolcano(world);
            BuildAtmosphere(world);
            BuildSession(world);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("MAPA gerado");
        }

        // ------------------------------------------------------------ terreno

        private static float Smooth(float from, float to, float value) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, value));

        private static float Mound(float x, float z, float cx, float cz, float radius, float height) =>
            height * (1f - Smooth(0f, radius, Vector2.Distance(new Vector2(x, z), new Vector2(cx, cz))));

        public static float Height(float x, float z)
        {
            float r = Mathf.Sqrt(x * x + z * z);
            float height = (Mathf.PerlinNoise(x * 0.045f + 9f, z * 0.045f + 3f) - 0.5f) * 1.8f * Smooth(4f, 16f, r);

            // Morrotes dentro da arena, para sentir as encostas.
            height += Mound(x, z, 19f, 15f, 10f, 2.6f);
            height += Mound(x, z, -23f, -9f, 12f, 3.2f);
            height += Mound(x, z, 8f, -28f, 9f, 2.0f);

            // Serra em volta, mais baixa na direção do vulcão para não escondê-lo.
            float north = r > 1f ? Smooth(0.55f, 0.95f, z / r) : 0f;
            float rim = Smooth(ArenaRadius - 1f, ArenaRadius + 30f, r);
            height += rim * (6f + 11f * Mathf.PerlinNoise(x * 0.03f, z * 0.03f)) * (1f - 0.8f * north);
            return height;
        }

        private static void BuildTerrain(Transform world)
        {
            int side = Cells + 1;
            var vertices = new Vector3[side * side];
            var colors = new Color[side * side];
            var grassA = new Color(0.27f, 0.42f, 0.19f);
            var grassB = new Color(0.42f, 0.50f, 0.20f);
            var dirt = new Color(0.45f, 0.30f, 0.21f);
            var rock = new Color(0.36f, 0.30f, 0.34f);
            var ash = new Color(0.20f, 0.15f, 0.18f);

            for (int z = 0; z < side; z++)
                for (int x = 0; x < side; x++)
                {
                    float wx = Mathf.Lerp(-HalfSize, HalfSize, (float)x / Cells);
                    float wz = Mathf.Lerp(-HalfSize, HalfSize, (float)z / Cells);
                    float h = Height(wx, wz);
                    int i = z * side + x;
                    vertices[i] = new Vector3(wx, h, wz);

                    Color color = Color.Lerp(grassA, grassB, Smooth(0.35f, 0.65f, Mathf.PerlinNoise(wx * 0.09f, wz * 0.09f)));
                    float path = Mathf.Abs(Mathf.PerlinNoise(wx * 0.028f + 40f, wz * 0.028f + 40f) - 0.5f);
                    color = Color.Lerp(dirt, color, Smooth(0.015f, 0.065f, path));
                    color = Color.Lerp(color, rock, Smooth(3.5f, 9f, h));
                    color = Color.Lerp(color, ash, Smooth(48f, 105f, wz + 12f * Mathf.PerlinNoise(wx * 0.06f, wz * 0.06f)));
                    color *= 0.92f + 0.16f * Mathf.PerlinNoise(wx * 0.45f, wz * 0.45f);
                    colors[i] = color.linear;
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
            const int count = 64;
            float width = 2f * Mathf.PI * ArenaRadius / count * 1.15f;
            for (int i = 0; i < count; i++)
            {
                float angle = 360f * i / count;
                var wall = new GameObject("Parede").AddComponent<BoxCollider>();
                wall.transform.SetParent(parent, false);
                wall.transform.rotation = Quaternion.Euler(0f, angle, 0f);
                wall.transform.position = wall.transform.forward * (ArenaRadius + 1f);
                wall.size = new Vector3(width, 40f, 2f);
                wall.center = new Vector3(0f, 12f, 0f);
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
                material.SetFloat("_Pulse", entry.name == "lava" ? 0.28f : 0f);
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

        private static float Range(Random random, float min, float max) => min + (max - min) * (float)random.NextDouble();

        /// <summary>Sorteia um ponto num anel, longe dos já ocupados.</summary>
        private static bool Find(Random random, List<Vector3> taken, float min, float max, float spacing, out Vector3 point)
        {
            for (int attempt = 0; attempt < 60; attempt++)
            {
                float angle = Range(random, 0f, Mathf.PI * 2f);
                float radius = Mathf.Sqrt(Range(random, min * min, max * max));
                float x = Mathf.Cos(angle) * radius, z = Mathf.Sin(angle) * radius;
                point = new Vector3(x, Height(x, z), z);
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

        private static void Trunk(GameObject instance, Vector3 position, float radius, float height, Transform parent)
        {
            var trunk = new GameObject("Obstaculo_Arvore").AddComponent<CapsuleCollider>();
            trunk.transform.SetParent(parent, false);
            trunk.transform.position = position;
            trunk.radius = radius;
            trunk.height = height;
            trunk.center = new Vector3(0f, height * 0.5f - 0.2f, 0f);
        }

        private static void BuildSolidProps(Transform world, Random random)
        {
            var parent = new GameObject("Solidos").transform;
            parent.SetParent(world, false);
            var taken = new List<Vector3>();
            string[] trees = { "ArvoreFrondosa", "ArvoreFrondosa", "Pinheiro", "Palmeira" };

            // Árvores dentro da arena, com tronco sólido.
            for (int i = 0; i < 46; i++)
            {
                if (!Find(random, taken, 11f, ArenaRadius - 3f, 6.5f, out Vector3 p)) continue;
                float scale = Range(random, 0.85f, 1.3f);
                GameObject tree = Spawn(trees[random.Next(trees.Length)], parent, p, Range(random, 0f, 360f), scale);
                Static(tree);
                Trunk(tree, p, 0.34f * scale, 4f * scale, parent);
            }

            // Troncos queimados perto do vulcão.
            for (int i = 0; i < 12; i++)
            {
                float x = Range(random, -34f, 34f), z = Range(random, 30f, 50f);
                var p = new Vector3(x, Height(x, z), z);
                if (taken.Any(o => Vector3.Distance(o, p) < 4f)) continue;
                taken.Add(p);
                float scale = Range(random, 0.8f, 1.2f);
                GameObject stump = Spawn("TroncoQueimado", parent, p, Range(random, 0f, 360f), scale);
                Static(stump);
                Trunk(stump, p, 0.3f * scale, 3f * scale, parent);
            }

            // Rochas sólidas.
            for (int i = 0; i < 34; i++)
            {
                if (!Find(random, taken, 9f, ArenaRadius - 2f, 4.5f, out Vector3 p)) continue;
                string model = random.NextDouble() < 0.4 ? "RochaGrande" : "RochaMedia";
                GameObject rock = Spawn(model, parent, p, Range(random, 0f, 360f), Range(random, 0.7f, 1.35f));
                Static(rock);
                foreach (MeshFilter filter in rock.GetComponentsInChildren<MeshFilter>())
                {
                    var collider = filter.gameObject.AddComponent<MeshCollider>();
                    collider.sharedMesh = filter.sharedMesh;
                    collider.convex = true;
                }
            }

            // Pedregulhos soltos: corpos físicos que rolam e podem ser empurrados.
            for (int i = 0; i < 18; i++)
            {
                if (!Find(random, taken, 5f, 34f, 3.5f, out Vector3 p)) continue;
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

            // Floresta fora da arena: só visual. Fica afastada para não tampar a câmera,
            // que passa além da borda quando o personagem está encostado nela.
            for (int i = 0; i < 330; i++)
            {
                if (!Find(random, taken, ArenaRadius + 12f, 114f, 4.2f, out Vector3 p)) continue;
                if (p.z > 45f && Mathf.Abs(p.x) < p.z * 0.55f && random.NextDouble() < 0.85) continue; // vista do vulcão
                string model = random.NextDouble() < 0.65 ? "Pinheiro" : "ArvoreFrondosa";
                Static(Spawn(model, parent, p, Range(random, 0f, 360f), Range(random, 0.9f, 1.6f)));
            }
        }

        private static void Static(GameObject root)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>())
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
        }

        /// <summary>Capim, arbustos, samambaias e flores, unidos por setor e material.</summary>
        private static void BuildVegetation(Transform world, Random random)
        {
            var parent = new GameObject("Vegetacao").transform;
            parent.SetParent(world, false);
            var groups = new Dictionary<(int, int, Material), List<CombineInstance>>();

            void Scatter(string model, int count, float min, float max, float minScale, float maxScale)
            {
                GameObject template = Spawn(model, parent, Vector3.zero, 0f, 1f);
                var filter = template.GetComponentInChildren<MeshFilter>();
                var renderer = filter.GetComponent<MeshRenderer>();
                Matrix4x4 local = filter.transform.localToWorldMatrix;

                for (int i = 0; i < count; i++)
                {
                    float angle = Range(random, 0f, Mathf.PI * 2f);
                    float radius = Mathf.Sqrt(Range(random, min * min, max * max));
                    float x = Mathf.Cos(angle) * radius, z = Mathf.Sin(angle) * radius;
                    if (z > 50f && random.NextDouble() < 0.75) continue; // solo de cinzas
                    Matrix4x4 place = Matrix4x4.TRS(new Vector3(x, Height(x, z) - 0.03f, z),
                        Quaternion.Euler(0f, Range(random, 0f, 360f), 0f),
                        Vector3.one * Range(random, minScale, maxScale));
                    for (int sub = 0; sub < filter.sharedMesh.subMeshCount; sub++)
                    {
                        var key = (Mathf.FloorToInt(x / 30f), Mathf.FloorToInt(z / 30f), renderer.sharedMaterials[sub]);
                        if (!groups.TryGetValue(key, out List<CombineInstance> list))
                            groups[key] = list = new List<CombineInstance>();
                        list.Add(new CombineInstance { mesh = filter.sharedMesh, subMeshIndex = sub, transform = place * local });
                    }
                }
                Object.DestroyImmediate(template);
            }

            Scatter("Capim", 2600, 2f, 72f, 0.8f, 1.35f);
            Scatter("Arbusto", 150, 8f, 75f, 0.6f, 1.15f);
            Scatter("Samambaia", 170, 6f, 62f, 0.7f, 1.2f);
            Scatter("Flores", 120, 4f, 50f, 0.8f, 1.2f);

            string path = $"{MapFolder}/ValeDaBrasa_Vegetacao.asset";
            AssetDatabase.DeleteAsset(path);
            var container = new Mesh { name = "Vegetacao" };
            AssetDatabase.CreateAsset(container, path);

            int index = 0;
            foreach (var group in groups)
            {
                var mesh = new Mesh { name = "Setor" + index++, indexFormat = IndexFormat.UInt32 };
                mesh.CombineMeshes(group.Value.ToArray(), true, true);
                AssetDatabase.AddObjectToAsset(mesh, path);
                var patch = new GameObject(mesh.name, typeof(MeshFilter), typeof(MeshRenderer));
                patch.transform.SetParent(parent, false);
                patch.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = patch.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = group.Key.Item3;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        private static void SaveAsset(Object asset, string path)
        {
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(asset, path);
        }

        // ------------------------------------------------------------ vulcão e atmosfera

        // Longe e baixo o bastante para a cratera aparecer inteira na visão panorâmica.
        private const float VolcanoScale = 0.78f;
        private static readonly Vector3 VolcanoPosition = new Vector3(0f, -2f, 198f);

        private static void BuildVolcano(Transform world)
        {
            // Girado 180°: os rios de lava ficam virados para a arena.
            GameObject volcano = Spawn("Vulcao", world, VolcanoPosition, 180f, VolcanoScale);
            foreach (Renderer renderer in volcano.GetComponentsInChildren<Renderer>())
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            Static(volcano);
        }

        private static Material ParticleMaterial(string name, bool additive, float softness)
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

        private static ParticleSystem Particles(string name, Transform parent, Vector3 position, Material material,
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

        private static void Fade(ParticleSystem system, Color start, Color end, float alpha)
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(start, 0f), new GradientColorKey(end, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(alpha, 0.15f), new GradientAlphaKey(0f, 1f) });
            var color = system.colorOverLifetime;
            color.enabled = true;
            color.color = gradient;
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
            RenderSettings.fogStartDistance = 45f;
            RenderSettings.fogEndDistance = 300f;
            RenderSettings.fogColor = new Color(0.55f, 0.27f, 0.28f);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.45f, 0.35f, 0.45f);

            Vector3 crater = VolcanoPosition + Vector3.up * (60f * VolcanoScale);
            Material smoke = ParticleMaterial("fumaca", false, 0.9f);
            Material glow = ParticleMaterial("brasa", true, 1.4f);

            ParticleSystem plume = Particles("Fumaca", world, crater, smoke, 18f,
                new Vector2(2.5f, 4.5f), new Vector2(11f, 21f), 5f, 130);
            Fade(plume, new Color(0.45f, 0.18f, 0.12f), new Color(0.12f, 0.10f, 0.14f), 0.75f);
            var shape = plume.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 9f;
            shape.radius = 6f;
            shape.rotation = new Vector3(-90f, 0f, 0f);
            var grow = plume.sizeOverLifetime;
            grow.enabled = true;
            grow.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.5f, 1f, 2.1f));
            var wind = plume.velocityOverLifetime;
            wind.enabled = true;
            wind.space = ParticleSystemSimulationSpace.World;
            wind.x = new ParticleSystem.MinMaxCurve(1.6f);
            wind.y = new ParticleSystem.MinMaxCurve(0f);
            wind.z = new ParticleSystem.MinMaxCurve(0f);

            ParticleSystem eruption = Particles("Lava_Jorrando", world, crater + Vector3.down * 4f, glow, 4f,
                new Vector2(10f, 19f), new Vector2(0.9f, 2.4f), 26f, 140);
            Fade(eruption, new Color(1f, 0.75f, 0.2f), new Color(0.9f, 0.15f, 0.02f), 1f);
            var spray = eruption.shape;
            spray.shapeType = ParticleSystemShapeType.Cone;
            spray.angle = 28f;
            spray.radius = 4f;
            spray.rotation = new Vector3(-90f, 0f, 0f);
            var fall = eruption.main;
            fall.gravityModifier = 1.3f;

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

        private static void BuildSession(Transform world)
        {
            var camera = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.Skybox;
            camera.nearClipPlane = 0.2f;
            camera.farClipPlane = 700f;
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
                rock = _materials["rocha_escura"]
            };

            Material gem = Material("cristal", new Color(0.3f, 0.85f, 1f), new Color(0.6f, 0.6f, 0.9f));
            gem.SetColor("_EmissionColor", new Color(0.05f, 0.35f, 0.5f));
            var combat = new CombatAssets
            {
                enemies = EnemyBuilder.Build(),
                glow = ParticleMaterial("brilho", true, 1.1f),
                bolt = ParticleMaterial("raio", true, 0.2f),
                gem = gem,
                orbCore = OrbMaterial("orbe_miolo", false),
                orbHalo = OrbMaterial("orbe_halo", true),
                rock = _materials["rocha_escura"],
                lava = LavaMaterial()
            };
            session.Configure(new Vector3(0f, Height(0f, 0f) + 0.2f, 0f), follow, effects, combat);
        }
    }
}
