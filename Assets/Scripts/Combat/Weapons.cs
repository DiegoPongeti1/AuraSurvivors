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
        public FollowCamera Camera;

        public readonly List<Enemy> Targets = new List<Enemy>();

        /// <summary>Cada forma despertada aumenta o dano em 25%.</summary>
        public float Power => Hero.Damage * (1f + 0.25f * Transformation.Form);

        public Vector3 Chest => Player.position + Vector3.up * 1.15f;

        /// <summary>Todo dano do jogador passa por aqui: sorteia o crítico e credita o golpe.</summary>
        public void Strike(Weapon source, Enemy enemy, float damage, Vector3 push)
        {
            if (!enemy.Alive) return;
            bool critical = Random.value < Hero.Critical;
            if (critical) damage *= 2f;
            if (source != null) source.Dealt += Mathf.Min(damage, enemy.Health);
            Horde.Hit(enemy, damage, push, critical);
        }

        public Vector3 OnGround(Vector3 point)
        {
            point.y = Ground.Height(point.x, point.z);
            return point;
        }
    }

    /// <summary>Golpe automático, do nível 1 ao 5. No nível 5 ele "desperta" e muda de comportamento.</summary>
    public abstract class Weapon
    {
        public const int MaxLevel = 5;
        protected Battle Battle;
        private float _wait = 0.4f, _full = 1f;

        public int Level { get; private set; } = 1;
        /// <summary>Quantas vezes o golpe saiu (usado pelo teste).</summary>
        public int Uses { get; private set; }
        /// <summary>Dano somado na partida, para o resumo do fim.</summary>
        public float Dealt { get; set; }
        /// <summary>De 0 (acabou de sair) a 1 (pronto), para o ícone do HUD.</summary>
        public virtual float Charge => 1f - Mathf.Clamp01(_wait / Mathf.Max(0.05f, _full));
        public bool Awakened => Level >= MaxLevel;

        /// <summary>O que muda nos níveis 2, 3, 4 e 5.</summary>
        protected abstract string[] Steps { get; }
        /// <summary>O que o próximo nível traz.</summary>
        public string NextStep => Level < MaxLevel ? Steps[Level - 1] : "";

        public void Bind(Battle battle)
        {
            Battle = battle;
            Changed();
        }

        public void Upgrade()
        {
            Level = Mathf.Min(MaxLevel, Level + 1);
            Changed();
        }

        /// <summary>Chamado ao aprender o golpe e a cada nível.</summary>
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
                _wait = _full = Interval * Battle.Hero.Cooldown;
            }
            else _wait = 0.15f;
        }

        /// <summary>Acerta todos no círculo; quem foi atingido fica em Battle.Targets.</summary>
        protected void HitAll(Vector3 center, float radius, float damage, float push)
        {
            Battle.Horde.InRadius(center, radius, Battle.Targets);
            foreach (Enemy enemy in Battle.Targets)
            {
                Vector3 away = enemy.Position - center;
                away.y = 0f;
                Battle.Strike(this, enemy, damage, away.normalized * push);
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
                Enemy target = Battle.Horde.Nearest(Battle.Player.position, 12.5f, _aimed);
                if (target == null) break;
                _aimed.Add(target);
                Battle.Orbs.Launch(this, target, Damage * Battle.Power, Splash * Battle.Hero.Area,
                    Size * (1f + 0.12f * Battle.Transformation.Form), Bounces);
            }
            if (_aimed.Count == 0) return false;
            Battle.Controller.Flourish("Attack", 0.45f);
            GameAudio.Character(Id, "ataque", 0.7f, 1.6f);
            return true;
        }

        /// <summary>A orbe estourou; quem foi atingido vem em <paramref name="struck"/>.</summary>
        public virtual void Landed(Vector3 center, float splash, List<Enemy> struck) { }
    }

    // ------------------------------------------------------------ Kael

    /// <summary>Orbe veloz, cercada por anéis, que solta arcos em quem passa perto.</summary>
    public sealed class ThunderOrb : OrbWeapon
    {
        private readonly List<Enemy> _chain = new List<Enemy>();

        protected override string Id => "Kael";
        protected override float Interval => 1.1f - 0.06f * Level;
        protected override float Damage => 14f + 4f * (Level - 1);
        protected override float Splash => 1.4f + 0.12f * Level;
        protected override float Size => 0.42f;
        protected override string[] Steps => new[]
        {
            "+4 de dano e estouro maior.",
            "Lança 2 orbes de uma vez.",
            "+4 de dano e recarga mais rápida.",
            "DESPERTAR: 3 orbes, e cada estouro vira uma corrente que salta por 4 inimigos."
        };

        public override void Landed(Vector3 center, float splash, List<Enemy> struck)
        {
            Battle.Vfx.Scorch(center, splash * 1.3f, new Color(0.45f, 1f, 1f));
            if (!Awakened) return;
            _chain.Clear();
            _chain.AddRange(struck);
            Vector3 from = center;
            for (int i = 0; i < 4; i++)
            {
                Enemy next = Battle.Horde.Nearest(from, 6.5f, _chain);
                if (next == null) break;
                _chain.Add(next);
                Battle.Vfx.Lightning(from + Vector3.up * 0.3f, next.Chest, new Color(0.55f, 1f, 1f), 0.4f);
                Battle.Strike(this, next, Damage * 0.6f * Battle.Power, Vector3.zero);
                Battle.Horde.Stun(next, 0.3f);
                from = next.Position + Vector3.up * 0.6f;
            }
        }
    }

    /// <summary>Correndo, Kael deixa um rastro elétrico e solta arcos em quem estiver mais perto.</summary>
    public sealed class LightningStep : Weapon
    {
        private struct Spot { public Vector3 Position; public float Age; }

        private readonly List<Spot> _trail = new List<Spot>();
        private readonly HashSet<Enemy> _burned = new HashSet<Enemy>();
        private Vector3 _last;
        private float _sky, _arc;

        protected override float Interval => 0.4f;
        public override float Charge => Mathf.Clamp01(_trail.Count / 6f);
        protected override string[] Steps => new[]
        {
            "+4 de dano e rastro mais largo.",
            "+4 de dano, e o rastro deixa os inimigos 25% mais lentos.",
            "+4 de dano e rastro que dura mais.",
            "DESPERTAR: enquanto você corre, raios caem do céu sobre o rastro."
        };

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
            // Correndo, a carga também salta para quem estiver mais perto.
            _arc -= deltaTime;
            if (_arc <= 0f && _trail.Count > 1)
            {
                Enemy near = Battle.Horde.Nearest(now, (4.2f + 0.4f * Level) * Battle.Hero.Area);
                if (near != null)
                {
                    _arc = (0.62f - 0.06f * Level) * Battle.Hero.Cooldown;
                    Battle.Vfx.Lightning(now + Vector3.up * 0.6f, near.Chest, new Color(0.35f, 0.95f, 1f), 0.3f);
                    Battle.Strike(this, near, (8f + 5f * Level) * Battle.Power, Vector3.zero);
                }
            }
            for (int i = _trail.Count - 1; i >= 0; i--)
            {
                Spot spot = _trail[i];
                spot.Age += deltaTime;
                if (spot.Age > 1.2f + 0.2f * Level) _trail.RemoveAt(i);
                else _trail[i] = spot;
            }
            if (Awakened && _trail.Count > 3 && (_sky -= deltaTime) <= 0f)
            {
                _sky = 0.5f * Battle.Hero.Cooldown;
                Vector3 point = Battle.OnGround(_trail[Random.Range(0, _trail.Count / 2)].Position);
                float radius = 2.1f * Battle.Hero.Area;
                SkyFury.Bolt(Battle, point, radius, 0.6f);
                HitAll(point, radius, 48f * Battle.Power, 3f);
            }
            base.Tick(deltaTime);
        }

        protected override bool Fire()
        {
            _burned.Clear();
            foreach (Spot spot in _trail)
            {
                Battle.Vfx.Sparks(spot.Position + Vector3.up * 0.25f, new Color(0.4f, 0.9f, 1f), 2, 2f, 0.2f);
                Battle.Horde.InRadius(spot.Position, (1.35f + 0.15f * Level) * Battle.Hero.Area, Battle.Targets);
                foreach (Enemy enemy in Battle.Targets)
                    if (_burned.Add(enemy))
                    {
                        Battle.Strike(this, enemy, (8f + 4f * Level) * Battle.Power, Vector3.zero);
                        if (Level >= 3) Battle.Horde.Chill(enemy, 0.25f, 0.8f);
                    }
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
        protected override string[] Steps => new[]
        {
            "Mais 1 relâmpago por chuva.",
            "Mais 1 relâmpago, e quem é atingido fica atordoado.",
            "Mais 1 relâmpago e recarga mais rápida.",
            "DESPERTAR: um raio colossal cai no inimigo mais forte por perto."
        };

        internal static void Bolt(Battle battle, Vector3 point, float radius, float width)
        {
            var sky = new Color(0.75f, 0.9f, 1f);
            battle.Vfx.Lightning(point + new Vector3(Random.Range(-1.5f, 1.5f), 14f, Random.Range(-1.5f, 1.5f)), point, sky, width);
            battle.Vfx.Ring(point, radius, new Color(0.45f, 0.8f, 1f));
            battle.Vfx.Scorch(point, radius, new Color(0.55f, 0.85f, 1f), 0.8f);
            battle.Vfx.Sparks(point + Vector3.up * 0.3f, new Color(0.7f, 0.95f, 1f), 10, 6f);
            battle.Vfx.Light(point + Vector3.up * 1.5f, new Color(0.9f, 1.5f, 2.2f), radius * 4f, 0.3f);
        }

        protected override bool Fire()
        {
            Battle.Horde.InRadius(Battle.Player.position, 14f, _near);
            if (_near.Count == 0) return false;

            Enemy strongest = Awakened ? Battle.Horde.Strongest(Battle.Player.position, 14f) : null;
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
                Bolt(Battle, point, radius, 0.8f);
                HitAll(point, radius, (24f + 8f * Level) * Battle.Power, 3f);
                if (Level >= 3) foreach (Enemy struck in Battle.Targets) Battle.Horde.Stun(struck, 0.6f);
            }
            if (strongest != null)
            {
                Vector3 point = strongest.Position;
                for (int i = 0; i < 3; i++) Bolt(Battle, point, radius * 1.9f, 1.8f);
                Battle.Vfx.Light(point + Vector3.up * 2f, new Color(1.6f, 2.4f, 3.2f), 22f, 0.5f);
                HitAll(point, radius * 1.9f, 150f * Battle.Power, 8f);
                Battle.Camera.Shake(0.3f, 0.4f);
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
        protected override string[] Steps => new[]
        {
            "+7 de dano, e o estouro deixa os inimigos queimando.",
            "Lança 2 orbes de uma vez.",
            "+7 de dano e estouro maior.",
            "DESPERTAR: 3 orbes, e cada estouro lança 3 bolas de magma em volta."
        };

        public override void Landed(Vector3 center, float splash, List<Enemy> struck)
        {
            Battle.Vfx.Light(center + Vector3.up * 0.5f, new Color(2f, 0.75f, 0.15f), splash * 3f, 0.35f);
            if (Level >= 2)
                foreach (Enemy enemy in struck) Battle.Horde.Ignite(enemy, (5f + 2f * Level) * Battle.Power, 2.5f);
            if (!Awakened) return;
            float turn = Random.value * 120f;
            for (int i = 0; i < 3; i++)
            {
                Vector3 point = Battle.OnGround(center + Quaternion.Euler(0f, turn + i * 120f, 0f) * Vector3.forward * (splash * 1.15f));
                float radius = splash * 0.6f;
                Battle.Vfx.Pool(point, radius * 0.7f, new Color(1f, 0.36f, 0.04f, 0.8f), 1f);
                Battle.Vfx.Ring(point, radius, new Color(1f, 0.5f, 0.1f));
                Battle.Vfx.Sparks(point + Vector3.up * 0.3f, new Color(1f, 0.6f, 0.15f), 8, 6f);
                HitAll(point, radius, Damage * 0.5f * Battle.Power, 5f);
            }
        }
    }

    /// <summary>Jorro de rocha derretida que deixa o chão ardendo.</summary>
    public sealed class MagmaSpurt : Weapon
    {
        private struct Fire_ { public Vector3 Position; public float Left, Radius, Next; }

        private readonly List<Fire_> _fires = new List<Fire_>();

        protected override float Interval => 3.4f - 0.2f * Level;
        protected override string[] Steps => new[]
        {
            "+2 de dano e poças maiores.",
            "Um segundo jorro sai para trás.",
            "+2 de dano e poças que duram mais.",
            "DESPERTAR: quatro jorros em cruz, e cada poça explode ao nascer."
        };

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
                    foreach (Enemy enemy in Battle.Targets) Battle.Horde.Ignite(enemy, (3f + Level) * Battle.Power, 1.5f);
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
            int arms = Awakened ? 4 : Level >= 3 ? 2 : 1;
            for (int arm = 0; arm < arms; arm++)
            {
                Vector3 toward = Quaternion.Euler(0f, arm * 360f / arms, 0f) * way;
                for (int i = 0; i < 3; i++)
                {
                    Vector3 point = Battle.OnGround(Battle.Player.position + toward * (2.8f + i * radius * 1.35f));
                    Battle.Vfx.Pool(point, radius, new Color(1f, 0.36f, 0.04f, 0.9f), life);
                    Battle.Vfx.Sparks(point + Vector3.up * 0.2f, new Color(1f, 0.7f, 0.2f), 10, 6f);
                    _fires.Add(new Fire_ { Position = point, Left = life, Radius = radius });
                    if (!Awakened) continue;
                    Battle.Vfx.Ring(point, radius * 1.2f, new Color(1f, 0.55f, 0.12f));
                    HitAll(point, radius * 1.1f, 26f * Battle.Power, 6f);
                }
                Battle.Vfx.Light(Battle.Player.position + toward * 4f + Vector3.up, new Color(2.2f, 0.8f, 0.15f), 9f, 0.6f);
            }
            GameAudio.Play("magma", 0.7f, 0.1f);
            GameAudio.Character("Vargo", "especial", 0.75f, 3f);
            return true;
        }
    }

    /// <summary>Couraça de brasa: queima quem encosta e reduz o dano recebido.</summary>
    public sealed class IgneousShell : Weapon
    {
        private static readonly Color Ember = new Color(1f, 0.4f, 0.08f, 0.55f);

        private GroundDisc _field;
        private float _counter;

        protected override float Interval => 0.5f;
        protected override string[] Steps => new[]
        {
            "Reduz 12% do dano recebido e queima mais forte.",
            "Reduz 18% do dano recebido e alcança mais longe.",
            "Reduz 24% do dano recebido e queima mais forte.",
            "DESPERTAR: reduz 30%, e ao levar um golpe a couraça explode em volta."
        };

        protected override void Changed()
        {
            Battle.Hero.Shell = 0.06f * Level;
            if (Level != 1) return;
            Battle.Hero.Hurt += Retaliate;
        }

        private float Radius => (2.4f + 0.28f * Level) * Battle.Hero.Area;

        public override void Tick(float deltaTime)
        {
            _counter -= deltaTime;
            if (_field == null || !_field.Active) _field = Battle.Vfx.Field(Battle.Player, Radius, Ember, 1.4f);
            _field.Renew(Radius);
            base.Tick(deltaTime);
        }

        private void Retaliate()
        {
            if (!Awakened || _counter > 0f) return;
            _counter = 2f;
            float radius = 5f * Battle.Hero.Area;
            Vector3 center = Battle.Player.position;
            Battle.Vfx.Ring(center, radius, new Color(1f, 0.5f, 0.1f), 0.45f);
            Battle.Vfx.Pool(center, radius * 0.6f, new Color(1f, 0.36f, 0.04f, 0.8f), 1f);
            Battle.Vfx.Sparks(center + Vector3.up * 0.5f, new Color(1f, 0.6f, 0.15f), 40, 11f, 0.32f);
            Battle.Vfx.Light(center + Vector3.up, new Color(2.6f, 0.9f, 0.2f), radius * 2.5f, 0.5f);
            HitAll(center, radius, 55f * Battle.Power, 16f);
            foreach (Enemy enemy in Battle.Targets) Battle.Horde.Ignite(enemy, 14f * Battle.Power, 3f);
            Battle.Camera.Shake(0.22f, 0.35f);
            GameAudio.Play("erupcao", 0.45f, 0.1f, 1f);
        }

        protected override bool Fire()
        {
            float radius = Radius;
            Vector3 center = Battle.Player.position;
            for (int i = 0; i < 10; i++)
            {
                float angle = Random.value * Mathf.PI * 2f;
                Vector3 p = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                p.y = Battle.Ground.Height(p.x, p.z) + 0.3f;
                Battle.Vfx.Sparks(p, new Color(1f, 0.4f, 0.08f), 1, 1.6f, 0.3f);
            }
            HitAll(center, radius, (6f + 3.5f * Level) * Battle.Power, 1.5f);
            foreach (Enemy enemy in Battle.Targets) Battle.Horde.Ignite(enemy, (2f + Level) * Battle.Power, 1.2f);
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
        protected override float Damage => 13f + 3f * (Level - 1);
        protected override float Splash => 1.1f + 0.1f * Level;
        protected override float Size => 0.46f;
        protected override int Bounces => Awakened ? 4 : 1 + Level / 2;
        /// <summary>Quanto o dano cresce a cada quique.</summary>
        public float Growth => Awakened ? 1.12f : 1f;
        protected override string[] Steps => new[]
        {
            "+3 de dano e mais 1 quique.",
            "Lança 2 orbes de uma vez.",
            "+3 de dano e mais 1 quique.",
            "DESPERTAR: 3 orbes com 4 quiques, cada quique 12% mais forte que o anterior."
        };

        public override void Landed(Vector3 center, float splash, List<Enemy> struck) =>
            Battle.Vfx.Light(center, new Color(1.6f, 1.15f, 0.25f), splash * 4f, 0.22f);
    }

    /// <summary>O bastão roda em volta dele e arremessa quem estiver perto.</summary>
    public sealed class StaffSpin : Weapon
    {
        private static readonly Color Gold = new Color(1f, 0.74f, 0.2f);
        private float _echo = -1f;

        protected override float Interval => 2.3f - 0.2f * Level;
        protected override string[] Steps => new[]
        {
            "+7 de dano e giro mais largo.",
            "+7 de dano, e quem é arremessado fica tonto.",
            "+7 de dano e recarga mais rápida.",
            "DESPERTAR: o giro solta uma segunda onda, com quase o dobro do alcance."
        };

        private float Radius => (2.8f + 0.3f * Level) * Battle.Hero.Area;

        public override void Tick(float deltaTime)
        {
            if (_echo > 0f && (_echo -= deltaTime) <= 0f)
            {
                float radius = Radius * 1.8f;
                Vector3 center = Battle.Player.position;
                Battle.Vfx.Ring(center, radius, new Color(1f, 0.85f, 0.35f), 0.5f);
                Battle.Vfx.Whirl(Battle.Player, radius, Gold, 0.4f);
                Battle.Vfx.Light(center + Vector3.up, new Color(2f, 1.4f, 0.4f), radius * 2f, 0.4f);
                HitAll(center, radius, (15f + 7f * Level) * 0.7f * Battle.Power, 15f);
                Battle.Camera.Shake(0.16f, 0.25f);
            }
            base.Tick(deltaTime);
        }

        protected override bool Fire()
        {
            float radius = Radius;
            Vector3 center = Battle.Player.position;
            if (Battle.Horde.Nearest(center, radius + 0.4f) == null) return false;

            Battle.Controller.Flourish("Attack", 0.45f);
            Battle.Vfx.Whirl(Battle.Player, radius, Gold, 0.45f);
            Battle.Vfx.Ring(center, radius, Gold);
            HitAll(center, radius, (15f + 7f * Level) * Battle.Power, 13f);
            if (Level >= 3) foreach (Enemy enemy in Battle.Targets) Battle.Horde.Stun(enemy, 0.5f);
            if (Awakened) _echo = 0.3f;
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

        protected override float Interval => 6.4f - 0.45f * Level;
        private float Reach => (15f + 1.6f * Level) * Battle.Hero.Area;
        private float Radius => (0.55f + 0.06f * Level + (Awakened ? 0.45f : 0f)) * Mathf.Sqrt(Battle.Hero.Area);
        protected override string[] Steps => new[]
        {
            "+5 de dano por batida e feixe mais longo.",
            "O Bonk só recebe metade do dano enquanto dispara.",
            "+5 de dano por batida e recarga mais rápida.",
            "DESPERTAR: feixe com o dobro da largura, que segue os inimigos."
        };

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
            if (Level >= 3) Battle.Hero.Guard = 0.5f;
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
                if (_target != null && _target.Alive) Face(_target, 420f * deltaTime);
                wave.Charge(hands, _time / _fireAt, Radius);
                return;
            }

            if (!_fired)
            {
                _fired = true;
                _hitWait = 0f;
                Aim();
                GameAudio.Character("Bonk", "especial", 0.8f, 3f);
                Battle.Vfx.Ring(Battle.Player.position, 2.2f, new Color(0.45f, 0.75f, 1f));
                Battle.Camera.Shake(0.12f, _endAt - _fireAt);
            }

            if (_time < _duration)
            {
                if (Awakened && _time < _endAt)
                {
                    Enemy next = Battle.Horde.Nearest(Battle.Player.position + _direction * 6f, 9f);
                    if (next != null) Face(next, 75f * deltaTime);
                    Aim();
                }
                float grow = Mathf.Clamp01((_time - _fireAt) / 0.18f);
                float fade = _time < _endAt ? 1f : 1f - Mathf.Clamp01((_time - _endAt) / Mathf.Max(0.05f, _duration - _endAt));
                wave.Beam(hands, _direction, Reach, Radius, grow, fade);
                if (_time < _endAt) Damage(hands, grow);
                return;
            }

            wave.Hide();
            Battle.Hero.Guard = 0f;
            _time = -1f;
        }

        private void Face(Enemy enemy, float degrees)
        {
            Vector3 to = enemy.Position - Battle.Player.position;
            to.y = 0f;
            if (to.sqrMagnitude > 0.01f)
                Battle.Player.rotation = Quaternion.RotateTowards(Battle.Player.rotation, Quaternion.LookRotation(to), degrees);
        }

        private void Aim()
        {
            _direction = Battle.Player.forward;
            _direction.y = 0f;
            _direction.Normalize();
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
            float damage = (13f + 5f * Level) * Battle.Power;
            foreach (Enemy enemy in _struck)
            {
                Battle.Strike(this, enemy, damage, _direction * 3.5f);
                Struck++;
            }
            for (int i = 1; i <= 3; i++)
                Battle.Vfx.Light(origin + _direction * (reach * i / 3.5f), new Color(0.5f, 1.1f, 2f), 7f, 0.2f);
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
