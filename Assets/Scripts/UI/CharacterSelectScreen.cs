using System;
using System.Collections.Generic;
using System.Linq;
using AuraSurvivors.Audio;
using AuraSurvivors.Characters;
using UnityEngine;
using UnityEngine.UI;

namespace AuraSurvivors.UI
{
    /// <summary>
    /// Seleção de personagem: modelo 3D animado, atributos, transformações e habilidades.
    /// Maestria, transformações e habilidades são apresentadas, mas ainda não funcionam em jogo.
    /// </summary>
    public sealed class CharacterSelectScreen : MonoBehaviour
    {
        public const string SaveKey = "personagem_escolhido";

        public static readonly (string state, string label)[] Animations =
        {
            ("Idle", "PARADO"), ("Walk", "ANDAR"), ("Run", "CORRER"), ("Attack", "ATACAR"),
            ("Special", "ESPECIAL"), ("Hurt", "DANO"), ("Transform", "DESPERTAR"),
        };

        /// <summary>Som de cada animação mostrada na prévia; parado é silêncio.</summary>
        public static string SoundFor(string state) =>
            state == "Walk" ? "andar" : state == "Run" ? "correr" : state == "Attack" ? "ataque" :
            state == "Special" ? "especial" : state == "Hurt" ? "dano" : state == "Transform" ? "transformar" : null;

        private static readonly Color Muted = new Color(0.72f, 0.71f, 0.82f);
        private static readonly Color Locked = new Color(0.55f, 0.54f, 0.64f);

        private readonly List<Button> _characterButtons = new List<Button>();
        private readonly List<Button> _animationButtons = new List<Button>();
        private readonly Image[,] _attributePips = new Image[4, 10];
        private readonly Text[] _formTexts = new Text[4];
        private readonly Text[] _abilityNames = new Text[3];
        private readonly Text[] _abilityTexts = new Text[3];
        private readonly Image[] _abilityIcons = new Image[3];

        private CharacterDefinition[] _characters;
        private Text _name, _title, _description, _chooseLabel;
        private Image _glow, _floor;

        public CharacterPreview Preview { get; private set; }
        public CharacterDefinition Current { get; private set; }
        public Button BackButton { get; private set; }
        public Button ChooseButton { get; private set; }
        public IReadOnlyList<Button> CharacterButtons => _characterButtons;
        public IReadOnlyList<Button> AnimationButtons => _animationButtons;
        public IReadOnlyList<CharacterDefinition> Characters => _characters;
        public bool IsOpen => gameObject.activeSelf;

        public void Build(MenuAmbience ambience, Action close)
        {
            var root = (RectTransform)transform;
            _characters = Resources.LoadAll<CharacterDefinition>("Characters").OrderBy(c => c.order).ToArray();

            UiFactory.Image("Veu", root, null, new Color(0.012f, 0.010f, 0.045f, 0.90f), true).rectTransform.Stretch();

            var topLeft = new Vector2(0f, 1f);
            UiFactory.Label("Cabecalho", root, "SELECIONAR PERSONAGEM", 44, Color.white,
                    TextAnchor.MiddleLeft, FontStyle.BoldAndItalic)
                .rectTransform.Place(topLeft, topLeft, new Vector2(100f, -70f), new Vector2(800f, 60f));

            BuildStage(root);
            BuildCharacterList(root, ambience);
            BuildInfo(root);
            BuildActions(root, ambience, close);

            gameObject.SetActive(false);
        }

        public void Open()
        {
            gameObject.SetActive(true);
            Preview.gameObject.SetActive(true);
            string saved = PlayerPrefs.GetString(SaveKey, "");
            Show(_characters.FirstOrDefault(c => c.id == saved) ?? _characters[0]);
        }

        public void Close()
        {
            GameAudio.Hush();
            Preview.gameObject.SetActive(false);
            gameObject.SetActive(false);
        }

        public Button SelectedCharacterButton => _characterButtons[Array.IndexOf(_characters, Current)];

        private void BuildStage(RectTransform root)
        {
            var anchor = new Vector2(0.43f, 0.5f);
            var middle = new Vector2(0.5f, 0.5f);
            Shader shader = Resources.Load<Shader>("UIAdditive");
            Material additive = shader != null ? new Material(shader) : null;

            _glow = UiFactory.Image("Aura", root, ProceduralArt.Glow(256, 1.5f), Color.clear);
            _glow.rectTransform.Place(anchor, middle, new Vector2(0f, 60f), new Vector2(760f, 1000f));
            _glow.material = additive;
            _floor = UiFactory.Image("Piso", root, ProceduralArt.Glow(256, 1.1f), Color.clear);
            _floor.rectTransform.Place(anchor, middle, new Vector2(0f, -268f), new Vector2(600f, 120f));
            _floor.material = additive;

            Preview = new GameObject("PalcoPrevia").AddComponent<CharacterPreview>();
            Preview.Build(1060, 1100);
            Preview.gameObject.SetActive(false);

            var picture = UiFactory.Rect("Modelo", root)
                .Place(anchor, middle, new Vector2(0f, 75f), new Vector2(800f, 831f))
                .gameObject.AddComponent<RawImage>();
            picture.texture = Preview.Texture;
            picture.gameObject.AddComponent<DragRotate>().Preview = Preview;

            UiFactory.Label("Dica", root, "Arraste o personagem para girar", 18, Muted, TextAnchor.MiddleCenter)
                .rectTransform.Place(new Vector2(0.43f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 162f),
                    new Vector2(500f, 30f));
        }

