using System;
using System.Collections.Generic;
using AuraSurvivors.Audio;
using UnityEngine;
using UnityEngine.Rendering;

namespace AuraSurvivors.Combat
{
    /// <summary>
    /// O que os inimigos deixam: cristais de experiência (a cor diz o valor), cura e o ímã que
    /// puxa tudo. Voam até o jogador quando ele chega perto.
    /// </summary>
    public sealed class ExperienceGems : MonoBehaviour
    {
        private const int Limit = 250;

        /// <summary>Tipos de item, do cristal comum ao ímã.</summary>
        private enum Kind { Small, Medium, Large, Heal, Magnet }

        private sealed class Gem
        {
            public Transform Transform;
            public MeshRenderer Renderer;
            public Kind Kind;
            public int Value;
            public float Speed, Age, Ground;
            public bool Flying;
        }

        private static readonly Color[] Colors =
        {
            new Color(0.16f, 0.62f, 1f), new Color(0.20f, 0.95f, 0.45f), new Color(0.78f, 0.30f, 1f),
            new Color(1f, 0.22f, 0.32f), new Color(1f, 0.80f, 0.20f)
        };
        private static readonly float[] Sizes = { 0.18f, 0.23f, 0.36f, 0.34f, 0.38f };

        private readonly List<Gem> _active = new List<Gem>();
        private readonly Stack<Gem> _pool = new Stack<Gem>();
        private readonly Material[] _materials = new Material[Colors.Length];
        private ArenaGround _ground;
        private Transform _player;
        private Hero _hero;
        private CombatVfx _vfx;

        public int Count => _active.Count;
        public int HealsTaken { get; private set; }
        public event Action<int> Collected;

        public void Init(ArenaGround ground, Transform player, Hero hero, CombatVfx vfx)
        {
            _ground = ground;
            _player = player;
            _hero = hero;
            _vfx = vfx;
            var shader = Resources.Load<Shader>("Gem");
            for (int i = 0; i < _materials.Length; i++)
            {
                _materials[i] = new Material(shader);
                _materials[i].SetColor("_Color", Colors[i]);
                _materials[i].SetFloat("_Glow", i >= (int)Kind.Heal ? 1.3f : 0.95f);
            }
        }

        /// <summary>Para onde vale a pena andar: a soma dos cristais em volta, os de perto contam mais.</summary>
        public Vector3 Pull(Vector3 from, float radius)
        {
            Vector3 pull = Vector3.zero;
            foreach (Gem gem in _active)
            {
                Vector3 gap = gem.Transform.position - from;
                gap.y = 0f;
                float distance = gap.magnitude;
                if (distance > radius || distance < 0.1f) continue;
                float worth = gem.Kind == Kind.Heal ? (1f - _hero.Health / _hero.MaxHealth) * 30f : gem.Kind == Kind.Magnet ? 20f : Mathf.Min(gem.Value, 8);
                pull += gap / distance * (worth / (1f + distance * distance * 0.12f));
            }
            return pull;
        }

        public void Drop(Vector3 position, int value)
        {
            // Com muitos no chão, o valor vai para um cristal que já existe.
            if (_active.Count >= Limit)
            {
                Gem other = _active[UnityEngine.Random.Range(0, _active.Count)];
                if (other.Kind <= Kind.Large)
                {
                    other.Value += value;
                    Dress(other, KindOf(other.Value));
                    return;
                }
            }
            Place(position, KindOf(value), value);
        }

        /// <summary>Um fruto que recupera um quinto da vida.</summary>
        public void DropHeal(Vector3 position) => Place(position, Kind.Heal, 0);

        /// <summary>Puxa todos os cristais do mapa.</summary>
        public void DropMagnet(Vector3 position) => Place(position, Kind.Magnet, 0);

        private static Kind KindOf(int value) => value >= 8 ? Kind.Large : value > 1 ? Kind.Medium : Kind.Small;

