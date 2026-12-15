using System;
using System.Collections.Generic;
using AuraSurvivors.Audio;
using AuraSurvivors.Combat;
using AuraSurvivors.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace AuraSurvivors.Game
{
    /// <summary>Vida, experiência, tempo, escolha de melhorias e tela de derrota.</summary>
    public sealed class CombatHud : MonoBehaviour
    {
        private static readonly Vector2 TopLeft = new Vector2(0f, 1f);
        private static readonly Vector2 Middle = new Vector2(0.5f, 0.5f);

        private CombatDirector _combat;
        private Color _aura;
        private Image _health, _experience, _blood;
        private Text _healthText, _clock, _score, _levelTitle, _summary;
        private GameObject _levelPanel, _overPanel;
        private InputAction[] _pick;
        private List<Upgrade> _offered;
        private float _flash;

        public readonly List<Button> Cards = new List<Button>();
        private readonly List<Text[]> _cardTexts = new List<Text[]>();

        public bool ChoosingUpgrade => _levelPanel.activeSelf;
        public bool GameOver => _overPanel.activeSelf;
        public Button RetryButton { get; private set; }

        /// <summary>O jogo precisa parar ou voltar a correr.</summary>
        public event Action Changed;

        public void Init(RectTransform root, CombatDirector combat, Color aura, Action retry, Action menu)
        {
            _combat = combat;
            _aura = aura;

            _blood = UiFactory.Image("Sangue", root, ProceduralArt.Make(128, 128, (x, y) => new Color(1f, 1f, 1f,
                Mathf.SmoothStep(0f, 1f, Vector2.Distance(new Vector2(x, y), new Vector2(0.5f, 0.5f)) * 1.9f - 0.55f))), new Color(0.8f, 0f, 0f, 0f));
            _blood.rectTransform.Stretch();

            _experience = Bar(root, "Experiencia", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 0f),
                new Vector2(0f, 12f), new Color(0.35f, 0.85f, 1f));
            _health = Bar(root, "Vida", TopLeft, TopLeft, new Vector2(42f, -164f), new Vector2(380f, 26f),
                new Color(0.92f, 0.22f, 0.25f));
            _healthText = UiFactory.Label("VidaTexto", _health.transform.parent, "", 18, Color.white,
                TextAnchor.MiddleCenter, FontStyle.Bold);
            _healthText.rectTransform.Stretch();

            var top = new Vector2(0.5f, 1f);
            _clock = UiFactory.Label("Tempo", root, "00:00", 44, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            _clock.rectTransform.Place(top, top, new Vector2(0f, -24f), new Vector2(300f, 52f));
            _clock.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(2f, -2f);
            var corner = new Vector2(1f, 1f);
            _score = UiFactory.Label("Placar", root, "", 24, Color.white, TextAnchor.UpperRight, FontStyle.Bold);
            _score.rectTransform.Place(corner, corner, new Vector2(-40f, -32f), new Vector2(420f, 80f));
            _score.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1f, -2f);

            BuildLevelPanel(root);
            BuildOverPanel(root, retry, menu);

            _pick = new InputAction[3];
            for (int i = 0; i < 3; i++)
            {
                int index = i;
                _pick[i] = new InputAction("Escolha" + i, InputActionType.Button, $"<Keyboard>/{i + 1}");
                _pick[i].performed += _ => Pick(index);
                _pick[i].Enable();
            }
            Refresh();
        }

        private void OnDestroy()
        {
            if (_pick == null) return;
            foreach (InputAction action in _pick) action.Dispose();
        }

        private static Image Bar(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 position,
            Vector2 size, Color color)
        {
            Image back = UiFactory.Image(name, parent, null, new Color(0.03f, 0.02f, 0.06f, 0.75f));
            RectTransform rect = back.rectTransform;
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = anchorMin;
            if (anchorMin != anchorMax) rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            Image fill = UiFactory.Image("Cheio", back.transform, null, color);
            fill.rectTransform.Stretch();
            return fill;
        }

        private static void Fill(Image bar, float amount) =>
            bar.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(amount), 1f);

        private Image Veil(Transform root, string name)
        {
            Image veil = UiFactory.Image(name, root, null, new Color(0.01f, 0.01f, 0.04f, 0.78f), true);
            veil.rectTransform.Stretch();
            return veil;
        }

        private void BuildLevelPanel(RectTransform root)
        {
            Image veil = Veil(root, "Melhorias");
            _levelPanel = veil.gameObject;
            _levelTitle = UiFactory.Label("Titulo", veil.transform, "", 60, Color.white, TextAnchor.MiddleCenter,
                FontStyle.BoldAndItalic);
            _levelTitle.rectTransform.Place(Middle, Middle, new Vector2(0f, 250f), new Vector2(1000f, 80f));
            var hint = UiFactory.Label("Dica", veil.transform, "Escolha com o mouse ou com as teclas 1, 2 e 3", 22,
                new Color(1f, 1f, 1f, 0.75f), TextAnchor.MiddleCenter);
            hint.rectTransform.Place(Middle, Middle, new Vector2(0f, -230f), new Vector2(900f, 34f));

            for (int i = 0; i < 3; i++)
            {
                int index = i;
                Image card = UiFactory.Image("Carta" + (i + 1), veil.transform, null, Color.white, true);
                card.rectTransform.Place(Middle, Middle, new Vector2((i - 1) * 440f, 0f), new Vector2(400f, 340f));
                var button = card.gameObject.AddComponent<Button>();
                ColorBlock colors = button.colors;
                colors.normalColor = new Color(0.10f, 0.08f, 0.18f, 0.97f);
                colors.highlightedColor = colors.selectedColor = Color.Lerp(_aura, Color.black, 0.55f);
                colors.pressedColor = Color.Lerp(_aura, Color.black, 0.35f);
                button.colors = colors;
                button.onClick.AddListener(() => Pick(index));
                Cards.Add(button);

                Text number = Line(card.transform, (i + 1).ToString(), 30, _aura, 132f, 40f, FontStyle.Bold);
                Text detail = Line(card.transform, "", 19, _aura, 88f, 30f, FontStyle.Bold);
                Text title = Line(card.transform, "", 32, Color.white, 34f, 80f, FontStyle.BoldAndItalic);
                Text description = Line(card.transform, "", 22, new Color(0.85f, 0.85f, 0.92f), -68f, 110f, FontStyle.Normal);
                _cardTexts.Add(new[] { number, detail, title, description });
            }
            _levelPanel.SetActive(false);
        }

        private static Text Line(Transform parent, string value, int size, Color color, float y, float height, FontStyle style)
        {
            Text text = UiFactory.Label("Texto", parent, value, size, color, TextAnchor.MiddleCenter, style);
            text.rectTransform.Place(Middle, Middle, new Vector2(0f, y), new Vector2(350f, height));
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.raycastTarget = false;
            return text;
        }

        private void BuildOverPanel(RectTransform root, Action retry, Action menu)
        {
            Image veil = Veil(root, "Derrota");
            _overPanel = veil.gameObject;
            UiFactory.Label("Titulo", veil.transform, "VOCÊ CAIU", 84, new Color(1f, 0.4f, 0.35f), TextAnchor.MiddleCenter,
                    FontStyle.BoldAndItalic)
                .rectTransform.Place(Middle, Middle, new Vector2(0f, 190f), new Vector2(900f, 100f));
            _summary = UiFactory.Label("Resumo", veil.transform, "", 28, Color.white, TextAnchor.MiddleCenter);
            _summary.rectTransform.Place(Middle, Middle, new Vector2(0f, 90f), new Vector2(900f, 40f));

            Sprite shape = ProceduralArt.Slanted(420, 66, 22);
            RetryButton = MenuButtonFactory.Create(veil.transform, "TENTAR DE NOVO", shape, new Vector2(420f, 66f),
                Middle, new Vector2(-210f, -20f), null);
            RetryButton.onClick.AddListener(() => retry());
            Button back = MenuButtonFactory.Create(veil.transform, "VOLTAR AO MENU", shape, new Vector2(420f, 66f),
                Middle, new Vector2(-210f, -104f), null);
            back.onClick.AddListener(() => menu());
            foreach (Button button in new[] { RetryButton, back })
                button.GetComponent<MenuButton>().Accent = _aura;
            _overPanel.SetActive(false);
        }

        private void Update()
        {
            if (_combat == null) return;
            Refresh();
            _flash = Mathf.Max(0f, _flash - Time.unscaledDeltaTime * 2.5f);
            _blood.color = new Color(0.9f, 0.02f, 0f, _flash * 0.22f);

            if (!GameOver && !ChoosingUpgrade && _combat.PendingChoices > 0 && !_combat.Hero.Dead) OpenChoices();
        }

        public void Flash() => _flash = 1f;

        private void Refresh()
        {
            Hero hero = _combat.Hero;
            Fill(_health, hero.Health / hero.MaxHealth);
            Fill(_experience, (float)_combat.Experience / _combat.Needed);
            _healthText.text = $"{Mathf.CeilToInt(hero.Health)} / {Mathf.RoundToInt(hero.MaxHealth)}";
            int seconds = Mathf.FloorToInt(_combat.Elapsed);
            _clock.text = $"{seconds / 60:00}:{seconds % 60:00}";
            _score.text = $"NÍVEL {_combat.Level}\n{_combat.Horde.Kills} abatidos";
        }

        private void OpenChoices()
        {
            _offered = _combat.Choices();
            _levelTitle.text = "SUBIU DE NÍVEL!";
            for (int i = 0; i < Cards.Count; i++)
            {
                bool used = i < _offered.Count;
                Cards[i].gameObject.SetActive(used);
                if (!used) continue;
                _cardTexts[i][1].text = _offered[i].Detail;
                _cardTexts[i][2].text = _offered[i].Title;
                _cardTexts[i][3].text = _offered[i].Description;
            }
            _levelPanel.SetActive(true);
            GameAudio.Play("nivel", 0.8f, 0f);
            Changed?.Invoke();
        }

        private void Pick(int index)
        {
            if (_levelPanel == null || !ChoosingUpgrade || index >= _offered.Count) return;
            _combat.Choose(_offered[index]);
            _levelPanel.SetActive(false);
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            Changed?.Invoke();
        }

        public void ShowGameOver()
        {
            int seconds = Mathf.FloorToInt(_combat.Elapsed);
            _summary.text = $"Sobreviveu {seconds / 60:00}:{seconds % 60:00}  •  nível {_combat.Level}  •  {_combat.Horde.Kills} abatidos";
            _levelPanel.SetActive(false);
            _overPanel.SetActive(true);
            GameAudio.Play("derrota", 0.9f, 0f);
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(RetryButton.gameObject);
            Changed?.Invoke();
        }
    }
}
