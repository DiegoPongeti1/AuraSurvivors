using System.Collections.Generic;
using AuraSurvivors.Audio;
using AuraSurvivors.Game;
using UnityEngine;

namespace AuraSurvivors.Combat
{
    /// <summary>O que um golpe precisa conhecer da partida.</summary>
    public sealed class Battle
    {
        public Transform Player;
        public PlayerController Controller;
        public PlayerTransformation Transformation;
        public Hero Hero;
        public EnemyHorde Horde;
        public CombatVfx Vfx;
        public EnergyOrbs Orbs;
        public ArenaGround Ground;

        public readonly List<Enemy> Targets = new List<Enemy>();

        /// <summary>Cada forma despertada aumenta o dano em 25%.</summary>
        public float Power => Hero.Damage * (1f + 0.25f * Transformation.Form);

        public Vector3 Chest => Player.position + Vector3.up * 1.15f;
    }

    /// <summary>Golpe automático, do nível 1 ao 5.</summary>
    public abstract class Weapon
    {
        public const int MaxLevel = 5;
        protected Battle Battle;
        private float _wait = 0.4f;

        public int Level { get; private set; } = 1;
        /// <summary>Quantas vezes o golpe saiu (usado pelo teste).</summary>
        public int Uses { get; private set; }

        public void Bind(Battle battle) => Battle = battle;

        public void Upgrade()
        {
            Level = Mathf.Min(MaxLevel, Level + 1);
            Changed();
        }

        protected virtual void Changed() { }

        protected abstract float Interval { get; }

        /// <summary>Executa o golpe; devolve falso se não havia alvo.</summary>
        protected abstract bool Fire();

        public virtual void Tick(float deltaTime)
        {
            _wait -= deltaTime;
            if (_wait > 0f) return;
            if (Fire())
            {
                Uses++;
                _wait = Interval * Battle.Hero.Cooldown;
            }
            else _wait = 0.15f;
        }

        protected void HitAll(Vector3 center, float radius, float damage, float push)
        {
            Battle.Horde.InRadius(center, radius, Battle.Targets);
            foreach (Enemy enemy in Battle.Targets)
            {
                Vector3 away = enemy.Position - center;
                away.y = 0f;
                Battle.Horde.Hit(enemy, damage, away.normalized * push);
            }
        }

        public static Weapon Create(string characterId, int slot)
        {
            if (characterId == "Kael")
                return slot == 0 ? new ThunderOrb() : slot == 1 ? (Weapon)new LightningStep() : new SkyFury();
            if (characterId == "Bonk")
                return slot == 0 ? new GoldenOrb() : slot == 1 ? (Weapon)new StaffSpin() : new SkyWave();
            if (characterId == "Iris")
                return slot == 0 ? new IceOrb() : slot == 1 ? (Weapon)new GlacialSmash() : new Blizzard();
            return slot == 0 ? new MagmaOrb() : slot == 1 ? (Weapon)new MagmaSpurt() : new IgneousShell();
        }
    }

    // ------------------------------------------------------------ Kael

    /// <summary>
    /// Golpe padrão: orbes de energia lançadas nos inimigos mais próximos.
    /// Saem duas a partir do nível 3 e três no nível 5.
    /// </summary>
    public abstract class OrbWeapon : Weapon
    {
        private readonly List<Enemy> _aimed = new List<Enemy>();

        protected abstract string Id { get; }
        protected abstract float Damage { get; }
        protected abstract float Splash { get; }
        protected abstract float Size { get; }
        /// <summary>Quantas vezes a orbe pula para outro inimigo depois de acertar.</summary>
        protected virtual int Bounces => 0;

