using System.Collections;
using System.Linq;
using AuraSurvivors.Audio;
using AuraSurvivors.Characters;
using AuraSurvivors.Combat;
using AuraSurvivors.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace AuraSurvivors.Game
{
    /// <summary>Entra no mapa com o personagem escolhido e cuida do HUD, da pausa e do fim da partida.</summary>
    public sealed class GameSession : MonoBehaviour
    {
        public const string FireMap = "ValeDaBrasa";
        public const string SnowMap = "ValeDasNeves";

        /// <summary>O mapa escolhido no menu; JOGAR e "jogar de novo" usam este.</summary>
        public static string MapScene = FireMap;
        public const string MenuScene = "MainMenu";

        [SerializeField] private Vector3 spawnPoint = new Vector3(0f, 2f, 0f);
        [SerializeField] private FollowCamera followCamera;
        [SerializeField] private TransformationAssets transformationAssets;
        [SerializeField] private CombatAssets combatAssets;

        private InputAction _pause, _back;
        private Button _settingsButton;
        private MapRegions _regions;
        private GameObject _pausePanel;

        public PlayerController Player { get; private set; }
        public PlayerTransformation Transformation { get; private set; }
        public CombatDirector Combat { get; private set; }
        public CombatHud CombatHud { get; private set; }
        public CharacterDefinition Character { get; private set; }
        public VolcanoEruption Eruption { get; private set; }
        public string MapName => _regions != null && !string.IsNullOrEmpty(_regions.MapName) ? _regions.MapName : "VALE DA BRASA";
        public FollowCamera Camera => followCamera;
        public Atmosphere Atmosphere { get; private set; }
        public Button ResumeButton { get; private set; }
        public Button MenuButtonInPause { get; private set; }
        public Button SettingsButtonInPause => _settingsButton;
        public SettingsScreen Settings { get; private set; }
        /// <summary>Lugar do mapa em que o jogador está; vazio em campo aberto.</summary>
        public string Region { get; private set; } = "";
        public bool Paused => _pausePanel != null && _pausePanel.activeSelf;

        public void Configure(Vector3 spawn, FollowCamera follow, TransformationAssets transformation, CombatAssets combat)
        {
            spawnPoint = spawn;
            followCamera = follow;
            transformationAssets = transformation;
            combatAssets = combat;
        }

        // Start, e não Awake: a partida depende de o cenário já estar pronto.
        private void Start()
        {
            Time.timeScale = 1f;
            GameSettings.Apply();
            SpawnPlayer();
            UiFactory.EnsureEventSystem();
            BuildHud();

            _pause = new InputAction("Pausa", InputActionType.Button, "<Keyboard>/escape");
            _pause.AddBinding("<Gamepad>/start");
            _pause.performed += _ =>
            {
                if (Settings.IsOpen) Settings.Close();
                else if (!CombatHud.ChoosingUpgrade && !CombatHud.GameOver && !Combat.Hero.Dead) SetPaused(!Paused);
            };
            _pause.Enable();
            _back = new InputAction("Voltar", InputActionType.Button, "<Gamepad>/buttonEast");
            _back.performed += _ => Settings.Close();
            _back.Enable();

            GameAudio.Music("musica_batalha");
            GameAudio.Ambience("ambiente");
        }

        private void OnDestroy()
        {
            _pause?.Dispose();
            _back?.Dispose();
            Time.timeScale = 1f;
        }

        private void SpawnPlayer()
        {
            CharacterDefinition[] all = Resources.LoadAll<CharacterDefinition>("Characters").OrderBy(c => c.order).ToArray();
            string saved = PlayerPrefs.GetString(CharacterSelectScreen.SaveKey, "");
            Character = all.FirstOrDefault(c => c.id == saved) ?? all[0];

            var player = new GameObject("Jogador");
            player.transform.position = spawnPoint;
            var body = player.AddComponent<CharacterController>();
            body.height = 1.9f;
            body.radius = 0.38f;
            body.center = new Vector3(0f, 0.96f, 0f);
            body.slopeLimit = 48f;
            body.stepOffset = 0.35f;
            body.skinWidth = 0.04f;

            GameObject model = Instantiate(Character.prefab, player.transform, false);
            model.transform.localPosition = Vector3.zero;
            Animator animator = model.GetComponent<Animator>();

            Player = player.AddComponent<PlayerController>();
            Player.Init(animator, Character);
            followCamera.Follow(player.transform);

            Transformation = player.AddComponent<PlayerTransformation>();
            Transformation.Init(Character, Player, animator, transformationAssets);

            Combat = new GameObject("Combate").AddComponent<CombatDirector>();
            Combat.Init(Character, combatAssets, Player, Transformation, followCamera, Difficulty.Current);
            Atmosphere = Atmosphere.Create(followCamera.GetComponent<UnityEngine.Camera>(), SceneManager.GetActiveScene().name == SnowMap);
            Combat.Hero.Hurt += () => CombatHud.Flash();
            Combat.Hero.Died += () => StartCoroutine(Die());

            // A última transformação desperta o vulcão (só o Vale da Brasa tem um).
            Eruption = FindFirstObjectByType<VolcanoEruption>();
            if (Eruption != null)
            {
                Eruption.Init(combatAssets, Combat.Vfx, Combat.Ground, player.transform, followCamera);
                Transformation.Changed += () => Eruption.SetActive(Transformation.Form == Transformation.LastForm);
            }
        }

        private void Update()
        {
            if (Player == null) return;
            Atmosphere.Danger = Combat.Hero.Dead ? 1f : Mathf.InverseLerp(0.35f, 0.1f, Combat.Hero.Health / Combat.Hero.MaxHealth);
            if (_regions == null) return;
            string here = _regions.At(Player.transform.position) ?? "";
            if (here == Region) return;
            Region = here;
            CombatHud.ShowPlace(MapName, here);
        }

        private IEnumerator Die()
        {
            Combat.Horde.SpawningEnabled = false;
            Player.Perform("Hurt", float.PositiveInfinity);
            GameAudio.Aura(null, 0);
            GameAudio.Character(Character.id, "morte", 1f);
            yield return new WaitForSeconds(1.2f);
            CombatHud.ShowGameOver();
        }

        private void UpdateTimeScale() =>
            Time.timeScale = Paused || CombatHud.ChoosingUpgrade || CombatHud.GameOver ? 0f : 1f;

        private void SetPaused(bool paused)
        {
            _pausePanel.SetActive(paused);
            UpdateTimeScale();
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(paused ? ResumeButton.gameObject : null);
        }

        private void Leave(string scene)
        {
            Time.timeScale = 1f;
            SceneManager.LoadScene(scene);
        }

        private void BuildHud()
        {
            RectTransform root = UiFactory.CreateCanvas(transform);

            _regions = FindFirstObjectByType<MapRegions>();
            CombatHud = gameObject.AddComponent<CombatHud>();
            CombatHud.Init(root, Combat, Character.auraColor, () => Leave(SceneManager.GetActiveScene().name),
                () => Leave(MenuScene));
            CombatHud.Changed += UpdateTimeScale;
            CombatHud.ShowPlace(MapName, "");

            var veil = UiFactory.Image("Pausa", root, null, new Color(0.012f, 0.008f, 0.035f, 0.72f), true);
            veil.rectTransform.Stretch();
            _pausePanel = veil.gameObject;
            var pauseGroup = _pausePanel.AddComponent<CanvasGroup>();
            var middle = new Vector2(0.5f, 0.5f);
            Color aura = Character.auraColor;
            UiFactory.Box("Caixa", veil.transform, new Color(0.05f, 0.038f, 0.10f, 0.985f), 30)
                .rectTransform.Place(middle, middle, new Vector2(0f, -20f), new Vector2(640f, 620f));
            UiFactory.Box("Borda", veil.transform, new Color(aura.r, aura.g, aura.b, 0.55f), 30, 3)
                .rectTransform.Place(middle, middle, new Vector2(0f, -20f), new Vector2(640f, 620f));
            UiFactory.Label("Titulo", veil.transform, "PAUSA", 72, Color.white, TextAnchor.MiddleCenter,
                    FontStyle.BoldAndItalic).Shaded(4f)
                .rectTransform.Place(middle, middle, new Vector2(0f, 212f), new Vector2(600f, 90f));
            UiFactory.Label("Modo", veil.transform, $"{MapName}  •  <color=#{ColorUtility.ToHtmlStringRGB(Combat.Mode.Color)}>{Combat.Mode.Name}</color>", 22,
                    new Color(0.84f, 0.84f, 0.93f), TextAnchor.MiddleCenter, FontStyle.Bold)
                .rectTransform.Place(middle, middle, new Vector2(0f, 154f), new Vector2(600f, 30f));

            Sprite shape = ProceduralArt.Slanted(420, 66, 22);
            Button Option(string label, float y) => MenuButtonFactory.Create(veil.transform, label, shape,
                new Vector2(420f, 66f), middle, new Vector2(-210f, y), null);

            string SoundLabel() => GameAudio.Enabled ? "SOM: LIGADO" : "SOM: DESLIGADO";
            ResumeButton = Option("CONTINUAR", 100f);
            ResumeButton.onClick.AddListener(() => SetPaused(false));
            Button sound = Option(SoundLabel(), 16f);
            sound.onClick.AddListener(() =>
            {
                GameAudio.Enabled = !GameAudio.Enabled;
                sound.GetComponentInChildren<Text>().text = SoundLabel();
            });
            _settingsButton = Option("CONFIGURAÇÕES", -68f);
            MenuButtonInPause = Option("VOLTAR AO MENU", -152f);
            MenuButtonInPause.onClick.AddListener(() => Leave(MenuScene));

            Settings = UiFactory.Rect("Configuracoes", root).Stretch().gameObject.AddComponent<SettingsScreen>();
            Settings.Build(Character.auraColor, null, () =>
            {
                pauseGroup.alpha = 1f;
                sound.GetComponentInChildren<Text>().text = SoundLabel();
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(_settingsButton.gameObject);
            });
            _settingsButton.onClick.AddListener(() =>
            {
                pauseGroup.alpha = 0f;
                Settings.Open();
            });

            foreach (Button button in new[] { ResumeButton, sound, _settingsButton, MenuButtonInPause })
                button.GetComponent<MenuButton>().Accent = aura;
            _pausePanel.SetActive(false);
        }
    }
}
