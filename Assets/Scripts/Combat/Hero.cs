using System;
using AuraSurvivors.Audio;
using AuraSurvivors.Characters;
using UnityEngine;

namespace AuraSurvivors.Combat
{
    /// <summary>Vida e atributos do personagem durante a partida.</summary>
    public sealed class Hero
    {
        private const float Mercy = 0.35f; // folga depois de cada golpe

        private readonly string _id;
        private float _protectedUntil, _lastHit;

        public float MaxHealth { get; private set; }
        public float Health { get; private set; }
        public float Damage = 1f;
        public float Cooldown = 1f;
        public float Area = 1f;
        public float MoveSpeed = 1f;
        public float PickupRadius = 3.2f;
        public float Regeneration;
        /// <summary>Chance de um golpe causar o dobro do dano.</summary>
        public float Critical = 0.05f;
        /// <summary>Parte do dano que não passa: melhorias e couraça do Vargo somam até 60%.</summary>
        public float Armor, Shell;
        /// <summary>Proteção de momento, à parte do limite acima (Bonk disparando a Onda Celeste).</summary>
        public float Guard;
        /// <summary>Quanto mais devagar a aura se gasta transformado (1 é o normal).</summary>
        public float AuraSpending = 1f;
        public float DamageTaken { get; private set; }
        public bool Dead => Health <= 0f;

        public event Action Hurt;
        public event Action Died;
        /// <summary>Recuperou vida de uma vez (cura do chão), não a recuperação contínua.</summary>
        public event Action<float> Healed;

        public Hero(CharacterDefinition character)
        {
            _id = character.id;
            MaxHealth = Health = 60f + character.vitality * 10f;
            Damage = 0.7f + character.strength * 0.05f;
            Cooldown = 1.15f - character.energy * 0.025f;
        }

        public void Take(float amount)
        {
            if (Dead) return;
            amount *= (1f - Mathf.Clamp(Armor + Shell, 0f, 0.6f)) * (1f - Guard);
            // Durante a folga só passa o que exceder o último golpe: um arranhão não anula uma pancada.
            if (Time.time < _protectedUntil)
            {
                float extra = amount - _lastHit;
                if (extra <= 0f) return;
                _lastHit = amount;
                amount = extra;
            }
            else
            {
                _lastHit = amount;
                _protectedUntil = Time.time + Mercy;
            }
            DamageTaken += Mathf.Min(amount, Health);
            Health = Mathf.Max(0f, Health - amount);
            if (Health > 0f) GameAudio.Character(_id, "dano", 0.85f, 0.6f);
            Hurt?.Invoke();
            if (Dead) Died?.Invoke();
        }

        public void Heal(float amount)
        {
            if (!Dead) Health = Mathf.Min(MaxHealth, Health + amount);
        }

        /// <summary>Cura de uma vez, com aviso na tela.</summary>
        public void Restore(float amount)
        {
            if (Dead) return;
            Heal(amount);
            Healed?.Invoke(amount);
        }

        public void Grow(float amount)
        {
            MaxHealth += amount;
            Heal(amount);
        }
    }
}