        protected override bool Fire()
        {
            _aimed.Clear();
            int orbs = Level >= 5 ? 3 : Level >= 3 ? 2 : 1;
            for (int i = 0; i < orbs; i++)
            {
                Enemy target = Battle.Horde.Nearest(Battle.Player.position, 14f, _aimed);
                if (target == null) break;
                _aimed.Add(target);
                Battle.Orbs.Launch(target, Damage * Battle.Power, Splash * Battle.Hero.Area,
                    Size * (1f + 0.12f * Battle.Transformation.Form), Bounces);
            }
            if (_aimed.Count == 0) return false;
            Battle.Controller.Flourish("Attack", 0.45f);
            GameAudio.Character(Id, "ataque", 0.7f, 1.6f);
            return true;
        }
    }

    /// <summary>Orbe veloz, cercada por anéis, que solta arcos em quem passa perto.</summary>
    public sealed class ThunderOrb : OrbWeapon
    {
        protected override string Id => "Kael";
        protected override float Interval => 1.1f - 0.06f * Level;
        protected override float Damage => 14f + 5f * (Level - 1);
        protected override float Splash => 1.4f + 0.12f * Level;
        protected override float Size => 0.42f;
    }
    /// <summary>Correndo, Kael deixa um rastro elétrico que fulmina quem o persegue.</summary>
    public sealed class LightningStep : Weapon
    {
        private struct Spot { public Vector3 Position; public float Age; }

        private readonly List<Spot> _trail = new List<Spot>();
        private readonly HashSet<Enemy> _burned = new HashSet<Enemy>();
        private Vector3 _last;
        private float _tick;

        protected override float Interval => 0.4f;

        public override void Tick(float deltaTime)
        {
            Vector3 now = Battle.Player.position;
            if ((now - _last).sqrMagnitude > 1.2f * 1.2f && Battle.Controller.Grounded)
            {
                Vector3 previous = (now - _last).magnitude < 3f ? _last : now;
                _last = now;
                _trail.Add(new Spot { Position = now });
                Battle.Vfx.Lightning(previous + Vector3.up * 0.3f, now + Vector3.up * 0.3f, new Color(0.25f, 0.85f, 1f), 0.35f);
            }
            for (int i = _trail.Count - 1; i >= 0; i--)
            {
                Spot spot = _trail[i];
                spot.Age += deltaTime;
                if (spot.Age > 1.2f + 0.2f * Level) _trail.RemoveAt(i);
                else _trail[i] = spot;
            }
            base.Tick(deltaTime);
        }

        protected override bool Fire()
        {
            _burned.Clear();
            _tick++;
            foreach (Spot spot in _trail)
            {
                Battle.Vfx.Sparks(spot.Position + Vector3.up * 0.25f, new Color(0.4f, 0.9f, 1f), 2, 2f, 0.2f);
                Battle.Horde.InRadius(spot.Position, (1.1f + 0.12f * Level) * Battle.Hero.Area, Battle.Targets);
                foreach (Enemy enemy in Battle.Targets)
                    if (_burned.Add(enemy))
                        Battle.Horde.Hit(enemy, (6f + 3f * Level) * Battle.Power, Vector3.zero);
            }
            if (_burned.Count > 0) GameAudio.Character("Kael", "rastro", 0.5f, 0.8f);
            return _trail.Count > 0;
        }
    }

    /// <summary>Relâmpagos caindo sobre inimigos ao redor.</summary>
    public sealed class SkyFury : Weapon
    {
        private readonly List<Enemy> _chosen = new List<Enemy>();
        private readonly List<Enemy> _near = new List<Enemy>();

        protected override float Interval => 3.6f - 0.25f * Level;