        private void BuildCharacterList(RectTransform root, MenuAmbience ambience)
        {
            Sprite shape = ProceduralArt.Slanted(360, 76, 24);
            for (int i = 0; i < _characters.Length; i++)
            {
                CharacterDefinition character = _characters[i];
                Button button = MenuButtonFactory.Create(root, character.displayName, shape, new Vector2(360f, 76f),
                    new Vector2(0f, 1f), new Vector2(100f, -180f - i * 92f), ambience, 34);
                button.onClick.AddListener(() =>
                {
                    Show(character);
                    GameAudio.Character(character.id, "escolher", 0.85f, 0f, true);
                });
                _characterButtons.Add(button);
            }
        }

        private void BuildInfo(RectTransform root)
        {
            var corner = new Vector2(1f, 1f);
            var panel = UiFactory.Rect("Ficha", root).Place(corner, corner, new Vector2(-80f, -50f), new Vector2(600f, 860f));

            _name = Row(panel, 0f, 80f, 72, Color.white, FontStyle.BoldAndItalic);
            _title = Row(panel, 80f, 34f, 27, Color.white, FontStyle.Bold);
            _description = Row(panel, 120f, 80f, 20, Muted);
            _description.alignment = TextAnchor.UpperLeft;

            Row(panel, 210f, 28f, 20, Color.white, FontStyle.Bold).text = "MAESTRIA 1";
            var experience = Row(panel, 210f, 28f, 18, Muted);
            experience.alignment = TextAnchor.MiddleRight;
            experience.text = "0 / 100 XP";
            Bar(panel, "BarraMaestria", 244f, 0f, 600f, new Color(1f, 1f, 1f, 0.14f));

            string[] attributes = { "Vitalidade", "Força", "Velocidade", "Energia" };
            for (int a = 0; a < attributes.Length; a++)
            {
                float y = 270f + a * 30f;
                Row(panel, y, 28f, 19, Muted).text = attributes[a];
                for (int p = 0; p < 10; p++)
                    _attributePips[a, p] = Bar(panel, "Ponto", y + 9f, 170f + p * 43f, 36f, Color.white);
            }

            Row(panel, 404f, 30f, 21, Color.white, FontStyle.Bold).text = "TRANSFORMAÇÕES";
            for (int i = 0; i < _formTexts.Length; i++)
                _formTexts[i] = Row(panel, 438f + i * 29f, 28f, 19, Muted);

            Row(panel, 568f, 30f, 21, Color.white, FontStyle.Bold).text = "HABILIDADES  (a 1ª já vem; as outras, subindo de nível)";
            for (int i = 0; i < _abilityNames.Length; i++)
            {
                var high = new Vector2(0f, 1f);
                Image tile = UiFactory.Box("Golpe", panel, new Color(0.115f, 0.095f, 0.20f), 12);
                tile.rectTransform.Place(high, high, new Vector2(0f, -606f - i * 74f), new Vector2(54f, 54f));
                _abilityIcons[i] = UiFactory.Image("Icone", tile.transform, null, Color.white);
                _abilityIcons[i].rectTransform.Place(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(38f, 38f));
                _abilityNames[i] = Row(panel, 602f + i * 74f, 28f, 21, Color.white, FontStyle.Bold);
                _abilityTexts[i] = Row(panel, 630f + i * 74f, 38f, 16, Muted);
                foreach (Text text in new[] { _abilityNames[i], _abilityTexts[i] })
                {
                    text.rectTransform.anchoredPosition += new Vector2(68f, 0f);
                    text.rectTransform.sizeDelta -= new Vector2(68f, 0f);
                }
            }
        }

