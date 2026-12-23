using System.Collections.Generic;
using AuraSurvivors.Audio;
using AuraSurvivors.Combat;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace AuraSurvivors.Game
{
    /// <summary>
    /// Fúria do vulcão, ligada pela última transformação: o céu escurece, a cratera jorra e
    /// bombas de lava caem na arena, deixando poças ardendo. É cenário: não causa dano.
    /// </summary>
    public sealed class VolcanoEruption : MonoBehaviour
    {
        private const float TransitionSeconds = 2.5f;
        private const float BombInterval = 0.42f;
        private static readonly int Global = Shader.PropertyToID("_Eruption");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        [SerializeField] private Light sun;
        [SerializeField] private ParticleSystem plume, spray, embers;
        [SerializeField] private Vector3 crater;

        private sealed class Bomb
        {
            public GameObject Go;
            public Transform Rock;
            public TrailRenderer Trail;
            public Vector3 From, To;
            public float Age, Duration, Height, Size;
        }

        private sealed class Puddle
        {
            public GameObject Go;
            public Mesh Mesh;
            public MeshRenderer Renderer;
            public float Age, Life, Seed;
        }

        private const int Around = 28, Rings = 5;
        private readonly List<Bomb> _bombs = new List<Bomb>();
        private readonly List<Puddle> _puddles = new List<Puddle>();
        private MaterialPropertyBlock _block;
        private CombatAssets _assets;
        private CombatVfx _vfx;
        private ArenaGround _ground;
        private Transform _player;
        private FollowCamera _camera;
        private Transform _glow;
        private Mesh _sphere, _cube;
        private Color _sunColor, _ambient, _fog;
        private float _sunIntensity;
        private float _nextBomb;
        private ParticleSystem.MinMaxCurve _spraySpeed, _spraySize;

        /// <summary>De 0 (vale calmo) a 1 (erupção completa).</summary>
        public float Amount { get; private set; }
        public bool Active { get; private set; }
        /// <summary>Bombas que já atingiram o chão (usado pelo teste).</summary>
        public int Impacts { get; private set; }

        public void Configure(Light light, ParticleSystem smoke, ParticleSystem lava, ParticleSystem sparks, Vector3 mouth)
        {
            sun = light;
            plume = smoke;
            spray = lava;
            embers = sparks;
            crater = mouth;
        }

        public void Init(CombatAssets assets, CombatVfx vfx, ArenaGround ground, Transform player, FollowCamera camera)
        {
            _assets = assets;
            _vfx = vfx;
            _ground = ground;
            _player = player;
            _camera = camera;
            _sunColor = sun.color;
            _sunIntensity = sun.intensity;
            _ambient = RenderSettings.ambientLight;
            _fog = RenderSettings.fogColor;
            _sphere = PrimitiveMesh(PrimitiveType.Sphere);
            _cube = PrimitiveMesh(PrimitiveType.Cube);
            _glow = Sphere(transform, "ClaraoDaCratera", assets.orbHalo, new Color(1f, 0.33f, 0.04f, 1f));
            _glow.position = crater;
            _glow.gameObject.SetActive(false);
            _spraySpeed = spray.main.startSpeed;
            _spraySize = spray.main.startSize;
            SetLimit(spray, 900);
            SetLimit(plume, 300);
            SetLimit(embers, 1500);
            Shader.SetGlobalFloat(Global, 0f);
        }

        public void SetActive(bool active)
        {
            if (active == Active || _assets == null) return;
            Active = active;
            if (active)
            {
                GameAudio.Play("erupcao", 0.9f, 0f, 0f);
                GameAudio.Ambience("vulcao_furia", 0.5f);
                _camera.Shake(0.45f, 2.5f);
                _nextBomb = 0.8f;
            }
            else
            {
                GameAudio.Ambience("ambiente");
            }
        }

        private void OnDestroy()
        {
            Shader.SetGlobalFloat(Global, 0f);
            foreach (Puddle puddle in _puddles) Destroy(puddle.Mesh);
        }

        private static void SetLimit(ParticleSystem system, int max)
        {
            var main = system.main;
            main.maxParticles = max;
        }

        private static Mesh PrimitiveMesh(PrimitiveType type)
        {
            GameObject temporary = GameObject.CreatePrimitive(type);
            Mesh mesh = temporary.GetComponent<MeshFilter>().sharedMesh;
            Destroy(temporary);
            return mesh;
        }

        private void Update()
        {
            float deltaTime = Time.deltaTime;
            if (deltaTime <= 0f || _assets == null) return;

            float wanted = Active ? 1f : 0f;
            if (!Mathf.Approximately(Amount, wanted))
            {
                Amount = Mathf.MoveTowards(Amount, wanted, deltaTime / TransitionSeconds);
                Apply();
            }
            Cool(deltaTime);
            embers.transform.position = new Vector3(_player.position.x, _player.position.y + 1f, _player.position.z);
            if (Amount > 0f)
                _glow.localScale = Vector3.one * (Amount * (68f + 9f * Mathf.Sin(Time.time * 7f)));

            if (Active && (_nextBomb -= deltaTime) <= 0f)
            {
                _nextBomb = BombInterval * Random.Range(0.6f, 1.4f);
                Throw();
            }
            foreach (Bomb bomb in _bombs)
                if (bomb.Go.activeSelf) Fly(bomb, deltaTime);
        }

        private void Apply()
        {
            Shader.SetGlobalFloat(Global, Amount);
            sun.color = Color.Lerp(_sunColor, new Color(1f, 0.4f, 0.24f), Amount);
            sun.intensity = Mathf.Lerp(_sunIntensity, 0.55f, Amount);
            RenderSettings.ambientLight = Color.Lerp(_ambient, new Color(0.22f, 0.10f, 0.12f), Amount);
            RenderSettings.fogColor = Color.Lerp(_fog, new Color(0.17f, 0.035f, 0.025f), Amount);
            _glow.gameObject.SetActive(Amount > 0f);

            var emission = spray.emission;
            emission.rateOverTime = Mathf.Lerp(26f, 190f, Amount);
            var main = spray.main;
            main.startSpeed = Grown(_spraySpeed, Mathf.Lerp(1f, 2.1f, Amount));
            main.startSize = Grown(_spraySize, Mathf.Lerp(1f, 2.15f, Amount));

            var smoke = plume.emission;
            smoke.rateOverTime = Mathf.Lerp(5f, 13f, Amount);
            var sparks = embers.emission;
            sparks.rateOverTime = Mathf.Lerp(45f, 210f, Amount);
        }

        private static ParticleSystem.MinMaxCurve Grown(ParticleSystem.MinMaxCurve curve, float factor) =>
            new ParticleSystem.MinMaxCurve(curve.constantMin * factor, curve.constantMax * factor);

        // ------------------------------------------------------------ bombas de lava

        private Transform Sphere(Transform parent, string name, Material material, Color color)
        {
            Transform part = Part(parent, name, _sphere, material);
            var block = new MaterialPropertyBlock();
            block.SetColor(ColorId, color);
            part.GetComponent<MeshRenderer>().SetPropertyBlock(block);
            return part;
        }

        private static Transform Part(Transform parent, string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return go.transform;
        }

        private Bomb Create()
        {
            var go = new GameObject("BombaDeLava");
            go.transform.SetParent(transform, false);
            var color = new Color(1f, 0.36f, 0.03f, 1f);
            Sphere(go.transform, "Miolo", _assets.orbCore, color);
            Sphere(go.transform, "Halo", _assets.orbHalo, color).localScale = Vector3.one * 2.4f;
            Transform rock = Part(go.transform, "Rocha", _cube, _assets.rock);
            rock.localScale = Vector3.one * 0.8f;

            var trail = go.AddComponent<TrailRenderer>();
            trail.sharedMaterial = _assets.bolt;
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.time = 0.45f;
            trail.minVertexDistance = 0.3f;
            trail.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);
            trail.startColor = new Color(1f, 0.55f, 0.08f, 0.9f);
            trail.endColor = new Color(0.8f, 0.08f, 0f, 0f);
            return new Bomb { Go = go, Rock = rock, Trail = trail };
        }

        private void Throw()
        {
            Bomb bomb = _bombs.Find(b => !b.Go.activeSelf);
            if (bomb == null) _bombs.Add(bomb = Create());

            // A maioria cai na frente da câmera, para ser vista.
            float facing = _camera.transform.eulerAngles.y;
            float angle = Random.value < 0.7f ? facing + Random.Range(-65f, 65f) : Random.Range(0f, 360f);
            Vector3 to = _player.position + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * Random.Range(5f, 30f);
            Vector2 flat = Vector2.ClampMagnitude(new Vector2(to.x, to.z), ArenaGround.Radius - 2f);
            to = new Vector3(flat.x, _ground.Height(flat.x, flat.y), flat.y);

            bool fromCrater = Random.value < 0.45f;
            bomb.From = fromCrater
                ? crater
                : to + new Vector3(Random.Range(-7f, 7f), Random.Range(24f, 34f), Random.Range(6f, 18f));
            bomb.To = to;
            bomb.Age = 0f;
            bomb.Duration = fromCrater ? 4.2f : 1.4f;
            bomb.Height = fromCrater ? 70f : 2f;
            bomb.Size = Random.Range(0.7f, 1.5f);

            bomb.Go.transform.position = bomb.From;
            bomb.Go.transform.localScale = Vector3.one * bomb.Size;
            bomb.Go.SetActive(true);
            bomb.Trail.Clear();
            bomb.Trail.widthMultiplier = bomb.Size * 1.1f;
        }

        private void Fly(Bomb bomb, float deltaTime)
        {
            bomb.Age += deltaTime;
            float t = bomb.Age / bomb.Duration;
            if (t >= 1f)
            {
                Land(bomb);
                return;
            }
            // Parábola; quem vem do alto acelera na queda.
            float along = bomb.Height > 10f ? t : t * t;
            Vector3 position = Vector3.Lerp(bomb.From, bomb.To, along);
            position.y += 4f * bomb.Height * t * (1f - t);
            bomb.Go.transform.position = position;
            bomb.Rock.Rotate(new Vector3(140f, 220f, 90f) * deltaTime, Space.Self);
        }

        /// <summary>Espalha uma poça de lava moldada ao relevo.</summary>
        private void Spill(Vector3 center, float radius, float life)
        {
            Puddle puddle = _puddles.Find(p => !p.Go.activeSelf);
            if (puddle == null) _puddles.Add(puddle = NewPuddle());

            var vertices = new Vector3[1 + Around * Rings];
            var uv = new Vector2[vertices.Length];
            vertices[0] = new Vector3(center.x, _ground.Height(center.x, center.z) + 0.1f, center.z);
            for (int ring = 0; ring < Rings; ring++)
                for (int i = 0; i < Around; i++)
                {
                    float angle = i * Mathf.PI * 2f / Around;
                    float reach = (ring + 1f) / Rings * 1.3f; // folga para a borda irregular
                    var flat = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * reach;
                    float x = center.x + flat.x * radius, z = center.z + flat.y * radius;
                    int v = 1 + ring * Around + i;
                    vertices[v] = new Vector3(x, _ground.Height(x, z) + 0.1f, z);
                    uv[v] = flat;
                }
            puddle.Mesh.vertices = vertices;
            puddle.Mesh.uv = uv;
            if (puddle.Mesh.GetIndexCount(0) == 0) puddle.Mesh.triangles = PuddleTriangles();
            puddle.Mesh.RecalculateBounds();

            puddle.Age = 0f;
            puddle.Life = life;
            puddle.Seed = Random.value * 50f;
            Paint(puddle, 1f);
            puddle.Go.SetActive(true);
        }

        private Puddle NewPuddle()
        {
            var go = new GameObject("PocaDeLava", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var mesh = new Mesh { name = "Poca" };
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = _assets.lava;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return new Puddle { Go = go, Mesh = mesh, Renderer = renderer };
        }

        private static int[] PuddleTriangles()
        {
            var triangles = new List<int>();
            for (int i = 0; i < Around; i++)
            {
                int next = (i + 1) % Around;
                triangles.AddRange(new[] { 0, 1 + next, 1 + i });
                for (int ring = 0; ring < Rings - 1; ring++)
                {
                    int a = 1 + ring * Around + i, b = 1 + ring * Around + next;
                    int c = a + Around, d = b + Around;
                    triangles.AddRange(new[] { a, d, c, a, b, d });
                }
            }
            return triangles.ToArray();
        }

        private void Paint(Puddle puddle, float heat)
        {
            _block ??= new MaterialPropertyBlock();
            _block.SetFloat("_Fade", heat);
            _block.SetFloat("_Seed", puddle.Seed);
            puddle.Renderer.SetPropertyBlock(_block);
        }

        private void Cool(float deltaTime)
        {
            foreach (Puddle puddle in _puddles)
            {
                if (!puddle.Go.activeSelf) continue;
                puddle.Age += deltaTime;
                if (puddle.Age >= puddle.Life) puddle.Go.SetActive(false);
                else Paint(puddle, Mathf.Clamp01((puddle.Life - puddle.Age) / 2.5f));
            }
        }

        private void Land(Bomb bomb)
        {
            bomb.Go.SetActive(false);
            Impacts++;
            Vector3 point = bomb.To;
            float radius = bomb.Size * 2.1f;
            // No lago a bomba some num grande respingo; em terra firme deixa uma poça.
            if (WaterZone.DepthAt(point, out WaterZone water) > 0.2f) water.Splash(point, 45);
            else Spill(point, radius * 1.3f, Random.Range(3.5f, 6f)); // some logo: o chão precisa continuar legível
            _vfx.Ring(point, radius * 1.7f, new Color(1f, 0.6f, 0.15f));
            _vfx.Sparks(point + Vector3.up * 0.3f, new Color(1f, 0.55f, 0.1f), 18, 8f, 0.35f);

            float distance = Vector3.Distance(point, _player.position);
            GameAudio.Play("lava_cai", Mathf.Lerp(0.6f, 0.12f, distance / 30f), 0.12f, 0.2f);
            if (distance < 12f) _camera.Shake(Mathf.Lerp(0.2f, 0.05f, distance / 12f), 0.35f);
        }
    }
}
