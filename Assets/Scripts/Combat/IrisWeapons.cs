using System.Collections.Generic;
using AuraSurvivors.Audio;
using UnityEngine;

namespace AuraSurvivors.Combat
{
    // ------------------------------------------------------------ Iris

    /// <summary>Floco de gelo que estilhaça no alvo.</summary>
    public sealed class IceOrb : OrbWeapon
    {
        protected override string Id => "Iris";
        protected override float Interval => 1.25f - 0.07f * Level;
        protected override float Damage => 15f + 5f * (Level - 1);
        protected override float Splash => 1.6f + 0.15f * Level;
        protected override float Size => 0.5f;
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
                    Battle.Vfx.Sparks(patch.Position + Vector3.up * 0.15f, new Color(0.85f, 0.97f, 1f), 2, 1.5f, 0.14f);
                }
                if (patch.Left <= 0f) _frost.RemoveAt(i);
                else _frost[i] = patch;
            }
            base.Tick(deltaTime);
        }

        protected override bool Fire()
        {
            float radius = (2.6f + 0.3f * Level) * Battle.Hero.Area;
            Vector3 center = Battle.Player.position;
            if (Battle.Horde.Nearest(center, radius + 0.5f) == null) return false;

            Battle.Controller.Flourish("Special", 0.55f);
            Battle.Vfx.Ring(center, radius, Ice, 0.45f);
            Battle.Vfx.Ring(center, radius * 0.6f, Color.white, 0.3f);
            // Cristais que saltam do chão em volta.
            for (int i = 0; i < 10; i++)
            {
                float angle = i * Mathf.PI * 2f / 10f + Random.Range(-0.15f, 0.15f);
                Vector3 p = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius * Random.Range(0.55f, 0.95f);
                p.y = Battle.Ground.Height(p.x, p.z) + 0.2f;
                Battle.Vfx.Sparks(p, new Color(0.8f, 0.95f, 1f), 3, 5f, 0.2f);
            }
            HitAll(center, radius, (16f + 6f * Level) * Battle.Power, 10f);

            float life = 2.5f + 0.35f * Level;
            Vector3 ground = center;
            ground.y = Battle.Ground.Height(center.x, center.z);
            Battle.Vfx.Pool(ground, radius * 0.8f, new Color(0.62f, 0.9f, 1f, 0.55f), life);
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

        protected override float Interval => 2.2f - 0.15f * Level;

        protected override bool Fire()
        {
            float radius = (2.2f + 0.25f * Level) * Battle.Hero.Area;
            Vector3 center = Battle.Player.position;
            if (Battle.Horde.Nearest(center, radius + 0.4f) == null) return false;

            Battle.Vfx.Whirl(Battle.Player, radius, Snow, 0.6f);
            for (int i = 0; i < 16; i++)
            {
                float angle = Random.value * Mathf.PI * 2f;
                Vector3 p = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius * Random.Range(0.4f, 1f);
                p.y = Battle.Ground.Height(p.x, p.z) + Random.Range(0.3f, 1.6f);
                Battle.Vfx.Sparks(p, Snow, 1, 2.5f, 0.18f);
            }
            HitAll(center, radius, (8f + 4f * Level) * Battle.Power, 4f);
            GameAudio.Character("Iris", "nevasca", 0.55f, 0.8f);
            return true;
        }
    }
}
