using System.Collections.Generic;
using AuraSurvivors.Audio;
using UnityEngine;

namespace AuraSurvivors.Combat
{
    // ------------------------------------------------------------ Iris

    /// <summary>Floco de gelo que estilhaça no alvo e deixa quem foi atingido mais lento.</summary>
    public sealed class IceOrb : OrbWeapon
    {
        private static readonly Color Shard = new Color(0.75f, 0.95f, 1f);
        private readonly List<Enemy> _pierced = new List<Enemy>();

        protected override string Id => "Iris";
        protected override float Interval => 1.25f - 0.07f * Level;
        protected override float Damage => 15f + 4f * (Level - 1);
        protected override float Splash => 1.6f + 0.15f * Level;
        protected override float Size => 0.5f;
        protected override string[] Steps => new[]
        {
            "+4 de dano e lentidão mais forte.",
            "Lança 2 orbes de uma vez.",
            "+4 de dano e estouro maior.",
            "DESPERTAR: 3 orbes que congelam, e cada estouro atira 5 lascas nos vizinhos."
        };

        public override void Landed(Vector3 center, float splash, List<Enemy> struck)
        {
            foreach (Enemy enemy in struck)
            {
                Battle.Horde.Chill(enemy, 0.25f + 0.05f * Level, 1.8f);
                if (Awakened) Battle.Horde.Freeze(enemy, 0.8f);
            }
            Battle.Vfx.Light(center, new Color(0.7f, 1.3f, 1.8f), splash * 3f, 0.25f);
            if (!Awakened) return;
            _pierced.Clear();
            _pierced.AddRange(struck);
            for (int i = 0; i < 5; i++)
            {
                Enemy next = Battle.Horde.Nearest(center, 7f, _pierced);
                if (next == null) break;
                _pierced.Add(next);
                Battle.Vfx.Lightning(center, next.Chest, Shard, 0.24f);
                Battle.Vfx.Sparks(next.Chest, Shard, 5, 4f, 0.16f);
                Battle.Strike(this, next, Damage * 0.55f * Battle.Power, Vector3.zero);
                Battle.Horde.Chill(next, 0.4f, 1.5f);
            }
        }
    }

    /// <summary>
    /// Pancada do tacape no chão: uma onda de gelo que empurra quem está perto e deixa
    /// uma placa congelada que continua ferindo quem pisa nela.
    /// </summary>
    public sealed class GlacialSmash : Weapon
    {
        private static readonly Color Ice = new Color(0.55f, 0.88f, 1f);

        private struct Frost { public Vector3 Position; public float Left, Radius, Next; }

        private readonly List<Frost> _frost = new List<Frost>();

        protected override float Interval => 3.0f - 0.18f * Level;
        protected override string[] Steps => new[]
        {
            "+6 de dano e onda mais larga.",
            "Quem leva a pancada fica congelado por 0,8 s.",
            "+6 de dano e placa de gelo que dura mais.",
            "DESPERTAR: estacas gigantes rompem o chão e congelam por 1,5 s."
        };

        public override void Tick(float deltaTime)
        {
            for (int i = _frost.Count - 1; i >= 0; i--)
            {
                Frost patch = _frost[i];
                patch.Left -= deltaTime;
                patch.Next -= deltaTime;
                if (patch.Next <= 0f)
                {
                    patch.Next = 0.5f;
                    HitAll(patch.Position, patch.Radius, (4f + 2f * Level) * Battle.Power, 0f);
                    foreach (Enemy enemy in Battle.Targets) Battle.Horde.Chill(enemy, 0.4f, 0.9f);
                    Battle.Vfx.Sparks(patch.Position + Vector3.up * 0.15f, new Color(0.85f, 0.97f, 1f), 2, 1.5f, 0.14f);
                }
                if (patch.Left <= 0f) _frost.RemoveAt(i);
                else _frost[i] = patch;
            }
            base.Tick(deltaTime);
        }

