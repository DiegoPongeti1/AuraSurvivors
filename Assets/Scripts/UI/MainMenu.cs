using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace AuraSurvivors.UI
{
    /// <summary>
    /// Menu principal. As telas internas ainda não existem: cada opção abre um aviso
    /// "em construção", que será substituído pela tela real em etapas futuras.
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

        private readonly List<Button> _buttons = new List<Button>();
        private CanvasGroup _rootGroup;
        private CanvasGroup _menuGroup;
        private MenuAmbience _ambience;
        private GameObject _panel;
        private Text _panelTitle;
        private Text _panelBody;
        private Text _title;
        private Outline _titleGlow;
        private InputAction _cancel;
        private int _openedFrom;

        public IReadOnlyList<Button> Buttons => _buttons;
        public Button BackButton { get; private set; }
        public bool PanelOpen => _panel != null && _panel.activeSelf;

        private void Awake()
        {
            QualitySettings.vSyncCount = 1;
            Application.targetFrameRate = -1;

            EnsureEventSystem();
            BuildInterface();

            _cancel = new InputAction("Voltar", InputActionType.Button);
            _cancel.AddBinding("<Keyboard>/escape");
            _cancel.AddBinding("<Gamepad>/buttonEast");
            _cancel.performed += _ => ClosePanel();

            if (MenuSelfTest.Requested) gameObject.AddComponent<MenuSelfTest>().Run(this);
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
                Select(PanelOpen ? BackButton : _buttons[_openedFrom]);
        }

        private void Press(int index)
        {
            if (index == Options.Length - 1)
            {
                Quit();
                return;
            }

            _openedFrom = index;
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

        private static void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            var go = new GameObject("EventSystem", typeof(EventSystem));
            go.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();
        }

        private void BuildInterface()
        {
            var canvasObject = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var root = UiFactory.Rect("Raiz", canvasObject.transform).Stretch();
            _rootGroup = root.gameObject.AddComponent<CanvasGroup>();

            var background = UiFactory.Rect("Cenario", root).Stretch();
            _ambience = background.gameObject.AddComponent<MenuAmbience>();
            _ambience.Build(background);

            BuildTitle(root);
            BuildButtons(root);
            BuildFooter(root);
            BuildPanel(root);
        }

        private void BuildTitle(RectTransform root)
        {
            var topLeft = new Vector2(0f, 1f);
            _title = UiFactory.Label("Titulo", root, "AURA SURVIVORS", 112, Color.white,
                TextAnchor.MiddleLeft, FontStyle.BoldAndItalic);
            _title.rectTransform.Place(topLeft, topLeft, new Vector2(120f, -78f), new Vector2(1200f, 140f));
            _titleGlow = _title.gameObject.AddComponent<Outline>();
            _titleGlow.effectDistance = new Vector2(4f, -4f);
            var shadow = _title.gameObject.AddComponent<Shadow>();
            shadow.effectDistance = new Vector2(0f, -10f);
            shadow.effectColor = new Color(0f, 0f, 0f, 0.6f);

            var subtitle = UiFactory.Label("Subtitulo", root, "SOBREVIVA À HORDA  •  DESPERTE SEU PODER", 26,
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
                Button button = CreateButton(column, Options[i].label, shape, new Vector2(520f, 66f),
                    new Vector2(0f, 1f), new Vector2(120f, -300f - i * 82f));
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

        private Button CreateButton(Transform parent, string text, Sprite shape, Vector2 size, Vector2 anchor, Vector2 position)
        {
            // A área de clique fica parada; só o visual desliza no destaque.
            var hit = UiFactory.Image(text, parent, null, Color.clear, true);
            hit.rectTransform.Place(anchor, new Vector2(0f, 1f), position, size);
            var button = hit.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.targetGraphic = hit;

            var visual = UiFactory.Rect("Visual", hit.transform).Stretch();
            var background = UiFactory.Image("Fundo", visual, shape, Color.clear);
            background.rectTransform.Stretch();
            var accent = UiFactory.Image("Marca", visual, shape, Color.white);
            accent.rectTransform.Place(new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0f), new Vector2(34f, size.y));
            var label = UiFactory.Label("Texto", visual, text, 28, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
            label.rectTransform.Stretch();
            label.rectTransform.offsetMin = new Vector2(58f, 0f);

            hit.gameObject.AddComponent<MenuButton>().Init(visual, background, accent, label, _ambience);
            return button;
        }

        private void BuildFooter(RectTransform root)
        {
            var stamp = Resources.Load<TextAsset>("build_info");
            string version = "Etapa 1  •  menu principal" + (stamp != null ? "  •  build " + stamp.text.Trim() : "");

            var right = new Vector2(1f, 0f);
            var label = UiFactory.Label("Versao", root, version, 20, new Color(1f, 1f, 1f, 0.6f), TextAnchor.LowerRight);
            label.rectTransform.Place(right, right, new Vector2(-36f, 26f), new Vector2(900f, 30f));

            var left = Vector2.zero;
            var help = UiFactory.Label("Ajuda", root, "Mouse ou setas para navegar  •  Enter confirma  •  Esc volta",
                20, new Color(1f, 1f, 1f, 0.6f), TextAnchor.LowerLeft);
            help.rectTransform.Place(left, left, new Vector2(36f, 26f), new Vector2(900f, 30f));
        }

        private void BuildPanel(RectTransform root)
        {
            var veil = UiFactory.Image("Painel", root, null, new Color(0.01f, 0.01f, 0.04f, 0.82f), true);
            veil.rectTransform.Stretch();
            _panel = veil.gameObject;

            var middle = new Vector2(0.5f, 0.5f);
            var box = UiFactory.Image("Caixa", veil.transform, null, new Color(0.08f, 0.07f, 0.16f, 0.96f));
            box.rectTransform.Place(middle, middle, Vector2.zero, new Vector2(960f, 440f));

            _panelTitle = UiFactory.Label("TituloPainel", box.transform, "", 46, Color.white,
                TextAnchor.MiddleCenter, FontStyle.BoldAndItalic);
            _panelTitle.rectTransform.Place(middle, middle, new Vector2(0f, 140f), new Vector2(880f, 70f));

            _panelBody = UiFactory.Label("TextoPainel", box.transform, "", 28, new Color(0.84f, 0.83f, 0.93f),
                TextAnchor.MiddleCenter);
            _panelBody.rectTransform.Place(middle, middle, new Vector2(0f, 10f), new Vector2(820f, 160f));

            BackButton = CreateButton(box.transform, "VOLTAR", ProceduralArt.Slanted(300, 64, 22),
                new Vector2(300f, 66f), middle, new Vector2(-150f, -110f));
            BackButton.navigation = new Navigation { mode = Navigation.Mode.None };
            BackButton.onClick.AddListener(ClosePanel);

            _panel.SetActive(false);
        }
    }
}
