using UnityEngine;
using UnityEngine.Rendering;

namespace AuraSurvivors.Game
{
    /// <summary>
    /// Pegadas na neve: segue os ossos dos pés (foot.L / foot.R) da personagem e, cada vez que um pé
    /// desce e encosta no chão, carimba uma pegada (um quadradinho com o shader SnowPrint) no terreno.
    /// As pegadas vão sendo cobertas pela neve e somem. Não marca em cima do gelo, das pontes ou das lajes.
    /// Sem ossos de pé, cai no plano B: uma pegada a cada passada, alternando os lados.
    /// </summary>
    public sealed class SnowTrails : MonoBehaviour
    {
        [SerializeField] private Material material;
        [SerializeField] private ParticleSystem puff;
        [SerializeField] private float life = 45f;
        [SerializeField] private float length = 0.40f;
        [SerializeField] private float width = 0.18f;

        private const int Max = 700;
        private const float Margin = 1.3f; // o quadrado é maior que a bota: sobra lugar para a borda de neve

        /// <summary>Quantas pegadas já foram marcadas (o autoteste confere).</summary>
        public static int Stamped { get; private set; }

        private struct Foot
        {
            public Transform bone;
            public float low;
            public bool raised;
            public bool right;
        }

        private readonly Vector3[] _vertices = new Vector3[Max * 4];
        private readonly Vector3[] _normals = new Vector3[Max * 4];
        private readonly Vector4[] _tangents = new Vector4[Max * 4];
        private readonly Vector2[] _uvs = new Vector2[Max * 4];
        private readonly Color[] _colors = new Color[Max * 4];
        private readonly float[] _born = new float[Max];
        private Mesh _mesh;
        private int _next;
        private bool _dirty;
        private float _refresh;

        private PlayerController _player;
        private Collider _terrain;
        private Foot[] _feet = new Foot[0];
        private float _search;
        private Vector3 _lastPosition;
        private float _walked;
        private bool _leftNext;
        private bool _wasGrounded = true;

        private void Awake()
        {
            Stamped = 0;
            _mesh = new Mesh { name = "Pegadas" };
            _mesh.MarkDynamic();
            var triangles = new int[Max * 6];
            for (int i = 0; i < Max; i++)
            {
                int v = i * 4, t = i * 6;
                triangles[t] = v; triangles[t + 1] = v + 2; triangles[t + 2] = v + 1;
                triangles[t + 3] = v; triangles[t + 4] = v + 3; triangles[t + 5] = v + 2;
                _born[i] = -999f;
            }
            _mesh.vertices = _vertices;
            _mesh.normals = _normals;
            _mesh.tangents = _tangents;
            _mesh.uv = _uvs;
            _mesh.colors = _colors;
            _mesh.triangles = triangles;
            _mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 600f);

            var filter = gameObject.AddComponent<MeshFilter>();
            filter.sharedMesh = _mesh;
            var renderer = gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = true;
            transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            transform.localScale = Vector3.one;
        }

        private void Update()
        {
            if (!Find()) return;
            if (_feet.Length > 0) TrackFeet();
            else TrackStride();

            _refresh -= Time.deltaTime;
            if (_refresh <= 0f) { _refresh = 0.25f; Fade(); }
            if (_dirty) Upload();
        }

        // ------------------------------------------------------------ quem pisa

        private bool Find()
        {
            if (_terrain == null)
            {
                GameObject ground = GameObject.Find("Terreno");
                if (ground != null) _terrain = ground.GetComponent<Collider>();
            }
            if (_player == null)
            {
                _player = FindAnyObjectByType<PlayerController>();
                _feet = new Foot[0];
                if (_player != null) _lastPosition = _player.transform.position;
            }
            if (_player == null || _terrain == null) return false;

            // O modelo troca na transformação: procura os pés de novo de tempos em tempos.
            _search -= Time.deltaTime;
            bool lost = false;
            foreach (Foot foot in _feet) lost |= foot.bone == null || !foot.bone.gameObject.activeInHierarchy;
            if (lost || (_feet.Length == 0 && _search <= 0f))
            {
                _search = 1f;
                var found = new System.Collections.Generic.List<Foot>();
                foreach (Transform bone in _player.GetComponentsInChildren<Transform>(false))
                {
                    string name = bone.name;
                    bool left = name.EndsWith("foot.L") || name.EndsWith("foot_L");
                    bool right = name.EndsWith("foot.R") || name.EndsWith("foot_R");
                    if (left || right) found.Add(new Foot { bone = bone, low = 99f, right = right });
                }
                _feet = found.Count >= 2 ? found.ToArray() : new Foot[0];
            }
            return true;
        }

        private float Scale => Mathf.Max(0.5f, _player.transform.lossyScale.y);

        private void TrackFeet()
        {
            float scale = Scale;
            float lift = 0.07f * scale, plant = 0.03f * scale;
            bool grounded = _player.Grounded;
            for (int i = 0; i < _feet.Length; i++)
            {
                Foot foot = _feet[i];
                Vector3 at = foot.bone.position;
                if (!Ground(at, out RaycastHit hit)) { foot.raised = true; _feet[i] = foot; continue; }
                float height = at.y - hit.point.y;
                foot.low = Mathf.Min(foot.low + Time.deltaTime * 0.08f, height);
                if (height > foot.low + lift || !grounded) foot.raised = true;
                else if (foot.raised && height < foot.low + plant)
                {
                    foot.raised = false;
                    Stamp(hit, foot.right, grounded && _player.State == "Run");
                }
                _feet[i] = foot;
            }
        }