        protected override bool Fire()
        {
            Battle.Horde.InRadius(Battle.Player.position, 14f, _near);
            if (_near.Count == 0) return false;

            int strikes = Mathf.Min(2 + Level, _near.Count);
            _chosen.Clear();
            for (int i = 0; i < strikes; i++)
            {
                int pick = Random.Range(0, _near.Count);
                _chosen.Add(_near[pick]);
                _near.RemoveAt(pick);
            }
            float radius = 2f * Battle.Hero.Area;
            foreach (Enemy enemy in _chosen)
            {
                Vector3 point = enemy.Position;
                Battle.Vfx.Lightning(point + new Vector3(Random.Range(-1.5f, 1.5f), 14f, Random.Range(-1.5f, 1.5f)),
                    point, new Color(0.75f, 0.9f, 1f), 0.8f);
                Battle.Vfx.Ring(point, radius, new Color(0.45f, 0.8f, 1f));
                Battle.Vfx.Sparks(point + Vector3.up * 0.3f, new Color(0.7f, 0.95f, 1f), 10, 6f);
                HitAll(point, radius, (24f + 8f * Level) * Battle.Power, 3f);
            }
            GameAudio.Play("trovao", 0.65f, 0.1f);
            GameAudio.Character("Kael", "especial", 0.75f, 3f);
            return true;
        }
    }

    // ------------------------------------------------------------ Vargo

    /// <summary>Orbe de magma com pedras em órbita: lenta, pesada e de estouro grande.</summary>
    public sealed class MagmaOrb : OrbWeapon
    {
        protected override string Id => "Vargo";
        protected override float Interval => 1.6f - 0.09f * Level;
        protected override float Damage => 20f + 7f * (Level - 1);
        protected override float Splash => 2.3f + 0.28f * Level;
        protected override float Size => 0.62f;
    }
    /// <summary>Jorro de rocha derretida que deixa o chão ardendo.</summary>
    public sealed class MagmaSpurt : Weapon
    {
        private struct Fire_ { public Vector3 Position; public float Left, Radius, Next; }

        private readonly List<Fire_> _fires = new List<Fire_>();

        protected override float Interval => 3.4f - 0.2f * Level;

        public override void Tick(float deltaTime)
        {
            for (int i = _fires.Count - 1; i >= 0; i--)
            {
                Fire_ fire = _fires[i];
                fire.Left -= deltaTime;
                fire.Next -= deltaTime;
                if (fire.Next <= 0f)
                {
                    fire.Next = 0.4f;
                    HitAll(fire.Position, fire.Radius, (5f + 2f * Level) * Battle.Power, 0f);
                    Battle.Vfx.Sparks(fire.Position + Vector3.up * 0.2f, new Color(1f, 0.45f, 0.1f), 3, 2.5f);
                }
                if (fire.Left <= 0f) _fires.RemoveAt(i);
                else _fires[i] = fire;
            }
            base.Tick(deltaTime);
        }

        protected override bool Fire()
        {
            Enemy target = Battle.Horde.Nearest(Battle.Player.position, 13f);
            if (target == null) return false;
            Vector3 way = target.Position - Battle.Player.position;
            way.y = 0f;
            way.Normalize();

            float radius = (1.5f + 0.18f * Level) * Battle.Hero.Area;
            float life = 3f + 0.4f * Level;
            for (int i = 0; i < 3; i++)
            {
                Vector3 point = Battle.Player.position + way * (2.8f + i * radius * 1.35f);
                point.y = Battle.Ground.Height(point.x, point.z);
                Battle.Vfx.Pool(point, radius, new Color(1f, 0.36f, 0.04f, 0.9f), life);
                Battle.Vfx.Sparks(point + Vector3.up * 0.2f, new Color(1f, 0.7f, 0.2f), 12, 5f);
                _fires.Add(new Fire_ { Position = point, Left = life, Radius = radius });
            }
            GameAudio.Play("magma", 0.7f, 0.1f);
            GameAudio.Character("Vargo", "especial", 0.75f, 3f);
            return true;
        }
    }

    /// <summary>Couraça de brasa: queima quem encosta e reduz o dano recebido.</summary>
    public sealed class IgneousShell : Weapon
    {
        protected override float Interval => 0.5f;

        protected override void Changed() => Battle.Hero.Armor = 0.08f * Level;

