using UnityEngine;
using UnityEngine.Rendering;

namespace AuraSurvivors.Combat
{
    /// <summary>
    /// Visual da Onda Celeste: a esfera que cresce entre as mãos na carga, o feixe (duas camadas de
    /// cilindro: miolo branco e casca azul) com a esfera da ponta, faíscas e uma luz azul que acompanha.
    /// Quem decide quando e onde é o golpe (SkyWave); aqui só se desenha.
    /// </summary>
    public sealed class EnergyWave : MonoBehaviour
    {
        private static readonly int Alpha = Shader.PropertyToID("_Alpha");
        private static readonly int Length = Shader.PropertyToID("_Length");
        private static readonly int Intensity = Shader.PropertyToID("_Intensity");

        private Transform _ball, _shell, _core, _tip, _flare;
        private Renderer[] _renderers;
        private MaterialPropertyBlock _block;
        private Light _light;
        private ParticleSystem _motes;

        public static EnergyWave Create(Transform parent, Material material)
        {
            var wave = new GameObject("Onda_Celeste").AddComponent<EnergyWave>();
            wave.transform.SetParent(parent, false);
            wave.Build(material);
            return wave;
        }

        private void Build(Material material)
        {
            _block = new MaterialPropertyBlock();
            Mesh tube = Tube(28);
            _shell = Part("Casca", tube, material);
            _core = Part("Miolo", tube, material);
            _ball = Part("Esfera", null, material);
            _tip = Part("Ponta", null, material);
            _flare = Part("Clarao", null, material);
            _renderers = new[]
            {
                _shell.GetComponent<Renderer>(), _core.GetComponent<Renderer>(), _ball.GetComponent<Renderer>(),
                _tip.GetComponent<Renderer>(), _flare.GetComponent<Renderer>(),
            };

            _light = new GameObject("Luz").AddComponent<Light>();
            _light.transform.SetParent(transform, false);
            _light.type = LightType.Point;
            _light.color = new Color(0.45f, 0.75f, 1f);
            _light.range = 7f;
            _light.shadows = LightShadows.None;

            _motes = Motes(material);
            Hide();
        }

        private Transform Part(string name, Mesh mesh, Material material)
        {
            GameObject go;
            if (mesh == null)
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(go.GetComponent<Collider>());
                go.name = name;
            }
            else
            {
                go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
            }
            go.transform.SetParent(transform, false);
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return go.transform;
        }

        /// <summary>Cilindro aberto de raio 1, de z = 0 a z = 1; UV.x ao longo, UV.y em volta.</summary>
        private static Mesh Tube(int sides)
        {
            const int rings = 2;
            var vertices = new Vector3[(sides + 1) * rings];
            var normals = new Vector3[vertices.Length];
            var uvs = new Vector2[vertices.Length];
            for (int r = 0; r < rings; r++)
                for (int s = 0; s <= sides; s++)
                {
                    float a = s / (float)sides * Mathf.PI * 2f;
                    var n = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                    int i = r * (sides + 1) + s;
                    vertices[i] = n + Vector3.forward * r;
                    normals[i] = n;
                    uvs[i] = new Vector2(r, s / (float)sides);
                }
            var triangles = new int[sides * 6];
            for (int s = 0; s < sides; s++)
            {
                int a = s, b = s + 1, c = sides + 1 + s, d = sides + 2 + s;
                int t = s * 6;
                triangles[t] = a; triangles[t + 1] = b; triangles[t + 2] = c; // horário visto de fora
                triangles[t + 3] = b; triangles[t + 4] = d; triangles[t + 5] = c;
            }
            var mesh = new Mesh { name = "Feixe", vertices = vertices, normals = normals, uv = uvs, triangles = triangles };
            mesh.RecalculateBounds();
            return mesh;
        }

