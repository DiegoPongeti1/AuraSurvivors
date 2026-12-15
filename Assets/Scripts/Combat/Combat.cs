using System;
using System.Collections.Generic;
using AuraSurvivors.Audio;
using AuraSurvivors.Characters;
using AuraSurvivors.Game;
using UnityEngine;
using Random = UnityEngine.Random;

namespace AuraSurvivors.Combat
{
    /// <summary>Uma das opções oferecidas ao subir de nível.</summary>
    public sealed class Upgrade
    {
        public string Title, Description, Detail;
        public Action Apply;
    }

    /// <summary>Junta as peças do combate: inimigos, golpes, experiência e melhorias.</summary>
    public sealed class CombatDirector : MonoBehaviour
    {
        private readonly Weapon[] _weapons = new Weapon[3];
        private readonly Dictionary<string, int> _taken = new Dictionary<string, int>();
        private CharacterDefinition _character;
        private Battle _battle;

        public Hero Hero { get; private set; }
        public EnemyHorde Horde { get; private set; }
        public ExperienceGems Gems { get; private set; }
        public EnergyOrbs Orbs { get; private set; }
        public int Level { get; private set; } = 1;
        public int Experience { get; private set; }
        public int Needed => Mathf.RoundToInt(5f + Level * 4f + Level * Level * 0.4f);
        public int PendingChoices { get; private set; }
        public float Elapsed => Horde.Elapsed;
        public CombatVfx Vfx => _battle.Vfx;
        public ArenaGround Ground => _battle.Ground;

        public Weapon Weapon(int slot) => _weapons[slot];

        public void Init(CharacterDefinition character, CombatAssets assets, PlayerController controller,
            PlayerTransformation transformation)
        {
            _character = character;
            var ground = new ArenaGround();
            Hero = new Hero(character);
            Horde = new GameObject("Inimigos").AddComponent<EnemyHorde>();
            Horde.Init(assets, ground, controller.transform);
            var vfx = new GameObject("Efeitos").AddComponent<CombatVfx>();
            vfx.Init(assets, ground);
            Orbs = new GameObject("Orbes").AddComponent<EnergyOrbs>();
            Gems = new GameObject("Cristais").AddComponent<ExperienceGems>();
            Gems.Init(assets.gem, ground, controller.transform, Hero);

            _battle = new Battle
            {
                Player = controller.transform, Controller = controller, Transformation = transformation,
                Hero = Hero, Horde = Horde, Vfx = vfx, Ground = ground, Orbs = Orbs
            };
            Orbs.Init(_battle, assets, character.id);

            Horde.Attacked += Hero.Take;
            Horde.Killed += (position, value) =>
            {
                vfx.Sparks(position + Vector3.up * 0.5f, new Color(1f, 0.45f, 0.15f), 6, 4f, 0.25f);
                Gems.Drop(position, value);
            };
            Gems.Collected += Gain;
            Learn(0);
        }

        public void Gain(int amount)
        {
            if (Hero.Dead) return;
            Experience += amount;
            while (Experience >= Needed)
            {
                Experience -= Needed;
                Level++;
                PendingChoices++;
            }
        }

        private void Learn(int slot)
        {
            _weapons[slot] = Combat.Weapon.Create(_character.id, slot);
            _weapons[slot].Bind(_battle);
            // Aplica o efeito passivo do nível 1 (a couraça, por exemplo).
            if (_weapons[slot] is IgneousShell) Hero.Armor = 0.08f;
        }

        private void Update()
        {
            float deltaTime = Time.deltaTime;
            if (deltaTime <= 0f || Hero == null || Hero.Dead) return;
            Hero.Heal(Hero.Regeneration * deltaTime);
            _battle.Controller.SpeedScale = Hero.MoveSpeed;
            foreach (Weapon weapon in _weapons)
                weapon?.Tick(deltaTime);
        }

        /// <summary>Sorteia até três melhorias diferentes.</summary>
        public List<Upgrade> Choices()
        {
            var options = new List<Upgrade>();
            var weapons = new List<Upgrade>();
            for (int slot = 0; slot < _weapons.Length && slot < _character.abilities.Length; slot++)
            {
                int index = slot;
                Weapon weapon = _weapons[slot];
                AbilityInfo info = _character.abilities[slot];
                if (weapon == null)
                    weapons.Add(new Upgrade
                    {
                        Title = info.name, Description = info.description, Detail = "NOVO GOLPE",
                        Apply = () => Learn(index)
                    });
                else if (weapon.Level < Combat.Weapon.MaxLevel)
                    weapons.Add(new Upgrade
                    {
                        Title = info.name, Description = "Mais dano, alcance ou frequência.",
                        Detail = $"NÍVEL {weapon.Level} → {weapon.Level + 1}", Apply = weapon.Upgrade
                    });
            }

            Passive(options, "Força", "Todos os golpes causam 12% mais dano.", 6, () => Hero.Damage *= 1.12f);
            Passive(options, "Fôlego", "Os golpes recarregam 8% mais rápido.", 5, () => Hero.Cooldown *= 0.92f);
            Passive(options, "Alcance", "Os golpes cobrem uma área 12% maior.", 4, () => Hero.Area *= 1.12f);
            Passive(options, "Pés ligeiros", "Você se move 8% mais rápido.", 4, () => Hero.MoveSpeed *= 1.08f);
            Passive(options, "Vigor", "+25 de vida máxima e cura 25.", 5, () => Hero.Grow(25f));
            Passive(options, "Magnetismo", "Puxa cristais de 40% mais longe.", 3, () => Hero.PickupRadius *= 1.4f);
            Passive(options, "Recuperação", "Recupera 0,8 de vida por segundo.", 4, () => Hero.Regeneration += 0.8f);

            var result = new List<Upgrade>();
            // Sempre que possível, uma das três opções é um golpe.
            if (weapons.Count > 0) result.Add(Draw(weapons));
            options.AddRange(weapons);
            while (result.Count < 3 && options.Count > 0) result.Add(Draw(options));
            if (result.Count == 0)
                result.Add(new Upgrade { Title = "Alento", Description = "Recupera 40 de vida.", Detail = "CURA", Apply = () => Hero.Heal(40f) });
            return result;
        }

        private void Passive(List<Upgrade> list, string title, string description, int limit, Action effect)
        {
            _taken.TryGetValue(title, out int level);
            if (level >= limit) return;
            list.Add(new Upgrade
            {
                Title = title, Description = description, Detail = $"ATRIBUTO {level + 1}/{limit}",
                Apply = () =>
                {
                    _taken[title] = level + 1;
                    effect();
                }
            });
        }

        private static Upgrade Draw(List<Upgrade> from)
        {
            int index = Random.Range(0, from.Count);
            Upgrade chosen = from[index];
            from.RemoveAt(index);
            return chosen;
        }

        public void Choose(Upgrade upgrade)
        {
            if (PendingChoices <= 0) return;
            PendingChoices--;
            upgrade.Apply();
            GameAudio.Play("ui_clicar", 0.8f);
            GameAudio.Character(_character.id, "escolher", 0.7f, 0.6f);
        }
    }
}
