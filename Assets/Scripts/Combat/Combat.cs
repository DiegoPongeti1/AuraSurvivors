using System;
using System.Collections.Generic;
using AuraSurvivors.Audio;
using AuraSurvivors.Characters;
using AuraSurvivors.Game;
using AuraSurvivors.UI;
using UnityEngine;
using Random = UnityEngine.Random;

namespace AuraSurvivors.Combat
{
    /// <summary>Uma das opções oferecidas ao subir de nível.</summary>
    public sealed class Upgrade
    {
        public string Title, Description, Detail;
        /// <summary>Desenho da carta (ver UiIcons).</summary>
        public string Icon;
        /// <summary>Nível que a carta dá e o máximo, para as bolinhas da carta.</summary>
        public int Level, Max;
        /// <summary>É um golpe do personagem; e se é o nível que o desperta.</summary>
        public bool Weapon, Awakening;
        public Action Apply;
    }

    /// <summary>Junta as peças do combate: inimigos, golpes, experiência e melhorias.</summary>
    public sealed class CombatDirector : MonoBehaviour
    {
        private readonly Weapon[] _weapons = new Weapon[3];
        private readonly List<(string icon, int level)> _passives = new List<(string icon, int level)>();
        private readonly Dictionary<string, int> _taken = new Dictionary<string, int>();
        private CharacterDefinition _character;
        private Battle _battle;

        public Hero Hero { get; private set; }
        public EnemyHorde Horde { get; private set; }
        public ExperienceGems Gems { get; private set; }
        public EnergyOrbs Orbs { get; private set; }
        public DamageNumbers Numbers { get; private set; }
        public Difficulty Mode { get; private set; }
        public int Level { get; private set; } = 1;
        public int Experience { get; private set; }
        public int Needed => Mathf.RoundToInt(3f + Level * 3f + Level * Level * 0.62f);
        public int PendingChoices { get; private set; }
        public float Elapsed => Horde.Elapsed;
        public CombatVfx Vfx => _battle.Vfx;
        public ArenaGround Ground => _battle.Ground;
        public CharacterDefinition Character => _character;
        public PlayerTransformation Transformation => _battle.Transformation;

        public Weapon Weapon(int slot) => _weapons[slot];

        /// <summary>Atributos já escolhidos: ícone e nível, na ordem em que vieram.</summary>
        public IReadOnlyList<(string icon, int level)> Passives => _passives;

        public void Init(CharacterDefinition character, CombatAssets assets, PlayerController controller,
            PlayerTransformation transformation, FollowCamera follow, Difficulty mode)
        {
            _character = character;
            Mode = mode;
            var ground = new ArenaGround();
            Hero = new Hero(character) { Regeneration = 0.35f * mode.Healing };
            var vfx = new GameObject("Efeitos").AddComponent<CombatVfx>();
            vfx.Init(assets, ground);
            Horde = new GameObject("Inimigos").AddComponent<EnemyHorde>();
            Horde.Init(assets, ground, controller.transform, mode, vfx);
            Orbs = new GameObject("Orbes").AddComponent<EnergyOrbs>();
            Gems = new GameObject("Cristais").AddComponent<ExperienceGems>();
            Gems.Init(ground, controller.transform, Hero, vfx);
            Numbers = new GameObject("NumerosDeDano").AddComponent<DamageNumbers>();
            Numbers.Init(UiFactory.Font, follow.GetComponent<Camera>());

            _battle = new Battle
            {
                Player = controller.transform, Controller = controller, Transformation = transformation,
                Hero = Hero, Horde = Horde, Vfx = vfx, Ground = ground, Orbs = Orbs, Camera = follow
            };
            Orbs.Init(_battle, assets, character.id);
            transformation.Bind(Hero, mode);

            Horde.Attacked += Hero.Take;
            Horde.Killed += Fell;
            Horde.Damaged += Numbers.Hit;
            Horde.Attacks.Shook += follow.Shake;
            Hero.Healed += amount => Numbers.Heal(controller.transform.position + Vector3.up * 2.2f, amount);
            Gems.Collected += Gain;
            Learn(0);
        }

        /// <summary>Um inimigo caiu: faíscas, cristais e, com sorte, cura.</summary>
        private void Fell(Enemy enemy)
        {
            CombatVfx vfx = _battle.Vfx;
            EnemyType type = enemy.Type;
            Vector3 position = enemy.Position, chest = enemy.Chest;
            if (type.Boss)
            {
                for (int i = 0; i < 4; i++) vfx.Ring(position, 5f + i * 3.5f, Color.Lerp(type.spark, Color.white, 0.3f), 0.5f + i * 0.15f);
                vfx.Sparks(chest, type.spark, 90, 15f, 0.5f);
                vfx.Sparks(chest, Color.white, 40, 11f, 0.3f);
                vfx.Light(chest, type.spark * 4f, 30f, 1.2f);
                _battle.Camera.Shake(0.6f, 1.1f);
                GameAudio.Play("erupcao", 0.7f, 0f);
                for (int i = 0; i < 12; i++)
                {
                    float angle = i * Mathf.PI / 6f;
                    Gems.Drop(position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 3f, type.experience / 12);
                }
                Gems.DropHeal(position + Vector3.right);
                Gems.DropHeal(position + Vector3.left);
                Gems.DropMagnet(position);
                _battle.Transformation.Charge(0.5f);
                return;
            }

            bool big = enemy.Elite || type.experience >= 8;
            vfx.Sparks(chest, type.spark, big ? 22 : 7, big ? 8f : 4.5f, big ? 0.32f : 0.24f);
            if (big)
            {
                vfx.Ring(position, enemy.Radius * 3f, type.spark, 0.4f);
                vfx.Light(chest, type.spark * 2f, 7f, 0.3f);
            }
            int experience = type.experience * (enemy.Elite ? 6 : 1);
            Gems.Drop(position, experience);
            // Quem está nas últimas tem mais sorte com a cura.
            float luck = (Hero.Health < Hero.MaxHealth * 0.35f ? 2.5f : 1f) * Mode.Healing;
            if (Random.value < (enemy.Elite ? 0.6f : 0.012f) * luck) Gems.DropHeal(position + Vector3.right * 0.6f);
            else if (Random.value < 0.0015f) Gems.DropMagnet(position + Vector3.right * 0.6f);
            _battle.Transformation.Charge(0.0035f + 0.0015f * experience);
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
                Hero.Heal(Hero.MaxHealth * 0.1f); // subir de nível dá um fôlego
            }
        }