        private void TrackStride()
        {
            Vector3 position = _player.transform.position;
            Vector3 moved = position - _lastPosition;
            _lastPosition = position;
            moved.y = 0f;
            if (moved.magnitude > 2f) moved = Vector3.zero;
            bool grounded = _player.Grounded;
            bool landed = grounded && !_wasGrounded;
            _wasGrounded = grounded;
            if (!grounded) return;

            _walked += moved.magnitude;
            float stride = (_player.State == "Run" ? 0.85f : 0.55f) * Scale;
            if (!landed && _walked < stride) return;
            _walked = 0f;
            _leftNext = !_leftNext;
            Vector3 foot = position + _player.transform.right * ((_leftNext ? -0.11f : 0.11f) * Scale);
            if (Ground(foot + Vector3.up * 0.1f, out RaycastHit hit)) Stamp(hit, !_leftNext, _player.State == "Run");
        }

        /// <summary>O chão debaixo do ponto, só se for a neve do terreno (não gelo, ponte ou laje).</summary>
        private bool Ground(Vector3 at, out RaycastHit hit)
        {
            hit = default;
            Vector3 top = at + Vector3.up * 0.8f;
            if (!_terrain.Raycast(new Ray(top, Vector3.down), out hit, 2.5f)) return false;
            if (hit.point.y < -0.01f) return false; // lago: o gelo fica por cima do leito
            // Tem outra coisa (ponte, laje, pedra) entre o pé e a neve?
            if (Physics.Raycast(top, Vector3.down, out RaycastHit first, 2.5f, ~(1 << 2), QueryTriggerInteraction.Ignore)
                && first.collider != _terrain && first.point.y > hit.point.y + 0.05f
                && !first.collider.transform.IsChildOf(_player.transform))
                return false;
            return true;
        }

        // ------------------------------------------------------------ carimbo

        private void Stamp(RaycastHit hit, bool right, bool running)
        {
            float scale = Scale;
            Vector3 normal = hit.normal;
            Vector3 forward = Vector3.ProjectOnPlane(_player.transform.forward, normal).normalized;
            if (forward.sqrMagnitude < 0.01f) return;
            forward = Quaternion.AngleAxis((right ? 7f : -7f) + Random.Range(-4f, 4f), normal) * forward; // ponta do pé um pouco para fora
            Vector3 side = Vector3.Cross(normal, forward);
            Vector3 center = hit.point + forward * (0.05f * scale) + normal * 0.012f;

            float halfLength = length * 0.5f * scale * Margin;
            float halfWidth = width * 0.5f * scale * Margin;
            int v = _next * 4;
            float mirror = right ? -1f : 1f;
            _vertices[v] = center - side * halfWidth - forward * halfLength;
            _vertices[v + 1] = center + side * halfWidth - forward * halfLength;
            _vertices[v + 2] = center + side * halfWidth + forward * halfLength;
            _vertices[v + 3] = center - side * halfWidth + forward * halfLength;
            _uvs[v] = new Vector2(-Margin * mirror, -Margin);
            _uvs[v + 1] = new Vector2(Margin * mirror, -Margin);
            _uvs[v + 2] = new Vector2(Margin * mirror, Margin);
            _uvs[v + 3] = new Vector2(-Margin * mirror, Margin);
            var seed = new Color(Random.value, 0f, 0f, 1f);
            for (int k = 0; k < 4; k++)
            {
                _normals[v + k] = normal;
                _tangents[v + k] = new Vector4(forward.x, forward.y, forward.z, mirror);
                _colors[v + k] = seed;
            }
            _born[_next] = Time.time;
            _next = (_next + 1) % Max;
            _dirty = true;
            Stamped++;

            if (puff != null)
            {
                var emit = new ParticleSystem.EmitParams
                {
                    position = hit.point + Vector3.up * 0.04f,
                    applyShapeToPosition = true,
                };
                puff.Emit(emit, running ? 5 : 2);
            }
        }

        /// <summary>Resumo para o autoteste: onde está a última pegada e se o material funciona.</summary>
        public string Describe()
        {
            int last = (_next + Max - 1) % Max;
            var renderer = GetComponent<MeshRenderer>();
            string shader = material == null ? "sem material" : $"{material.shader.name} suportado={material.shader.isSupported}";
            var recent = new System.Text.StringBuilder();
            for (int i = 1; i <= Mathf.Min(12, Stamped); i++)
            {
                int k = (_next + Max - i) % Max;
                Vector3 c = (_vertices[k * 4] + _vertices[k * 4 + 2]) * 0.5f;
                recent.Append($" ({c.x:0.0},{c.y:0.00},{c.z:0.0} a={_colors[k * 4].a:0.0})");
            }
            return $"{shader}, renderer={(renderer != null && renderer.enabled)}, recentes:{recent}";
        }

        /// <summary>A neve cai e vai enchendo as pegadas: somem nos últimos 40% da vida.</summary>
        private void Fade()
        {
            float now = Time.time;
            for (int i = 0; i < Max; i++)
            {
                float age = now - _born[i];
                if (age > life + 1f) continue;
                float alpha = age >= life ? 0f : 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(life * 0.6f, life, age));
                int v = i * 4;
                if (Mathf.Approximately(_colors[v].a, alpha)) continue;
                for (int k = 0; k < 4; k++) _colors[v + k].a = alpha;
                _dirty = true;
            }
        }

        private void Upload()
        {
            _dirty = false;
            _mesh.vertices = _vertices;
            _mesh.normals = _normals;
            _mesh.tangents = _tangents;
            _mesh.uv = _uvs;
            _mesh.colors = _colors;
        }

        private void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
        }
    }
}
