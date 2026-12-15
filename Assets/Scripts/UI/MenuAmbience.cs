using UnityEngine;
using UnityEngine.UI;

namespace AuraSurvivors.UI
{
    /// <summary>
    /// Cenário animado do menu: céu, montanhas, núcleo de energia, anéis, faíscas e raios.
    /// Todos os objetos são criados uma vez; o Update não aloca memória.
    /// </summary>
    public sealed class MenuAmbience : MonoBehaviour
    {
        // Cada cor representa um "despertar" de energia; o menu alterna entre elas.
        private static readonly Color[] Auras =
        {
            new Color(1.00f, 0.74f, 0.20f),
            new Color(0.25f, 0.66f, 1.00f),
            new Color(0.70f, 0.36f, 1.00f),
            new Color(1.00f, 0.30f, 0.34f),
        };

        private const float AuraSeconds = 5f;
        private const int EmberCount = 110;
        private const int StarCount = 90;
        private const int BoltCount = 3;
        private const int BoltSegments = 7;

        private readonly RectTransform[] _embers = new RectTransform[EmberCount];
        private readonly Image[] _emberImages = new Image[EmberCount];
        private readonly Vector4[] _emberData = new Vector4[EmberCount]; // x, velocidade, fase, tamanho
        private readonly Image[] _stars = new Image[StarCount];
        private readonly Image[] _rings = new Image[3];
        private readonly Image[] _bolts = new Image[BoltCount * BoltSegments];
        private Image _halo, _core, _center, _pillar, _farMountains, _nearMountains;
        private Material _additive;
        private RectTransform _orb;
        private float _nextBolt;

        /// <summary>Cor atual da aura, usada também pelo título e pelos botões.</summary>
        public Color Aura { get; private set; }

        public void Build(RectTransform root)
        {
            Aura = Auras[0];
            Shader shader = Resources.Load<Shader>("UIAdditive");
            if (shader != null) _additive = new Material(shader);
            else Debug.LogError("Shader UIAdditive não encontrado.");

            var sky = UiFactory.Image("Ceu", root, ProceduralArt.VerticalGradient(
                (0f, new Color(0.20f, 0.07f, 0.10f)),
                (0.30f, new Color(0.42f, 0.16f, 0.20f)),
                (0.55f, new Color(0.11f, 0.08f, 0.23f)),
                (1f, new Color(0.015f, 0.015f, 0.06f))), Color.white);
            sky.rectTransform.Stretch();

            Sprite dot = ProceduralArt.Glow(32, 2.2f);
            var random = new System.Random(7);
            for (int i = 0; i < StarCount; i++)
            {
                _stars[i] = Additive("Estrela", root, dot, Color.white);
                var anchor = new Vector2((float)random.NextDouble(), 0.45f + 0.55f * (float)random.NextDouble());
                float size = 3f + 7f * (float)random.NextDouble();
                _stars[i].rectTransform.Place(anchor, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size, size));
            }

            _farMountains = Layer("MontanhasLonge", root,
                ProceduralArt.Mountains(1024, 256, 3, 0.62f, 0.95f), new Color(0.13f, 0.07f, 0.17f), 520f);

            _orb = UiFactory.Rect("Nucleo", root)
                .Place(new Vector2(0.70f, 0.52f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);

            Sprite soft = ProceduralArt.Glow(256, 1.6f);
            _pillar = Additive("Pilar", _orb, soft, Color.white);
            Center(_pillar, 340f, 1500f);
            _halo = Additive("Halo", _orb, soft, Color.white);
            Center(_halo, 900f, 900f);

            _rings[0] = Additive("Anel1", _orb, ProceduralArt.Ring(512, 0.92f, 0.035f, 3), Color.white);
            Center(_rings[0], 620f, 620f);
            _rings[1] = Additive("Anel2", _orb, ProceduralArt.Ring(512, 0.90f, 0.022f, 5), Color.white);
            Center(_rings[1], 470f, 470f);
            _rings[2] = Additive("Anel3", _orb, ProceduralArt.Ring(512, 0.86f, 0.06f, 2), Color.white);
            Center(_rings[2], 330f, 330f);

            Sprite line = ProceduralArt.Make(8, 16, (x, y) => new Color(1f, 1f, 1f, 1f - Mathf.Abs(y - 0.5f) * 2f));
            for (int i = 0; i < _bolts.Length; i++)
            {
                _bolts[i] = Additive("Raio", _orb, line, Color.clear);
                _bolts[i].rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);
            }

            _core = Additive("Brilho", _orb, ProceduralArt.Glow(256, 2.4f), Color.white);
            Center(_core, 300f, 300f);
            _center = Additive("Centro", _orb, ProceduralArt.Glow(128, 1.4f), Color.white);
            Center(_center, 110f, 110f);

            _nearMountains = Layer("MontanhasPerto", root,
                ProceduralArt.Mountains(1024, 256, 11, 0.55f, 0.85f), new Color(0.045f, 0.025f, 0.07f), 320f);

