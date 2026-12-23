using UnityEngine;
using UnityEngine.Rendering;

namespace AuraSurvivors.Combat
{
    /// <summary>O desenho que o disco mostra; os números são os do shader GroundFx.</summary>
    public enum GroundStyle { Shockwave = 0, Magma = 1, Frost = 2, Warning = 3, Field = 4, Scorch = 5 }

    /// <summary>
    /// Disco moldado ao relevo. A malha só é refeita quando o disco abre (ou quando ele segue
    /// alguém); toda a animação acontece no shader.
    /// </summary>
    public sealed class GroundDisc
    {
        private const int Segments = 40, Rings = 5, Stride = Segments + 1;
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int StyleId = Shader.PropertyToID("_Style");
        private static readonly int AgeId = Shader.PropertyToID("_Age");
        private static readonly int FadeId = Shader.PropertyToID("_Fade");
        private static readonly int SeedId = Shader.PropertyToID("_Seed");
        private static Vector2[] _shape;
        private static int[] _triangles;

        private readonly GameObject _go;
        private readonly Mesh _mesh;
        private readonly MeshRenderer _renderer;
        private readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();
        private readonly Vector3[] _vertices = new Vector3[Stride * Rings];
        private GroundStyle _style;
        private Transform _follow;
        private float _age, _life, _radius;

        public bool Active => _go.activeSelf;

        public GroundDisc(Transform parent, Material material)
        {
            if (_shape == null) BuildShape();
            _go = new GameObject("Disco", typeof(MeshFilter), typeof(MeshRenderer));
            _go.transform.SetParent(parent, false);
            _mesh = new Mesh { name = "Disco" };
            _mesh.MarkDynamic();
            _mesh.vertices = _vertices;
            _mesh.uv = _shape;
            _mesh.triangles = _triangles;
            _go.GetComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = _go.GetComponent<MeshRenderer>();
            _renderer.sharedMaterial = material;
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _go.SetActive(false);
        }

        // A coordenada de textura é a posição no disco, de -1 a 1.
        private static void BuildShape()
        {
            _shape = new Vector2[Stride * Rings];
            for (int ring = 0; ring < Rings; ring++)
                for (int s = 0; s < Stride; s++)
                {
                    float angle = s * Mathf.PI * 2f / Segments;
                    _shape[ring * Stride + s] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (ring / (Rings - 1f));
                }
            _triangles = new int[(Rings - 1) * Segments * 6];
            int t = 0;
            for (int ring = 0; ring < Rings - 1; ring++)
                for (int s = 0; s < Segments; s++)
                {
                    int a = ring * Stride + s, b = a + Stride;
                    _triangles[t++] = a; _triangles[t++] = b; _triangles[t++] = b + 1;
                    _triangles[t++] = a; _triangles[t++] = b + 1; _triangles[t++] = a + 1;
                }
        }

        public void Show(ArenaGround ground, GroundStyle style, Vector3 center, float radius, Color color, float life,
            Transform follow = null)
        {
            _style = style;
            _radius = radius;
            _life = Mathf.Max(0.02f, life);
            _age = 0f;
            _follow = follow;
            Mold(ground, center);
            _block.SetColor(ColorId, color);
            _block.SetFloat(StyleId, (float)style);
            _block.SetFloat(SeedId, Random.value * 60f);
            _go.SetActive(true);
            Paint();
        }

        /// <summary>Mantém aceso um disco que segue alguém, com o raio atual.</summary>
        public void Renew(float radius)
        {
            _radius = radius;
            _age = Mathf.Min(_age, _life * 0.5f);
        }

        public void Stop() => _go.SetActive(false);

        private void Mold(ArenaGround ground, Vector3 center)
        {
            for (int i = 0; i < _vertices.Length; i++)
            {
                float x = center.x + _shape[i].x * _radius, z = center.z + _shape[i].y * _radius;
                _vertices[i] = new Vector3(x, ground.Height(x, z) + 0.1f, z);
            }
            _mesh.vertices = _vertices;
            _mesh.bounds = new Bounds(center, new Vector3(_radius * 2f, 8f, _radius * 2f));
        }

        private void Paint()
        {
            float progress = Mathf.Clamp01(_age / _life);
            // O que fica no chão surge depressa e some devagar.
            float fade = _style == GroundStyle.Shockwave || _style == GroundStyle.Scorch || _style == GroundStyle.Warning ? 1f
                : Mathf.Clamp01(_age * 7f) * Mathf.Clamp01((_life - _age) / Mathf.Min(0.8f, _life * 0.5f));
            _block.SetFloat(AgeId, progress);
            _block.SetFloat(FadeId, fade);
            _renderer.SetPropertyBlock(_block);
        }

        public void Tick(ArenaGround ground, float deltaTime)
        {
            _age += deltaTime;
            if (_age >= _life)
            {
                // O aviso só sai quando o golpe acontece, para nunca faltar no último instante.
                if (_style != GroundStyle.Warning || _age > _life + 0.25f) Stop();
                return;
            }
            if (_follow != null) Mold(ground, _follow.position);
            Paint();
        }

        public void Destroy() => Object.Destroy(_mesh);
    }
}