        private void Learn(int slot)
        {
            _weapons[slot] = Combat.Weapon.Create(_character.id, slot);
            _weapons[slot].Bind(_battle);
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
                string icon = $"{_character.id}_{slot}";
                if (weapon == null)
                    weapons.Add(new Upgrade
                    {
                        Title = info.name, Description = info.description, Detail = "NOVO GOLPE", Icon = icon,
                        Level = 1, Max = Combat.Weapon.MaxLevel, Weapon = true, Apply = () => Learn(index)
                    });
                else if (weapon.Level < Combat.Weapon.MaxLevel)
                {
                    bool last = weapon.Level + 1 == Combat.Weapon.MaxLevel;
                    weapons.Add(new Upgrade
                    {
                        Title = info.name, Description = weapon.NextStep.Replace("DESPERTAR: ", ""),
                        Detail = last ? "DESPERTAR" : $"NÍVEL {weapon.Level} → {weapon.Level + 1}", Icon = icon,
                        Level = weapon.Level + 1, Max = Combat.Weapon.MaxLevel, Weapon = true, Awakening = last,
                        Apply = weapon.Upgrade
                    });
                }
            }

            Passive(options, "Força", "Todos os golpes causam 12% mais dano.", 6, "forca", () => Hero.Damage *= 1.12f);
            Passive(options, "Fôlego", "Os golpes recarregam 8% mais rápido.", 5, "folego", () => Hero.Cooldown *= 0.92f);
            Passive(options, "Alcance", "Os golpes cobrem uma área 12% maior.", 4, "alcance", () => Hero.Area *= 1.12f);
            Passive(options, "Precisão", "Mais 7% de chance de um golpe causar o dobro do dano.", 5, "precisao", () => Hero.Critical += 0.07f);
            Passive(options, "Pés ligeiros", "Você se move 8% mais rápido.", 4, "pes", () => Hero.MoveSpeed *= 1.08f);
            Passive(options, "Vigor", "+25 de vida máxima e cura 25.", 5, "vigor", () => Hero.Grow(25f));
            Passive(options, "Casca grossa", "Recebe 7% menos dano.", 4, "casca", () => Hero.Armor += 0.07f);
            Passive(options, "Recuperação", "Recupera 0,8 de vida por segundo.", 4, "recuperacao", () => Hero.Regeneration += 0.8f);
            Passive(options, "Magnetismo", "Puxa cristais de 40% mais longe.", 3, "magnetismo", () => Hero.PickupRadius *= 1.4f);
            Passive(options, "Aura plena", "Transformado, a aura se gasta 20% mais devagar.", 3, "aura", () => Hero.AuraSpending *= 0.8f);

            var result = new List<Upgrade>();
            // Sempre que possível, uma das três opções é um golpe.
            if (weapons.Count > 0) result.Add(Draw(weapons));
            options.AddRange(weapons);
            while (result.Count < 3 && options.Count > 0) result.Add(Draw(options));
            if (result.Count == 0)
                result.Add(new Upgrade
                {
                    Title = "Alento", Description = "Recupera 40 de vida.", Detail = "CURA", Icon = "vigor",
                    Apply = () => Hero.Restore(40f)
                });
            return result;
        }

        private void Passive(List<Upgrade> list, string title, string description, int limit, string icon, Action effect)
        {
            _taken.TryGetValue(title, out int level);
            if (level >= limit) return;
            list.Add(new Upgrade
            {
                Title = title, Description = description, Detail = "ATRIBUTO", Icon = icon, Level = level + 1, Max = limit,
                Apply = () =>
                {
                    _taken[title] = level + 1;
                    int at = _passives.FindIndex(p => p.icon == icon);
                    if (at < 0) _passives.Add((icon, 1));
                    else _passives[at] = (icon, level + 1);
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
            if (upgrade.Awakening)
            {
                Vector3 here = _battle.Player.position;
                Vfx.Ring(here, 8f, _character.auraColor, 0.7f);
                Vfx.Sparks(here + Vector3.up, _character.auraColor, 60, 10f, 0.35f);
                Vfx.Light(here + Vector3.up, _character.auraColor * 3f, 16f, 0.8f);
                _battle.Camera.Shake(0.25f, 0.5f);
                GameAudio.Play("transformar", 0.6f, 0f);
            }
            GameAudio.Play("ui_clicar", 0.8f);
            GameAudio.Character(_character.id, "escolher", 0.7f, 0.6f);
        }
    }
}
