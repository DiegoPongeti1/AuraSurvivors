using System.Collections.Generic;
using AuraSurvivors.Game;
using UnityEngine;
using UnityEngine.Rendering;

namespace AuraSurvivors.Combat
{
    /// <summary>
    /// Números de dano que saltam dos inimigos. Todos cabem numa malha só, desenhada com o atlas da
    /// fonte; golpes seguidos no mesmo inimigo somam no mesmo número para não virar poluição.
    /// </summary>
    public sealed class DamageNumbers : MonoBehaviour
    {
        private const int MaxNumbers = 90, MaxQuads = MaxNumbers * 12, Points = 48;
        private const string Characters = "0123456789+!";

        private sealed class Number
        {
            public Enemy Enemy;
            public Vector3 Position;
            public float Value, Age, Life, Drift;
            public bool Critical, Heal;
        }

        private readonly List<Number> _numbers = new List<Number>();
        private readonly Vector3[] _vertices = new Vector3[MaxQuads * 4];
        private readonly Vector2[] _uv = new Vector2[MaxQuads * 4];
        private readonly Color32[] _colors = new Color32[MaxQuads * 4];
        private Mesh _mesh;
        private Font _font;
        private Material _material;
        private Camera _camera;
        private int _used;

        public int Showing => _numbers.Count;

        public void Init(Font font, Camera camera)
        {
            _font = font;
            _camera = camera;
            _mesh = new Mesh { name = "Numeros" };
            _mesh.MarkDynamic();
            var triangles = new int[MaxQuads * 6];
            for (int i = 0; i < MaxQuads; i++)
            {
                int v = i * 4, t = i * 6;
                triangles[t] = v; triangles[t + 1] = v + 1; triangles[t + 2] = v + 2;
                triangles[t + 3] = v; triangles[t + 4] = v + 2; triangles[t + 5] = v + 3;
            }
            _mesh.vertices = _vertices;
            _mesh.uv = _uv;
            _mesh.triangles = triangles;
            _mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2000f);
            _material = new Material(font.material) { renderQueue = (int)RenderQueue.Overlay };
            gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var renderer = gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        public void Hit(Enemy enemy, float damage, bool critical)
        {
            if (!GameSettings.Current.damageNumbers) return;
            foreach (Number other in _numbers)
                if (other.Enemy == enemy && other.Age < 0.16f)
                {
                    other.Value += damage;
                    other.Critical |= critical;
                    return;
                }
            Add(enemy, enemy.Position + Vector3.up * (enemy.Height + 0.25f), damage, critical, false);
        }

        public void Heal(Vector3 position, float amount) => Add(null, position, amount, false, true);

        private void Add(Enemy enemy, Vector3 position, float value, bool critical, bool heal)
        {
            if (_numbers.Count >= MaxNumbers)
            {
                if (!critical && !heal) return; // tela cheia: só os importantes entram
                _numbers.RemoveAt(0);
            }
            _numbers.Add(new Number
            {
                Enemy = enemy, Position = position + Random.insideUnitSphere * 0.25f, Value = value,
                Critical = critical, Heal = heal, Life = critical || heal ? 0.95f : 0.65f, Drift = Random.Range(-0.7f, 0.7f)
            });
        }

        private void LateUpdate()
        {
            if (_mesh == null || _camera == null) return;
            float deltaTime = Time.deltaTime;
            int before = _used;
            _used = 0;
            _font.RequestCharactersInTexture(Characters, Points, FontStyle.Bold);
            Vector3 right = _camera.transform.right, up = _camera.transform.up;
            for (int i = _numbers.Count - 1; i >= 0; i--)
            {
                Number number = _numbers[i];
                number.Age += deltaTime;
                if (number.Age >= number.Life) { _numbers.RemoveAt(i); continue; }
                Draw(number, right, up);
            }
            if (_used == 0 && before == 0) return;
            for (int v = _used * 4; v < before * 4; v++) _vertices[v] = Vector3.zero;
            _mesh.vertices = _vertices;
            _mesh.uv = _uv;
            _mesh.colors32 = _colors;
        }

        private void Draw(Number number, Vector3 right, Vector3 up)
        {
            float t = number.Age / number.Life;
            float pop = number.Age < 0.1f ? Mathf.Lerp(0.5f, 1.25f, number.Age / 0.1f) : Mathf.Lerp(1.25f, 1f, (number.Age - 0.1f) / 0.1f);
            Vector3 center = number.Position + up * (1.3f * (1f - (1f - t) * (1f - t))) + right * (number.Drift * t);
            // Mantém o tamanho parecido na tela, de perto ou de longe.
            float distance = Vector3.Distance(center, _camera.transform.position);
            float height = distance * Mathf.Tan(_camera.fieldOfView * 0.5f * Mathf.Deg2Rad) * 2f *
                           (number.Critical ? 0.040f : number.Heal ? 0.036f : 0.026f) * pop;
            float unit = height / Points;
            Color color = number.Heal ? new Color(0.45f, 1f, 0.5f) : number.Critical ? new Color(1f, 0.82f, 0.18f) : Color.white;
            color.a = Mathf.Clamp01((1f - t) * 3f);
            string text = Mathf.Max(1, Mathf.RoundToInt(number.Value)).ToString();
            if (number.Heal) text = "+" + text;
            else if (number.Critical) text += "!";

            var shade = new Color(0.05f, 0.02f, 0.08f, color.a * 0.85f);
            float edge = height * 0.055f;
            Write(text, center + (right - up) * edge, right, up, unit, shade);
            Write(text, center, right, up, unit, color);
        }

        private void Write(string text, Vector3 center, Vector3 right, Vector3 up, float unit, Color32 color)
        {
            float width = 0f;
            foreach (char c in text)
                if (_font.GetCharacterInfo(c, out CharacterInfo info, Points, FontStyle.Bold)) width += info.advance;
            float x = -width * 0.5f;
            foreach (char c in text)
            {
                if (_used >= MaxQuads || !_font.GetCharacterInfo(c, out CharacterInfo info, Points, FontStyle.Bold)) continue;
                int v = _used++ * 4;
                Vector3 At(float px, float py) => center + right * ((x + px) * unit) + up * (py * unit);
                _vertices[v] = At(info.minX, info.minY); _uv[v] = info.uvBottomLeft;
                _vertices[v + 1] = At(info.minX, info.maxY); _uv[v + 1] = info.uvTopLeft;
                _vertices[v + 2] = At(info.maxX, info.maxY); _uv[v + 2] = info.uvTopRight;
                _vertices[v + 3] = At(info.maxX, info.minY); _uv[v + 3] = info.uvBottomRight;
                _colors[v] = _colors[v + 1] = _colors[v + 2] = _colors[v + 3] = color;
                x += info.advance;
            }
        }

        private void OnDestroy()
        {
            Destroy(_mesh);
            Destroy(_material);
        }
    }
}