            for (int i = 0; i < EmberCount; i++)
            {
                _emberImages[i] = Additive("Faisca", root, dot, Color.white);
                _embers[i] = _emberImages[i].rectTransform;
                _embers[i].Place(Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
                _emberData[i] = new Vector4(
                    Mathf.Pow((float)random.NextDouble(), 0.8f),
                    0.035f + 0.10f * (float)random.NextDouble(),
                    (float)random.NextDouble(),
                    5f + 16f * (float)random.NextDouble() * (float)random.NextDouble());
            }

            // Escurece o lado esquerdo para o texto do menu ficar legível.
            var shade = UiFactory.Image("Sombra", root,
                ProceduralArt.Make(256, 4, (x, y) => new Color(0f, 0f, 0.02f, 0.75f * Mathf.Pow(1f - x, 1.6f))), Color.white);
            shade.rectTransform.Stretch();
            shade.rectTransform.anchorMax = new Vector2(0.62f, 1f);
        }

        private void Update()
        {
            if (_orb == null) return;
            float time = Time.unscaledTime;

            float cycle = time / AuraSeconds;
            int index = (int)cycle % Auras.Length;
            float blend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.75f, 1f, cycle - Mathf.Floor(cycle)));
            Aura = Color.Lerp(Auras[index], Auras[(index + 1) % Auras.Length], blend);

            float pulse = 1f + 0.05f * Mathf.Sin(time * 2.6f) + 0.025f * Mathf.Sin(time * 11f);
            Tint(_pillar, Aura, 0.28f + 0.06f * Mathf.Sin(time * 3.1f));
            Tint(_halo, Aura, 0.42f);
            Tint(_core, Aura, 0.95f);
            Tint(_center, Color.Lerp(Aura, Color.white, 0.8f), 1f);
            _halo.rectTransform.localScale = Vector3.one * pulse;
            _core.rectTransform.localScale = Vector3.one * (pulse * pulse);
            _orb.anchoredPosition = new Vector2(0f, Mathf.Sin(time * 0.8f) * 14f);

            for (int i = 0; i < _rings.Length; i++)
            {
                float speed = (i % 2 == 0 ? 1f : -1f) * (14f + i * 17f);
                _rings[i].rectTransform.localRotation = Quaternion.Euler(0f, 0f, time * speed);
                Tint(_rings[i], Aura, 0.75f - i * 0.1f);
            }

            for (int i = 0; i < StarCount; i++)
                Tint(_stars[i], Color.white, 0.25f + 0.35f * (0.5f + 0.5f * Mathf.Sin(time * 1.7f + i)));

            Vector2 size = ((RectTransform)transform).rect.size;
            for (int i = 0; i < EmberCount; i++)
            {
                Vector4 data = _emberData[i];
                float life = Mathf.Repeat(data.z + time * data.y, 1f);
                float sway = Mathf.Sin(time * 1.3f + data.z * 20f) * 22f;
                _embers[i].anchoredPosition = new Vector2(data.x * size.x + sway, life * size.y * 1.05f - 20f);
                _embers[i].sizeDelta = Vector2.one * (data.w * (1f - life * 0.5f));
                Tint(_emberImages[i], Aura, Mathf.Sin(life * Mathf.PI) * 0.8f);
            }

            _farMountains.rectTransform.anchoredPosition = new Vector2(Mathf.Sin(time * 0.11f) * 26f, 0f);
            _nearMountains.rectTransform.anchoredPosition = new Vector2(Mathf.Sin(time * 0.11f) * 52f, -10f);

            if (time >= _nextBolt)
            {
                _nextBolt = time + 0.07f;
                StrikeBolts();
            }
        }

        /// <summary>Redesenha os raios como linhas quebradas saindo do núcleo.</summary>
        private void StrikeBolts()
        {
            for (int bolt = 0; bolt < BoltCount; bolt++)
            {
                bool visible = Random.value < 0.45f;
                float angle = Random.value * Mathf.PI * 2f;
                Vector2 point = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 70f;
                for (int s = 0; s < BoltSegments; s++)
                {
                    Image image = _bolts[bolt * BoltSegments + s];
                    float heading = angle + Random.Range(-0.9f, 0.9f);
                    float length = Random.Range(22f, 52f);
                    RectTransform rect = image.rectTransform;
                    rect.anchoredPosition = point;
                    rect.sizeDelta = new Vector2(length, 9f - s);
                    rect.localRotation = Quaternion.Euler(0f, 0f, heading * Mathf.Rad2Deg);
                    Tint(image, Color.Lerp(Aura, Color.white, 0.55f), visible ? 0.9f - s * 0.09f : 0f);
                    point += new Vector2(Mathf.Cos(heading), Mathf.Sin(heading)) * length;
                }
            }
        }

        private Image Additive(string name, Transform parent, Sprite sprite, Color color)
        {
            Image image = UiFactory.Image(name, parent, sprite, color);
            if (_additive != null) image.material = _additive;
            return image;
        }

        private static Image Layer(string name, Transform parent, Sprite sprite, Color color, float height)
        {
            Image image = UiFactory.Image(name, parent, sprite, color);
            RectTransform rect = image.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.sizeDelta = new Vector2(140f, height); // sobra lateral para o movimento
            rect.anchoredPosition = Vector2.zero;
            return image;
        }

        private static void Center(Image image, float width, float height) =>
            image.rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(width, height));

        private static void Tint(Image image, Color color, float alpha)
        {
            color.a = alpha;
            image.color = color;
        }
    }
}
