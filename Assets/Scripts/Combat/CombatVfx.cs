using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace AuraSurvivors.Combat
{
    /// <summary>Raios, faíscas, marcas no chão, estacas de gelo e clarões, todos reaproveitados.</summary>
    public sealed class CombatVfx : MonoBehaviour
    {
        private static readonly int LightPositions = Shader.PropertyToID("_PowerLightPosition");
        private static readonly int LightColors = Shader.PropertyToID("_PowerLightColor");
        private static readonly int LightCount = Shader.PropertyToID("_PowerLightCount");

        private sealed class Bolt { public LineRenderer Line; public float Age, Life; public Color Color; }

        private sealed class Spike { public Transform Root; public Vector3 Base; public float Age, Life, Size; }

        private struct Flash { public Vector3 Position; public Color Color; public float Range, Age, Life; }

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
        private readonly List<GroundDisc> _discs = new List<GroundDisc>();
        private readonly List<Spike> _spikes = new List<Spike>();
        private readonly Flash[] _lights = new Flash[8];
        private readonly Vector4[] _lightPositions = new Vector4[8], _lightColors = new Vector4[8];
        private Material _groundMaterial, _glowMaterial;
        private CombatAssets _assets;
        private ArenaGround _ground;
        private ParticleSystem _sparks;
        private EnergyWave _wave;

        /// <summary>O visual da Onda Celeste (criado no primeiro uso).</summary>
        public EnergyWave Wave => _wave != null ? _wave : (_wave = EnergyWave.Create(transform, _assets.beam != null ? _assets.beam : _assets.glow));

        /// <summary>Raios e rastros, com brilho acima do branco para o bloom pegar.</summary>
        public Material BoltMaterial { get; private set; }
        /// <summary>Cristal de gelo translúcido (estacas e lâminas).</summary>
        public Material IceMaterial { get; private set; }

        public void Init(CombatAssets assets, ArenaGround ground)
        {
            _assets = assets;
            _ground = ground;
            _groundMaterial = new Material(Resources.Load<Shader>("GroundFx"));
            _glowMaterial = new Material(assets.glow);
            _glowMaterial.SetFloat("_Intensity", 2.2f);
            BoltMaterial = new Material(Resources.Load<Shader>("Bolt"));
            IceMaterial = new Material(Resources.Load<Shader>("Gem"));
            IceMaterial.SetColor("_Color", new Color(0.42f, 0.78f, 1f));
            IceMaterial.SetFloat("_Glow", 0.55f);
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
            main.maxParticles = 2500;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = system.emission;
            emission.enabled = false;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _glowMaterial;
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
                line.sharedMaterial = BoltMaterial;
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
            bolt.Line.widthMultiplier = width * 1.9f; // a claridade em volta do miolo ocupa a maior parte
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
                    line.sharedMaterial = BoltMaterial;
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
                line.widthMultiplier = 0.62f - 0.12f * i;
                Color color = staff.Color;
                color.a = (i == 0 ? 1f : 0.45f / i) * Mathf.Clamp01((1f - progress) * 4f);
                line.startColor = line.endColor = color;
            }
        }

        // ------------------------------------------------------------ chão

        /// <summary>Onda que se abre no chão.</summary>
        public void Ring(Vector3 center, float radius, Color color, float life = 0.35f) =>
            Show(GroundStyle.Shockwave, center, radius * 1.15f, color, life + 0.1f);

        /// <summary>Poça de magma que fica ardendo.</summary>
        public void Pool(Vector3 center, float radius, Color color, float life) =>
            Show(GroundStyle.Magma, center, radius * 1.25f, color, life);

        /// <summary>Placa de gelo sobre o chão.</summary>
        public void Frost(Vector3 center, float radius, Color color, float life) =>
            Show(GroundStyle.Frost, center, radius * 1.2f, color, life);

        /// <summary>Marca de raio: riscos acesos que se apagam depressa.</summary>
        public void Scorch(Vector3 center, float radius, Color color, float life = 0.7f) =>
            Show(GroundStyle.Scorch, center, radius, color, life);

        /// <summary>Área de perigo que vai se enchendo até o golpe.</summary>
        public GroundDisc Warning(Vector3 center, float radius, Color color, float delay) =>
            Show(GroundStyle.Warning, center, radius, color, delay);

        /// <summary>Campo que acompanha alguém (nevasca, couraça); chame Renew para mantê-lo aceso.</summary>
        public GroundDisc Field(Transform around, float radius, Color color, float life) =>
            Show(GroundStyle.Field, around.position, radius, color, life, around);

        private GroundDisc Show(GroundStyle style, Vector3 center, float radius, Color color, float life, Transform follow = null)
        {
            GroundDisc disc = _discs.Find(d => !d.Active);
            if (disc == null) _discs.Add(disc = new GroundDisc(transform, _groundMaterial));
            disc.Show(_ground, style, center, radius, color, life, follow);
            return disc;
        }

        // ------------------------------------------------------------ estacas de gelo

        /// <summary>Cristais que rompem o chão em volta do ponto e depois afundam.</summary>
        public void Spikes(Vector3 center, float radius, int count, float life)
        {
            for (int i = 0; i < count; i++)
            {
                Spike spike = _spikes.Find(s => !s.Root.gameObject.activeSelf);
                if (spike == null)
                    _spikes.Add(spike = new Spike { Root = VfxMeshes.Part(transform, "Estaca", VfxMeshes.Crystal, IceMaterial) });
                float angle = (i + Random.Range(-0.3f, 0.3f)) * Mathf.PI * 2f / count;
                var way = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 point = center + way * (radius * Mathf.Sqrt(Random.Range(0.25f, 1f)));
                point.y = _ground.Height(point.x, point.z);
                spike.Base = point;
                spike.Size = Random.Range(0.55f, 1.15f) * Mathf.Clamp(radius * 0.32f, 0.6f, 1.4f);
                spike.Age = -Random.Range(0f, 0.08f);
                spike.Life = life * Random.Range(0.8f, 1.2f);
                spike.Root.rotation = Quaternion.Euler(way.z * 22f, Random.value * 360f, -way.x * 22f);
                spike.Root.localScale = Vector3.zero;
                spike.Root.gameObject.SetActive(true);
            }
        }

        private static void Grow(Spike spike, float deltaTime)
        {
            spike.Age += deltaTime;
            if (spike.Age >= spike.Life)
            {
                spike.Root.gameObject.SetActive(false);
                return;
            }
            float up = Mathf.Clamp01(spike.Age / 0.09f) * Mathf.Clamp01((spike.Life - spike.Age) / 0.25f);
            spike.Root.localScale = new Vector3(0.26f, 0.95f * up, 0.26f) * spike.Size;
            spike.Root.position = spike.Base + spike.Root.up * (spike.Size * (0.75f * up - 0.35f));
        }

        // ------------------------------------------------------------ luzes

        /// <summary>
        /// Clarão que ilumina chão, plantas e inimigos. São luzes próprias dos shaders do jogo
        /// (PowerLights.hlsl): no máximo oito, as mais fortes do momento.
        /// </summary>
        public void Light(Vector3 position, Color color, float range, float life)
        {
            int slot = 0;
            float weakest = float.MaxValue;
            for (int i = 0; i < _lights.Length; i++)
            {
                float left = _lights[i].Life <= 0f ? 0f : (1f - _lights[i].Age / _lights[i].Life) * _lights[i].Color.maxColorComponent;
                if (left < weakest) { weakest = left; slot = i; }
            }
            _lights[slot] = new Flash { Position = position, Color = color, Range = range, Life = life };
        }

        private void Shine(float deltaTime)
        {
            int count = 0;
            for (int i = 0; i < _lights.Length; i++)
            {
                Flash light = _lights[i];
                if (light.Life <= 0f) continue;
                light.Age += deltaTime;
                if (light.Age >= light.Life) light.Life = 0f;
                _lights[i] = light;
                if (light.Life <= 0f) continue;
                float left = 1f - light.Age / light.Life;
                _lightPositions[count] = new Vector4(light.Position.x, light.Position.y, light.Position.z, light.Range);
                _lightColors[count++] = light.Color * (left * left);
            }
            Shader.SetGlobalVectorArray(LightPositions, _lightPositions);
            Shader.SetGlobalVectorArray(LightColors, _lightColors);
            Shader.SetGlobalFloat(LightCount, count);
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
            foreach (GroundDisc disc in _discs)
                if (disc.Active) disc.Tick(_ground, deltaTime);
            foreach (Spike spike in _spikes)
                if (spike.Root.gameObject.activeSelf) Grow(spike, deltaTime);
            Shine(deltaTime);
        }

        private void OnDestroy()
        {
            foreach (GroundDisc disc in _discs) disc.Destroy();
            foreach (Material material in new[] { _groundMaterial, _glowMaterial, BoltMaterial, IceMaterial })
                if (material != null) Destroy(material);
            Shader.SetGlobalFloat(LightCount, 0f);
        }
    }
}
