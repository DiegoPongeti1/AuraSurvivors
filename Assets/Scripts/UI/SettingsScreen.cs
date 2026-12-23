using System;
using System.Collections.Generic;
using System.Linq;
using AuraSurvivors.Audio;
using AuraSurvivors.Game;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AuraSurvivors.UI
{
    /// <summary>
    /// Tela de configurações (vídeo, áudio e controles), usada no menu principal e na pausa.
    /// Tudo vale na hora e fica salvo neste computador.
    /// </summary>
    public sealed class SettingsScreen : MonoBehaviour
    {
        private const float RowHeight = 62f;
        private const float RowWidth = 1120f;
        private static readonly Vector2 Middle = new Vector2(0.5f, 0.5f);

        private sealed class Page
        {
            public GameObject Root;
            public Button Tab;
            public readonly List<Selectable> Rows = new List<Selectable>();
        }

        private readonly List<Page> _pages = new List<Page>();
        private readonly List<Action> _refresh = new List<Action>();
        private Color _accent;
        private Action _closed;
        private int _current;
        private float _nextSample;

        public Button BackButton { get; private set; }
        public Button ResetButton { get; private set; }
        public bool IsOpen => gameObject.activeSelf;
        public int PageIndex => _current;
        public IReadOnlyList<Button> Tabs => _pages.Select(p => p.Tab).ToList();
        public IReadOnlyList<Selectable> Rows => _pages[_current].Rows;
        public Button CurrentTab => _pages[_current].Tab;

        public void Build(Color accent, MenuAmbience ambience, Action closed)
        {
            _accent = accent;
            _closed = closed;
            var root = (RectTransform)transform;

            Image veil = UiFactory.Image("Veu", root, null, new Color(0.02f, 0.015f, 0.06f, 0.95f), true);
            veil.rectTransform.Stretch();

            UiFactory.Label("Titulo", root, "CONFIGURAÇÕES", 68, Color.white, TextAnchor.MiddleCenter,
                    FontStyle.BoldAndItalic)
                .rectTransform.Place(Middle, Middle, new Vector2(0f, 430f), new Vector2(900f, 90f));

            Sprite tabShape = ProceduralArt.Slanted(320, 58, 20);
            string[] names = { "VÍDEO", "ÁUDIO", "CONTROLES" };
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                Button tab = MenuButtonFactory.Create(root, names[i], tabShape, new Vector2(320f, 58f), Middle,
                    new Vector2(-500f + i * 340f, 369f), ambience, 28, true);
                tab.GetComponent<MenuButton>().Accent = accent;
                tab.onClick.AddListener(() => Show(index));
                var page = new Page { Tab = tab, Root = UiFactory.Rect("Pagina" + names[i], root).Stretch().gameObject };
                _pages.Add(page);
            }

            BuildVideo(_pages[0]);
            BuildAudio(_pages[1]);
            BuildControls(_pages[2]);

            Sprite shape = ProceduralArt.Slanted(420, 66, 22);
            ResetButton = MenuButtonFactory.Create(root, "RESTAURAR PADRÃO", shape, new Vector2(420f, 66f), Middle,
                new Vector2(-440f, -397f), ambience);
            ResetButton.onClick.AddListener(Restore);
            BackButton = MenuButtonFactory.Create(root, "VOLTAR", shape, new Vector2(420f, 66f), Middle,
                new Vector2(20f, -397f), ambience);
            BackButton.onClick.AddListener(Close);
            ResetButton.GetComponent<MenuButton>().Accent = BackButton.GetComponent<MenuButton>().Accent = accent;

            gameObject.SetActive(false);
        }

        public void Open()
        {
            gameObject.SetActive(true);
            Show(0);
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(_pages[0].Tab.gameObject);
        }

        public void Close()
        {
            if (!IsOpen) return;
            PlayerPrefs.Save();
            gameObject.SetActive(false);
            _closed?.Invoke();
        }

        private void Show(int index)
        {
            _current = index;
            for (int i = 0; i < _pages.Count; i++)
            {
                _pages[i].Root.SetActive(i == index);
                _pages[i].Tab.GetComponent<MenuButton>().Marked = i == index;
            }
            Refresh();
            Wire();
        }

        private void Refresh()
        {
            foreach (Action refresh in _refresh) refresh();
        }

        private void Restore()
        {
            GameAudio.Enabled = true;
            GameSettings.Reset();
            Refresh();
        }

        /// <summary>Setas e gamepad: abas em cima, linhas no meio, botões embaixo.</summary>
        private void Wire()
        {
            Page page = _pages[_current];
            Selectable first = page.Rows[0], last = page.Rows[page.Rows.Count - 1];
            for (int i = 0; i < _pages.Count; i++)
                _pages[i].Tab.navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnLeft = _pages[(i + _pages.Count - 1) % _pages.Count].Tab,
                    selectOnRight = _pages[(i + 1) % _pages.Count].Tab,
                    selectOnDown = first,
                    selectOnUp = BackButton
                };
            for (int i = 0; i < page.Rows.Count; i++)
                page.Rows[i].navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnUp = i > 0 ? page.Rows[i - 1] : page.Tab,
                    selectOnDown = i < page.Rows.Count - 1 ? page.Rows[i + 1] : BackButton
                };
            ResetButton.navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit, selectOnUp = last, selectOnDown = page.Tab,
                selectOnLeft = BackButton, selectOnRight = BackButton
            };
            BackButton.navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit, selectOnUp = last, selectOnDown = page.Tab,
                selectOnLeft = ResetButton, selectOnRight = ResetButton
            };
        }

        // ------------------------------------------------------------ páginas

        private void BuildVideo(Page page)
        {
            GameSettings.Data Now() => GameSettings.Current;
            string[] shadows = { "Desligadas", "Curtas", "Completas" };
            string[] smoothing = { "Desligada", "2x", "4x" };
            string[] plants = { "Pouca", "Média", "Cheia" };

            Choice(page, "Modo de tela", () => Now().fullscreen ? "Tela cheia" : "Janela",
                _ => Now().fullscreen = !Now().fullscreen);
            Choice(page, "Resolução", () => Now().width > 0 ? $"{Now().width} x {Now().height}" : "Automática",
                NextResolution);
            Choice(page, "Sincronização vertical (V-Sync)", () => Now().vsync ? "Ligada" : "Desligada",
                _ => Now().vsync = !Now().vsync);
            Choice(page, "Limite de quadros por segundo", () => Now().vsync ? "Segue o monitor (V-Sync)"
                    : Now().fpsLimit > 0 ? Now().fpsLimit + " FPS" : "Sem limite",
                direction =>
                {
                    if (Now().vsync) return;
                    int at = Mathf.Max(0, Array.IndexOf(GameSettings.FpsLimits, Now().fpsLimit));
                    Now().fpsLimit = GameSettings.FpsLimits[Wrap(at + direction, GameSettings.FpsLimits.Length)];
                });
            Choice(page, "Sombras", () => shadows[Now().shadows], d => Now().shadows = Wrap(Now().shadows + d, 3));
            Choice(page, "Suavização de bordas", () => smoothing[Now().antialias],
                d => Now().antialias = Wrap(Now().antialias + d, 3));
            Choice(page, "Vegetação", () => plants[Now().vegetation], d => Now().vegetation = Wrap(Now().vegetation + d, 3));
            Choice(page, "Mostrar FPS", () => Now().showFps ? "Sim" : "Não", _ => Now().showFps = !Now().showFps);
            Choice(page, "Brilho e cores de cinema", () => Now().glow ? "Ligado" : "Desligado", _ => Now().glow = !Now().glow);
            Choice(page, "Números de dano", () => Now().damageNumbers ? "Sim" : "Não", _ => Now().damageNumbers = !Now().damageNumbers);
        }

        private void BuildAudio(Page page)
        {
            GameSettings.Data Now() => GameSettings.Current;
            string Percent(float steps) => Mathf.RoundToInt(steps * 5f) + "%";

            Choice(page, "Som", () => GameAudio.Enabled ? "Ligado" : "Desligado",
                _ => GameAudio.Enabled = !GameAudio.Enabled);
            Bar(page, "Volume geral", 0, 20, () => Now().master * 20f, v => Now().master = v / 20f, Percent);
            Bar(page, "Música", 0, 20, () => Now().music * 20f, v => Now().music = v / 20f, Percent);
            Bar(page, "Efeitos e ambiente", 0, 20, () => Now().effects * 20f, v =>
            {
                Now().effects = v / 20f;
                Sample(() => GameAudio.Play("cristal", 0.8f, 0f));
            }, Percent);
            Bar(page, "Vozes dos personagens", 0, 20, () => Now().voices * 20f, v =>
            {
                Now().voices = v / 20f;
                Sample(() => GameAudio.Character(
                    PlayerPrefs.GetString(CharacterSelectScreen.SaveKey, "Kael"), "escolher", 0.85f, 0f, true));
            }, Percent);
        }

        private void BuildControls(Page page)
        {
            GameSettings.Data Now() => GameSettings.Current;
            Bar(page, "Sensibilidade ao virar", 5, 18, () => Now().turn * 10f, v => Now().turn = v / 10f,
                steps => Mathf.RoundToInt(steps * 10f) + "%");
            Bar(page, "Tremor da câmera", 0, 10, () => Now().shake * 10f, v => Now().shake = v / 10f,
                steps => Mathf.RoundToInt(steps * 10f) + "%");

            Choice(page, "Aura infinita (para testar as formas)", () => Now().endlessAura ? "Ligada" : "Desligada",
                _ => Now().endlessAura = !Now().endlessAura);

            const string keys =
                "Andar para frente / de ré\nVirar\nAndar devagar\nPular\nTransformar\nVisão panorâmica / de cima\nAproximar e afastar\nPausar";
            const string keyboard =
                "W / S  ou  setas\nA / D  ou  setas\nShift\nEspaço\nT\nV\nRoda do mouse\nEsc";
            var top = new Vector2(0f, 1f);
            Column(page, "TECLAS", new Vector2(-520f, 28f), 24, _accent, 40f);
            Column(page, keys, new Vector2(-520f, -18f), 24, new Color(0.82f, 0.80f, 0.92f), 300f);
            Column(page, keyboard, new Vector2(20f, -18f), 24, Color.white, 300f);
            Column(page, "Os golpes saem sozinhos. Ainda não é possível trocar as teclas.", new Vector2(-520f, -290f), 20,
                new Color(1f, 1f, 1f, 0.55f), 30f);

            void Column(Page target, string value, Vector2 position, int size, Color color, float height)
            {
                Text text = UiFactory.Label("Texto", target.Root.transform, value, size, color, TextAnchor.UpperLeft);
                text.rectTransform.Place(Middle, top, position, new Vector2(1040f, height));
                text.lineSpacing = 1.15f;
            }
        }

        private static int Wrap(int value, int count) => (value % count + count) % count;

        private static void NextResolution(int direction)
        {
            var sizes = new List<(int width, int height)>
                { (1280, 720), (1366, 768), (1600, 900), (1920, 1080), (2560, 1440), (3840, 2160) };
            sizes.RemoveAll(s => s.width > Display.main.systemWidth || s.height > Display.main.systemHeight);
            if (sizes.Count == 0) return;

            GameSettings.Data data = GameSettings.Current;
            int width = data.width > 0 ? data.width : Screen.width;
            // Parte do tamanho mais próximo do atual.
            int at = sizes.IndexOf(sizes.OrderBy(s => Mathf.Abs(s.width - width)).First());
            (data.width, data.height) = sizes[Wrap(at + direction, sizes.Count)];
        }

        // Toca uma amostra do volume escolhido sem disparar a cada passo da barra.
        private void Sample(Action play)
        {
            if (!IsOpen || Time.unscaledTime < _nextSample) return;
            _nextSample = Time.unscaledTime + 0.45f;
            play();
        }

        // ------------------------------------------------------------ linhas

        private Image Row(Page page, string label)
        {
            float y = 290f - page.Rows.Count * (RowHeight + 6f) - RowHeight * 0.5f;
            Image back = UiFactory.Image(label, page.Root.transform, null, Color.white, true);
            back.rectTransform.Place(Middle, Middle, new Vector2(0f, y), new Vector2(RowWidth, RowHeight));
            Text name = UiFactory.Label("Nome", back.transform, label, 26, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
            name.rectTransform.Place(Middle, Middle, new Vector2(-270f, 0f), new Vector2(520f, RowHeight));
            return back;
        }

        private void Choice(Page page, string label, Func<string> value, Action<int> change)
        {
            Image back = Row(page, label);
            var selectable = back.gameObject.AddComponent<Selectable>();
            selectable.transition = Selectable.Transition.None;

            Text shown = UiFactory.Label("Valor", back.transform, "", 26, Color.white, TextAnchor.MiddleCenter);
            shown.rectTransform.Place(Middle, Middle, new Vector2(270f, 0f), new Vector2(360f, RowHeight));
            var row = back.gameObject.AddComponent<SettingRow>();
            row.Init(back, _accent, direction =>
            {
                change(direction);
                GameSettings.Commit();
                Refresh();
            });
            Arrow(back.transform, "<", 60f, () => row.Step(-1));
            Arrow(back.transform, ">", 480f, () => row.Step(1));

            page.Rows.Add(selectable);
            _refresh.Add(() => shown.text = value());
        }

        private void Arrow(Transform parent, string symbol, float x, Action press)
        {
            Image image = UiFactory.Image("Seta " + symbol, parent, null, Color.white, true);
            image.rectTransform.Place(Middle, Middle, new Vector2(x, 0f), new Vector2(54f, 46f));
            var button = image.gameObject.AddComponent<Button>();
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            ColorBlock colors = button.colors;
            colors.normalColor = new Color(0.16f, 0.13f, 0.28f, 1f);
            colors.highlightedColor = colors.selectedColor = new Color(_accent.r, _accent.g, _accent.b, 0.55f);
            colors.pressedColor = _accent;
            button.colors = colors;
            button.onClick.AddListener(() => press());
            UiFactory.Label("Simbolo", image.transform, symbol, 30, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold)
                .rectTransform.Stretch();
        }

        private void Bar(Page page, string label, int min, int max, Func<float> get, Action<float> set,
            Func<float, string> format)
        {
            Image back = Row(page, label);
            RectTransform control = UiFactory.Rect("Barra", back.transform)
                .Place(Middle, Middle, new Vector2(230f, 0f), new Vector2(380f, 36f));

            Image track = UiFactory.Image("Trilho", control, null, new Color(1f, 1f, 1f, 0.16f), true);
            track.rectTransform.anchorMin = new Vector2(0f, 0.36f);
            track.rectTransform.anchorMax = new Vector2(1f, 0.64f);
            track.rectTransform.offsetMin = track.rectTransform.offsetMax = Vector2.zero;

            RectTransform fillArea = UiFactory.Rect("Area", track.transform).Stretch();
            Image fill = UiFactory.Image("Cheio", fillArea, null, _accent);
            fill.rectTransform.Stretch();

            RectTransform handleArea = UiFactory.Rect("AreaPino", control).Stretch();
            Image handle = UiFactory.Image("Pino", handleArea, null, Color.white, true);
            handle.rectTransform.Stretch();
            handle.rectTransform.sizeDelta = new Vector2(20f, 0f);

            var slider = control.gameObject.AddComponent<Slider>();
            slider.transition = Selectable.Transition.None;
            slider.targetGraphic = handle;
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = true;

            Text shown = UiFactory.Label("Valor", back.transform, "", 26, Color.white, TextAnchor.MiddleRight);
            shown.rectTransform.Place(Middle, Middle, new Vector2(490f, 0f), new Vector2(110f, RowHeight));
            control.gameObject.AddComponent<SettingRow>().Init(back, _accent, null);
            slider.onValueChanged.AddListener(value =>
            {
                set(value);
                shown.text = format(value);
                GameSettings.Commit();
            });

            page.Rows.Add(slider);
            _refresh.Add(() =>
            {
                slider.SetValueWithoutNotify(Mathf.Round(get()));
                shown.text = format(slider.value);
            });
        }
    }
}