        protected override bool Fire()
        {
            float radius = (2.1f + 0.25f * Level) * Battle.Hero.Area;
            Vector3 center = Battle.Player.position;
            for (int i = 0; i < 14; i++)
            {
                float angle = Random.value * Mathf.PI * 2f;
                Vector3 p = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                p.y = Battle.Ground.Height(p.x, p.z) + 0.3f;
                Battle.Vfx.Sparks(p, new Color(1f, 0.4f, 0.08f), 1, 1.6f, 0.3f);
            }
            HitAll(center, radius, (4f + 2.5f * Level) * Battle.Power, 1.5f);
            if (Battle.Targets.Count > 0) GameAudio.Character("Vargo", "couraca", 0.35f, 1.4f);
            return true;
        }
    }

    // ------------------------------------------------------------ Bonk

    /// <summary>Orbe dourada que quica de um inimigo para outro.</summary>
    public sealed class GoldenOrb : OrbWeapon
    {
        protected override string Id => "Bonk";
        protected override float Interval => 1.35f - 0.07f * Level;
        protected override float Damage => 13f + 4.5f * (Level - 1);
        protected override float Splash => 1.1f + 0.1f * Level;
        protected override float Size => 0.46f;
        protected override int Bounces => 1 + Level / 2;
    }

    /// <summary>O bastão roda em volta dele e arremessa quem estiver perto.</summary>
    public sealed class StaffSpin : Weapon
    {
        private static readonly Color Gold = new Color(1f, 0.74f, 0.2f);

        protected override float Interval => 2.6f - 0.2f * Level;

        protected override bool Fire()
        {
            float radius = (2.5f + 0.28f * Level) * Battle.Hero.Area;
            Vector3 center = Battle.Player.position;
            if (Battle.Horde.Nearest(center, radius + 0.4f) == null) return false;

            Battle.Controller.Flourish("Attack", 0.45f);
            Battle.Vfx.Whirl(Battle.Player, radius, Gold, 0.45f);
            Battle.Vfx.Ring(center, radius, Gold);
            HitAll(center, radius, (11f + 5f * Level) * Battle.Power, 13f);
            GameAudio.Character("Bonk", "bastao", 0.6f, 0.5f);
            return true;
        }
    }

    /// <summary>
    /// Onda Celeste: o Bonk vira para o inimigo mais perto, junta as mãos ao lado do quadril e carrega
    /// uma esfera de energia; depois empurra as mãos para a frente e solta um feixe azul que atravessa
    /// tudo no caminho, batendo várias vezes e empurrando para longe. Ele fica parado enquanto isso.
    /// O tempo segue a animação "Wave" (carga até o quadro 37 de 80, feixe até o 72).
    /// </summary>
    public sealed class SkyWave : Weapon
    {
        private const float FireFrame = 37f / 80f, EndFrame = 72f / 80f;

        private readonly HashSet<Enemy> _struck = new HashSet<Enemy>();
        private Transform _handLeft, _handRight;
        private Enemy _target;
        private Vector3 _direction;
        private float _time = -1f, _duration, _fireAt, _endAt, _hitWait;
        private bool _fired;

        /// <summary>Em que parte está agora (o autoteste fotografa cada uma).</summary>
        public bool Charging => _time >= 0f && !_fired;
        public bool Firing => _time >= 0f && _fired && _time < _endAt;
        public int Struck { get; private set; }

        protected override float Interval => 7.2f - 0.45f * Level;
        private float Reach => (15f + 1.6f * Level) * Battle.Hero.Area;
        private float Radius => (0.55f + 0.06f * Level) * Mathf.Sqrt(Battle.Hero.Area);

