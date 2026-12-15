using System;
using AuraSurvivors.Audio;
using AuraSurvivors.Characters;
using UnityEngine;

namespace AuraSurvivors.Combat
{
    /// <summary>Vida e atributos do personagem durante a partida.</summary>
    public sealed class Hero
    {
        private readonly string _id;
        private float _protectedUntil;

        public float MaxHealth { get; private set; }
        public float Health { get; private set; }
        public float Damage = 1f;
        public float Cooldown = 1f;
        public float Area = 1f;
        public float MoveSpeed = 1f;
        public float PickupRadius = 2.6f;
        public float Regeneration;
        public float Armor;
        public bool Dead => Health <= 0f;

        public event Action Hurt;
        public event Action Died;

        public Hero(CharacterDefinition character)
        {
            _id = character.id;
            MaxHealth = Health = 60f + character.vitality * 10f;
            Damage = 0.7f + character.strength * 0.05f;
            Cooldown = 1.15f - character.energy * 0.025f;
        }

        public void Take(float amount)
        {
            if (Dead || Time.time < _protectedUntil) return;
            _protectedUntil = Time.time + 0.35f;
            Health = Mathf.Max(0f, Health - amount * (1f - Mathf.Clamp(Armor, 0f, 0.6f)));
            if (Health > 0f) GameAudio.Character(_id, "dano", 0.85f, 0.6f);
            Hurt?.Invoke();
            if (Dead) Died?.Invoke();
        }

        public void Heal(float amount)
        {
            if (!Dead) Health = Mathf.Min(MaxHealth, Health + amount);
        }

        public void Grow(float amount)
        {
            MaxHealth += amount;
            Heal(amount);
        }
    }
}