        protected override bool Fire()
        {
            float radius = (2.6f + 0.3f * Level + (Awakened ? 1f : 0f)) * Battle.Hero.Area;
            Vector3 center = Battle.Player.position;
            if (Battle.Horde.Nearest(center, radius + 0.5f) == null) return false;

            Battle.Controller.Flourish("Special", 0.55f);
            Battle.Vfx.Ring(center, radius, Ice, 0.45f);
            Battle.Vfx.Ring(center, radius * 0.6f, Color.white, 0.3f);
            Battle.Vfx.Light(center + Vector3.up, new Color(0.8f, 1.5f, 2.2f), radius * 2.4f, 0.4f);
            // Cristais que saltam do chão em volta.
            Battle.Vfx.Spikes(center, radius * 0.95f, Awakened ? 18 : 7 + Level, Awakened ? 1.4f : 0.8f);
            for (int i = 0; i < 10; i++)
            {
                float angle = i * Mathf.PI * 2f / 10f + Random.Range(-0.15f, 0.15f);
                Vector3 p = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius * Random.Range(0.55f, 0.95f);
                p.y = Battle.Ground.Height(p.x, p.z) + 0.2f;
                Battle.Vfx.Sparks(p, new Color(0.8f, 0.95f, 1f), 3, 5f, 0.2f);
            }
            HitAll(center, radius, (16f + 6f * Level) * (Awakened ? 1.35f : 1f) * Battle.Power, 10f);
            if (Level >= 3) foreach (Enemy enemy in Battle.Targets) Battle.Horde.Freeze(enemy, Awakened ? 1.5f : 0.8f);
            if (Awakened) Battle.Camera.Shake(0.2f, 0.3f);

            float life = 2.5f + 0.35f * Level;
            Vector3 ground = Battle.OnGround(center);
            Battle.Vfx.Frost(ground, radius * 0.8f, new Color(0.62f, 0.9f, 1f, 0.55f), life);
            _frost.Add(new Frost { Position = ground, Left = life, Radius = radius * 0.8f });

            GameAudio.Character("Iris", "pancada", 0.7f, 0.5f);
            GameAudio.Character("Iris", "especial", 0.7f, 3f);
            return true;
        }
    }

    /// <summary>Redemoinho de neve que gira em volta dela e corta quem chega perto.</summary>
    public sealed class Blizzard : Weapon
    {
        private static readonly Color Snow = new Color(0.82f, 0.95f, 1f);
        private GroundDisc _field;

        // No nível 5 a nevasca não para mais: cortes menores, sem intervalo.
        protected override float Interval => Awakened ? 0.5f : 2.2f - 0.15f * Level;
        protected override string[] Steps => new[]
        {
            "+6 de dano e redemoinho mais largo.",
            "+6 de dano, e o vento deixa os inimigos 35% mais lentos.",
            "+6 de dano e recarga mais rápida.",
            "DESPERTAR: a nevasca nunca mais para de girar em volta dela."
        };

        private float Radius => (2.5f + 0.28f * Level + (Awakened ? 0.6f : 0f)) * Battle.Hero.Area;

        public override void Tick(float deltaTime)
        {
            if (Awakened)
            {
                if (_field == null || !_field.Active)
                    _field = Battle.Vfx.Field(Battle.Player, Radius, new Color(0.62f, 0.88f, 1f, 0.75f), 1.4f);
                _field.Renew(Radius);
                if (Random.value < deltaTime * 24f)
                {
                    float angle = Random.value * Mathf.PI * 2f;
                    Vector3 p = Battle.Player.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (Radius * Random.Range(0.4f, 1f));
                    Battle.Vfx.Sparks(p + Vector3.up * Random.Range(0.3f, 1.6f), Snow, 1, 2f, 0.18f);
                }
            }
            base.Tick(deltaTime);
        }

        protected override bool Fire()
        {
            float radius = Radius;
            Vector3 center = Battle.Player.position;
            if (Battle.Horde.Nearest(center, radius + 0.4f) == null) return false;

            if (!Awakened)
            {
                Battle.Vfx.Whirl(Battle.Player, radius, Snow, 0.6f);
                Battle.Vfx.Field(Battle.Player, radius, new Color(0.62f, 0.88f, 1f, 0.8f), 0.7f);
                for (int i = 0; i < 16; i++)
                {
                    float angle = Random.value * Mathf.PI * 2f;
                    Vector3 p = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius * Random.Range(0.4f, 1f);
                    p.y = Battle.Ground.Height(p.x, p.z) + Random.Range(0.3f, 1.6f);
                    Battle.Vfx.Sparks(p, Snow, 1, 2.5f, 0.18f);
                }
            }
            HitAll(center, radius, (12f + 6f * Level) * (Awakened ? 0.5f : 1f) * Battle.Power, Awakened ? 1.5f : 4f);
            if (Level >= 3) foreach (Enemy enemy in Battle.Targets) Battle.Horde.Chill(enemy, 0.35f, 1.2f);
            GameAudio.Character("Iris", "nevasca", 0.55f, 0.8f);
            return true;
        }
    }
}