        protected override bool Fire()
        {
            if (Battle.Controller.Busy) return false;
            Enemy target = Battle.Horde.Nearest(Battle.Player.position, 13f);
            if (target == null) return false;

            _target = target;
            _duration = Battle.Controller.ClipLength("Wave");
            string state = "Wave";
            if (_duration <= 0f) { _duration = 2.4f; state = "Special"; }
            _fireAt = _duration * FireFrame;
            _endAt = _duration * EndFrame;
            _time = 0f;
            _fired = false;
            Battle.Controller.Perform(state, _duration);
            GameAudio.Character("Bonk", "faisca", 0.45f, 0.4f);
            return true;
        }

        public override void Tick(float deltaTime)
        {
            if (_time < 0f) { base.Tick(deltaTime); return; }
            _time += deltaTime;
            EnergyWave wave = Battle.Vfx.Wave;
            Vector3 hands = Hands();

            if (_time < _fireAt)
            {
                // Vira para o alvo enquanto carrega.
                if (_target != null && _target.Alive)
                {
                    Vector3 to = _target.Position - Battle.Player.position;
                    to.y = 0f;
                    if (to.sqrMagnitude > 0.01f)
                        Battle.Player.rotation = Quaternion.RotateTowards(Battle.Player.rotation,
                            Quaternion.LookRotation(to), 420f * deltaTime);
                }
                wave.Charge(hands, _time / _fireAt, Radius);
                return;
            }

            if (!_fired)
            {
                _fired = true;
                _direction = Battle.Player.forward;
                _direction.y = 0f;
                _direction.Normalize();
                _hitWait = 0f;
                GameAudio.Character("Bonk", "especial", 0.8f, 3f);
                Battle.Vfx.Ring(Battle.Player.position, 2.2f, new Color(0.45f, 0.75f, 1f));
            }

            if (_time < _duration)
            {
                float grow = Mathf.Clamp01((_time - _fireAt) / 0.18f);
                float fade = _time < _endAt ? 1f : 1f - Mathf.Clamp01((_time - _endAt) / Mathf.Max(0.05f, _duration - _endAt));
                wave.Beam(hands, _direction, Reach, Radius, grow, fade);
                if (_time < _endAt) Damage(hands, grow);
                return;
            }

            wave.Hide();
            _time = -1f;
        }

        private void Damage(Vector3 origin, float grow)
        {
            _hitWait -= Time.deltaTime;
            if (_hitWait > 0f) return;
            _hitWait = 0.14f;

            _struck.Clear();
            float reach = Reach * grow, radius = Radius + 0.35f;
            Vector3 start = origin;
            start.y = Battle.Player.position.y;
            for (float d = 0f; d <= reach; d += radius)
            {
                Battle.Horde.InRadius(start + _direction * d, radius, Battle.Targets);
                foreach (Enemy enemy in Battle.Targets) _struck.Add(enemy);
            }
            float damage = (9f + 3.2f * Level) * Battle.Power;
            foreach (Enemy enemy in _struck)
            {
                Battle.Horde.Hit(enemy, damage, _direction * 3.5f);
                Struck++;
            }
            if (_struck.Count > 0) Battle.Vfx.Sparks(origin + _direction * reach, new Color(0.65f, 0.88f, 1f), 6, 6f);
        }

        /// <summary>Entre as mãos (os ossos hand.L e hand.R); sem ossos, na frente do peito.</summary>
        private Vector3 Hands()
        {
            if (_handLeft == null || _handRight == null || !_handLeft.gameObject.activeInHierarchy)
            {
                _handLeft = _handRight = null;
                foreach (Transform bone in Battle.Player.GetComponentsInChildren<Transform>(false))
                {
                    if (bone.name.EndsWith("hand.L")) _handLeft = bone;
                    else if (bone.name.EndsWith("hand.R")) _handRight = bone;
                }
            }
            if (_handLeft == null || _handRight == null) return Battle.Chest + Battle.Player.forward * 0.5f;
            // O osso da mão fica no pulso; a esfera fica um palmo adiante, entre as palmas.
            Vector3 middle = (_handLeft.position + _handRight.position) * 0.5f;
            return middle + Battle.Player.forward * 0.16f;
        }
    }
}
