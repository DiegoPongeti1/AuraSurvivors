using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AuraSurvivors.Audio;
using AuraSurvivors.Combat;
using AuraSurvivors.Game;
using AuraSurvivors.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace AuraSurvivors.EditorTools
{
    /// <summary>
    /// Roda o jogo dentro do Editor em modo batch, sem abrir janela: tira fotos ("fotos") ou joga
    /// partidas com um robô para medir o equilíbrio ("equilibrio").
    /// Uso: Unity -batchmode -projectPath . -executeMethod AuraSurvivors.EditorTools.Vistoria.Run
    ///      -vistoria fotos|equilibrio -pasta C:/saida [-filtro texto]
    /// </summary>
    public static class Vistoria
    {
        private const string Active = "vistoria_ativa";
        private const int Width = 1600, Height = 900;

        private static readonly Stack<IEnumerator> Steps = new Stack<IEnumerator>();
        private static int _lastFrame = -1;
        private static RenderTexture _screen, _uiScreen;
        private static Camera _uiCamera;

        private static string Argument(string name, string fallback = "")
        {
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, name);
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : fallback;
        }

        private static string Folder => Argument("-pasta", "Logs/vistoria");
        private static string Filter => Argument("-filtro");

        public static void Run()
        {
            Directory.CreateDirectory(Folder);
            SessionState.SetBool(Active, true);
            // Só nesta sessão do Editor: garante que as três cenas possam ser carregadas.
            EditorBuildSettings.scenes = new[] { ProjectSetup.ScenePath, MapBuilder.ScenePath, NatalMapBuilder.ScenePath }
                .Select(path => new EditorBuildSettingsScene(path, true)).ToArray();
            EditorSceneManager.OpenScene(ProjectSetup.ScenePath);
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        private static void Hook()
        {
            if (!SessionState.GetBool(Active, false)) return;
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.EnteredPlayMode) return;
                Difficulty.Practice = true;
                SessionState.SetBool(Active, false);
                string mode = Argument("-vistoria");
                Steps.Push(mode == "equilibrio" ? Balance() : mode == "cartoes" ? Postcards() : Photos());
                EditorApplication.update += Tick;
            };
        }

        private static void Tick()
        {
            if (Time.frameCount == _lastFrame) return;
            _lastFrame = Time.frameCount;
            try
            {
                while (Steps.Count > 0)
                {
                    IEnumerator top = Steps.Peek();
                    if (!top.MoveNext()) { Steps.Pop(); continue; }
                    if (top.Current is IEnumerator inner) { Steps.Push(inner); continue; }
                    return;
                }
                Debug.Log("VISTORIA concluida");
                EditorApplication.Exit(0);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Debug.Log("VISTORIA falhou");
                EditorApplication.Exit(3);
            }
        }

        private static IEnumerator Frames(int count)
        {
            for (int i = 0; i < count; i++) yield return null;
        }

        /// <summary>Espera em tempo de jogo; com o jogo parado conta quadros.</summary>
        private static IEnumerator Seconds(float seconds) => Frames(Mathf.CeilToInt(seconds * Time.captureFramerate));

        private static IEnumerator Load(string scene)
        {
            Time.timeScale = 1f;
            SceneManager.LoadScene(scene);
            yield return Frames(4);
        }

        // ------------------------------------------------------------ fotos

        // A interface é filmada à parte, sobre preto e sobre branco: a diferença dá a transparência exata.
        private static IEnumerator Shot(string name)
        {
            if (_screen == null) _screen = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            if (_uiScreen == null) _uiScreen = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            Camera camera = Camera.main;
            camera.targetTexture = _screen;
            if (_uiCamera == null)
            {
                _uiCamera = new GameObject("CameraDaInterface").AddComponent<Camera>();
                _uiCamera.transform.position = new Vector3(0f, -5000f, 0f);
                _uiCamera.farClipPlane = 50f;
                _uiCamera.orthographic = true;
                _uiCamera.clearFlags = CameraClearFlags.SolidColor;
                _uiCamera.targetTexture = _uiScreen;
            }
            _uiCamera.enabled = true;
            foreach (Canvas canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (!canvas.isRootCanvas || canvas.worldCamera == _uiCamera) continue;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = _uiCamera;
                canvas.planeDistance = 10f;
            }
            _uiCamera.backgroundColor = Color.black;
            yield return Frames(3);
            Color[] world = Read(_screen), black = Read(_uiScreen);
            _uiCamera.backgroundColor = Color.white;
            float scale = Time.timeScale;
            Time.timeScale = 0f; // o mesmo instante nas duas passadas
            yield return Frames(2);
            Time.timeScale = scale;
            Color[] white = Read(_uiScreen);
            _uiCamera.enabled = false;

            var picture = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            for (int i = 0; i < world.Length; i++)
            {
                float left = Mathf.Clamp01(white[i].g - black[i].g);
                world[i] = world[i] * left + black[i];
            }
            picture.SetPixels(world);
            picture.Apply();
            File.WriteAllBytes(Path.Combine(Folder, name + ".jpg"), picture.EncodeToJPG(88));
            Object.Destroy(picture);
            Debug.Log("VISTORIA foto " + name);
        }

        private static Color[] Read(RenderTexture source)
        {
            RenderTexture.active = source;
            var copy = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            copy.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            copy.Apply();
            RenderTexture.active = null;
            Color[] pixels = copy.GetPixels();
            Object.Destroy(copy);
            return pixels;
        }

        private static GameSession Session => Object.FindFirstObjectByType<GameSession>();

        private static void Surround(string type, int count, float near, float far)
        {
            EnemyHorde horde = Session.Combat.Horde;
            if (horde.Type(type) == null) return;
            for (int i = 0; i < count; i++)
            {
                float angle = i * 2.399f, distance = Mathf.Lerp(near, far, (i % 17) / 16f);
                horde.Spawn(horde.Type(type), Session.Player.transform.position +
                    new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * distance);
            }
        }

        /// <summary>Os inimigos de cada mapa, do mais comum ao mais raro (sem o chefe).</summary>
        private static string[] Roster(string map) => map == GameSession.FireMap
            ? new[] { "Cinzento", "Rastejante", "Cuspidor", "Golem" }
            : new[] { "Gelido", "RastejanteGelido", "Espreitador", "Bruto" };

        private static IEnumerator Photos()
        {
            Time.captureFramerate = 60;
            GameAudio.Muted = true;
            yield return Seconds(2f);
            var menu = Object.FindFirstObjectByType<MainMenu>();
            if (Wants("menu")) yield return Shot("menu");
            if (Wants("telas"))
            {
                menu.Buttons[0].onClick.Invoke();
                yield return Seconds(0.5f);
                yield return Shot("telas_mapas");
                menu.CloseMaps();
                menu.Buttons[1].onClick.Invoke();
                yield return Seconds(0.8f);
                yield return Shot("telas_selecao");
                menu.Selection.BackButton.onClick.Invoke();
                menu.Buttons[5].onClick.Invoke();
                yield return Seconds(0.5f);
                yield return Shot("telas_config");
                menu.Settings.Close();
            }
            foreach (string map in new[] { GameSession.FireMap, GameSession.SnowMap })
                foreach (string who in new[] { "Kael", "Vargo", "Bonk", "Iris" })
                {
                    string label = (map == GameSession.FireMap ? "fogo_" : "neve_") + who;
                    if (!Wants(label)) continue;
                    PlayerPrefs.SetString(CharacterSelectScreen.SaveKey, who);
                    yield return Load(map);
                    Session.Combat.Horde.SpawningEnabled = false;
                    yield return Seconds(3.8f);
                    yield return Shot(label + "_1mapa");
                    Session.Combat.Gain(120);
                    // As cartas entram em tempo real: espera terminarem, senão a foto sai dupla.
                    for (float end = Time.realtimeSinceStartup + 1f; Time.realtimeSinceStartup < end;) yield return null;
                    yield return Shot(label + "_2cartas");
                    while (Session.CombatHud.ChoosingUpgrade || Session.Combat.PendingChoices > 0)
                    {
                        if (Session.CombatHud.ChoosingUpgrade) Session.CombatHud.Cards[0].onClick.Invoke();
                        yield return Frames(3);
                    }
                    string[] types = Roster(map);
                    Surround(types[0], 60, 6f, 20f);
                    Surround(types[1], 12, 6f, 20f);
                    Surround(types[2], 5, 9f, 13f);
                    Surround(types[3], 4, 7f, 14f);
                    yield return Seconds(1.9f);
                    yield return Shot(label + "_3combate");
                    Session.Combat.Horde.Clear();
                    Session.Combat.Hero.Grow(5000f);
                    Session.Combat.Horde.SummonBoss();
                    yield return Seconds(4.2f);
                    yield return Shot(label + "_4chefe");
                    Session.Transformation.Charge(1f);
                    Session.Transformation.Advance();
                    yield return Seconds(4f);
                    yield return Shot(label + "_5forma");
                    if (!Wants("derrota")) continue;
                    while (!Session.Combat.Hero.Dead)
                    {
                        Session.Combat.Hero.Take(1e7f);
                        yield return Seconds(0.5f);
                    }
                    yield return Seconds(1.6f);
                    yield return Shot(label + "_6derrota");
                }
        }

        /// <summary>As fotos dos mapas usadas na tela de escolha, sem personagem nem interface.</summary>
        private static IEnumerator Postcards()
        {
            const string folder = "Assets/Textures/Resources/Mapas";
            Directory.CreateDirectory(folder);
            Time.captureFramerate = 60;
            GameAudio.Muted = true;
            foreach ((string map, Vector3 from, Vector3 at) in new[]
                     {
                         (GameSession.FireMap, new Vector3(-9f, 9f, -26f), new Vector3(3f, 9.5f, 20f)),
                         (GameSession.SnowMap, new Vector3(-13f, 9f, -30f), new Vector3(3f, 4.5f, 20f))
                     })
            {
                yield return Load(map);
                Session.Combat.Horde.SpawningEnabled = false;
                yield return Seconds(2f);
                Session.Player.transform.GetChild(0).gameObject.SetActive(false);
                Camera camera = Camera.main;
                camera.GetComponent<FollowCamera>().enabled = false;
                Shader.SetGlobalVector("_SeeThroughTarget", Vector4.zero);
                camera.transform.position = from;
                camera.transform.LookAt(at);
                var screen = new RenderTexture(1140, 570, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
                camera.targetTexture = screen;
                yield return Frames(4);
                RenderTexture.active = screen;
                var picture = new Texture2D(1140, 570, TextureFormat.RGB24, false);
                picture.ReadPixels(new Rect(0, 0, 1140, 570), 0, 0);
                picture.Apply();
                RenderTexture.active = null;
                File.WriteAllBytes($"{folder}/{map}.jpg", picture.EncodeToJPG(92));
                Debug.Log("VISTORIA cartao " + map);
            }
        }

        private static bool Wants(string label) => Filter.Length == 0 || Filter.Split(',').Any(label.Contains);

        // ------------------------------------------------------------ equilíbrio

        /// <summary>
        /// Joga partidas inteiras com o robô. O filtro aceita personagens, mapas e modos, por exemplo
        /// "Kael,Iris,fogo,1"; sem mapa ou modo, usa o Vale da Brasa no Médio.
        /// </summary>
        private static IEnumerator Balance()
        {
            Time.captureFramerate = 30;
            GameAudio.Muted = true;
            string path = Path.Combine(Folder, "equilibrio.txt");
            File.WriteAllText(path, "");
            string[] wanted = Filter.Split(',');
            string[] heroes = new[] { "Kael", "Vargo", "Bonk", "Iris" }.Where(h => !wanted.Any(w => w.Length > 1 && w != "fogo" && w != "neve") || wanted.Contains(h)).ToArray();
            int[] modes = Enumerable.Range(0, 3).Where(m => wanted.Contains(m.ToString())).DefaultIfEmpty(1).ToArray();
            string[] maps = new[] { "fogo", "neve" }.Where(m => wanted.Contains(m)).DefaultIfEmpty("fogo").ToArray();
            float budget = float.TryParse(Argument("-segundos", "60"), out float s) ? s : 60f;
            foreach (string map in maps)
                foreach (int mode in modes)
                    foreach (string who in heroes)
                    {
                        PlayerPrefs.SetString(CharacterSelectScreen.SaveKey, who);
                        Difficulty.Index = mode;
                        yield return Load(map == "fogo" ? GameSession.FireMap : GameSession.SnowMap);
                        yield return Match(path, $"{who} {map} {Difficulty.Current.Name}", budget);
                    }
        }

        private static IEnumerator Match(string path, string label, float budget)
        {
            var pilot = new Pilot(Session);
            Session.Player.Autopilot = pilot.Steer;
            CombatDirector combat = Session.Combat;
            float stop = Time.realtimeSinceStartup + budget, mark = 60f;
            var line = new System.Text.StringBuilder();
            // De onde vem o dano: quantos golpes de cada tamanho em cada meio minuto.
            var hurts = new SortedDictionary<int, Dictionary<int, int>>();
            float before = combat.Hero.DamageTaken;
            while (!Session.CombatHud.GameOver && combat.Elapsed < 960f && Time.realtimeSinceStartup < stop)
            {
                if (Session.CombatHud.ChoosingUpgrade)
                {
                    int count = Session.CombatHud.Cards.Count(c => c.gameObject.activeSelf);
                    // Como a maioria: prefere os golpes, mas nem sempre.
                    Session.CombatHud.Cards[Random.value < 0.55f ? 0 : Random.Range(0, count)].onClick.Invoke();
                }
                if (combat.Hero.DamageTaken > before)
                {
                    int half = (int)(combat.Elapsed / 30f), size = Mathf.RoundToInt(combat.Hero.DamageTaken - before);
                    before = combat.Hero.DamageTaken;
                    if (!hurts.TryGetValue(half, out Dictionary<int, int> sizes)) hurts[half] = sizes = new Dictionary<int, int>();
                    sizes[size] = sizes.TryGetValue(size, out int many) ? many + 1 : 1;
                }
                if (combat.Elapsed > mark)
                {
                    line.Append($"  {mark / 60f:0}min nv{combat.Level} ab{combat.Horde.Kills} vv{combat.Horde.AliveCount} hp{combat.Hero.Health / combat.Hero.MaxHealth * 100f:0}%\n");
                    mark += 60f;
                }
                yield return null;
            }
            float all = Mathf.Max(1f, Enumerable.Range(0, 3).Sum(i => combat.Weapon(i)?.Dealt ?? 0f));
            string shares = string.Join("/", Enumerable.Range(0, 3).Select(i => combat.Weapon(i) == null ? "-" : $"nv{combat.Weapon(i).Level}:{combat.Weapon(i).Dealt / all * 100f:0}%"));
            string end = Session.CombatHud.GameOver ? "MORREU" : "parou";
            File.AppendAllText(path, $"{label}: {end} em {combat.Elapsed / 60f:0.0} min, nível {combat.Level}, {combat.Horde.Kills} abates, " +
                $"{combat.Horde.BossesDefeated} chefes, golpes {shares}, levou {combat.Hero.DamageTaken:0}, formas {pilot.Awakenings}\n{line}" +
                "  dano (tamanho x vezes) por meio minuto: " + string.Join(" | ", hurts.Select(h =>
                    $"{h.Key * 30}s " + string.Join(" ", h.Value.OrderByDescending(v => v.Key * v.Value).Take(4).Select(v => $"{v.Key}x{v.Value}")))) + "\n");
            Debug.Log("VISTORIA " + label);
        }

        /// <summary>Um jogador razoável: foge de quem está perto, busca cristais e não cola na borda.</summary>
        private sealed class Pilot
        {
            private readonly GameSession _session;
            private readonly List<Enemy> _near = new List<Enemy>();
            private Vector3 _heading = Vector3.forward, _last;
            private float _think, _stuck, _power;
            public int Awakenings;

            public Pilot(GameSession session)
            {
                _session = session;
                _last = session.Player.transform.position;
            }

            public Vector2 Steer()
            {
                Transform body = _session.Player.transform;
                _think -= Time.deltaTime;
                _power -= Time.deltaTime;
                if (_power <= 0f)
                {
                    _power = 1f;
                    PlayerTransformation aura = _session.Transformation;
                    bool boss = _session.Combat.Horde.Boss != null;
                    // Desperta com a barra cheia no aperto ou contra um chefe; na segunda forma já fica.
                    if (aura.Form == 0 ? aura.Aura > (boss ? 0.5f : 0.95f) && _near.Count > 6 : aura.Form == 1 && aura.Aura > 0.6f)
                    {
                        if (aura.Form == 0) Awakenings++;
                        aura.Advance();
                    }
                }
                if (_think <= 0f)
                {
                    _think = 0.22f; // tempo de reação de uma pessoa
                    bool blocked = (body.position - _last).magnitude < 0.6f;
                    _last = body.position;
                    _stuck = blocked ? _stuck + 1f : 0f;
                    if (_stuck >= 2f) { _heading = Quaternion.Euler(0f, Random.Range(80f, 280f), 0f) * body.forward; _stuck = -2f; }
                    else if (_stuck >= 0f) Think(body);
                    else _stuck += 1f;
                }
                float angle = Vector3.SignedAngle(body.forward, _heading, Vector3.up);
                return new Vector2(Mathf.Clamp(angle / 20f, -1f, 1f), Mathf.Abs(angle) < 110f ? 1f : 0f);
            }

            private void Think(Transform body)
            {
                Vector3 here = body.position;
                _session.Combat.Horde.InRadius(here, 13f, _near);
                Vector3 pull = _session.Combat.Gems.Pull(here, 18f);
                pull = Vector3.ClampMagnitude(pull * 0.35f, 1.6f);
                float best = float.NegativeInfinity;
                for (int i = 0; i < 16; i++)
                {
                    Vector3 way = Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward;
                    float score = Vector3.Dot(way, body.forward) * 0.35f + Random.value * 0.2f + Vector3.Dot(way, pull);
                    for (int step = 1; step <= 3; step++)
                    {
                        Vector3 point = here + way * (step * 2.2f);
                        float edge = new Vector2(point.x, point.z).magnitude;
                        if (edge > 88f) score -= (edge - 88f) * 0.5f;
                        score -= _session.Combat.Horde.Attacks.Danger(point) * 1.4f;
                        foreach (Enemy enemy in _near)
                        {
                            Vector3 gap = enemy.Position - point;
                            gap.y = 0f;
                            float d = Mathf.Max(0.3f, gap.magnitude - enemy.Type.radius);
                            if (d < 3.5f) score -= (3.5f - d) * (step == 1 ? 0.9f : 0.5f);
                        }
                    }
                    if (score > best) { best = score; _heading = way; }
                }
            }
        }
    }
}
