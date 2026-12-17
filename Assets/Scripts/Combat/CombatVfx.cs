using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace AuraSurvivors.Combat
{
    /// <summary>Raios, anéis de impacto, poças de magma e faíscas, todos reaproveitados.</summary>
    public sealed class CombatVfx : MonoBehaviour
    {
        private const int RingSegments = 48;

        private sealed class Bolt { public LineRenderer Line; public float Age, Life; public Color Color; }

        private sealed class Disc
        {
            public GameObject Go;
            public Mesh Mesh;
            public float Age, Life, Radius;
            public Color Color;
            public bool Ring;
            public Vector3 Center;
        }

        /// <summary>Um bastão de luz rodando, com duas "sombras" atrás que dão o borrão do giro.</summary>
        private sealed class Staff
        {
            public LineRenderer[] Lines;
            public Transform Around;
            public float Age, Life, Radius;
            public Color Color;
        }

        private readonly List<Staff> _staffs = new List<Staff>();
        private readonly List<Bolt> _bolts = new List<Bolt>();
        private readonly List<Disc> _discs = new List<Disc>();
        private CombatAssets _assets;
        private ArenaGround _ground;
        private ParticleSystem _sparks;
        private EnergyWave _wave;

        /// <summary>O visual da Onda Celeste (criado no primeiro uso).</summary>
        public EnergyWave Wave => _wave != null ? _wave : (_wave = EnergyWave.Create(transform, _assets.beam != null ? _assets.beam : _assets.glow));

        public void Init(CombatAssets assets, ArenaGround ground)
        {
            _assets = assets;
            _ground = ground;
            _sparks = CreateSparks();
        }

        // ------------------------------------------------------------ faíscas

        private ParticleSystem CreateSparks()
        {
            var go = new GameObject("Faiscas");
            go.transform.SetParent(transform, false);
            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.startLifetime = 0.5f;
            main.startSpeed = 0f;
            main.gravityModifier = 0.8f;
            main.maxParticles = 1200;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = system.emission;
            emission.enabled = false;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _assets.glow;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            system.Play();
            return system;
        }

        public void Sparks(Vector3 position, Color color, int count, float speed = 4f, float size = 0.22f)
        {
            for (int i = 0; i < count; i++)
            {
                Vector3 way = Random.onUnitSphere;
                way.y = Mathf.Abs(way.y);
                _sparks.Emit(new ParticleSystem.EmitParams
                {
                    position = position,
                    velocity = way * Random.Range(speed * 0.4f, speed),
                    startSize = Random.Range(size * 0.5f, size * 1.4f),
                    startColor = color,
                    startLifetime = Random.Range(0.25f, 0.6f)
                }, 1);
            }
        }

        // ------------------------------------------------------------ raios

        public void Lightning(Vector3 from, Vector3 to, Color color, float width = 0.45f)
        {
            Bolt bolt = _bolts.Find(b => !b.Line.enabled);
            if (bolt == null)
            {
                var line = new GameObject("Raio").AddComponent<LineRenderer>();
                line.transform.SetParent(transform, false);
                line.sharedMaterial = _assets.bolt;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.useWorldSpace = true;
                line.numCapVertices = 2;
                bolt = new Bolt { Line = line };
                _bolts.Add(bolt);
            }

            const int points = 14;
            bolt.Line.positionCount = points;
            float jag = Mathf.Min(0.7f, Vector3.Distance(from, to) * 0.07f);
            for (int i = 0; i < points; i++)
            {
                float t = i / (points - 1f);
                Vector3 point = Vector3.Lerp(from, to, t);
                if (i > 0 && i < points - 1) point += Random.insideUnitSphere * jag;
                bolt.Line.SetPosition(i, point);
            }
            bolt.Line.widthMultiplier = width;
            bolt.Color = color;
            bolt.Age = 0f;
            bolt.Life = 0.18f;
            bolt.Line.startColor = bolt.Line.endColor = color;
            bolt.Line.enabled = true;
        }

        // ------------------------------------------------------------ bastão

        /// <summary>Dá duas voltas com um bastão de luz em torno de quem o segura.</summary>
        public void Whirl(Transform around, float radius, Color color, float life)
        {
            Staff staff = _staffs.Find(s => !s.Lines[0].enabled);
            if (staff == null)
            {
                staff = new Staff { Lines = new LineRenderer[3] };
                for (int i = 0; i < staff.Lines.Length; i++)
                {
                    var line = new GameObject("Bastao").AddComponent<LineRenderer>();
                    line.transform.SetParent(transform, false);
                    line.sharedMaterial = _assets.bolt;
                    line.shadowCastingMode = ShadowCastingMode.Off;
                    line.useWorldSpace = true;
                    line.numCapVertices = 4;
                    line.positionCount = 5;
                    // Grosso nas ponteiras, fino no meio.
                    line.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.14f, 0.55f),
                        new Keyframe(0.86f, 0.55f), new Keyframe(1f, 1f));
                    staff.Lines[i] = line;
                }
                _staffs.Add(staff);
            }
            staff.Around = around;
            staff.Radius = radius;
            staff.Color = color;
            staff.Life = life;
            staff.Age = 0f;
            foreach (LineRenderer line in staff.Lines) line.enabled = true;
            Turn(staff);
        }

        private static void Turn(Staff staff)
        {
            Vector3 center = staff.Around.position + Vector3.up * 0.75f;
            float progress = staff.Age / staff.Life;
            for (int i = 0; i < staff.Lines.Length; i++)
            {
                float angle = (progress * 720f - i * 24f) * Mathf.Deg2Rad;
                var way = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                LineRenderer line = staff.Lines[i];
                for (int p = 0; p < 5; p++)
                    line.SetPosition(p, center + way * (staff.Radius * (p / 2f - 1f)));
                line.widthMultiplier = 0.34f - 0.07f * i;
                Color color = staff.Color;
                color.a = (i == 0 ? 1f : 0.45f / i) * Mathf.Clamp01((1f - progress) * 4f);
                line.startColor = line.endColor = color;
            }
        }

        // ------------------------------------------------------------ anéis e poças

        /// <summary>Onda que se abre no chão.</summary>
        public void Ring(Vector3 center, float radius, Color color, float life = 0.35f) =>
            Show(center, radius, color, life, true);

        /// <summary>Poça incandescente que fica ardendo.</summary>
        public void Pool(Vector3 center, float radius, Color color, float life) =>
            Show(center, radius, color, life, false);

        private void Show(Vector3 center, float radius, Color color, float life, bool ring)
        {
            Disc disc = _discs.Find(d => !d.Go.activeSelf);
            if (disc == null)
            {
                var go = new GameObject("Disco", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(transform, false);
                var mesh = BuildMesh();
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = _assets.glow;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                disc = new Disc { Go = go, Mesh = mesh };
                _discs.Add(disc);
            }
            disc.Center = center;
            disc.Radius = radius;
            disc.Color = color;
            disc.Life = life;
            disc.Age = 0f;
            disc.Ring = ring;
            disc.Go.SetActive(true);
            Shape(disc);
        }

        private static Mesh BuildMesh()
        {
            // Três círculos concêntricos: interior, crista e borda.
            const int stride = RingSegments + 1;
            var mesh = new Mesh { name = "Disco" };
            var vertices = new Vector3[stride * 3];
            var uv = new Vector2[stride * 3];
            for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(0.5f, 0.5f);
            var triangles = new int[RingSegments * 12];
            int t = 0;
            for (int band = 0; band < 2; band++)
                for (int s = 0; s < RingSegments; s++)
                {
                    int a = band * stride + s, b = a + stride;
                    triangles[t++] = a; triangles[t++] = b; triangles[t++] = b + 1;
                    triangles[t++] = a; triangles[t++] = b + 1; triangles[t++] = a + 1;
                }
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.triangles = triangles;
            mesh.MarkDynamic();
            return mesh;
        }

        private void Shape(Disc disc)
        {
            const int stride = RingSegments + 1;
            float progress = disc.Age / disc.Life;
            float radius, inner, middle;
            float alpha, centerAlpha;
            if (disc.Ring)
            {
                radius = disc.Radius * Mathf.Sqrt(Mathf.Clamp01(progress * 1.25f));
                inner = 0.55f;
                middle = 0.86f;
                alpha = 1f - progress;
                centerAlpha = 0f;
            }
            else
            {
                radius = disc.Radius * Mathf.Clamp01(disc.Age * 6f);
                inner = 0.05f;
                middle = 0.6f;
                alpha = Mathf.Clamp01((disc.Life - disc.Age) / 0.8f) * (0.75f + 0.25f * Mathf.Sin(disc.Age * 11f));
                centerAlpha = alpha * 0.85f;
            }

            var vertices = new Vector3[stride * 3];
            var colors = new Color[stride * 3];
            for (int s = 0; s < stride; s++)
            {
                float angle = s * Mathf.PI * 2f / RingSegments;
                var way = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                for (int band = 0; band < 3; band++)
                {
                    float scale = band == 0 ? inner : band == 1 ? middle : 1f;
                    Vector3 p = disc.Center + way * (radius * scale);
                    p.y = _ground.Height(p.x, p.z) + 0.12f;
                    int i = band * stride + s;
                    vertices[i] = p;
                    Color color = disc.Color;
                    color.a *= band == 0 ? centerAlpha : band == 1 ? alpha : 0f;
                    colors[i] = color;
                }
            }
            disc.Mesh.vertices = vertices;
            disc.Mesh.colors = colors;
            disc.Mesh.RecalculateBounds();
        }

        private void Update()
        {
            float deltaTime = Time.deltaTime;
            if (deltaTime <= 0f) return;
            foreach (Bolt bolt in _bolts)
            {
                if (!bolt.Line.enabled) continue;
                bolt.Age += deltaTime;
                if (bolt.Age >= bolt.Life)
                {
                    bolt.Line.enabled = false;
                    continue;
                }
                Color color = bolt.Color;
                color.a *= 1f - bolt.Age / bolt.Life;
                bolt.Line.startColor = bolt.Line.endColor = color;
            }
            foreach (Staff staff in _staffs)
            {
                if (!staff.Lines[0].enabled) continue;
                staff.Age += deltaTime;
                if (staff.Age >= staff.Life)
                    foreach (LineRenderer line in staff.Lines) line.enabled = false;
                else Turn(staff);
            }
            foreach (Disc disc in _discs)
            {
                if (!disc.Go.activeSelf) continue;
                disc.Age += deltaTime;
                if (disc.Age >= disc.Life) disc.Go.SetActive(false);
                else Shape(disc);
            }
        }

        private void OnDestroy()
        {
            foreach (Disc disc in _discs) Destroy(disc.Mesh);
        }
    }
}