        private void BuildActions(RectTransform root, MenuAmbience ambience, Action close)
        {
            const float width = 124f;
            const float step = 128f;
            Sprite small = ProceduralArt.Slanted((int)width, 52, 12);
            float start = -(Animations.Length * step) / 2f;
            for (int i = 0; i < Animations.Length; i++)
            {
                string state = Animations[i].state;
                Button button = MenuButtonFactory.Create(root, Animations[i].label, small, new Vector2(width, 52f),
                    new Vector2(0.43f, 0f), new Vector2(start + i * step, 150f), ambience, 17, true);
                button.onClick.AddListener(() =>
                {
                    Preview.Play(state);
                    GameAudio.Hush();
                    string sound = SoundFor(state);
                    if (sound != null) GameAudio.Character(Current.id, sound, 0.9f, 0f, true);
                });
                _animationButtons.Add(button);
            }

            Sprite shape = ProceduralArt.Slanted(300, 66, 22);
            BackButton = MenuButtonFactory.Create(root, "VOLTAR", shape, new Vector2(260f, 66f),
                Vector2.zero, new Vector2(100f, 106f), ambience);
            BackButton.onClick.AddListener(() => close());

            ChooseButton = MenuButtonFactory.Create(root, "ESCOLHER", shape, new Vector2(320f, 66f),
                new Vector2(1f, 0f), new Vector2(-400f, 106f), ambience);
            ChooseButton.onClick.AddListener(Choose);
            _chooseLabel = ChooseButton.GetComponentInChildren<Text>();
        }

        private void Show(CharacterDefinition character)
        {
            Current = character;
            Preview.Show(character);

            _name.text = character.displayName;
            _title.text = character.title;
            _title.color = character.auraColor;
            _description.text = character.description;

            int[] values = { character.vitality, character.strength, character.speed, character.energy };
            for (int a = 0; a < 4; a++)
                for (int p = 0; p < 10; p++)
                    _attributePips[a, p].color = p < values[a] ? character.auraColor : new Color(1f, 1f, 1f, 0.12f);

            for (int i = 0; i < _formTexts.Length; i++)
            {
                TransformationInfo form = character.transformations[i];
                bool unlocked = form.masteryLevel <= 1;
                _formTexts[i].text = unlocked ? form.name : $"{form.name}  •  bloqueada (maestria {form.masteryLevel})";
                _formTexts[i].color = unlocked ? Color.white : Locked;
            }

            for (int i = 0; i < _abilityNames.Length; i++)
            {
                _abilityNames[i].text = character.abilities[i].name;
                _abilityTexts[i].text = character.abilities[i].description;
                _abilityIcons[i].sprite = UiIcons.Get($"{character.id}_{i}");
                _abilityIcons[i].color = character.auraColor;
            }

            RefreshChoice();
        }

        private void Choose()
        {
            PlayerPrefs.SetString(SaveKey, Current.id);
            PlayerPrefs.Save();
            RefreshChoice();
            GameAudio.Character(Current.id, "escolher", 0.85f, 0f, true);
        }

        private void RefreshChoice()
        {
            string saved = PlayerPrefs.GetString(SaveKey, "");
            _chooseLabel.text = saved == Current.id ? "ESCOLHIDO" : "ESCOLHER";
            for (int i = 0; i < _characters.Length; i++)
                _characterButtons[i].GetComponent<MenuButton>().Marked = _characters[i] == Current;
        }

        // A aura atrás do personagem pulsa, e explode durante o "Despertar".
        private void Update()
        {
            if (Current == null) return;
            float time = Time.unscaledTime;
            bool awakening = Preview.IsPlaying("Transform");

            Color color = Current.auraColor;
            color.a = awakening ? 0.55f + 0.2f * Mathf.Sin(time * 34f) : 0.20f + 0.04f * Mathf.Sin(time * 2.4f);
            _glow.color = Color.Lerp(_glow.color, color, Time.unscaledDeltaTime * 9f);

            float scale = awakening ? 1.25f + 0.05f * Mathf.Sin(time * 27f) : 1f;
            _glow.rectTransform.localScale = Vector3.Lerp(_glow.rectTransform.localScale,
                Vector3.one * scale, Time.unscaledDeltaTime * 7f);

            color.a = awakening ? 0.9f : 0.5f;
            _floor.color = color;
        }

        private static Text Row(RectTransform panel, float top, float height, int size, Color color,
            FontStyle style = FontStyle.Normal)
        {
            var label = UiFactory.Label("Linha", panel, "", size, color, TextAnchor.MiddleLeft, style);
            var topLeft = new Vector2(0f, 1f);
            label.rectTransform.Place(topLeft, topLeft, new Vector2(0f, -top), new Vector2(600f, height));
            return label;
        }

        private static Image Bar(RectTransform panel, string name, float top, float left, float width, Color color)
        {
            var image = UiFactory.Image(name, panel, null, color);
            var topLeft = new Vector2(0f, 1f);
            image.rectTransform.Place(topLeft, topLeft, new Vector2(left, -top), new Vector2(width, 10f));
            return image;
        }
    }
}
