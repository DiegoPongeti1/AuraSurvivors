using System.Collections.Generic;
using AuraSurvivors.Audio;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace AuraSurvivors.Game
{
    /// <summary>
    /// Rachaduras que acompanham o relevo, com lascas de pedra saltando. Elas somem sozinhas.
    /// </summary>
    public sealed class GroundCracks : MonoBehaviour
    {
        private const int PoolSize = 48;
        private const int Segments = 10;
        private const int TextureSize = 256;

        private sealed class Crack
        {
            public Mesh Mesh;
            public MeshRenderer Renderer;
            public float Age, Life, Heat;
        }

        private static readonly int GlowId = Shader.PropertyToID("_Glow");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");

        private readonly List<Crack> _pool = new List<Crack>();
        private readonly Texture2D[] _textures = new Texture2D[4];
        private MaterialPropertyBlock _block;
        private ParticleSystem _debris;
        private Collider _ground;
        private Color _color;
        private int _next;

        /// <summary>Quantas rachaduras já foram abertas (usado pelo teste).</summary>
        public int Total { get; private set; }

        public void Init(Material crack, Material rock, Color color)
        {
            _color = color;
            _block = new MaterialPropertyBlock();
            GameObject terrain = GameObject.Find("Terreno");
            _ground = terrain != null ? terrain.GetComponent<Collider>() : null;

            for (int i = 0; i < _textures.Length; i++) _textures[i] = DrawTexture(31 + i * 17);
            for (int i = 0; i < PoolSize; i++) _pool.Add(CreateCrack(crack, i));
            _debris = CreateDebris(rock);
        }

        private void OnDestroy()
        {
            foreach (Texture2D texture in _textures)
                if (texture != null) Destroy(texture);
            foreach (Crack crack in _pool) Destroy(crack.Mesh);
        }

        /// <summary>Abre uma rachadura sob o ponto, se ali houver chão do terreno por perto.</summary>
        public void Open(Vector3 point, float size, float life, int rocks)
        {
            if (!Sample(point, out float height) || Mathf.Abs(point.y - height) > 0.6f) return;

            Crack crack = _pool[_next];
            _next = (_next + 1) % _pool.Count;
            Shape(crack.Mesh, new Vector3(point.x, height, point.z), size, Random.Range(0f, 360f));
            _block.Clear();
            _block.SetTexture(MainTexId, _textures[Random.Range(0, _textures.Length)]);
            crack.Renderer.SetPropertyBlock(_block);
            crack.Age = 0f;
            crack.Life = life;
            crack.Heat = life * 0.45f;
            crack.Renderer.enabled = true;
            Paint(crack);
            Total++;
            GameAudio.Play("rachar" + Random.Range(1, 4), 0.55f, 0.15f, 0.12f);
            Throw(new Vector3(point.x, height, point.z), size, rocks);
        }

        private void Update()
        {
            foreach (Crack crack in _pool)
            {
                if (!crack.Renderer.enabled) continue;
                crack.Age += Time.deltaTime;
                if (crack.Age >= crack.Life) crack.Renderer.enabled = false;
                else Paint(crack);
            }
        }

        private void Paint(Crack crack)
        {
            float heat = Mathf.Clamp01(1f - crack.Age / crack.Heat);
            float fade = Mathf.Clamp01((crack.Life - crack.Age) / (crack.Life * 0.35f));
            Color glow = _color * heat;
            glow.a = fade;
            crack.Renderer.GetPropertyBlock(_block);
            _block.SetColor(GlowId, glow);
            crack.Renderer.SetPropertyBlock(_block);
        }

        private bool Sample(Vector3 point, out float height)
        {
            height = 0f;
            if (_ground == null ||
                !_ground.Raycast(new Ray(new Vector3(point.x, point.y + 6f, point.z), Vector3.down),
                    out RaycastHit hit, 30f)) return false;
            height = hit.point.y;
            return true;
        }

        private Crack CreateCrack(Material material, int index)
        {
            const int side = Segments + 1;
            var uv = new Vector2[side * side];
            var triangles = new int[Segments * Segments * 6];
            for (int z = 0; z < side; z++)
                for (int x = 0; x < side; x++)
                    uv[z * side + x] = new Vector2((float)x / Segments, (float)z / Segments);
            int t = 0;
            for (int z = 0; z < Segments; z++)
                for (int x = 0; x < Segments; x++)
                {
                    int i = z * side + x;
                    triangles[t++] = i; triangles[t++] = i + side; triangles[t++] = i + side + 1;
                    triangles[t++] = i; triangles[t++] = i + side + 1; triangles[t++] = i + 1;
                }

            var mesh = new Mesh { name = "Rachadura" };
            mesh.vertices = new Vector3[side * side];
            mesh.uv = uv;
            mesh.triangles = triangles;

            var go = new GameObject("Rachadura" + index, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(transform, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.enabled = false;
            return new Crack { Mesh = mesh, Renderer = renderer };
        }

        /// <summary>Molda a malha sobre o terreno, em coordenadas do mundo.</summary>
        private void Shape(Mesh mesh, Vector3 center, float size, float yaw)
        {
            const int side = Segments + 1;
            var vertices = new Vector3[side * side];
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
            for (int z = 0; z < side; z++)
                for (int x = 0; x < side; x++)
                {
                    var local = new Vector3(((float)x / Segments - 0.5f) * size, 0f, ((float)z / Segments - 0.5f) * size);
                    Vector3 world = center + turn * local;
                    world.y = (Sample(world, out float height) ? height : center.y) + 0.05f;
                    vertices[z * side + x] = world;
                }
            mesh.vertices = vertices;
            mesh.RecalculateBounds();
        }

        // ------------------------------------------------------------ lascas

        private ParticleSystem CreateDebris(Material rock)
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Mesh mesh = cube.GetComponent<MeshFilter>().sharedMesh;
            Destroy(cube);

            var go = new GameObject("Lascas");
            go.transform.SetParent(transform, false);
            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.startLifetime = 0.8f;
            main.startSpeed = 0f;
            main.gravityModifier = 2.2f;
            main.maxParticles = 300;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startRotation3D = true;
            var emission = system.emission;
            emission.enabled = false;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = mesh;
            renderer.sharedMaterial = rock;
            system.Play();
            return system;
        }

        private void Throw(Vector3 center, float size, int count)
        {
            for (int i = 0; i < count; i++)
            {
                Vector2 spread = Random.insideUnitCircle;
                var particle = new ParticleSystem.EmitParams
                {
                    position = center + new Vector3(spread.x, 0.05f, spread.y) * (size * 0.3f),
                    velocity = new Vector3(spread.x * 2.5f, Random.Range(2.5f, 6f), spread.y * 2.5f),
                    startSize = Random.Range(0.07f, 0.2f),
                    rotation3D = new Vector3(Random.Range(0f, 360f), Random.Range(0f, 360f), 0f)
                };
                _debris.Emit(particle, 1);
            }
        }

        // ------------------------------------------------------------ desenho da fenda

        /// <summary>Galhos tortos saindo do centro, cada vez mais finos.</summary>
        private static Texture2D DrawTexture(int seed)
        {
            var random = new System.Random(seed);
            var mask = new float[TextureSize * TextureSize];
            var core = new float[TextureSize * TextureSize];
            float Next(float min, float max) => min + (max - min) * (float)random.NextDouble();

            void Stamp(float[] target, Vector2 p, float radius)
            {
                int r = Mathf.CeilToInt(radius + 1f);
                for (int y = (int)p.y - r; y <= (int)p.y + r; y++)
                    for (int x = (int)p.x - r; x <= (int)p.x + r; x++)
                    {
                        if (x < 0 || y < 0 || x >= TextureSize || y >= TextureSize) continue;
                        float value = Mathf.Clamp01(radius + 0.5f - Vector2.Distance(new Vector2(x, y), p));
                        int i = y * TextureSize + x;
                        if (value > target[i]) target[i] = value;
                    }
            }

            void Branch(Vector2 start, float angle, float length, float width, int depth)
            {
                Vector2 p = start;
                const float step = 2f;
                int steps = Mathf.RoundToInt(length / step);
                for (int i = 0; i < steps; i++)
                {
                    if (i % 6 == 5) angle += Next(-0.75f, 0.75f);
                    p += new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * step;
                    float thin = width * (1f - (float)i / steps);
                    Stamp(mask, p, Mathf.Max(0.6f, thin));
                    if (thin > 1.6f) Stamp(core, p, thin * 0.55f);
                    if (depth > 0 && i > 4 && random.NextDouble() < 0.07)
                        Branch(p, angle + Next(0.6f, 1.2f) * (random.NextDouble() < 0.5 ? -1f : 1f),
                            length * 0.45f * (1f - (float)i / steps), thin * 0.65f, depth - 1);
                }
            }

            var center = new Vector2(TextureSize / 2f, TextureSize / 2f);
            const int arms = 7;
            for (int i = 0; i < arms; i++)
                Branch(center, i * Mathf.PI * 2f / arms + Next(-0.3f, 0.3f), Next(84f, 122f), Next(5f, 7.5f), 2);

            var pixels = new Color32[mask.Length];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = new Color32((byte)(mask[i] * 255f), (byte)(core[i] * 255f), 0, 255);
            var texture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, true, true)
                { wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }
    }
}