        private void Place(Vector3 position, Kind kind, int value)
        {
            Gem gem = _pool.Count > 0 ? _pool.Pop() : Create();
            gem.Value = value;
            gem.Speed = gem.Age = 0f;
            gem.Flying = false;
            gem.Ground = _ground.Height(position.x, position.z) + 0.42f;
            gem.Transform.position = new Vector3(position.x, gem.Ground, position.z);
            Dress(gem, kind);
            gem.Transform.gameObject.SetActive(true);
            _active.Add(gem);
        }

        private void Dress(Gem gem, Kind kind)
        {
            gem.Kind = kind;
            gem.Renderer.sharedMaterial = _materials[(int)kind];
        }

        private Gem Create()
        {
            Transform part = VfxMeshes.Part(transform, "Cristal", VfxMeshes.Crystal, _materials[0]);
            return new Gem { Transform = part, Renderer = part.GetComponent<MeshRenderer>() };
        }

        private void Update()
        {
            float deltaTime = Time.deltaTime;
            if (deltaTime <= 0f || _player == null || _hero.Dead) return;
            Vector3 target = _player.position + Vector3.up * 0.9f;
            float reach = _hero.PickupRadius * _hero.PickupRadius;
            var spin = Quaternion.Euler(0f, Time.time * 140f, 0f);

            for (int i = _active.Count - 1; i >= 0; i--)
            {
                Gem gem = _active[i];
                gem.Age += deltaTime;
                Vector3 position = gem.Transform.position;
                if (!gem.Flying)
                {
                    float dx = position.x - target.x, dz = position.z - target.z;
                    // Quem está com a vida cheia não gasta a cura à toa.
                    bool wanted = gem.Kind != Kind.Heal || _hero.Health < _hero.MaxHealth;
                    gem.Flying = wanted && dx * dx + dz * dz < reach;
                    // Pula ao nascer e depois flutua.
                    float hop = gem.Age < 0.4f ? Mathf.Sin(gem.Age / 0.4f * Mathf.PI) * 0.9f : 0f;
                    position.y = gem.Ground + hop + Mathf.Sin(Time.time * 3f + position.x) * 0.07f;
                }
                if (gem.Flying)
                {
                    gem.Speed += 40f * deltaTime;
                    position = Vector3.MoveTowards(position, target, gem.Speed * deltaTime);
                    if ((position - target).sqrMagnitude < 0.09f)
                    {
                        gem.Transform.gameObject.SetActive(false);
                        _pool.Push(gem);
                        _active[i] = _active[_active.Count - 1];
                        _active.RemoveAt(_active.Count - 1);
                        Take(gem);
                        continue;
                    }
                }
                float grow = Mathf.Clamp01(gem.Age * 6f);
                float size = Sizes[(int)gem.Kind] * grow;
                if (gem.Kind >= Kind.Heal) size *= 1f + 0.12f * Mathf.Sin(Time.time * 6f);
                gem.Transform.localScale = new Vector3(0.8f, 1f, 0.8f) * size;
                gem.Transform.SetPositionAndRotation(position, spin);
            }
        }

        private void Take(Gem gem)
        {
            GameAudio.Play("cristal", gem.Kind >= Kind.Heal ? 0.9f : 0.5f, 0.12f, 0.06f);
            if (gem.Kind == Kind.Heal)
            {
                HealsTaken++;
                _hero.Restore(_hero.MaxHealth * 0.2f);
                _vfx.Sparks(_player.position + Vector3.up, new Color(0.35f, 1f, 0.45f), 22, 4f, 0.24f);
                return;
            }
            if (gem.Kind == Kind.Magnet)
            {
                foreach (Gem other in _active)
                    if (other.Kind <= Kind.Large) other.Flying = true;
                _vfx.Ring(_player.position, 9f, new Color(1f, 0.85f, 0.3f), 0.6f);
                return;
            }
            Collected?.Invoke(gem.Value);
        }

        private void OnDestroy()
        {
            foreach (Material material in _materials)
                if (material != null) Destroy(material);
        }
    }
}
