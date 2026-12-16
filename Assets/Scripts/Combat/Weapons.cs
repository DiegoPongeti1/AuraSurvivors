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
                return slot == 0 ? new GoldenOrb() : slot == 1 ? (Weapon)new StaffSpin() : new BlueSpark();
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

    /// <summary>Do joinha sai um raio azul que salta de inimigo em inimigo.</summary>
    public sealed class BlueSpark : Weapon
    {
        private readonly List<Enemy> _struck = new List<Enemy>();

        protected override float Interval => 3.3f - 0.22f * Level;

        protected override bool Fire()
        {
            Enemy next = Battle.Horde.Nearest(Battle.Player.position, 12f);
            if (next == null) return false;

            _struck.Clear();
            Vector3 from = Battle.Chest;
            var blue = new Color(0.3f, 0.65f, 1f);
            for (int i = 0; i < 3 + Level && next != null; i++)
            {
                _struck.Add(next);
                Vector3 point = next.Position;
                Vector3 hit = point + Vector3.up * 0.7f;
                Battle.Vfx.Lightning(from, hit, blue, 0.55f);
                Battle.Vfx.Sparks(hit, new Color(0.65f, 0.85f, 1f), 8, 5f);
                Battle.Horde.Hit(next, (17f + 6f * Level) * Battle.Power * Battle.Hero.Area, Vector3.zero);
                from = hit;
                next = Battle.Horde.Nearest(point, 7f, _struck);
            }
            GameAudio.Character("Bonk", "faisca", 0.65f, 0.3f);
            GameAudio.Character("Bonk", "especial", 0.7f, 3f);
            return true;
        }
    }
}
