using System;
using System.Collections.Generic;
using System.Linq;
using AuraSurvivors.Audio;
using AuraSurvivors.Characters;
using AuraSurvivors.Game;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace AuraSurvivors.UI
{
    /// <summary>
    /// Menu principal. Seleção de personagem e configurações têm tela própria; as outras opções
    /// ainda abrem um aviso "em construção".
    /// </summary>
    public sealed class MainMenu : MonoBehaviour
    {
        private static readonly (string label, string description)[] Options =
        {
            ("JOGAR", "Escolha um mapa e enfrente as hordas."),
            ("SELECIONAR PERSONAGEM", "Atributos, habilidades e maestria de cada guerreiro."),
            ("MELHORIAS PERMANENTES", "Fortaleça seus guerreiros entre as partidas."),
            ("PERSONAGENS DESBLOQUEADOS", "Os guerreiros que já se juntaram à sua causa."),
            ("COLEÇÃO DE TRANSFORMAÇÕES", "Todos os despertares de energia que você alcançou."),
            ("CONFIGURAÇÕES", "Vídeo, áudio e controles."),
            ("SAIR", "Fechar o jogo."),
        };

        /// <summary>Os mapas da tela JOGAR: cena, nome, descrição e cor do cartão.</summary>
        private static readonly (string scene, string label, string description, Color tint)[] Maps =
        {
            (GameSession.FireMap, "VALE DA BRASA",
                "Ruínas de templo, lago sereno e o vulcão que desperta na última transformação.",
                new Color(1f, 0.5f, 0.18f)),
            (GameSession.SnowMap, "VALE DAS NEVES",
                "Lago congelado, castelo de gelo, caverna de cristal e a vila enfeitada para o Natal.",
                new Color(0.5f, 0.85f, 1f)),
        };

        public const string MapKey = "mapa_escolhido";

        private readonly List<Button> _buttons = new List<Button>();
        private readonly List<Button> _mapButtons = new List<Button>();
        private readonly List<Button> _modeButtons = new List<Button>();
        private readonly List<Text> _records = new List<Text>();
        private Text _modeText, _heroName, _heroTitle;
        private Image _mapFrame;
        private CharacterPreview _hero;
        private CanvasGroup _heroGroup;
        private GameObject _mapPanel;
        private CanvasGroup _rootGroup;
        private CanvasGroup _menuGroup;
        private MenuAmbience _ambience;
        private GameObject _panel;
        private Text _panelTitle;
        private Text _panelBody;
        private Text _title;
        private Outline _titleGlow;
        private InputAction _cancel;
        private GameObject _header;
        private int _openedFrom;

        public IReadOnlyList<Button> Buttons => _buttons;
        public IReadOnlyList<Button> MapButtons => _mapButtons;
        /// <summary>Fácil, Médio e Difícil, nesta ordem.</summary>
        public IReadOnlyList<Button> ModeButtons => _modeButtons;
        public Button MapBackButton { get; private set; }
        public bool MapsOpen => _mapPanel != null && _mapPanel.activeSelf;
        public Button BackButton { get; private set; }
        public bool PanelOpen => _panel != null && _panel.activeSelf;
        public CharacterSelectScreen Selection { get; private set; }
        public bool SelectionOpen => Selection != null && Selection.IsOpen;
        public SettingsScreen Settings { get; private set; }
        public bool SettingsOpen => Settings != null && Settings.IsOpen;

        private void Awake()
        {
            GameSettings.Apply();
            Time.timeScale = 1f;
            UiFactory.EnsureEventSystem();
            GameAudio.Music("musica_menu");
            GameAudio.Ambience("");
            BuildInterface();

            _cancel = new InputAction("Voltar", InputActionType.Button);
            _cancel.AddBinding("<Keyboard>/escape");
            _cancel.AddBinding("<Gamepad>/buttonEast");
            _cancel.performed += _ => Back();

            MenuSelfTest.StartIfRequested(this);
        }

        private void Start() => Select(_buttons[0]);

        private void OnEnable() => _cancel?.Enable();

        private void OnDisable() => _cancel?.Disable();

        private void OnDestroy() => _cancel?.Dispose();

        private void Update()
        {
            float time = Time.unscaledTime;
            _rootGroup.alpha = Mathf.Clamp01(Time.timeSinceLevelLoad / 0.8f);

            Color glow = _ambience.Aura;
            glow.a = 0.45f + 0.2f * Mathf.Sin(time * 2.2f);
            _titleGlow.effectColor = glow;
            _title.color = Color.Lerp(Color.white, _ambience.Aura, 0.18f);

            // Clicar no vazio limpa a seleção; recupera para teclado e gamepad.
            var events = EventSystem.current;
            if (events != null && events.currentSelectedGameObject == null)
                Select(SettingsOpen ? Settings.CurrentTab : SelectionOpen ? Selection.SelectedCharacterButton
                    : PanelOpen ? BackButton : MapsOpen ? _mapButtons[ChosenMap()] : _buttons[_openedFrom]);
        }

        private void Press(int index)
        {
            if (index == Options.Length - 1)
            {
                Quit();
                return;
            }

            _openedFrom = index;
            if (index == 0)
            {
                OpenMaps();
                return;
            }
            if (index == 1)
            {
                OpenSelection();
                return;
            }

            if (index == Options.Length - 2)
            {
                OpenSettings();
                return;
            }

            _panelTitle.text = Options[index].label;
            _panelBody.text = Options[index].description + "\n\nEm construção: esta tela chega nas próximas etapas.";
            _panel.SetActive(true);
            _menuGroup.interactable = false;
            _menuGroup.blocksRaycasts = false;
            Select(BackButton);
        }

        public void ClosePanel()
        {
            if (!PanelOpen) return;
            _panel.SetActive(false);
            _menuGroup.interactable = true;
            _menuGroup.blocksRaycasts = true;
            Select(_buttons[_openedFrom]);
        }

        private static int ChosenMap()
        {
            string saved = PlayerPrefs.GetString(MapKey, GameSession.FireMap);
            for (int i = 0; i < Maps.Length; i++)
                if (Maps[i].scene == saved) return i;
            return 0;
        }

        private void OpenMaps()
        {
            _mapPanel.SetActive(true);
            ShowMode();
            _menuGroup.interactable = false;
            _menuGroup.blocksRaycasts = false;
            Select(_mapButtons[ChosenMap()]);
        }

        public void CloseMaps()
        {
            if (!MapsOpen) return;
            _mapPanel.SetActive(false);
            _menuGroup.interactable = true;
            _menuGroup.blocksRaycasts = true;
            Select(_buttons[_openedFrom]);
        }

        private static void Play(int map)
        {
            GameSession.MapScene = Maps[map].scene;
            PlayerPrefs.SetString(MapKey, Maps[map].scene);
            PlayerPrefs.Save();
            SceneManager.LoadScene(Maps[map].scene);
        }

        private void OpenSelection()
        {
            _menuGroup.interactable = false;
            _menuGroup.blocksRaycasts = false;
            ShowHero(false);
            Selection.Open();
            Select(Selection.SelectedCharacterButton);
            _menuGroup.alpha = 0f;
            _header.SetActive(false);
        }

        private void CloseSelection()
        {
            Selection.Close();
            ShowHero(true);
            _menuGroup.alpha = 1f;
            _menuGroup.interactable = true;
            _menuGroup.blocksRaycasts = true;
            _header.SetActive(true);
            Select(_buttons[_openedFrom]);
        }

        private void OpenSettings()
        {
            _menuGroup.interactable = false;
            _menuGroup.blocksRaycasts = false;
            _menuGroup.alpha = 0f;
            _header.SetActive(false);
            ShowHero(false);
            Settings.Open();
        }

        private void CloseSettings()
        {
            ShowHero(true);
            _menuGroup.alpha = 1f;
            _menuGroup.interactable = true;
            _menuGroup.blocksRaycasts = true;
            _header.SetActive(true);
            Select(_buttons[_openedFrom]);
        }

        private void Back()
        {
            if (SettingsOpen) Settings.Close();
            else if (SelectionOpen) CloseSelection();
            else if (MapsOpen) CloseMaps();
            else ClosePanel();
        }

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private static void Select(Button button)
        {
            if (EventSystem.current != null && button != null)
                EventSystem.current.SetSelectedGameObject(button.gameObject);
        }

        private void BuildInterface()
        {
            RectTransform root = UiFactory.CreateCanvas(transform);
            _rootGroup = root.gameObject.AddComponent<CanvasGroup>();

            var background = UiFactory.Rect("Cenario", root).Stretch();
            _ambience = background.gameObject.AddComponent<MenuAmbience>();
            _ambience.Build(background);

            BuildHero(root);
            BuildTitle(root);
            BuildButtons(root);
            BuildFooter(root);
            BuildPanel(root);
            BuildMapPanel(root);

            Selection = UiFactory.Rect("Selecao", root).Stretch().gameObject.AddComponent<CharacterSelectScreen>();
            Selection.Build(_ambience, CloseSelection);

            Settings = UiFactory.Rect("Configuracoes", root).Stretch().gameObject.AddComponent<SettingsScreen>();
            Settings.Build(new Color(1f, 0.74f, 0.2f), _ambience, CloseSettings);
            ShowHero(true);
        }

        private void BuildTitle(RectTransform root)
        {
            var topLeft = new Vector2(0f, 1f);
            var header = UiFactory.Rect("Cabecalho", root).Stretch();
            _header = header.gameObject;
            _title = UiFactory.Label("Titulo", header, "AURA SURVIVORS", 112, Color.white,
                TextAnchor.MiddleLeft, FontStyle.BoldAndItalic);
            _title.rectTransform.Place(topLeft, topLeft, new Vector2(120f, -78f), new Vector2(1200f, 140f));
            _titleGlow = _title.gameObject.AddComponent<Outline>();
            _titleGlow.effectDistance = new Vector2(4f, -4f);
            var shadow = _title.gameObject.AddComponent<Shadow>();
            shadow.effectDistance = new Vector2(0f, -10f);
            shadow.effectColor = new Color(0f, 0f, 0f, 0.6f);

            var subtitle = UiFactory.Label("Subtitulo", header, "SOBREVIVA À HORDA  •  DESPERTE SEU PODER", 26,
                new Color(0.82f, 0.80f, 0.92f));
            subtitle.rectTransform.Place(topLeft, topLeft, new Vector2(128f, -214f), new Vector2(900f, 40f));
        }

        private void BuildButtons(RectTransform root)
        {
            var column = UiFactory.Rect("Botoes", root).Stretch();
            _menuGroup = column.gameObject.AddComponent<CanvasGroup>();
            Sprite shape = ProceduralArt.Slanted(520, 64, 22);

            for (int i = 0; i < Options.Length; i++)
            {
                int index = i;
                Button button = MenuButtonFactory.Create(column, Options[i].label, shape, new Vector2(520f, 66f),
                    new Vector2(0f, 1f), new Vector2(120f, -300f - i * 82f), _ambience);
                button.onClick.AddListener(() => Press(index));
                _buttons.Add(button);
            }

            // Navegação vertical explícita e circular.
            for (int i = 0; i < _buttons.Count; i++)
            {
                _buttons[i].navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnUp = _buttons[(i + _buttons.Count - 1) % _buttons.Count],
                    selectOnDown = _buttons[(i + 1) % _buttons.Count]
                };
            }
        }

        private void BuildFooter(RectTransform root)
        {
            var stamp = Resources.Load<TextAsset>("build_info");
            string version = "Versão em desenvolvimento" + (stamp != null ? "  •  build " + stamp.text.Trim() : "");

            var right = new Vector2(1f, 0f);
            var label = UiFactory.Label("Versao", root, version, 20, new Color(1f, 1f, 1f, 0.6f), TextAnchor.LowerRight);
            label.rectTransform.Place(right, right, new Vector2(-36f, 26f), new Vector2(900f, 30f));

            var left = Vector2.zero;
            var help = UiFactory.Label("Ajuda", root, "Mouse ou setas para navegar  •  Enter confirma  •  Esc volta",
                20, new Color(1f, 1f, 1f, 0.6f), TextAnchor.LowerLeft);
            help.rectTransform.Place(left, left, new Vector2(36f, 26f), new Vector2(900f, 30f));
        }

        /// <summary>Modo de jogo em cima, os dois mapas com foto no meio e o melhor tempo de cada um.</summary>
        private void BuildMapPanel(RectTransform root)
        {
            var veil = UiFactory.Image("Mapas", root, null, new Color(0.012f, 0.008f, 0.035f, 0.86f), true);
            veil.rectTransform.Stretch();
            _mapPanel = veil.gameObject;

            var middle = new Vector2(0.5f, 0.5f);
            var box = UiFactory.Box("CaixaMapas", veil.transform, new Color(0.05f, 0.038f, 0.10f, 1f), 30);
            box.rectTransform.Place(middle, middle, Vector2.zero, new Vector2(1320f, 930f));
            _mapFrame = UiFactory.Box("Borda", box.transform, Color.white, 30, 3);
            _mapFrame.rectTransform.Stretch();
            UiFactory.Label("TituloMapas", box.transform, "PREPARE A PARTIDA", 50, Color.white, TextAnchor.MiddleCenter,
                    FontStyle.BoldAndItalic).Shaded(3f)
                .rectTransform.Place(middle, middle, new Vector2(0f, 408f), new Vector2(1000f, 70f));

            // ---- modo de jogo
            Sprite tab = ProceduralArt.Slanted(300, 62, 18);
            for (int i = 0; i < Difficulty.All.Length; i++)
            {
                int index = i;
                Button button = MenuButtonFactory.Create(box.transform, Difficulty.All[i].Name, tab, new Vector2(300f, 62f), middle,
                    new Vector2((i - 1) * 324f - 150f, 356f), null, 30, true);
                button.name = "Modo_" + i;
                button.GetComponent<MenuButton>().Accent = Difficulty.All[i].Color;
                button.onClick.AddListener(() => ChooseMode(index));
                _modeButtons.Add(button);
            }
            _modeText = UiFactory.Label("SobreModo", box.transform, "", 23, Color.white, TextAnchor.MiddleCenter);
            _modeText.rectTransform.Place(middle, middle, new Vector2(0f, 264f), new Vector2(1160f, 34f));

            // ---- mapas
            Sprite shape = ProceduralArt.Slanted(520, 64, 22);
            for (int i = 0; i < Maps.Length; i++)
            {
                int map = i;
                float x = (i - (Maps.Length - 1) * 0.5f) * 610f;
                Color tint = Maps[i].tint;

                var card = UiFactory.Box("Cartao_" + Maps[i].scene, box.transform, new Color(tint.r * 0.16f, tint.g * 0.16f, tint.b * 0.20f, 1f), 22);
                card.rectTransform.Place(middle, middle, new Vector2(x, 10f), new Vector2(570f, 430f));
                card.gameObject.AddComponent<Mask>();
                var photo = UiFactory.Rect("Foto", card.transform).gameObject.AddComponent<RawImage>();
                photo.rectTransform.Place(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(570f, 285f));
                photo.texture = Resources.Load<Texture2D>("Mapas/" + Maps[i].scene);
                if (photo.texture == null) photo.color = tint * 0.5f;
                photo.raycastTarget = false;
                var fade = UiFactory.Image("Sombra", photo.transform, ProceduralArt.VerticalGradient(
                    (0f, new Color(tint.r * 0.16f, tint.g * 0.16f, tint.b * 0.20f, 1f)), (0.55f, new Color(0f, 0f, 0f, 0f)), (1f, new Color(0f, 0f, 0f, 0f))), Color.white);
                fade.rectTransform.Stretch();
                UiFactory.Label("Nome", card.transform, Maps[i].label, 42, Color.Lerp(tint, Color.white, 0.35f), TextAnchor.MiddleLeft,
                        FontStyle.BoldAndItalic).Shaded(3f)
                    .rectTransform.Place(middle, middle, new Vector2(8f, -50f), new Vector2(530f, 56f));
                UiFactory.Label("Sobre", card.transform, Maps[i].description, 21, new Color(0.86f, 0.86f, 0.94f), TextAnchor.UpperLeft)
                    .rectTransform.Place(middle, middle, new Vector2(8f, -114f), new Vector2(530f, 60f));
                Image clock = UiFactory.Image("Relogio", card.transform, UiIcons.Get("relogio"), tint);
                clock.rectTransform.Place(middle, middle, new Vector2(-245f, -178f), new Vector2(24f, 24f));
                Text best = UiFactory.Label("Recorde", card.transform, "", 21, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
                best.rectTransform.Place(middle, middle, new Vector2(28f, -178f), new Vector2(500f, 30f));
                _records.Add(best);
                var border = UiFactory.Box("Contorno", box.transform, new Color(tint.r, tint.g, tint.b, 0.7f), 22, 3);
                border.rectTransform.Place(middle, middle, new Vector2(x, 10f), new Vector2(570f, 430f));

                Button button = MenuButtonFactory.Create(box.transform, "JOGAR AQUI", shape, new Vector2(520f, 66f),
                    middle, new Vector2(x - 260f, -230f), null);
                button.name = Maps[i].scene;
                button.GetComponent<MenuButton>().Accent = tint;
                button.onClick.AddListener(() => Play(map));
                _mapButtons.Add(button);
            }

            MapBackButton = MenuButtonFactory.Create(box.transform, "VOLTAR", ProceduralArt.Slanted(300, 60, 20),
                new Vector2(300f, 60f), middle, new Vector2(-150f, -346f), _ambience, 26, true);
            MapBackButton.onClick.AddListener(CloseMaps);

            WireMaps();
            _mapPanel.SetActive(false);
        }

        private void ChooseMode(int index)
        {
            Difficulty.Index = index;
            PlayerPrefs.Save();
            ShowMode();
        }

        private void ShowMode()
        {
            Difficulty mode = Difficulty.Current;
            for (int i = 0; i < _modeButtons.Count; i++) _modeButtons[i].GetComponent<MenuButton>().Marked = i == Difficulty.Index;
            _modeText.text = mode.Description;
            _modeText.color = Color.Lerp(mode.Color, Color.white, 0.55f);
            _mapFrame.color = new Color(mode.Color.r, mode.Color.g, mode.Color.b, 0.6f);
            for (int i = 0; i < _records.Count; i++)
            {
                int seconds = Difficulty.Record(Maps[i].scene, Difficulty.Index);
                _records[i].text = seconds > 0 ? $"Melhor tempo no {mode.Name}: {seconds / 60:00}:{seconds % 60:00}" : $"Sem tempo no {mode.Name} ainda";
            }
            WireMaps();
        }

        /// <summary>Setas e gamepad: modos em cima, mapas no meio, voltar embaixo.</summary>
        private void WireMaps()
        {
            for (int i = 0; i < _modeButtons.Count; i++)
                _modeButtons[i].navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnLeft = _modeButtons[(i + _modeButtons.Count - 1) % _modeButtons.Count],
                    selectOnRight = _modeButtons[(i + 1) % _modeButtons.Count],
                    selectOnDown = _mapButtons[ChosenMap()], selectOnUp = MapBackButton
                };
            for (int i = 0; i < _mapButtons.Count; i++)
                _mapButtons[i].navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnLeft = _mapButtons[(i + _mapButtons.Count - 1) % _mapButtons.Count],
                    selectOnRight = _mapButtons[(i + 1) % _mapButtons.Count],
                    selectOnUp = _modeButtons[Difficulty.Index], selectOnDown = MapBackButton
                };
            MapBackButton.navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit, selectOnUp = _mapButtons[0], selectOnDown = _modeButtons[Difficulty.Index]
            };
        }

        // ------------------------------------------------------------ guerreiro escolhido

        /// <summary>O personagem escolhido fica de pé diante do núcleo de energia.</summary>
        private void BuildHero(RectTransform root)
        {
            _hero = new GameObject("PalcoMenu").AddComponent<CharacterPreview>();
            _hero.Build(900, 1000);
            _hero.transform.position += Vector3.right * 100f; // longe do palco da seleção
            var spot = new Vector2(0.70f, 0.5f);
            _heroGroup = UiFactory.Rect("Guerreiro", root).Stretch().gameObject.AddComponent<CanvasGroup>();
            _heroGroup.blocksRaycasts = false;
            var picture = UiFactory.Rect("Retrato", _heroGroup.transform).gameObject.AddComponent<RawImage>();
            picture.rectTransform.Place(spot, new Vector2(0.5f, 0.5f), new Vector2(0f, 58f), new Vector2(702f, 780f));
            picture.texture = _hero.Texture;
            picture.raycastTarget = false;
            _heroName = UiFactory.Label("NomeGuerreiro", _heroGroup.transform, "", 58, Color.white, TextAnchor.MiddleCenter, FontStyle.BoldAndItalic).Shaded(4f);
            _heroName.rectTransform.Place(spot, new Vector2(0.5f, 0.5f), new Vector2(0f, -410f), new Vector2(700f, 70f));
            _heroTitle = UiFactory.Label("TituloGuerreiro", _heroGroup.transform, "", 24, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold).Shaded();
            _heroTitle.rectTransform.Place(spot, new Vector2(0.5f, 0.5f), new Vector2(0f, -458f), new Vector2(700f, 34f));
        }

        private void ShowHero(bool visible)
        {
            _heroGroup.alpha = visible ? 1f : 0f;
            _hero.gameObject.SetActive(visible);
            if (!visible) return;
            string saved = PlayerPrefs.GetString(CharacterSelectScreen.SaveKey, "");
            CharacterDefinition chosen = Selection.Characters.FirstOrDefault(c => c.id == saved) ?? Selection.Characters[0];
            _hero.Show(chosen);
            _heroName.text = chosen.displayName;
            _heroTitle.text = chosen.title;
            _heroTitle.color = Color.Lerp(chosen.auraColor, Color.white, 0.25f);
        }

        private void BuildPanel(RectTransform root)
        {
            var veil = UiFactory.Image("Painel", root, null, new Color(0.01f, 0.01f, 0.04f, 0.82f), true);
            veil.rectTransform.Stretch();
            _panel = veil.gameObject;

            var middle = new Vector2(0.5f, 0.5f);
            var box = UiFactory.Box("Caixa", veil.transform, new Color(0.05f, 0.038f, 0.10f, 1f), 30);
            box.rectTransform.Place(middle, middle, Vector2.zero, new Vector2(960f, 440f));

            _panelTitle = UiFactory.Label("TituloPainel", box.transform, "", 46, Color.white,
                TextAnchor.MiddleCenter, FontStyle.BoldAndItalic);
            _panelTitle.rectTransform.Place(middle, middle, new Vector2(0f, 140f), new Vector2(880f, 70f));

            _panelBody = UiFactory.Label("TextoPainel", box.transform, "", 28, new Color(0.84f, 0.83f, 0.93f),
                TextAnchor.MiddleCenter);
            _panelBody.rectTransform.Place(middle, middle, new Vector2(0f, 10f), new Vector2(820f, 160f));

            BackButton = MenuButtonFactory.Create(box.transform, "VOLTAR", ProceduralArt.Slanted(300, 64, 22),
                new Vector2(300f, 66f), middle, new Vector2(-150f, -110f), _ambience);
            BackButton.navigation = new Navigation { mode = Navigation.Mode.None };
            BackButton.onClick.AddListener(ClosePanel);

            _panel.SetActive(false);
        }
    }
}
