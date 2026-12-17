using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace AuraSurvivors.Game
{
    /// <summary>
    /// Forma dourada (Bonk e Iris): transformados, o cabelo fica amarelo e brilha, raios estalam em volta
    /// do corpo e uma aura de chamas douradas sobe ao redor, com uma luz que pisca no chão.
    /// Cada forma acima da base deixa tudo mais forte. Na base, tudo some devagar.
    /// </summary>
    public sealed class SuperForm : MonoBehaviour
    {
        private static readonly int Recolor = Shader.PropertyToID("_Recolor");
        private static readonly Color Gold = new Color(1f, 0.82f, 0.22f);
        private static readonly Color[] BoltColors =
        {
            new Color(0.75f, 0.92f, 1f), new Color(1f, 0.95f, 0.55f), new Color(0.55f, 0.82f, 1f),
        };

        private sealed class Arc
        {
            public LineRenderer Line;
            public float Life, Age, Rejag;
            public Vector3 From, To;
        }

        private readonly List<(Renderer renderer, int index)> _hair = new List<(Renderer, int)>();
        private readonly List<Arc> _arcs = new List<Arc>();
        private MaterialPropertyBlock _block;
        private ParticleSystem _flames;
        private Light _glow;
        private float _height = 1.4f;
        private float _hairAmount, _hairTarget, _power, _nextArc;
        private int _form;

        /// <summary>Quanto o cabelo está dourado agora (0..1); o autoteste confere.</summary>
        public float HairAmount => _hairAmount;
        public int HairParts => _hair.Count;
        public int ArcsShown { get; private set; }

        public void Init(Material bolt, Material flame)
        {
            _block = new MaterialPropertyBlock();
            FindHair();
            _height = Height();

            for (int i = 0; i < 7; i++)
            {
                var line = new GameObject("Raio_Aura").AddComponent<LineRenderer>();
                line.transform.SetParent(transform, false);
                line.sharedMaterial = bolt;
                line.useWorldSpace = true;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.numCapVertices = 2;
                line.positionCount = 7;
                line.enabled = false;
                _arcs.Add(new Arc { Line = line });
            }

            _flames = CreateFlames(flame);

            _glow = new GameObject("Brilho_Aura").AddComponent<Light>();
            _glow.transform.SetParent(transform, false);
            _glow.transform.localPosition = new Vector3(0f, _height * 0.5f, 0f);
            _glow.type = LightType.Point;
            _glow.color = Gold;
            _glow.range = 5f;
            _glow.intensity = 0f;
            _glow.shadows = LightShadows.None;
            _glow.enabled = false;
        }

        /// <summary>Forma nova: 0 é a base (desliga), 1..3 cada vez mais forte.</summary>
        public void SetForm(int form, int lastForm)
        {
            _form = form;
            _power = form <= 0 ? 0f : Mathf.Lerp(0.55f, 1f, (form - 1f) / Mathf.Max(1f, lastForm - 1f));
            _hairTarget = form > 0 ? 1f : 0f;
            if (_hair.Count == 0 || _hair.Exists(h => h.renderer == null)) FindHair();

            var emission = _flames.emission;
            emission.rateOverTime = 70f * _power;
            var main = _flames.main;
            main.startSize = new ParticleSystem.MinMaxCurve(0.22f + 0.12f * _power, 0.42f + 0.25f * _power);
            if (form > 0 && !_flames.isPlaying) _flames.Play();
            _nextArc = 0f;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            // Cabelo: acende rápido na transformação, apaga mais devagar.
            float speed = _hairTarget > _hairAmount ? 2.6f : 1.2f;
            _hairAmount = Mathf.MoveTowards(_hairAmount, _hairTarget, speed * dt);
            ApplyHair();

            float flicker = 0.75f + 0.25f * Mathf.PerlinNoise(Time.time * 7f, 0.3f);
            _glow.enabled = _hairAmount > 0.01f;
            _glow.intensity = 2.2f * _hairAmount * Mathf.Max(_power, 0.4f) * flicker;

            // Raios: estalam aqui e ali em volta do corpo, mais vezes nas formas altas.
            if (_form > 0)
            {
                _nextArc -= dt;
                if (_nextArc <= 0f)
                {
                    Spark();
                    float rate = Mathf.Lerp(4f, 16f, _power);
                    _nextArc = Random.Range(0.4f, 1.6f) / rate;
                }
            }
            foreach (Arc arc in _arcs)
            {
                if (!arc.Line.enabled) continue;
                arc.Age += dt;
                if (arc.Age >= arc.Life) { arc.Line.enabled = false; continue; }
                arc.Rejag -= dt;
                if (arc.Rejag <= 0f) { Shape(arc); arc.Rejag = 0.035f; }
                float fade = 1f - arc.Age / arc.Life;
                Color c = arc.Line.startColor;
                c.a = fade;
                arc.Line.startColor = arc.Line.endColor = c;
            }
        }

        // ------------------------------------------------------------ cabelo

        private void FindHair()
        {
            _hair.Clear();
            foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
            {
                if (renderer is ParticleSystemRenderer || renderer is LineRenderer) continue;
                Material[] materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                    if (materials[i] != null && materials[i].name.ToLowerInvariant().Contains("cabelo"))
                        _hair.Add((renderer, i));
            }
        }

        private void ApplyHair()
        {
            foreach (var (renderer, index) in _hair)
            {
                if (renderer == null) continue;
                renderer.GetPropertyBlock(_block, index);
                _block.SetFloat(Recolor, _hairAmount);
                renderer.SetPropertyBlock(_block, index);
            }
        }

        private float Height()
        {
            var bounds = new Bounds(transform.position, Vector3.zero);
            bool any = false;
            foreach (Renderer renderer in GetComponentsInChildren<Renderer>())
            {
                if (renderer is ParticleSystemRenderer || renderer is LineRenderer) continue;
                if (!any) { bounds = renderer.bounds; any = true; }
                else bounds.Encapsulate(renderer.bounds);
            }
            return any ? Mathf.Clamp(bounds.max.y - transform.position.y, 0.8f, 3f) : 1.4f;
        }

        // ------------------------------------------------------------ raios

        private void Spark()
        {
            Arc arc = _arcs.Find(a => !a.Line.enabled);
            if (arc == null) return;
            float radius = Random.Range(0.32f, 0.62f) * Mathf.Max(0.6f, _height / 1.4f);
            float angle = Random.Range(0f, Mathf.PI * 2f);
            float y = Random.Range(0.1f, 0.95f) * _height;
            Vector3 around = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            // Arco curto que corre pela superfície da aura, quase sempre na vertical.
            float turn = Random.Range(-0.9f, 0.9f);
            Vector3 along = new Vector3(Mathf.Cos(angle + turn), 0f, Mathf.Sin(angle + turn));
            float span = Random.Range(0.35f, 0.75f) * (0.8f + 0.4f * _power);
            arc.From = around * radius + Vector3.up * y;
            arc.To = along * (radius * Random.Range(0.9f, 1.25f)) + Vector3.up * (y + Random.Range(-1f, 1f) * span);
            arc.Life = Random.Range(0.08f, 0.16f);
            arc.Age = 0f;
            arc.Rejag = 0f;
            arc.Line.widthMultiplier = Random.Range(0.018f, 0.04f) * (0.8f + 0.5f * _power);
            Color c = BoltColors[Random.Range(0, BoltColors.Length)];
            arc.Line.startColor = arc.Line.endColor = c;
            Shape(arc);
            arc.Line.enabled = true;
            ArcsShown++;
        }

        /// <summary>Redesenha o zigue-zague do raio (local ao corpo, então acompanha quem corre).</summary>
        private void Shape(Arc arc)
        {
            int count = arc.Line.positionCount;
            float jag = Vector3.Distance(arc.From, arc.To) * 0.22f;
            for (int i = 0; i < count; i++)
            {
                float t = i / (count - 1f);
                Vector3 local = Vector3.Lerp(arc.From, arc.To, t);
                if (i > 0 && i < count - 1) local += Random.insideUnitSphere * jag;
                arc.Line.SetPosition(i, transform.TransformPoint(local));
            }
        }

        // ------------------------------------------------------------ chamas

        private ParticleSystem CreateFlames(Material material)
        {
            var go = new GameObject("Aura_Dourada");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = Vector3.zero;
            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = system.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.6f);
            main.startSpeed = 0f;
            main.startColor = new ParticleSystem.MinMaxGradient(Gold, new Color(1f, 0.95f, 0.6f));
            main.maxParticles = 300;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = system.emission;
            emission.rateOverTime = 0f;

            // Uma "casca" em volta do corpo: o cone sai do chão e abre um pouco.
            var shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 12f;
            shape.radius = 0.45f * Mathf.Max(0.6f, _height / 1.4f);
            shape.radiusThickness = 0.25f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var rise = system.velocityOverLifetime;
            rise.enabled = true;
            rise.space = ParticleSystemSimulationSpace.World;
            rise.x = new ParticleSystem.MinMaxCurve(0f, 0f);
            rise.y = new ParticleSystem.MinMaxCurve(2.6f * _height / 1.4f, 4.6f * _height / 1.4f);
            rise.z = new ParticleSystem.MinMaxCurve(0f, 0f);

            // Encolhe no topo: a ponta da chama afina.
            var size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.7f), new Keyframe(0.3f, 1f), new Keyframe(1f, 0.15f)));

            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.7f, 0.2f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.7f, 0.15f), new GradientAlphaKey(0f, 1f) });
            var color = system.colorOverLifetime;
            color.enabled = true;
            color.color = gradient;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.renderMode = ParticleSystemRenderMode.Stretch; // línguas de fogo esticadas para cima
            renderer.velocityScale = 0.09f;
            renderer.lengthScale = 1.6f;
            return system;
        }
    }
}
