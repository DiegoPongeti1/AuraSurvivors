using System;
using UnityEngine;

namespace AuraSurvivors.Combat
{
    /// <summary>Como o inimigo ataca, além de machucar quem encosta nele.</summary>
    public enum EnemyAttack
    {
        Contact, // só persegue
        Leap,    // agacha e dá um bote
        Shoot,   // fica longe e arremessa em linha reta
        Lob,     // fica longe e cospe em arco, no lugar onde o jogador vai estar
        Slam,    // marca o chão e bate com tudo
        Boss     // alterna leque, pancada, chuva e chamado
    }

    [Serializable]
    public sealed class EnemyType
    {
        public string name;
        [Tooltip("Nome mostrado na barra de vida (chefes)")] public string title;
        public GameObject prefab;
        public EnemyAttack attack;
        [Tooltip("Golpes de gelo em vez de fogo")] public bool cold;
        public float health = 20f;
        public float speed = 3f;
        public float damage = 8f;
        public float radius = 0.4f;
        public float height = 1.2f;
        public int experience = 1;
        [Tooltip("Tamanho em relação ao modelo")] public float scale = 1f;
        [Tooltip("Cor das faíscas quando apanha")] public Color spark = new Color(1f, 0.45f, 0.15f);
        [Tooltip("Segundos de partida até começar a aparecer")] public float firstAppears;
        [Tooltip("Peso no sorteio")] public float weight = 1f;
        [Tooltip("Quantos podem estar vivos ao mesmo tempo (0: sem limite)")] public int limit;

        public bool Boss => attack == EnemyAttack.Boss;
        public bool Ranged => attack == EnemyAttack.Shoot || attack == EnemyAttack.Lob;
    }

    /// <summary>Tudo o que o combate usa; o montador do mapa preenche.</summary>
    [Serializable]
    public sealed class CombatAssets
    {
        public EnemyType[] enemies;
        public Material glow;   // partículas, anéis e poças (aditivo)
        public Material bolt;   // raios (aditivo)
        public Material gem;    // cristais de experiência
        public Material orbCore, orbHalo; // orbes de energia
        public Material rock;   // pedras em órbita da orbe de magma
        public Material lava;   // poças da erupção
        public Material beam;   // feixe da Onda Celeste (aditivo)
    }
}
