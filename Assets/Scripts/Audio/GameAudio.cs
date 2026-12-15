using System.Collections.Generic;
using AuraSurvivors.Game;
using UnityEngine;

namespace AuraSurvivors.Audio
{
    /// <summary>
    /// Toca efeitos, música e ambiente. Os arquivos ficam em Resources/Audio e são gerados por
    /// Tools/audio/criar_sons.py. Sobrevive à troca de cenas.
    /// </summary>
    public sealed class GameAudio : MonoBehaviour
    {
        private const string PrefKey = "som_ligado";
        private const int Voices = 24;
        private const float SpeechVolume = 0.55f; // falas e gritos ficam abaixo dos efeitos

        private static GameAudio _instance;

        private readonly Dictionary<string, AudioClip> _clips = new Dictionary<string, AudioClip>();
        private readonly Dictionary<string, float> _lastPlayed = new Dictionary<string, float>();
        private readonly Dictionary<string, int> _count = new Dictionary<string, int>();
        private AudioSource[] _voices;
        private AudioSource _music, _ambience, _voice, _aura;
        private int _voicePriority;
        private float _ambienceLevel = 0.22f, _auraLevel;
        private static bool _muted;
        private readonly Dictionary<string, int> _variants = new Dictionary<string, int>();
        private int _next;

        private static GameAudio Instance
        {
            get
            {
                if (_instance == null)
                {
                    var go = new GameObject("Audio");
                    DontDestroyOnLoad(go);
                    _instance = go.AddComponent<GameAudio>();
                }
                return _instance;
            }
        }

        public static bool Enabled
        {
            get => PlayerPrefs.GetInt(PrefKey, 1) == 1;
            set
            {
                PlayerPrefs.SetInt(PrefKey, value ? 1 : 0);
                ApplyListener();
            }
        }

        /// <summary>Silencia tudo sem mexer nas escolhas do jogador (usado pelo teste).</summary>
        public static bool Muted
        {
            get => _muted;
            set
            {
                _muted = value;
                ApplyListener();
            }
        }

        private static GameSettings.Data Mix => GameSettings.Current;
        public static float MusicVolume => Instance._music.volume;

        private static void ApplyListener() => AudioListener.volume = _muted || !Enabled ? 0f : Mix.master;

        private void ApplyVolumes()
        {
            ApplyListener();
            _music.volume = 0.32f * Mix.music;
            _ambience.volume = _ambienceLevel * Mix.effects;
            _aura.volume = _auraLevel * Mix.effects;
        }

        private void Awake()
        {
            _voices = new AudioSource[Voices];
            for (int i = 0; i < Voices; i++) _voices[i] = Source(false);
            _music = Source(true);
            _ambience = Source(true);
            _voice = Source(false);
            _aura = Source(true);
            ApplyVolumes();
            GameSettings.Changed += ApplyVolumes;
        }

        private void OnDestroy() => GameSettings.Changed -= ApplyVolumes;

        private AudioSource Source(bool loop)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 0f;
            return source;
        }

        private AudioClip Clip(string name)
        {
            if (!_clips.TryGetValue(name, out AudioClip clip))
            {
                clip = Resources.Load<AudioClip>("Audio/" + name);
                if (clip == null) Debug.LogError("Som não encontrado: " + name);
                _clips[name] = clip;
            }
            return clip;
        }

        /// <summary>Toca um efeito. O intervalo mínimo evita que hordas virem uma parede de ruído.</summary>
        public static void Play(string name, float volume = 1f, float jitter = 0.06f, float interval = 0.05f)
        {
            GameAudio audio = Instance;
            float now = Time.unscaledTime;
            if (audio._lastPlayed.TryGetValue(name, out float last) && now - last < interval) return;
            AudioClip clip = audio.Clip(name);
            if (clip == null) return;

            audio._lastPlayed[name] = now;
            audio._count[name] = Count(name) + 1;
            AudioSource voice = audio._voices[audio._next];
            audio._next = (audio._next + 1) % Voices;
            voice.clip = clip;
            voice.volume = volume * Mix.effects;
            voice.pitch = 1f + Random.Range(-jitter, jitter);
            voice.Play();
        }

