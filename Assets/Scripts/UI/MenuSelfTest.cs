using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AuraSurvivors.Audio;
using AuraSurvivors.Combat;
using AuraSurvivors.Game;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace AuraSurvivors.UI
{
    /// <summary>
    /// Teste do executável, ativado só por "-autoteste &lt;pasta&gt;": percorre o menu e o mapa
    /// com mouse e teclado simulados, captura telas e termina pelo botão SAIR.
    /// </summary>
    public sealed class MenuSelfTest : MonoBehaviour
    {
        private const int PlayIndex = 0;
        private const int SelectionIndex = 1;
        private const int SettingsIndex = 5;

        private static bool _started;

        private string _folder;
        private int _failures;
        private int _errors;
        private Mouse _mouse;
        private Keyboard _keyboard;

        private static string Folder()
        {
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-autoteste");
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }

        /// <summary>Cria o testador uma única vez; ele sobrevive à troca de cenas.</summary>
        public static void StartIfRequested(MainMenu menu)
        {
            if (_started || Folder() == null) return;
            _started = true;
            var tester = new GameObject("Autoteste").AddComponent<MenuSelfTest>();
            DontDestroyOnLoad(tester.gameObject);
            tester.Run(menu);
        }

        private void Run(MainMenu menu)
        {
            _folder = Folder();
            Directory.CreateDirectory(_folder);
            File.Delete(ReportPath);
            Application.logMessageReceived += CountErrors;
            Application.quitting += () => Log("o jogo encerrou");
            // O teste precisa funcionar mesmo com a janela sem foco.
            Application.runInBackground = true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            StartCoroutine(Script(menu));
        }

        private string ReportPath => Path.Combine(_folder, "relatorio.txt");

        private void Log(string line) => File.AppendAllText(ReportPath, line + Environment.NewLine);

        private void CountErrors(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception) return;
            _errors++;
            Log("ERRO: " + message);
        }

        private IEnumerator Script(MainMenu menu)
        {
            yield return new WaitForSecondsRealtime(2.5f);
            Log($"tela {Screen.width}x{Screen.height}, {1f / Time.smoothDeltaTime:0} fps no menu");
            yield return Capture("menu.png");
            Check(GameAudio.MusicPlaying == "musica_menu", "a música do menu toca");
            GameAudio.Muted = true; // o teste roda em silêncio

            // O teste mexe nas configurações; guarda as do jogador para devolver depois.
            string playerSettings = PlayerPrefs.GetString(GameSettings.Key, "");
            bool playerSound = GameAudio.Enabled;
            GameSettings.Reset();
            int playerMode = Difficulty.Index;
            Difficulty.Practice = true; // as partidas do teste não viram recorde

            // Mouse e teclado de verdade são ignorados para não atrapalhar o teste.
            foreach (InputDevice real in InputSystem.devices.Where(d => d is Mouse || d is Keyboard).ToArray())
                InputSystem.DisableDevice(real);
            _mouse = InputSystem.AddDevice<Mouse>("MouseDeTeste");
            _keyboard = InputSystem.AddDevice<Keyboard>("TecladoDeTeste");

            for (int i = 0; i < menu.Buttons.Count - 1; i++)
            {
                if (i == PlayIndex || i == SelectionIndex || i == SettingsIndex) continue;
                Button button = menu.Buttons[i];
                yield return Click(button);
                Check(menu.PanelOpen, "clique abre " + button.name);
                yield return Click(menu.BackButton);
                Check(!menu.PanelOpen, "clique em VOLTAR fecha " + button.name);
            }

            // O teste troca o personagem escolhido; guarda a escolha do jogador para devolver depois.
            string playerChoice = PlayerPrefs.GetString(CharacterSelectScreen.SaveKey, "");
            yield return TestSettings(menu);
            GameSettings.Current.endlessAura = true; // as formas são testadas em sequência, sem gastar a barra
            yield return TestSelection(menu);
            yield return TestMap(menu);

            menu = FindFirstObjectByType<MainMenu>();
            string playerMap = PlayerPrefs.GetString(MainMenu.MapKey, "");
            yield return TestSnowMap(menu);
            menu = FindFirstObjectByType<MainMenu>();
            if (playerMap.Length > 0) PlayerPrefs.SetString(MainMenu.MapKey, playerMap);
            PlayerPrefs.SetString(CharacterSelectScreen.SaveKey, playerChoice);
            if (playerSettings.Length > 0) PlayerPrefs.SetString(GameSettings.Key, playerSettings);
            else PlayerPrefs.DeleteKey(GameSettings.Key);
            GameAudio.Enabled = playerSound;
            Difficulty.Index = playerMode;
            PlayerPrefs.Save();
            Log($"resultado: {_failures} falha(s), {_errors} erro(s)");
            Log("clicando em SAIR");
            yield return Click(menu.Buttons[menu.Buttons.Count - 1]);

            // Só chega aqui se SAIR não funcionar.
            yield return new WaitForSecondsRealtime(3f);
            Log("FALHA: SAIR não encerrou o jogo");
            Application.Quit(1);
        }

        private IEnumerator TestSelection(MainMenu menu)
        {
            yield return Click(menu.Buttons[SelectionIndex]);
            CharacterSelectScreen screen = menu.Selection;
            Check(menu.SelectionOpen, "abre a seleção de personagem");
            Check(screen.Characters.Count == 4, "há 4 personagens");

            for (int c = 0; c < screen.CharacterButtons.Count; c++)
            {
                yield return Click(screen.CharacterButtons[c]);
                string id = screen.Current.id;
                Check(id == screen.Characters[c].id, "seleciona " + id);
                yield return new WaitForSecondsRealtime(0.8f);
                yield return Capture(id + "_parado.png");

                Transform hand = Find(screen.Preview.Model, "hand.R");
                Check(hand != null, id + " tem esqueleto");
                Vector3 rest = hand != null ? Local(screen, hand) : Vector3.zero;

                for (int a = 1; a < screen.AnimationButtons.Count; a++)
                {
                    string state = CharacterSelectScreen.Animations[a].state;
                    string action = CharacterSelectScreen.SoundFor(state);
                    int heard = action == null ? 0 : GameAudio.Count(id + "_" + action);
                    yield return Click(screen.AnimationButtons[a]);
                    if (action != null)
                        Check(GameAudio.Count(id + "_" + action) > heard, id + " tem som próprio para " + CharacterSelectScreen.Animations[a].label);
                    yield return new WaitForSecondsRealtime(state == "Transform" ? 1.1f : 0.15f);
                    Check(screen.Preview.IsPlaying(state), id + " toca " + state);

                    if (state == "Attack")
                    {
                        float moved = hand != null ? Vector3.Distance(rest, Local(screen, hand)) : 0f;
                        Check(moved > 0.15f, $"{id} move o braço no ataque ({moved:0.00} m)");
                    }
                    if (state == "Special" || state == "Transform") yield return Capture($"{id}_{state}.png");

                    yield return Click(screen.AnimationButtons[0]);
                    yield return new WaitForSecondsRealtime(0.25f);
                }

                yield return Click(screen.ChooseButton);
                Check(PlayerPrefs.GetString(CharacterSelectScreen.SaveKey) == id, "ESCOLHER guarda " + id);
            }

            // Os testes de mapa e combate seguem com o Vargo; o Bonk é testado no fim.
            yield return Click(screen.CharacterButtons[1]);
            yield return Click(screen.ChooseButton);

            yield return Click(screen.BackButton);
            Check(!menu.SelectionOpen, "VOLTAR fecha a seleção");
        }

        private IEnumerator TestMap(MainMenu menu)
        {
            string chosen = PlayerPrefs.GetString(CharacterSelectScreen.SaveKey);
            yield return Click(menu.Buttons[PlayIndex]);
            Check(menu.MapsOpen && menu.MapButtons.Count == 2, "JOGAR abre a escolha entre os 2 mapas");
            Check(menu.ModeButtons.Count == 3, "há 3 modos de jogo");
            for (int mode = 0; mode < menu.ModeButtons.Count; mode++)
            {
                yield return Click(menu.ModeButtons[mode]);
                Check(Difficulty.Index == mode, "escolhe o modo " + Difficulty.All[mode].Name);
                if (mode == 2) yield return Capture("escolha_dificil.png");
            }
            yield return Click(menu.ModeButtons[1]);
            yield return Capture("escolha_mapa.png");
            yield return Click(menu.MapBackButton);
            Check(!menu.MapsOpen, "VOLTAR fecha a escolha de mapa");
            yield return Click(menu.Buttons[PlayIndex]);
            yield return Click(menu.MapButtons[0]);
            yield return new WaitForSecondsRealtime(1f);
            Check(SceneManager.GetActiveScene().name == GameSession.FireMap, "JOGAR carrega o Vale da Brasa");

            var session = FindFirstObjectByType<GameSession>();
            if (session == null)
            {
                Check(false, "a partida existe");
                yield break;
            }
            session.Combat.Horde.SpawningEnabled = false; // os testes de movimento são sem inimigos
            PlayerController player = session.Player;
            Transform body = player.transform;
            Check(session.Character.id == chosen, "entra com o personagem escolhido (" + session.Character.id + ")");
            yield return Capture("mapa_abertura.png");

            yield return new WaitForSecondsRealtime(3.5f);
            Check(player.Grounded, "o personagem está apoiado no chão");
            Log($"      {1f / Time.smoothDeltaTime:0} fps no mapa");
            yield return Capture("mapa_panorama.png");

            // Correr
            Vector3 start = body.position;
            yield return Hold(Key.W, 1.0f, () => { });
            float run = Flat(body.position - start);
            Check(run > 4f, $"corre com o teclado ({run:0.0} m)");

            // De ré: recua sem virar
            yield return new WaitForSecondsRealtime(0.3f);
            start = body.position;
            Vector3 facing = body.forward;
            yield return Hold(Key.S, 1.0f, () => { });
            float back = -Vector3.Dot(body.position - start, facing);
            Check(back > 1.5f && Vector3.Angle(facing, body.forward) < 1f, $"anda de ré sem virar ({back:0.0} m)");

            // Virar: a câmera acompanha
            yield return Place(player, Vector3.zero);
            yield return Hold(Key.D, 0.6f, () => { });
            yield return new WaitForSecondsRealtime(0.8f);
            float turned = Mathf.DeltaAngle(0f, body.eulerAngles.y);
            float behind = CameraOffset(session, body);
            Check(turned > 60f && turned < 120f, $"D vira o personagem ({turned:0} graus)");
            Check(behind < 3f, $"a câmera gira junto ({behind:0.0} graus de diferença)");
            yield return Capture("mapa_virado_leste.png");
            start = body.position;
            yield return Hold(Key.W, 0.8f, () => { });
            Check(body.position.x - start.x > 2f, "depois de virar, W segue para o novo lado");

            // Correndo e virando ao mesmo tempo
            yield return Place(player, Vector3.zero);
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.W, Key.A));
            float worst = 0f;
            for (float time = 0f; time < 1.5f; time += Time.deltaTime)
            {
                if (time > 0.3f) worst = Mathf.Max(worst, CameraOffset(session, body));
                yield return null;
            }
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            Check(worst < 20f, $"a câmera acompanha a curva correndo (atraso máximo {worst:0} graus)");

            // Vistas para os outros lados, incluindo de costas para a borda
            yield return Place(player, new Vector3(0f, 0f, 98f), 180f);
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Capture("mapa_virado_sul.png");
            yield return Place(player, new Vector3(98f, 0f, 0f), 270f);
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Capture("mapa_virado_oeste.png");

            // Pular e cair pela gravidade
            float ground = body.position.y, peak = ground;
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.Space));
            for (float t = 0f; t < 1.2f; t += Time.deltaTime)
            {
                if (t > 0.05f) InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
                peak = Mathf.Max(peak, body.position.y);
                yield return null;
            }
            Check(peak - ground > 0.8f, $"pula ({peak - ground:0.00} m)");
            Check(player.Grounded && Mathf.Abs(body.position.y - ground) < 0.3f, "a gravidade traz de volta ao chão");

            // Tronco sólido
            Transform tree = FindObjectsByType<CapsuleCollider>(FindObjectsSortMode.None)
                .Where(c => c.name == "Obstaculo_Arvore").Select(c => c.transform)
                .OrderBy(t => t.position.magnitude).First();
            yield return Place(player, tree.position + new Vector3(0f, 0f, -3f));
            yield return Hold(Key.W, 1.0f, () => { });
            float gap = tree.position.z - body.position.z;
            Check(gap > 0.35f && gap < 1.6f, $"o tronco segura o personagem (parou a {gap:0.00} m do centro)");

            // Pedregulho solto
            Rigidbody boulder = FindObjectsByType<Rigidbody>(FindObjectsSortMode.None)
                .OrderBy(r => r.position.magnitude).First();
            boulder.linearVelocity = boulder.angularVelocity = Vector3.zero;
            yield return Place(player, boulder.position + new Vector3(0f, 0f, -2.2f));
            Log($"      pedregulho antes do empurrão: {boulder.linearVelocity.magnitude:0.0} m/s");
            Vector3 before = boulder.position;
            yield return Hold(Key.W, 0.9f, () => { });
            yield return new WaitForSecondsRealtime(0.6f);
            float pushed = Flat(boulder.position - before);
            Check(pushed > 0.5f, $"empurra o pedregulho ({pushed:0.0} m)");
            yield return Capture("mapa_pedregulho.png");

            // Limite da arena
            float bearing = ClearBearing();
            yield return Place(player, Quaternion.Euler(0f, bearing, 0f) * Vector3.forward * 97f, bearing);
            yield return Hold(Key.W, 2.0f, () => { });
            float reached = Flat(body.position);
            Check(reached < 106f && reached > 102f, $"o limite da arena segura (raio {reached:0.0} m)");
            Check(body.position.y > -5f, "não atravessa o chão");

            yield return TestRegions(session, player, run);
            yield return TestTransformation(session, player);

            // Visão tática
            yield return Place(player, new Vector3(0f, 0f, 0f));
            yield return Tap(Key.V);
            yield return new WaitForSecondsRealtime(1.2f);
            Check(session.Camera.Zoom > 0.5f, "V muda para a visão tática");
            yield return Capture("mapa_tatico.png");

            yield return TestCombat(session);
            session = FindFirstObjectByType<GameSession>();

            // Pausa e volta ao menu
            yield return Tap(Key.Escape);
            Check(session.Paused && Time.timeScale == 0f, "Esc pausa o jogo");
            yield return Capture("mapa_pausa.png");
            yield return Click(session.SettingsButtonInPause);
            Check(session.Settings.IsOpen && session.Paused, "a pausa abre as configurações");
            yield return Capture("pausa_config.png");
            yield return Tap(Key.Escape);
            Check(!session.Settings.IsOpen && session.Paused, "Esc fecha as configurações sem sair da pausa");
            yield return Click(session.MenuButtonInPause);
            yield return new WaitForSecondsRealtime(1f);
            Check(SceneManager.GetActiveScene().name == GameSession.MenuScene && Time.timeScale == 1f, "volta ao menu");
        }

        private IEnumerator TestSettings(MainMenu menu)
        {
            yield return Click(menu.Buttons[SettingsIndex]);
            SettingsScreen screen = menu.Settings;
            Check(menu.SettingsOpen, "abre as configurações");
            GameSettings.Data now() => GameSettings.Current;
            Selectable Row(string label) => screen.Rows.First(r => r.name == label || r.transform.parent.name == label);
            yield return new WaitForSecondsRealtime(0.4f);
            yield return Capture("config_video.png");

            yield return Click(Row("Vegetação"));
            Check(now().vegetation == 0, "clicar na linha troca a opção (vegetação)");
            EventSystem.current.SetSelectedGameObject(Row("Sombras").gameObject);
            yield return Tap(Key.LeftArrow);
            Check(now().shadows == 1, "as setas trocam a opção (sombras)");
            yield return Tap(Key.DownArrow);
            Check(EventSystem.current.currentSelectedGameObject == Row("Suavização de bordas").gameObject,
                "seta para baixo vai para a próxima linha");
            yield return Click(Row("Mostrar FPS"));
            Check(now().showFps, "liga o contador de FPS");

            yield return Click(screen.Tabs[1]);
            Check(screen.PageIndex == 1, "abre a aba de áudio");
            float music = GameAudio.MusicVolume;
            EventSystem.current.SetSelectedGameObject(Row("Música").gameObject);
            yield return Tap(Key.LeftArrow);
            yield return Tap(Key.LeftArrow);
            Check(Mathf.Abs(now().music - 0.9f) < 0.01f && GameAudio.MusicVolume < music,
                $"a barra baixa o volume da música ({now().music * 100f:0}%)");
            yield return Capture("config_audio.png");
            Check(PlayerPrefs.GetString(GameSettings.Key).Contains("\"showFps\":true"), "as opções ficam salvas");

            yield return Click(screen.Tabs[2]);
            yield return Capture("config_controles.png");
            yield return Click(screen.ResetButton);
            Check(now().music > 0.99f && now().vegetation == 2 && now().shadows == 2 && !now().showFps,
                "RESTAURAR PADRÃO volta tudo ao normal");
            yield return Click(screen.BackButton);
            Check(!menu.SettingsOpen, "VOLTAR fecha as configurações");

            yield return Click(menu.Buttons[SettingsIndex]);
            yield return Tap(Key.Escape);
            Check(!menu.SettingsOpen, "Esc fecha as configurações");
        }

        /// <summary>Visita cada lugar do mapa, atravessa o lago e confere a opção de vegetação.</summary>
        private IEnumerator TestRegions(GameSession session, PlayerController player, float run)
        {
            MapRegions map = FindFirstObjectByType<MapRegions>();
            Check(map != null && map.All.Length == 8, "o mapa tem 8 lugares com nome");
            int index = 0;
            foreach (MapRegions.Region region in map.All)
            {
                var center = new Vector3(region.center.x, 0f, region.center.y);
                Vector3 way = center.sqrMagnitude > 1f ? center.normalized : Vector3.forward;
                Vector3 spot = center.sqrMagnitude > 1f ? center - way * (region.radius * 0.85f) : Vector3.zero;
                yield return Place(player, spot, Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg);
                yield return new WaitForSecondsRealtime(0.8f);
                Check(session.Region == region.name, "o HUD anuncia " + region.name);
                Log($"      {1f / Time.smoothDeltaTime:0} fps em {region.name}");
                yield return Capture($"lugar{++index}.png");
            }

            WaterZone lake = FindFirstObjectByType<WaterZone>();
            yield return Place(player, lake.Center + new Vector3(-3f, 0f, 0f), 90f);
            Check(player.Wading, "o personagem entra na água");
            int splashes = lake.Splashes;
            Vector3 start = player.transform.position;
            yield return Hold(Key.W, 1.0f, () => { });
            float waded = Flat(player.transform.position - start);
            Check(waded > 2f && waded < run * 0.85f, $"na água anda mais devagar ({waded:0.0} m contra {run:0.0} m)");
            Check(lake.Splashes > splashes, "a água respinga");
            yield return Capture("lago.png");

            VegetationField field = FindFirstObjectByType<VegetationField>();
            int full = field.Shown;
            Check(full == field.Total && full > 5000, $"a vegetação carrega inteira ({full} peças)");
            GameSettings.Current.vegetation = 0;
            GameSettings.Commit();
            yield return null;
            Check(field.Shown < full * 0.8f, $"a opção de pouca vegetação reduz as plantas ({field.Shown})");
            GameSettings.Current.vegetation = 2;
            GameSettings.Commit();
        }

        /// <summary>Uma direção sem nada encostado na borda, para medir o limite da arena.</summary>
        private static float ClearBearing()
        {
            for (float bearing = 180f; bearing < 540f; bearing += 3f)
            {
                Vector3 way = Quaternion.Euler(0f, bearing, 0f) * Vector3.forward;
                bool clear = true;
                for (float r = 92f; r <= 106f && clear; r += 1f)
                {
                    Vector3 point = way * r;
                    point.y = 60f;
                    foreach (RaycastHit hit in Physics.SphereCastAll(point, 0.8f, Vector3.down, 120f, 1 << 0))
                        if (hit.collider.name != "Terreno") clear = false;
                }
                if (clear) return bearing;
            }
            return 180f;
        }

        private IEnumerator TestTransformation(GameSession session, PlayerController player)
        {
            PlayerTransformation power = session.Transformation;
            yield return Place(player, Vector3.zero);

            for (int form = 1; form <= power.LastForm; form++)
            {
                yield return Tap(Key.T);
                Check(power.Form == form && player.Busy, "T transforma em " + power.FormName);
                yield return new WaitForSecondsRealtime(1.1f);
                yield return Capture($"forma{form}.png");
                while (player.Busy) yield return null;
                if (form == power.LastForm) break;
                yield return Place(player, Vector3.zero);
                yield return Hold(Key.W, 0.8f, () => { });
                Check(power.CracksMade == 0, power.FormName + ": o chão não racha");
                yield return Place(player, Vector3.zero);
            }

            int burst = power.CracksMade;
            Check(burst > 0, $"a última forma racha o chão ao despertar ({burst})");
            yield return Hold(Key.W, 1.2f, () => { });
            int steps = power.CracksMade - burst;
            Check(steps >= 3, $"cada passo deixa uma rachadura ({steps})");
            Log($"      {1f / Time.smoothDeltaTime:0} fps com rachaduras");
            yield return new WaitForSecondsRealtime(0.3f);
            yield return Capture("mapa_rachaduras.png");

            // A última forma desperta o vulcão.
            yield return Place(player, Vector3.zero);
            yield return new WaitForSecondsRealtime(4.5f);
            Check(session.Eruption.Active && session.Eruption.Amount > 0.99f, "na última forma o vulcão entra em erupção");
            Check(session.Eruption.Impacts > 5, $"a lava cai no cenário ({session.Eruption.Impacts} impactos)");
            Check(GameAudio.AmbiencePlaying == "vulcao_furia", "o ronco da erupção toca");
            Log($"      {1f / Time.smoothDeltaTime:0} fps na erupção");
            yield return Capture("erupcao.png");

            yield return Tap(Key.T);
            Check(power.Form == 0, "T depois da última volta à forma base");
            yield return new WaitForSecondsRealtime(3f);
            Check(!session.Eruption.Active && session.Eruption.Amount < 0.01f && GameAudio.AmbiencePlaying == "ambiente",
                "na forma base o vale se acalma");
            int total = power.CracksMade;
            yield return Hold(Key.S, 0.8f, () => { });
            Check(power.CracksMade == total, "na forma base o chão não racha");
            for (int i = 0; i < power.LastForm; i++)
            {
                yield return Tap(Key.T);
                while (player.Busy) yield return null;
            }
            yield return Hold(Key.W, 0.8f, () => { });
        }

        /// <summary>Deixa o combate correr, escolhendo a primeira melhoria quando aparecer.</summary>
        private IEnumerator Fight(GameSession session, float seconds)
        {
            for (float time = 0f; time < seconds; time += Time.unscaledDeltaTime)
            {
                if (session.CombatHud.ChoosingUpgrade) yield return Tap(Key.Digit1);
                else yield return null;
            }
        }

        private static void Surround(GameSession session, string type, int count, float near, float far)
        {
            EnemyHorde horde = session.Combat.Horde;
            for (int i = 0; i < count; i++)
            {
                float angle = i * 2.399f;
                float distance = Mathf.Lerp(near, far, (i % 17) / 16f);
                horde.Spawn(horde.Type(type), session.Player.transform.position +
                    new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * distance);
            }
        }

        private IEnumerator LevelUp(GameSession session, string picture)
        {
            CombatDirector combat = session.Combat;
            combat.Gain(600);
            yield return new WaitForSecondsRealtime(0.3f);
            Check(session.CombatHud.ChoosingUpgrade && Time.timeScale == 0f, "subir de nível pausa e mostra as melhorias");
            if (picture != null) yield return Capture(picture);
            yield return Click(session.CombatHud.Cards[0]);
            int picks = 1;
            while (session.CombatHud.ChoosingUpgrade || combat.PendingChoices > 0)
            {
                yield return Tap(Key.Digit1);
                if (++picks > 40) break;
            }
            Check(Time.timeScale == 1f && combat.PendingChoices == 0, $"escolhe {picks} melhorias e o jogo volta");
            Check(combat.Weapon(1) != null && combat.Weapon(2) != null, "os três golpes ficam liberados");
        }

        private IEnumerator TestAttacks(GameSession session, string picture)
        {
            CombatDirector combat = session.Combat;
            session.Player.Teleport(new Vector3(0f, 1f, 0f));
            combat.Hero.Grow(20000f); // para aguentar a multidão enquanto mede

            // Foto da orbe no ar, contra poucos alvos distantes.
            combat.Horde.Clear();
            Surround(session, "Golem", 5, 11f, 13f);
            for (float time = 0f; time < 4f && combat.Orbs.Active == 0; time += Time.unscaledDeltaTime) yield return null;
            yield return new WaitForSecondsRealtime(0.3f);
            yield return Capture("orbe_" + session.Character.id + ".png");
            combat.Horde.Clear();
            Surround(session, "Cinzento", 180, 5f, 22f);
            Surround(session, "Rastejante", 34, 6f, 20f);
            Surround(session, "Golem", 6, 9f, 16f);
            yield return Fight(session, 1.2f);
            int frames = Time.frameCount;
            float start = Time.realtimeSinceStartup;
            yield return Fight(session, 1.0f);
            Log($"      {(Time.frameCount - frames) / (Time.realtimeSinceStartup - start):0} fps com {combat.Horde.AliveCount} inimigos");
            yield return Capture(picture);
            // Correndo em círculo: o rastro elétrico só existe em movimento.
            for (float time = 0f; time < 5f; time += Time.unscaledDeltaTime)
            {
                if (session.CombatHud.ChoosingUpgrade) yield return Tap(Key.Digit1);
                else
                {
                    InputSystem.QueueStateEvent(_keyboard, new KeyboardState(Key.W, Key.A));
                    yield return null;
                }
            }
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            for (int slot = 0; slot < 3; slot++)
                Check(combat.Weapon(slot).Uses > 0,
                    $"{session.Character.abilities[slot].name} atacou ({combat.Weapon(slot).Uses} vezes)");
            Check(combat.Orbs.Exploded > 0, $"as orbes voam e estouram ({combat.Orbs.Exploded})");
        }

        /// <summary>Sem a aura infinita, a barra se gasta, derruba a forma ao acabar e impede despertar vazia.</summary>
        private IEnumerator TestAura(GameSession session)
        {
            PlayerTransformation power = session.Transformation;
            session.Combat.Horde.Clear();
            yield return Fight(session, 0.5f);
            for (int i = 0; i <= power.LastForm && power.Form != 0; i++)
            {
                yield return Tap(Key.T);
                while (session.Player.Busy) yield return null;
            }
            GameSettings.Current.endlessAura = false;
            power.Charge(1f);
            yield return Tap(Key.T);
            while (session.Player.Busy) yield return null;
            float full = power.Aura;
            yield return new WaitForSecondsRealtime(2f);
            Check(power.Form == 1 && power.Aura < full - 0.02f, $"transformado, a aura se gasta ({full:0.00} para {power.Aura:0.00})");
            for (float time = 0f; time < 12f && power.Form > 0; time += Time.unscaledDeltaTime)
            {
                if (session.CombatHud.ChoosingUpgrade) yield return Tap(Key.Digit1);
                else { Time.timeScale = 12f; yield return null; }
            }
            Time.timeScale = 1f;
            Check(power.Form == 0, "sem aura, volta à forma base");
            yield return Tap(Key.T);
            Check(power.Form == 0, "com a barra vazia o T não transforma");
            power.Charge(1f);
            yield return Tap(Key.T);
            Check(power.Form == 1, "com a barra cheia transforma de novo");
            while (session.Player.Busy) yield return null;
            GameSettings.Current.endlessAura = true;
        }

        /// <summary>O chefe do mapa aparece, ataca, apanha e deixa a recompensa.</summary>
        private IEnumerator TestBoss(GameSession session, string picture)
        {
            CombatDirector combat = session.Combat;
            combat.Horde.Clear();
            yield return Place(session.Player, Vector3.zero);
            combat.Horde.SummonBoss();
            Enemy boss = combat.Horde.Boss;
            Check(boss != null && boss.Type.Boss, "o chefe aparece: " + (boss != null ? boss.Type.title : "nenhum"));
            if (boss == null) yield break;
            int attacks = combat.Horde.Attacks.Fired + combat.Horde.Attacks.Bursts;
            yield return Fight(session, 5f);
            yield return Capture(picture);
            yield return Fight(session, 4f);
            Check(combat.Horde.Attacks.Fired + combat.Horde.Attacks.Bursts > attacks, "o chefe ataca");
            Check(boss.Health < boss.MaxHealth, "os golpes ferem o chefe");
            if (boss.Alive) combat.Horde.Hit(boss, 1e8f, Vector3.zero);
            yield return Fight(session, 1.5f);
            Check(combat.Horde.BossesDefeated > 0 && combat.Horde.Boss == null, "o chefe cai");
            combat.Horde.Clear();
            while (session.CombatHud.ChoosingUpgrade || combat.PendingChoices > 0) yield return Tap(Key.Digit1);
        }

        private IEnumerator TestCombat(GameSession session)
        {
            CombatDirector combat = session.Combat;
            session.Player.Teleport(new Vector3(0f, 1f, 0f));
            yield return new WaitForSecondsRealtime(0.5f);
            Check(GameAudio.MusicPlaying == "musica_batalha", "a música de batalha toca");
            foreach (string action in new[] { "passo", "pulo", "queda", "transformar", "destransformar" })
                Check(GameAudio.Count(session.Character.id + "_" + action) > 0, "no jogo toca o som de " + action);
            Check(GameAudio.Count("rachar1") + GameAudio.Count("rachar2") +
                GameAudio.Count("rachar3") > 0, "as rachaduras têm som");

            Surround(session, "Cinzento", 8, 6f, 8f);
            yield return Fight(session, 1.0f);
            yield return Capture("inimigos.png");
            yield return Fight(session, 5f);
            Check(combat.Horde.Kills > 0, $"o primeiro golpe abate inimigos ({combat.Horde.Kills})");
            Check(combat.Experience > 0 || combat.Level > 1, "os cristais dão experiência");

            float health = combat.Hero.Health;
            Surround(session, "Golem", 1, 1.5f, 1.5f);
            yield return Fight(session, 2.5f);
            Check(combat.Hero.Health < health, $"inimigo encostado causa dano ({health - combat.Hero.Health:0})");

            yield return LevelUp(session, "melhorias.png");
            yield return TestAttacks(session, "combate.png");
            yield return TestAura(session);
            yield return TestBoss(session, "chefe_fogo.png");

            combat.Horde.Clear();
            for (int i = 0; i < 20 && !combat.Hero.Dead; i++)
            {
                combat.Hero.Take(1e7f);
                yield return new WaitForSecondsRealtime(0.4f);
            }
            yield return new WaitForSecondsRealtime(1.8f);
            Check(session.CombatHud.GameOver && Time.timeScale == 0f, "sem vida aparece a derrota");
            foreach (string action in new[] { "ataque", "orbe", "estouro", "especial", "dano", "morte", "couraca", "escolher" })
                Check(GameAudio.Count("Vargo_" + action) > 0, "Vargo emite o som de " + action);
            yield return Capture("derrota.png");

            PlayerPrefs.SetString(CharacterSelectScreen.SaveKey, "Kael");
            yield return Click(session.CombatHud.RetryButton);
            yield return new WaitForSecondsRealtime(1f);
            session = FindFirstObjectByType<GameSession>();
            Check(session != null && session.Character.id == "Kael" && session.Combat.Horde.Kills == 0 &&
                  !session.Combat.Hero.Dead && Time.timeScale == 1f, "TENTAR DE NOVO recomeça a partida");
            session.Combat.Horde.SpawningEnabled = false;
            yield return new WaitForSecondsRealtime(1f);
            yield return LevelUp(session, null);
            yield return TestAttacks(session, "combate_kael.png");

            foreach (string action in new[] { "ataque", "orbe", "estouro", "especial", "rastro" })
                Check(GameAudio.Count("Kael_" + action) > 0, "Kael emite o som de " + action);
            yield return Tap(Key.T);
            yield return new WaitForSecondsRealtime(0.3f);
            Check(GameAudio.AuraPlaying, "a forma despertada zumbe");

            // As ondas normais aparecem sozinhas.
            session.Combat.Horde.Clear();
            session.Combat.Horde.SpawningEnabled = true;
            yield return Fight(session, 6f);
            Check(session.Combat.Horde.AliveCount + session.Combat.Horde.Kills > 0, "as ondas criam inimigos");
            session.Combat.Horde.SpawningEnabled = false;

            yield return TestBonk(session);
            yield return TestIris();
        }

        /// <summary>O Vale das Neves: entra pelo menu, visita cada lugar, luta e volta ao menu.</summary>
        private IEnumerator TestSnowMap(MainMenu menu)
        {
            PlayerPrefs.SetString(CharacterSelectScreen.SaveKey, "Iris");
            yield return Click(menu.Buttons[PlayIndex]);
            yield return Click(menu.MapButtons[1]);
            yield return new WaitForSecondsRealtime(1.5f);
            Check(SceneManager.GetActiveScene().name == GameSession.SnowMap, "o segundo mapa carrega o Vale das Neves");
            var session = FindFirstObjectByType<GameSession>();
            if (session == null)
            {
                Check(false, "a partida no Vale das Neves existe");
                yield break;
            }
            session.Combat.Horde.SpawningEnabled = false;
            Check(session.MapName == "VALE DAS NEVES", "o HUD mostra o nome do Vale das Neves");
            Check(session.Eruption == null, "o Vale das Neves não tem vulcão");
            yield return new WaitForSecondsRealtime(2f);
            yield return Capture("neve_abertura.png");
            Log($"{1f / Time.smoothDeltaTime:0} fps no Vale das Neves");

            var regions = FindFirstObjectByType<MapRegions>();
            int index = 0;
            foreach (MapRegions.Region region in regions.All)
            {
                Vector3 at = new Vector3(region.center.x, 0f, region.center.y);
                Vector3 toward = -at.normalized;
                if (at.sqrMagnitude < 1f) toward = Vector3.forward;
                // Fica na beira do lugar, olhando para o meio dele.
                Vector3 stand = at - toward * (region.radius * 0.55f);
                float yaw = Mathf.Atan2(toward.x, toward.z) * Mathf.Rad2Deg;
                if (at.sqrMagnitude < 1f) { stand = new Vector3(0f, 0f, -8f); yaw = 0f; }
                yield return Place(session.Player, stand, yaw);
                yield return new WaitForSecondsRealtime(1.2f);
                Check(session.Region == region.name, $"o HUD anuncia {region.name} (\"{session.Region}\")");
                yield return Capture($"neve_lugar{++index}.png");
            }

            // Pegadas: anda na neve e depois olha para trás, para o rastro.
            int printsBefore = SnowTrails.Stamped;
            Vector3 walkFrom = OpenSnow();
            Log($"pegadas: caminhada sai de {walkFrom}");
            yield return Place(session.Player, walkFrom, 0f);
            yield return new WaitForSecondsRealtime(0.4f);
            yield return Hold(Key.W, 2.2f, () => { });
            yield return new WaitForSecondsRealtime(0.3f);
            Vector3 walkedTo = session.Player.transform.position;
            Check(SnowTrails.Stamped - printsBefore >= 4, $"a personagem deixa pegadas na neve ({SnowTrails.Stamped - printsBefore})");
            var trails = FindFirstObjectByType<SnowTrails>();
            Log(trails != null ? $"pegadas: {trails.Describe()} | jogador em {walkedTo}" : "pegadas: componente não achado");
            // Ao lado do começo do rastro, olhando ao longo dele (de trás o corpo dela tapa as pegadas).
            yield return Place(session.Player, walkFrom + Vector3.right * 1.6f - Vector3.forward * 2.5f, -6f);
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Capture("neve_pegadas.png");

            yield return Place(session.Player, new Vector3(0f, 0f, 0f));
            session.Combat.Horde.SpawningEnabled = true;
            yield return Fight(session, 6f);
            yield return Capture("neve_combate.png");
            foreach (string type in new[] { "Gelido", "RastejanteGelido", "Espreitador", "Bruto", "DemonioDeGelo" })
                Check(session.Combat.Horde.Type(type) != null, "o Vale das Neves tem " + type);
            session.Combat.Hero.Grow(20000f);
            yield return TestBoss(session, "chefe_neve.png");
            for (int form = 1; form <= session.Transformation.LastForm; form++)
            {
                yield return Tap(Key.T);
                yield return new WaitForSecondsRealtime(1.1f);
                while (session.Player.Busy) yield return null;
            }
            yield return Fight(session, 3f);
            yield return Capture("neve_ultima_forma.png");

            yield return Tap(Key.Escape);
            yield return Click(session.MenuButtonInPause);
            yield return new WaitForSecondsRealtime(1f);
            Check(SceneManager.GetActiveScene().name == GameSession.MenuScene, "do Vale das Neves volta ao menu");
        }

        private IEnumerator TestIris()
        {
            GameSession session = FindFirstObjectByType<GameSession>();
            CombatDirector combat = session.Combat;
            for (int i = 0; i < 20 && !combat.Hero.Dead; i++)
            {
                combat.Hero.Take(1e7f);
                yield return new WaitForSecondsRealtime(0.4f);
            }
            yield return new WaitForSecondsRealtime(1.8f);
            PlayerPrefs.SetString(CharacterSelectScreen.SaveKey, "Iris");
            yield return Click(session.CombatHud.RetryButton);
            yield return new WaitForSecondsRealtime(1f);
            session = FindFirstObjectByType<GameSession>();
            Check(session != null && session.Character.id == "Iris", "a partida começa com a Iris");
            session.Combat.Horde.SpawningEnabled = false;
            yield return new WaitForSecondsRealtime(2.5f);
            yield return Capture("iris_mapa.png");
            yield return Hold(Key.W, 0.6f, () => { });
            yield return Capture("iris_correndo.png");

            yield return LevelUp(session, "iris_melhorias.png");
            yield return TestAttacks(session, "combate_iris.png");
            foreach (string action in new[] { "ataque", "orbe", "estouro", "especial", "pancada", "nevasca" })
                Check(GameAudio.Count("Iris_" + action) > 0, "Iris emite o som de " + action);

            session.Combat.Horde.Clear();
            for (int form = 1; form <= session.Transformation.LastForm; form++)
            {
                yield return Tap(Key.T);
                yield return new WaitForSecondsRealtime(1.1f);
                yield return Capture($"iris_forma{form}.png");
                while (session.Player.Busy) yield return null;
            }
            CheckGolden(session, "Iris");
        }

        private IEnumerator TestBonk(GameSession session)
        {
            CombatDirector combat = session.Combat;
            for (int i = 0; i < 20 && !combat.Hero.Dead; i++)
            {
                combat.Hero.Take(1e7f);
                yield return new WaitForSecondsRealtime(0.4f);
            }
            yield return new WaitForSecondsRealtime(1.8f);
            PlayerPrefs.SetString(CharacterSelectScreen.SaveKey, "Bonk");
            yield return Click(session.CombatHud.RetryButton);
            yield return new WaitForSecondsRealtime(1f);
            session = FindFirstObjectByType<GameSession>();
            Check(session != null && session.Character.id == "Bonk", "a partida começa com o Bonk");
            session.Combat.Horde.SpawningEnabled = false;
            yield return new WaitForSecondsRealtime(2.5f);
            yield return Capture("bonk_mapa.png");
            // Andando de ré a câmera continua atrás; virando para o lado dá para ver o perfil no jogo.
            yield return Hold(Key.W, 0.6f, () => { });
            yield return Capture("bonk_correndo.png");

            yield return LevelUp(session, "bonk_melhorias.png");
            yield return TestAttacks(session, "combate_bonk.png");
            foreach (string action in new[] { "ataque", "orbe", "estouro", "especial", "bastao", "faisca" })
                Check(GameAudio.Count("Bonk_" + action) > 0, "Bonk emite o som de " + action);

            // Onda Celeste: fotografa a carga e o feixe, e confere que o feixe acerta.
            var wave = session.Combat.Weapon(2) as SkyWave;
            Check(wave != null, "o especial do Bonk é a Onda Celeste");
            if (wave != null)
            {
                session.Combat.Horde.Clear();
                // Inimigos só à frente: o feixe sai para longe da câmera.
                Transform bonk = session.Player.transform;
                for (int i = 0; i < 14; i++)
                    session.Combat.Horde.Spawn(session.Combat.Horde.Type("Cinzento"),
                        bonk.position + bonk.forward * (7f + i * 0.6f) + bonk.right * ((i % 5) - 2f) * 0.9f);
                for (float time = 0f; time < 10f && !wave.Charging; time += Time.unscaledDeltaTime) yield return null;
                Check(wave.Charging, "o Bonk carrega a Onda Celeste");
                yield return new WaitForSecondsRealtime(0.75f);
                yield return Capture("bonk_onda_carga.png");
                for (float time = 0f; time < 4f && !wave.Firing; time += Time.unscaledDeltaTime) yield return null;
                yield return new WaitForSecondsRealtime(0.35f);
                yield return Capture("bonk_onda.png");
                for (float time = 0f; time < 3f && wave.Firing; time += Time.unscaledDeltaTime) yield return null;
                Check(wave.Struck > 0, $"a Onda Celeste acerta os inimigos ({wave.Struck} golpes)");
            }

            session.Combat.Horde.Clear();
            for (int form = 1; form <= session.Transformation.LastForm; form++)
            {
                yield return Tap(Key.T);
                yield return new WaitForSecondsRealtime(1.1f);
                yield return Capture($"bonk_forma{form}.png");
                while (session.Player.Busy) yield return null;
            }
            CheckGolden(session, "Bonk");
        }

        /// <summary>Bonk e Iris transformados: cabelo dourado, raios em volta e aura de chamas.</summary>
        private void CheckGolden(GameSession session, string who)
        {
            SuperForm super = session.Transformation.Super;
            Check(super != null, who + " tem a forma dourada");
            if (super == null) return;
            Check(super.HairParts > 0, $"{who}: acha o cabelo ({super.HairParts} parte(s))");
            Check(super.HairAmount > 0.95f, $"{who}: cabelo dourado na última forma ({super.HairAmount:0.00})");
            Check(super.ArcsShown > 3, $"{who}: raios saindo em volta ({super.ArcsShown})");
        }

        private static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        /// <summary>Ângulo entre a direção da câmera e a do personagem.</summary>
        private static float CameraOffset(GameSession session, Transform body) =>
            Mathf.Abs(Mathf.DeltaAngle(session.Camera.transform.eulerAngles.y, body.eulerAngles.y));

        /// <summary>Um trecho de neve aberto (nada num corredor de 4 x 16 m para o norte), fora do lago.</summary>
        private static Vector3 OpenSnow()
        {
            for (float radius = 40f; radius <= 90f; radius += 6f)
                for (float angle = 0f; angle < 360f; angle += 15f)
                {
                    Vector3 at = Quaternion.Euler(0f, angle, 0f) * Vector3.forward * radius;
                    bool clear = true;
                    for (float z = -3f; z <= 19f && clear; z += 2f)
                    {
                        Vector3 probe = at + Vector3.forward * z;
                        if (!Physics.Raycast(probe + Vector3.up * 60f, Vector3.down, out RaycastHit hit, 120f, ~(1 << 2),
                                QueryTriggerInteraction.Ignore) || hit.collider.name != "Terreno" || hit.point.y < 0.3f)
                            clear = false;
                        else
                            foreach (Collider near in Physics.OverlapSphere(hit.point + Vector3.up * 1.5f, 3f, ~(1 << 2),
                                         QueryTriggerInteraction.Ignore))
                                if (near.name != "Terreno") { clear = false; break; }
                    }
                    if (clear) return at;
                }
            return new Vector3(42f, 0f, -28f);
        }

        /// <summary>Coloca o jogador sobre o terreno no ponto pedido e espera assentar.</summary>
        private IEnumerator Place(PlayerController player, Vector3 position, float yaw = 0f)
        {
            foreach (RaycastHit hit in Physics.RaycastAll(new Vector3(position.x, 60f, position.z), Vector3.down, 120f))
                if (hit.collider.name == "Terreno") position.y = hit.point.y + 0.1f;
            player.Teleport(position, yaw);
            yield return new WaitForSecondsRealtime(0.5f);
        }

        private IEnumerator Hold(Key key, float seconds, Action each)
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(key));
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                each();
                yield return null;
            }
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return null;
        }

        private IEnumerator Tap(Key key)
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(key));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            yield return new WaitForSecondsRealtime(0.2f);
        }

        /// <summary>Posição da peça em relação ao personagem, sem o giro da plataforma.</summary>
        private static Vector3 Local(CharacterSelectScreen screen, Transform part) =>
            screen.Preview.Model.InverseTransformPoint(part.position);

        private static Transform Find(Transform root, string name) =>
            root.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == name);

        private IEnumerator Click(Selectable button)
        {
            var rect = (RectTransform)button.transform;
            Vector2 point = rect.TransformPoint(rect.rect.center);

            var pointer = new PointerEventData(EventSystem.current) { position = point };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            bool reachable = hits.Count > 0 && hits[0].gameObject == button.gameObject;
            if (!reachable) Check(false, button.name + " está clicável");

            InputSystem.QueueStateEvent(_mouse, new MouseState { position = point });
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = point }.WithButton(MouseButton.Left));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = point });
            yield return new WaitForSecondsRealtime(0.15f);
        }

        private void Check(bool ok, string what)
        {
            if (!ok) _failures++;
            Log((ok ? "OK    " : "FALHA ") + what);
        }

        private IEnumerator Capture(string name)
        {
            string path = Path.Combine(_folder, name);
            File.Delete(path);
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(path);
            yield return null;
            yield return null;
        }
    }
}
