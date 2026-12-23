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
    /// <summary>Tudo o que se lê durante a partida: vida, aura, golpes, chefe, avisos, cartas e a derrota.</summary>
    public sealed class CombatHud : MonoBehaviour
    {
        private const float HelpSeconds = 16f;

        private static readonly Vector2 TopLeft = new Vector2(0f, 1f), Top = new Vector2(0.5f, 1f), TopRight = Vector2.one;
        private static readonly Vector2 Middle = new Vector2(0.5f, 0.5f);
        private static readonly Color Dark = new Color(0.045f, 0.035f, 0.085f, 0.80f);
        private static readonly Color Tray = new Color(0.115f, 0.095f, 0.20f);
        private static readonly Color Soft = new Color(0.84f, 0.84f, 0.93f);
        private static readonly Color Gold = new Color(1f, 0.80f, 0.26f);
        private static readonly Color Life = new Color(0.95f, 0.22f, 0.27f);

        /// <summary>Barra com um rastro claro que mostra quanto acabou de ser perdido.</summary>
        private sealed class Gauge
        {
            public Image Fill, Ghost;
            public RectTransform Area;
            private float _shown = 1f;

            public void Set(float amount, float deltaTime)
            {
                amount = Mathf.Clamp01(amount);
                _shown = amount >= _shown ? amount : Mathf.MoveTowards(_shown, amount, deltaTime * Mathf.Max(0.25f, (_shown - amount) * 2.2f));
                Stretch(Fill, amount);
                if (Ghost != null) Stretch(Ghost, _shown);
            }

            private static void Stretch(Image image, float amount)
            {
                image.enabled = amount > 0.002f;
                image.rectTransform.anchorMax = new Vector2(Mathf.Max(amount, 0.015f), 1f);
            }
        }

        /// <summary>Um golpe no canto da tela: ícone, recarga girando e nível.</summary>
        private sealed class Slot
        {
            public Image Back, Frame, Icon, Shade;
            public Image[] Pips;
        }

        private sealed class Card
        {
            public Image Back, Frame, Medal, Icon, Glow;
            public Text Detail, Title, Description;
            public Image[] Pips;
            public CardMotion Motion;
        }

        private CombatDirector _combat;
        private PlayerTransformation _transformation;
        private Color _aura;
        private Image _experience, _blood, _levelRing, _bandBack;
        private Gauge _health, _auraGauge, _boss;
        private Image _auraFill;
        private Text _healthText, _clock, _kills, _levelText, _form, _formHint, _bossName, _band, _bandDetail, _place, _region, _toast;
        private CanvasGroup _bandGroup, _bossGroup, _helpGroup, _hudGroup;
        private readonly Slot[] _slots = new Slot[3];
        private readonly List<(Image back, Image icon, Text level)> _passives = new List<(Image, Image, Text)>();
        private RectTransform _passiveRow, _root;
        private GameObject _levelPanel, _overPanel;
        private Text _levelTitle, _levelSubtitle;
        private InputAction[] _pick;
        private List<Upgrade> _offered;
        private readonly List<Card> _cards = new List<Card>();
        private float _flash, _bandAge = 10f, _regionAge = 10f, _toastAge = 10f, _age, _levelPulse;
        private int _lastLevel = 1, _shownSecond = -1, _shownKills = -1;
        private Action _retry, _menu;

        public readonly List<Button> Cards = new List<Button>();
        public bool ChoosingUpgrade => _levelPanel.activeSelf;
        public bool GameOver => _overPanel != null;
        public Button RetryButton { get; private set; }

        /// <summary>O jogo precisa parar ou voltar a correr.</summary>
        public event Action Changed;

        public void Init(RectTransform root, CombatDirector combat, Color aura, Action retry, Action menu)
        {
            _combat = combat;
            _transformation = combat.Transformation;
            _aura = aura;
            _retry = retry;
            _menu = menu;
            _root = root;

            _blood = UiFactory.Image("Sangue", root, ProceduralArt.Make(128, 128, (x, y) => new Color(1f, 1f, 1f,
                Mathf.SmoothStep(0f, 1f, Vector2.Distance(new Vector2(x, y), new Vector2(0.5f, 0.5f)) * 1.9f - 0.75f))), Color.clear);
            _blood.rectTransform.Stretch();

            RectTransform hud = UiFactory.Rect("Painel", root).Stretch();
            _hudGroup = hud.gameObject.AddComponent<CanvasGroup>();
            _hudGroup.blocksRaycasts = false;
            BuildExperience(hud);
            BuildHero(hud);
            BuildSlots(hud);
            BuildTop(hud);
            BuildNotices(hud);
            BuildHelp(hud);
            BuildLevelPanel(root);

            _pick = new InputAction[3];
            for (int i = 0; i < 3; i++)
            {
                int index = i;
                _pick[i] = new InputAction("Escolha" + i, InputActionType.Button, $"<Keyboard>/{i + 1}");
                _pick[i].AddBinding($"<Keyboard>/numpad{i + 1}");
                _pick[i].performed += _ => Pick(index);
                _pick[i].Enable();
            }

            combat.Horde.Announced += (text, boss) => Announce(text, boss ? Life : new Color(1f, 0.62f, 0.2f), boss ? "CHEFE" : "CERCO");
            combat.Hero.Healed += amount => Toast($"+{Mathf.RoundToInt(amount)} DE VIDA", new Color(0.45f, 1f, 0.55f));
            _transformation.Refused += () => Toast("AURA INSUFICIENTE", new Color(1f, 0.55f, 0.45f));
            _transformation.Changed += () =>
            {
                ShowForm();
                if (_transformation.Form == 0 && _transformation.Aura <= 0f) Toast("AURA ESGOTADA", new Color(1f, 0.55f, 0.45f));
            };
            ShowForm();
            Refresh(1f);
        }

        private void OnDestroy()
        {
            if (_pick == null) return;
            foreach (InputAction action in _pick) action.Dispose();
        }

        // ------------------------------------------------------------ montagem do painel

        private static Text Write(Transform parent, string value, int size, Color color, Vector2 anchor, Vector2 position, Vector2 box,
            TextAnchor alignment = TextAnchor.MiddleLeft, FontStyle style = FontStyle.Bold)
        {
            Text text = UiFactory.Label("Texto", parent, value, size, color, alignment, style);
            var pivot = new Vector2(alignment == TextAnchor.MiddleLeft || alignment == TextAnchor.UpperLeft ? 0f
                : alignment == TextAnchor.MiddleRight || alignment == TextAnchor.UpperRight ? 1f : 0.5f, 0.5f);
            text.rectTransform.Place(anchor, pivot, position, box);
            return text;
        }

        private static Gauge Bar(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size,
            Color color, bool ghost)
        {
            int radius = Mathf.RoundToInt(size.y * 0.5f);
            Image back = UiFactory.Box(name, parent, Dark, radius);
            back.rectTransform.Place(anchor, pivot, position, size);
            RectTransform area = UiFactory.Rect("Area", back.transform).Stretch();
            area.offsetMin = new Vector2(3f, 3f);
            area.offsetMax = new Vector2(-3f, -3f);
            var gauge = new Gauge { Area = back.rectTransform };
            if (ghost) (gauge.Ghost = UiFactory.Box("Perda", area, new Color(1f, 0.92f, 0.78f, 0.75f), radius - 3)).rectTransform.Stretch();
            (gauge.Fill = UiFactory.Box("Cheio", area, color, radius - 3)).rectTransform.Stretch();
            // Um fio de luz na metade de cima dá volume à barra.
            Image shine = UiFactory.Box("Luz", gauge.Fill.transform, new Color(1f, 1f, 1f, 0.20f), Mathf.Max(2, radius / 2 - 2));
            shine.rectTransform.anchorMin = new Vector2(0f, 0.52f);
            shine.rectTransform.anchorMax = Vector2.one;
            shine.rectTransform.offsetMin = new Vector2(3f, 0f);
            shine.rectTransform.offsetMax = new Vector2(-3f, -1f);
            return gauge;
        }

        private void BuildExperience(RectTransform root)
        {
            Image back = UiFactory.Image("Experiencia", root, null, new Color(0.03f, 0.02f, 0.06f, 0.75f));
            RectTransform rect = back.rectTransform;
            rect.anchorMin = TopLeft;
            rect.anchorMax = Vector2.one;
            rect.pivot = Top;
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(0f, 12f);
            _experience = UiFactory.Image("Cheio", rect, null, new Color(0.30f, 0.80f, 1f));
            _experience.rectTransform.Stretch();
            Image tip = UiFactory.Image("Ponta", _experience.transform, ProceduralArt.Glow(64, 1.8f), new Color(0.75f, 0.95f, 1f, 0.9f));
            tip.rectTransform.Place(new Vector2(1f, 0.5f), Middle, Vector2.zero, new Vector2(70f, 44f));
        }

        private void BuildHero(RectTransform root)
        {
            // Medalha com o nível; o anel em volta enche com a experiência.
            Image medal = UiFactory.Image("Nivel", root, ProceduralArt.Disc(128), new Color(0.05f, 0.04f, 0.10f, 0.92f));
            medal.rectTransform.Place(TopLeft, Middle, new Vector2(84f, -86f), new Vector2(108f, 108f));
            Image track = UiFactory.Image("Trilho", medal.transform, ProceduralArt.Disc(128, 0.86f), new Color(1f, 1f, 1f, 0.14f));
            track.rectTransform.Stretch();
            _levelRing = UiFactory.Image("Anel", medal.transform, ProceduralArt.Disc(128, 0.86f), _aura);
            _levelRing.rectTransform.Stretch();
            _levelRing.type = Image.Type.Filled;
            _levelRing.fillMethod = Image.FillMethod.Radial360;
            _levelRing.fillOrigin = (int)Image.Origin360.Top;
            _levelText = Write(medal.transform, "1", 46, Color.white, Middle, new Vector2(0f, 8f), new Vector2(100f, 56f), TextAnchor.MiddleCenter);
            Write(medal.transform, "NÍVEL", 14, _aura, Middle, new Vector2(0f, -25f), new Vector2(100f, 20f), TextAnchor.MiddleCenter);

            Write(root, _combat.Character.displayName, 34, Color.white, TopLeft, new Vector2(154f, -48f), new Vector2(420f, 44f),
                style: FontStyle.BoldAndItalic).Shaded();

            _health = Bar(root, "Vida", TopLeft, new Vector2(0f, 0.5f), new Vector2(150f, -86f), new Vector2(400f, 30f), Life, true);
            _healthText = Write(_health.Area, "", 18, Color.white, Middle, Vector2.zero, new Vector2(390f, 28f), TextAnchor.MiddleCenter).Shaded(1.5f);

            _auraGauge = Bar(root, "Aura", TopLeft, new Vector2(0f, 0.5f), new Vector2(150f, -114f), new Vector2(330f, 16f), _aura, false);
            _auraFill = _auraGauge.Fill;
            // Marca do mínimo para despertar.
            Image mark = UiFactory.Image("Minimo", _auraGauge.Area, null, new Color(1f, 1f, 1f, 0.55f));
            mark.rectTransform.Place(new Vector2(PlayerTransformation.Threshold, 0.5f), Middle, Vector2.zero, new Vector2(2f, 10f));

            _form = Write(root, "", 18, Color.white, TopLeft, new Vector2(154f, -139f), new Vector2(420f, 26f)).Shaded(1.5f);
            _formHint = Write(root, "", 16, _aura, TopLeft, new Vector2(490f, -114f), new Vector2(300f, 24f)).Shaded(1.5f);
        }

        private void BuildSlots(RectTransform root)
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                var slot = new Slot();
                slot.Back = UiFactory.Box("Golpe" + i, root, Dark, 14);
                slot.Back.rectTransform.Place(TopLeft, TopLeft, new Vector2(32f + i * 78f, -166f), new Vector2(70f, 70f));
                slot.Icon = UiFactory.Image("Icone", slot.Back.transform, UiIcons.Get($"{_combat.Character.id}_{i}"), Color.white);
                slot.Icon.rectTransform.Place(Middle, Middle, new Vector2(0f, 4f), new Vector2(44f, 44f));
                slot.Shade = UiFactory.Box("Recarga", slot.Back.transform, new Color(0.02f, 0.01f, 0.05f, 0.72f), 14);
                slot.Shade.rectTransform.Stretch();
                slot.Shade.type = Image.Type.Filled;
                slot.Shade.fillMethod = Image.FillMethod.Radial360;
                slot.Shade.fillOrigin = (int)Image.Origin360.Top;
                slot.Shade.fillClockwise = false;
                slot.Frame = UiFactory.Box("Borda", slot.Back.transform, _aura, 14, 3);
                slot.Frame.rectTransform.Stretch();
                slot.Pips = Pips(slot.Back.transform, Weapon.MaxLevel, new Vector2(0f, -26f), 6f, 10f);
                _slots[i] = slot;
            }
            _passiveRow = UiFactory.Rect("Atributos", root).Place(TopLeft, TopLeft, new Vector2(32f, -248f), new Vector2(400f, 40f));
        }

        private static Image[] Pips(Transform parent, int count, Vector2 center, float size, float step)
        {
            var pips = new Image[count];
            for (int i = 0; i < count; i++)
            {
                pips[i] = UiFactory.Image("Bolinha", parent, ProceduralArt.Disc(32), Color.white);
                pips[i].rectTransform.Place(Middle, Middle, center + new Vector2((i - (count - 1) * 0.5f) * step, 0f), Vector2.one * size);
            }
            return pips;
        }

        private void BuildTop(RectTransform root)
        {
            Image pill = UiFactory.Box("Relogio", root, Dark, 26);
            pill.rectTransform.Place(Top, Top, new Vector2(0f, -24f), new Vector2(190f, 56f));
            _clock = Write(pill.transform, "", 38, Color.white, Middle, Vector2.zero, new Vector2(180f, 50f), TextAnchor.MiddleCenter);

            Difficulty mode = _combat.Mode;
            Image badge = UiFactory.Box("Modo", root, Color.Lerp(mode.Color, Color.black, 0.45f), 12);
            badge.rectTransform.Place(Top, Middle, new Vector2(0f, -92f), new Vector2(112f, 24f));
            Write(badge.transform, mode.Name, 16, Color.white, Middle, Vector2.zero, new Vector2(110f, 22f), TextAnchor.MiddleCenter);

            Image tally = UiFactory.Box("Abatidos", root, Dark, 24);
            tally.rectTransform.Place(TopRight, TopRight, new Vector2(-32f, -28f), new Vector2(172f, 48f));
            UiFactory.Image("Caveira", tally.transform, UiIcons.Get("caveira"), Soft)
                .rectTransform.Place(new Vector2(0f, 0.5f), Middle, new Vector2(30f, 0f), new Vector2(30f, 30f));
            _kills = Write(tally.transform, "", 28, Color.white, new Vector2(1f, 0.5f), new Vector2(-20f, 0f), new Vector2(120f, 40f), TextAnchor.MiddleRight);
            _place = Write(root, "", 18, Color.white, TopRight, new Vector2(-36f, -94f), new Vector2(620f, 26f), TextAnchor.MiddleRight).Shaded(1.5f);

            _boss = Bar(root, "Chefe", Top, Middle, new Vector2(0f, -156f), new Vector2(820f, 26f), new Color(0.98f, 0.30f, 0.20f), true);
            _bossGroup = _boss.Area.gameObject.AddComponent<CanvasGroup>();
            _bossGroup.alpha = 0f;
            _bossName = Write(_boss.Area, "", 26, Color.white, Middle, new Vector2(0f, 30f), new Vector2(800f, 34f), TextAnchor.MiddleCenter,
                FontStyle.BoldAndItalic).Shaded();
            Image horned = UiFactory.Image("Icone", _boss.Area, UiIcons.Get("chefe"), new Color(1f, 0.85f, 0.75f));
            horned.rectTransform.Place(new Vector2(0f, 0.5f), Middle, new Vector2(-30f, 2f), new Vector2(46f, 46f));
        }

        private void BuildNotices(RectTransform root)
        {
            _region = Write(root, "", 40, Color.clear, Top, new Vector2(0f, -232f), new Vector2(1000f, 56f), TextAnchor.MiddleCenter,
                FontStyle.BoldAndItalic).Shaded(3f);

            _bandBack = UiFactory.Image("Aviso", root, ProceduralArt.Band(), Color.black);
            _bandBack.rectTransform.Place(Middle, Middle, new Vector2(0f, 205f), new Vector2(1500f, 128f));
            _bandGroup = _bandBack.gameObject.AddComponent<CanvasGroup>();
            _bandGroup.alpha = 0f;
            _bandDetail = Write(_bandBack.transform, "", 20, Color.white, Middle, new Vector2(0f, 38f), new Vector2(900f, 26f), TextAnchor.MiddleCenter);
            _band = Write(_bandBack.transform, "", 58, Color.white, Middle, new Vector2(0f, -8f), new Vector2(1400f, 74f), TextAnchor.MiddleCenter,
                FontStyle.BoldAndItalic).Shaded(3f);

            _toast = Write(root, "", 26, Color.clear, Middle, new Vector2(0f, -190f), new Vector2(700f, 40f), TextAnchor.MiddleCenter).Shaded(2f);
        }

        private void BuildHelp(RectTransform root)
        {
            var bottom = new Vector2(0.5f, 0f);
            Image back = UiFactory.Box("Ajuda", root, new Color(0.045f, 0.035f, 0.085f, 0.66f), 20);
            back.rectTransform.Place(bottom, bottom, new Vector2(0f, 22f), new Vector2(1180f, 42f));
            _helpGroup = back.gameObject.AddComponent<CanvasGroup>();
            Write(back.transform, "W/S  andar     A/D  virar     ESPAÇO  pular     T  transformar     V  câmera     ESC  pausa     os golpes saem sozinhos",
                19, new Color(1f, 1f, 1f, 0.92f), Middle, Vector2.zero, new Vector2(1160f, 34f), TextAnchor.MiddleCenter);
        }

        // ------------------------------------------------------------ avisos

        public void Announce(string text, Color color, string detail)
        {
            _band.text = text;
            _bandDetail.text = detail;
            _bandDetail.color = color;
            _bandBack.color = Color.Lerp(color, Color.black, 0.78f) * new Color(1f, 1f, 1f, 0.86f);
            _bandAge = 0f;
        }

        private void Toast(string text, Color color)
        {
            _toast.text = text;
            _toast.color = color;
            _toastAge = 0f;
        }

        /// <summary>Mostra onde o jogador está; ao entrar num lugar com nome, também no meio da tela.</summary>
        public void ShowPlace(string map, string region)
        {
            _place.text = region.Length > 0 ? map + "  •  " + region : map;
            if (region.Length == 0) return;
            _region.text = region;
            _regionAge = 0f;
        }

        public void Flash() => _flash = 1f;

        private void ShowForm()
        {
            int form = _transformation.Form;
            _form.text = form == 0 ? _transformation.FormName.ToUpperInvariant()
                : $"{_transformation.FormName.ToUpperInvariant()}   <color=#{ColorUtility.ToHtmlStringRGB(Gold)}>DANO +{form * 25}%</color>";
        }

        // ------------------------------------------------------------ a cada quadro

        private void Update()
        {
            if (_combat == null) return;
            float deltaTime = Time.unscaledDeltaTime;
            Refresh(deltaTime);
            if (!GameOver && !ChoosingUpgrade && _combat.PendingChoices > 0 && !_combat.Hero.Dead && Time.timeScale > 0f) OpenChoices();
        }

        private void Refresh(float deltaTime)
        {
            Hero hero = _combat.Hero;
            float health = hero.Health / hero.MaxHealth;
            _health.Set(health, deltaTime);
            _healthText.text = $"{Mathf.CeilToInt(hero.Health)} / {Mathf.RoundToInt(hero.MaxHealth)}";
            bool danger = health < 0.3f && !hero.Dead;
            _health.Fill.color = danger ? Color.Lerp(Life, new Color(1f, 0.62f, 0.55f), 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 9f)) : Life;
            _flash = Mathf.Max(0f, _flash - deltaTime * 2.5f);
            _blood.color = new Color(0.9f, 0.02f, 0f, _flash * 0.11f + (danger ? 0.05f + 0.03f * Mathf.Sin(Time.unscaledTime * 5f) : 0f));

            float progress = Mathf.Clamp01((float)_combat.Experience / _combat.Needed);
            _experience.rectTransform.anchorMax = new Vector2(progress, 1f);
            _levelRing.fillAmount = progress;
            if (_combat.Level != _lastLevel)
            {
                _lastLevel = _combat.Level;
                _levelPulse = 1f;
                _levelText.text = _combat.Level.ToString();
            }
            _levelPulse = Mathf.Max(0f, _levelPulse - deltaTime * 2.5f);
            _levelText.rectTransform.localScale = Vector3.one * (1f + 0.45f * _levelPulse);

            int seconds = Mathf.FloorToInt(_combat.Elapsed);
            if (seconds != _shownSecond)
            {
                _shownSecond = seconds;
                _clock.text = Clock(seconds);
            }
            if (_combat.Horde.Kills != _shownKills)
            {
                _shownKills = _combat.Horde.Kills;
                _kills.text = _shownKills.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
            }

            RefreshAura(deltaTime);
            RefreshSlots();
            RefreshBoss(deltaTime);
            RefreshNotices();
        }

        private void RefreshAura(float deltaTime)
        {
            float aura = _transformation.Aura;
            bool ready = _transformation.Ready, burning = _transformation.Form > 0;
            _auraGauge.Set(aura, deltaTime);
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * (burning ? 8f : 3f));
            _auraFill.color = ready ? Color.Lerp(_aura, Color.white, 0.15f + pulse * 0.25f) : Color.Lerp(_aura, Color.black, 0.45f);
            _formHint.text = GameSettings.Current.endlessAura ? "AURA INFINITA" : burning ? $"{Mathf.CeilToInt(aura * 100f)}%"
                : ready ? "T  DESPERTAR" : "carregando";
            _formHint.color = ready ? Color.Lerp(_aura, Color.white, pulse * 0.5f) : new Color(1f, 1f, 1f, 0.6f);
        }

        private void RefreshSlots()
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                Slot slot = _slots[i];
                Weapon weapon = _combat.Weapon(i);
                bool known = weapon != null;
                slot.Shade.enabled = known;
                slot.Icon.color = known ? weapon.Awakened ? Gold : Color.white : new Color(1f, 1f, 1f, 0.14f);
                slot.Frame.color = !known ? new Color(1f, 1f, 1f, 0.12f) : weapon.Awakened ? Gold : _aura;
                if (known) slot.Shade.fillAmount = 1f - weapon.Charge;
                for (int p = 0; p < slot.Pips.Length; p++)
                {
                    slot.Pips[p].enabled = known;
                    if (known) slot.Pips[p].color = p < weapon.Level ? weapon.Awakened ? Gold : Color.white : new Color(1f, 1f, 1f, 0.2f);
                }
            }

            IReadOnlyList<(string icon, int level)> taken = _combat.Passives;
            for (int i = 0; i < taken.Count; i++)
            {
                if (i >= _passives.Count)
                {
                    Image back = UiFactory.Box("Atributo", _passiveRow, Dark, 10);
                    back.rectTransform.Place(TopLeft, TopLeft, new Vector2(i % 6 * 44f, -(i / 6) * 44f), new Vector2(38f, 38f));
                    Image icon = UiFactory.Image("Icone", back.transform, UiIcons.Get(taken[i].icon), Soft);
                    icon.rectTransform.Place(Middle, Middle, Vector2.zero, new Vector2(23f, 23f));
                    Text level = Write(back.transform, "", 14, _aura, new Vector2(1f, 0f), new Vector2(-2f, 6f), new Vector2(20f, 18f), TextAnchor.MiddleRight).Shaded(1.5f);
                    _passives.Add((back, icon, level));
                }
                string value = taken[i].level.ToString();
                if (_passives[i].level.text != value) _passives[i].level.text = value;
            }
        }

        private void RefreshBoss(float deltaTime)
        {
            Enemy boss = _combat.Horde.Boss;
            _bossGroup.alpha = Mathf.MoveTowards(_bossGroup.alpha, boss != null ? 1f : 0f, deltaTime * 3f);
            if (boss == null) return;
            if (_bossName.text != boss.Type.title) _bossName.text = boss.Type.title;
            _boss.Set(boss.Health / boss.MaxHealth, deltaTime);
        }

        private void RefreshNotices()
        {
            // Tempo de jogo: com a partida parada, os avisos esperam.
            float step = Time.deltaTime;
            _age += step;
            _helpGroup.alpha = Mathf.Clamp01(HelpSeconds - _age);

            _bandAge += step;
            float shown = Mathf.Clamp01(_bandAge * 5f) * Mathf.Clamp01((3f - _bandAge) * 2f);
            _bandGroup.alpha = shown;
            _band.rectTransform.anchoredPosition = new Vector2((1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_bandAge * 4f))) * 220f, -8f);

            _regionAge += step;
            float region = Mathf.Clamp01(_regionAge * 3f) * Mathf.Clamp01(3.2f - _regionAge) * (_bossGroup.alpha > 0.5f ? 0f : 1f);
            _region.color = new Color(1f, 0.93f, 0.8f, region);

            _toastAge += step;
            Color toast = _toast.color;
            toast.a = Mathf.Clamp01((1.4f - _toastAge) * 2.5f);
            _toast.color = toast;
            _toast.rectTransform.anchoredPosition = new Vector2(0f, -190f + Mathf.Min(_toastAge, 1.4f) * 26f);
        }

        private static string Clock(int seconds) => $"{seconds / 60:00}:{seconds % 60:00}";

        // ------------------------------------------------------------ cartas

        private static Image Veil(Transform root, string name, float strength)
        {
            Image veil = UiFactory.Image(name, root, null, new Color(0.012f, 0.008f, 0.035f, strength), true);
            veil.rectTransform.Stretch();
            return veil;
        }

        private void BuildLevelPanel(RectTransform root)
        {
            Image veil = Veil(root, "Melhorias", 0.76f);
            _levelPanel = veil.gameObject;
            Image glow = UiFactory.Image("Clarao", veil.transform, ProceduralArt.Glow(256, 1.7f), new Color(_aura.r, _aura.g, _aura.b, 0.20f));
            glow.rectTransform.Place(Middle, Middle, new Vector2(0f, 120f), new Vector2(1900f, 900f));
            _levelTitle = Write(veil.transform, "", 68, Color.white, Middle, new Vector2(0f, 346f), new Vector2(1100f, 84f), TextAnchor.MiddleCenter,
                FontStyle.BoldAndItalic).Shaded(4f);
            _levelSubtitle = Write(veil.transform, "", 24, Soft, Middle, new Vector2(0f, 292f), new Vector2(1100f, 34f), TextAnchor.MiddleCenter,
                FontStyle.Normal);
            Write(veil.transform, "Escolha com o mouse ou com as teclas 1, 2 e 3", 21, new Color(1f, 1f, 1f, 0.7f), Middle,
                new Vector2(0f, -330f), new Vector2(900f, 32f), TextAnchor.MiddleCenter, FontStyle.Normal);

            for (int i = 0; i < 3; i++) BuildCard(veil.transform, i);
            _levelPanel.SetActive(false);
        }

        private void BuildCard(Transform parent, int index)
        {
            Image hit = UiFactory.Image("Carta" + (index + 1), parent, null, Color.clear, true);
            hit.rectTransform.Place(Middle, Middle, new Vector2((index - 1) * 430f, -18f), new Vector2(392f, 520f));
            var button = hit.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() => Pick(index));
            Cards.Add(button);

            var card = new Card();
            RectTransform visual = UiFactory.Rect("Visual", hit.transform).Place(Middle, Middle, Vector2.zero, new Vector2(392f, 520f));
            card.Glow = UiFactory.Image("Halo", visual, ProceduralArt.Glow(128, 1.4f), Color.white);
            card.Glow.rectTransform.Place(Middle, Middle, Vector2.zero, new Vector2(700f, 820f));
            var halo = card.Glow.gameObject.AddComponent<CanvasGroup>();
            card.Back = UiFactory.Box("Fundo", visual, Color.white, 26);
            card.Back.rectTransform.Stretch();
            card.Frame = UiFactory.Box("Borda", visual, Color.white, 26, 4);
            card.Frame.rectTransform.Stretch();

            Image key = UiFactory.Box("Tecla", visual, new Color(0f, 0f, 0f, 0.35f), 10);
            key.rectTransform.Place(TopLeft, TopLeft, new Vector2(20f, -20f), new Vector2(38f, 38f));
            Write(key.transform, (index + 1).ToString(), 24, Color.white, Middle, Vector2.zero, new Vector2(38f, 38f), TextAnchor.MiddleCenter);
            card.Detail = Write(visual, "", 19, Color.white, Middle, new Vector2(0f, 220f), new Vector2(260f, 30f), TextAnchor.MiddleCenter);

            card.Medal = UiFactory.Image("Medalha", visual, ProceduralArt.Disc(256), Color.white);
            card.Medal.rectTransform.Place(Middle, Middle, new Vector2(0f, 112f), new Vector2(158f, 158f));
            Image rim = UiFactory.Image("Aro", card.Medal.transform, ProceduralArt.Disc(256, 0.93f), new Color(1f, 1f, 1f, 0.65f));
            rim.rectTransform.Stretch();
            card.Icon = UiFactory.Image("Icone", card.Medal.transform, null, Color.white);
            card.Icon.rectTransform.Place(Middle, Middle, Vector2.zero, new Vector2(96f, 96f));

            card.Title = Write(visual, "", 33, Color.white, Middle, new Vector2(0f, -6f), new Vector2(360f, 46f), TextAnchor.MiddleCenter, FontStyle.BoldAndItalic);
            card.Description = Write(visual, "", 21, Soft, Middle, new Vector2(0f, -108f), new Vector2(336f, 140f), TextAnchor.MiddleCenter, FontStyle.Normal);
            card.Pips = Pips(visual, 6, Vector2.zero, 14f, 22f);
            card.Motion = hit.gameObject.AddComponent<CardMotion>();
            card.Motion.Init(visual, halo);
            _cards.Add(card);
        }

        private void OpenChoices()
        {
            _offered = _combat.Choices();
            _levelTitle.text = "SUBIU DE NÍVEL!";
            int more = _combat.PendingChoices - 1;
            _levelSubtitle.text = $"Nível {_combat.Level - more}" + (more > 0 ? $"  •  mais {more} {(more > 1 ? "escolhas" : "escolha")} depois desta" : "");
            for (int i = 0; i < Cards.Count; i++)
            {
                bool used = i < _offered.Count;
                Cards[i].gameObject.SetActive(used);
                if (used) Fill(_cards[i], _offered[i], i);
            }
            _levelPanel.SetActive(true);
            GameAudio.Play("nivel", 0.8f, 0f);
            Changed?.Invoke();
        }

        private void Fill(Card card, Upgrade upgrade, int index)
        {
            Color tint = upgrade.Awakening ? Gold : upgrade.Weapon ? _aura : new Color(0.62f, 0.66f, 0.92f);
            Color deep = Color.Lerp(tint, new Color(0.05f, 0.035f, 0.11f), 0.86f);
            deep.a = 0.98f;
            card.Back.color = deep;
            card.Frame.color = tint;
            card.Glow.color = new Color(tint.r, tint.g, tint.b, upgrade.Awakening ? 0.55f : 0.34f);
            card.Medal.color = Color.Lerp(tint, new Color(0.04f, 0.03f, 0.09f), 0.62f);
            card.Icon.sprite = UiIcons.Get(upgrade.Icon);
            card.Icon.color = Color.Lerp(tint, Color.white, 0.55f);
            card.Detail.text = upgrade.Detail;
            card.Detail.color = tint;
            card.Title.text = upgrade.Title;
            card.Description.text = upgrade.Description;
            for (int p = 0; p < card.Pips.Length; p++)
            {
                bool used = p < upgrade.Max;
                card.Pips[p].enabled = used;
                if (!used) continue;
                card.Pips[p].rectTransform.anchoredPosition = new Vector2((p - (upgrade.Max - 1) * 0.5f) * 24f, -218f);
                // O nível que a carta dá aparece aceso, maior que os que já existem.
                card.Pips[p].rectTransform.sizeDelta = Vector2.one * (p == upgrade.Level - 1 ? 18f : 12f);
                card.Pips[p].color = p < upgrade.Level - 1 ? Color.Lerp(tint, Color.black, 0.2f) : p == upgrade.Level - 1 ? Color.white : new Color(1f, 1f, 1f, 0.18f);
            }
            card.Motion.Enter(index * 0.07f);
        }

        private void Pick(int index)
        {
            if (_levelPanel == null || !ChoosingUpgrade || _offered == null || index >= _offered.Count) return;
            _combat.Choose(_offered[index]);
            _levelPanel.SetActive(false);
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            Changed?.Invoke();
        }

        // ------------------------------------------------------------ derrota

        public void ShowGameOver()
        {
            _levelPanel.SetActive(false);
            _hudGroup.alpha = 0f;
            int seconds = Mathf.FloorToInt(_combat.Elapsed);
            int before = Difficulty.Record(GameSession.MapScene, Difficulty.Index);
            bool record = Difficulty.Submit(GameSession.MapScene, Difficulty.Index, seconds);

            Image veil = Veil(_root, "Derrota", 0.80f);
            _overPanel = veil.gameObject;
            // A pausa e as configurações continuam por cima da derrota na ordem de desenho.
            veil.transform.SetSiblingIndex(_levelPanel.transform.GetSiblingIndex() + 1);
            Image box = UiFactory.Box("Caixa", veil.transform, new Color(0.05f, 0.038f, 0.10f, 1f), 30);
            box.rectTransform.Place(Middle, Middle, Vector2.zero, new Vector2(1180f, 800f));
            UiFactory.Box("Borda", box.transform, new Color(_aura.r, _aura.g, _aura.b, 0.55f), 30, 3).rectTransform.Stretch();

            Write(box.transform, "VOCÊ CAIU", 82, new Color(1f, 0.42f, 0.36f), Middle, new Vector2(0f, 326f), new Vector2(1000f, 100f),
                TextAnchor.MiddleCenter, FontStyle.BoldAndItalic).Shaded(4f);
            Write(box.transform, record && before > 0 ? $"NOVO RECORDE!  Antes era {Clock(before)}" : record ? "SEU PRIMEIRO TEMPO NESTE MODO"
                    : before > 0 ? $"Seu melhor tempo aqui é {Clock(before)}" : "Tente de novo!", 24, record ? Gold : Soft, Middle, new Vector2(0f, 262f), new Vector2(1000f, 34f), TextAnchor.MiddleCenter);

            Tile(box.transform, 0, "relogio", Clock(seconds), "SOBREVIVEU", record ? Gold : Color.white);
            Tile(box.transform, 1, "estrela", _combat.Level.ToString(), "NÍVEL", Color.white);
            Tile(box.transform, 2, "caveira", _combat.Horde.Kills.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")), "ABATIDOS", Color.white);
            Tile(box.transform, 3, "chefe", _combat.Horde.BossesDefeated.ToString(), "CHEFES", Color.white);
            Tile(box.transform, 4, "aura", _combat.Mode.Name, "MODO", _combat.Mode.Color);
            Damage(box.transform);

            Sprite shape = ProceduralArt.Slanted(420, 66, 22);
            RetryButton = MenuButtonFactory.Create(box.transform, "TENTAR DE NOVO", shape, new Vector2(420f, 66f), Middle, new Vector2(-440f, -296f), null);
            RetryButton.onClick.AddListener(() => _retry());
            Button back = MenuButtonFactory.Create(box.transform, "VOLTAR AO MENU", shape, new Vector2(420f, 66f), Middle, new Vector2(20f, -296f), null);
            back.onClick.AddListener(() => _menu());
            foreach (Button button in new[] { RetryButton, back }) button.GetComponent<MenuButton>().Accent = _aura;

            GameAudio.Play("derrota", 0.9f, 0f);
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(RetryButton.gameObject);
            Changed?.Invoke();
        }

        private static void Tile(Transform parent, int index, string icon, string value, string label, Color color)
        {
            Image tile = UiFactory.Box("Dado", parent, Tray, 18);
            tile.rectTransform.Place(Middle, Middle, new Vector2((index - 2) * 216f, 168f), new Vector2(202f, 118f));
            UiFactory.Image("Icone", tile.transform, UiIcons.Get(icon), new Color(color.r, color.g, color.b, 0.85f))
                .rectTransform.Place(new Vector2(0f, 1f), Middle, new Vector2(26f, -24f), new Vector2(24f, 24f));
            Write(tile.transform, label, 15, Soft, new Vector2(0f, 1f), new Vector2(46f, -24f), new Vector2(150f, 22f));
            Write(tile.transform, value, 40, color, Middle, new Vector2(0f, -16f), new Vector2(196f, 54f), TextAnchor.MiddleCenter);
        }

        /// <summary>Quanto cada golpe rendeu, para comparar as escolhas entre partidas.</summary>
        private void Damage(Transform parent)
        {
            Write(parent, "DANO POR GOLPE", 20, _aura, Middle, new Vector2(-532f, 76f), new Vector2(500f, 28f));
            float total = 0f, best = 1f;
            for (int i = 0; i < 3; i++)
            {
                Weapon weapon = _combat.Weapon(i);
                if (weapon == null) continue;
                total += weapon.Dealt;
                best = Mathf.Max(best, weapon.Dealt);
            }
            int row = 0;
            for (int i = 0; i < 3; i++)
            {
                Weapon weapon = _combat.Weapon(i);
                if (weapon == null) continue;
                float y = 26f - row++ * 66f;
                Color tint = weapon.Awakened ? Gold : _aura;
                Image tile = UiFactory.Box("Golpe", parent, Tray, 12);
                tile.rectTransform.Place(Middle, Middle, new Vector2(-504f, y), new Vector2(54f, 54f));
                UiFactory.Image("Icone", tile.transform, UiIcons.Get($"{_combat.Character.id}_{i}"), tint)
                    .rectTransform.Place(Middle, Middle, Vector2.zero, new Vector2(36f, 36f));
                Write(parent, _combat.Character.abilities[i].name, 22, Color.white, Middle, new Vector2(-462f, y + 11f), new Vector2(330f, 28f));
                Write(parent, weapon.Awakened ? "DESPERTO" : "nível " + weapon.Level, 17, weapon.Awakened ? Gold : Soft, Middle, new Vector2(-462f, y - 14f), new Vector2(330f, 22f), style: FontStyle.Normal);
                Gauge bar = Bar(parent, "Barra", Middle, new Vector2(0f, 0.5f), new Vector2(-130f, y), new Vector2(480f, 24f), tint, false);
                bar.Set(weapon.Dealt / best, 1f);
                int share = total > 0f ? Mathf.RoundToInt(weapon.Dealt / total * 100f) : 0;
                Write(parent, $"{Short(weapon.Dealt)}  ({share}%)", 21, Color.white, Middle, new Vector2(532f, y), new Vector2(170f, 30f), TextAnchor.MiddleRight);
            }

            // Atributos escolhidos, embaixo.
            IReadOnlyList<(string icon, int level)> taken = _combat.Passives;
            for (int i = 0; i < taken.Count; i++)
            {
                Image chip = UiFactory.Box("Atributo", parent, Tray, 12);
                chip.rectTransform.Place(Middle, Middle, new Vector2((i - (taken.Count - 1) * 0.5f) * 86f, -210f), new Vector2(76f, 46f));
                UiFactory.Image("Icone", chip.transform, UiIcons.Get(taken[i].icon), Soft)
                    .rectTransform.Place(new Vector2(0f, 0.5f), Middle, new Vector2(25f, 0f), new Vector2(28f, 28f));
                Write(chip.transform, taken[i].level.ToString(), 22, Color.white, new Vector2(1f, 0.5f), new Vector2(-14f, 0f), new Vector2(30f, 30f), TextAnchor.MiddleRight);
            }
        }

        private static string Short(float value) => value >= 1e6f ? $"{value / 1e6f:0.0} mi" : value >= 1e4f ? $"{value / 1e3f:0} mil"
            : value >= 1e3f ? $"{value / 1e3f:0.0} mil" : Mathf.RoundToInt(value).ToString();
    }
}