        // Falas do personagem: só uma por vez, e a mais importante não é cortada por outra menor.
        private static readonly Dictionary<string, int> Spoken = new Dictionary<string, int>
        {
            { "ataque", 1 }, { "pulo", 1 }, { "queda", 1 }, { "escolher", 2 }, { "dano", 3 },
            { "especial", 4 }, { "destransformar", 5 }, { "transformar", 5 }, { "morte", 6 }
        };

        /// <summary>
        /// Som de uma ação de um personagem (arquivos "Kael_ataque1", "Kael_ataque2"...).
        /// Com <paramref name="interrupt"/>, corta a fala atual (usado na tela de seleção).
        /// </summary>
        public static void Character(string id, string action, float volume = 0.85f, float interval = 0.1f,
            bool interrupt = false)
        {
            GameAudio audio = Instance;
            string key = id + "_" + action;
            float now = Time.unscaledTime;
            if (!interrupt && audio._lastPlayed.TryGetValue(key, out float last) && now - last < interval) return;

            if (!audio._variants.TryGetValue(key, out int variants))
            {
                while (Resources.Load<AudioClip>("Audio/" + key + (variants + 1)) != null) variants++;
                if (variants == 0) Debug.LogError("Som não encontrado: " + key);
                audio._variants[key] = variants;
            }
            if (variants == 0) return;
            AudioClip clip = audio.Clip(key + Random.Range(1, variants + 1));

            AudioSource source;
            if (Spoken.TryGetValue(action, out int priority))
            {
                source = audio._voice;
                if (!interrupt && source.isPlaying && audio._voicePriority > priority) return;
                audio._voicePriority = priority;
                source.pitch = 1f + Random.Range(-0.03f, 0.03f);
            }
            else
            {
                source = audio._voices[audio._next];
                audio._next = (audio._next + 1) % Voices;
                source.pitch = 1f + Random.Range(-0.07f, 0.07f);
            }
            audio._lastPlayed[key] = now;
            audio._count[key] = Count(key) + 1;
            source.clip = clip;
            source.volume = Spoken.ContainsKey(action) ? volume * SpeechVolume * Mix.voices : volume * Mix.effects;
            source.Play();
        }

        /// <summary>Cala a fala e os efeitos em andamento (troca de ação na tela de seleção).</summary>
        public static void Hush()
        {
            Instance._voice.Stop();
            foreach (AudioSource source in Instance._voices) source.Stop();
        }

        /// <summary>Zumbido contínuo da forma despertada; sobe de tom e volume a cada nível.</summary>
        public static void Aura(string id, int form)
        {
            AudioSource source = Instance._aura;
            if (form <= 0)
            {
                source.Stop();
                return;
            }
            AudioClip clip = Instance.Clip(id + "_aura1");
            Instance._auraLevel = 0.1f + 0.06f * form;
            source.volume = Instance._auraLevel * Mix.effects;
            source.pitch = 0.86f + 0.09f * form;
            if (clip == null || (source.isPlaying && source.clip == clip)) return;
            source.clip = clip;
            source.Play();
        }

        public static bool AuraPlaying => Instance._aura.isPlaying;

        /// <summary>Quantas vezes um efeito tocou (usado pelo teste).</summary>
        public static int Count(string name) => Instance._count.TryGetValue(name, out int count) ? count : 0;

        public static string MusicPlaying => Instance._music.isPlaying ? Instance._music.clip.name : "";

        public static void Music(string name) => Loop(Instance._music, name);

        public static void Ambience(string name, float volume = 0.22f)
        {
            Instance._ambienceLevel = volume;
            Instance._ambience.volume = volume * Mix.effects;
            Loop(Instance._ambience, name);
        }

        public static string AmbiencePlaying => Instance._ambience.isPlaying ? Instance._ambience.clip.name : "";

        private static void Loop(AudioSource source, string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                source.Stop();
                return;
            }
            AudioClip clip = Instance.Clip(name);
            if (clip == null || (source.isPlaying && source.clip == clip)) return;
            source.clip = clip;
            source.Play();
        }
    }
}