        private ParticleSystem Motes(Material material)
        {
            var go = new GameObject("Particulas");
            go.transform.SetParent(transform, false);
            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.5f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.14f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.6f, 0.85f, 1f), Color.white);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 400;
            var emission = system.emission;
            emission.rateOverTime = 0f;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            var color = system.colorOverLifetime;
            color.enabled = true;
            color.color = gradient;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            system.Play();
            return system;
        }

        private void Set(Renderer renderer, float alpha, float intensity, float length = 1f)
        {
            renderer.enabled = alpha > 0.001f;
            if (!renderer.enabled) return;
            renderer.GetPropertyBlock(_block);
            _block.SetFloat(Alpha, alpha);
            _block.SetFloat(Intensity, intensity);
            _block.SetFloat(Length, length);
            renderer.SetPropertyBlock(_block);
        }

        public void Hide()
        {
            foreach (Renderer renderer in _renderers) renderer.enabled = false;
            _light.enabled = false;
        }

        /// <summary>Carga: a esfera cresce e pulsa entre as mãos; faíscas são puxadas para ela.</summary>
        public void Charge(Vector3 hands, float progress, float size)
        {
            Hide();
            float pulse = 1f + 0.12f * Mathf.Sin(Time.time * 38f);
            float radius = size * Mathf.Lerp(0.15f, 0.55f, Mathf.SmoothStep(0f, 1f, progress)) * pulse;
            _ball.position = hands;
            _ball.localScale = Vector3.one * radius * 2f;
            Set(_renderers[2], Mathf.Clamp01(progress * 3f) * 0.85f, 1f + 0.35f * progress);
            _flare.position = hands;
            _flare.localScale = Vector3.one * radius * 2.8f;
            Set(_renderers[4], 0.2f * progress, 0.7f);

            _light.enabled = true;
            _light.transform.position = hands;
            _light.intensity = 1f + 1.6f * progress;

            // Partículas nascem em volta e "caem" na esfera.
            for (int i = 0; i < 2; i++)
            {
                Vector3 offset = Random.onUnitSphere * radius * Random.Range(3f, 6f);
                var emit = new ParticleSystem.EmitParams
                {
                    position = hands + offset,
                    velocity = -offset / 0.3f,
                    startLifetime = 0.3f,
                };
                _motes.Emit(emit, 1);
            }
        }

        /// <summary>O feixe saindo das mãos na direção dada; `grow` 0..1 estica, `fade` 1..0 apaga.</summary>
        public void Beam(Vector3 hands, Vector3 direction, float length, float radius, float grow, float fade)
        {
            float reach = length * Mathf.SmoothStep(0f, 1f, grow);
            float wobble = 1f + 0.07f * Mathf.Sin(Time.time * 45f) + 0.04f * Mathf.Sin(Time.time * 71f);
            float r = radius * wobble * Mathf.Lerp(0.2f, 1f, fade);
            Quaternion look = Quaternion.LookRotation(direction);

            _shell.SetPositionAndRotation(hands, look);
            _shell.localScale = new Vector3(r, r, reach);
            Set(_renderers[0], fade, 1.2f, reach);
            _core.SetPositionAndRotation(hands, look);
            _core.localScale = new Vector3(r * 0.5f, r * 0.5f, reach);
            Set(_renderers[1], fade, 1.6f, reach);

            _ball.position = hands;
            _ball.localScale = Vector3.one * r * 1.9f; // menor que o corpo: o herói precisa continuar visível
            Set(_renderers[2], fade * 0.85f, 1.2f);
            _tip.position = hands + direction * reach;
            _tip.localScale = Vector3.one * r * 3.0f;
            Set(_renderers[3], fade, 1.6f);
            _flare.position = hands;
            _flare.localScale = Vector3.one * r * 3.2f;
            Set(_renderers[4], 0.16f * fade, 0.7f);

            _light.enabled = true;
            _light.transform.position = hands + direction * Mathf.Min(reach, 2.5f);
            _light.intensity = 3f * fade;
            _light.range = 9f;

            // Faíscas espirrando do feixe e da ponta.
            for (int i = 0; i < 4; i++)
            {
                float t = Random.value;
                Vector3 side = Quaternion.AngleAxis(Random.Range(0f, 360f), direction) * Vector3.Cross(direction, Vector3.up).normalized;
                var emit = new ParticleSystem.EmitParams
                {
                    position = hands + direction * (reach * t) + side * r,
                    velocity = side * Random.Range(2f, 5f) + direction * Random.Range(1f, 4f),
                };
                _motes.Emit(emit, 1);
            }
            var tip = new ParticleSystem.EmitParams
            {
                position = hands + direction * reach,
                velocity = Random.onUnitSphere * Random.Range(3f, 7f),
            };
            _motes.Emit(tip, 3);
        }
    }
}
