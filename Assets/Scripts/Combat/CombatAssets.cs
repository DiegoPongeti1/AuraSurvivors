using System;
using UnityEngine;

namespace AuraSurvivors.Combat
{
    [Serializable]
    public sealed class EnemyType
    {
        public string name;
        public GameObject prefab;
        public float health = 20f;
        public float speed = 3f;
        public float damage = 8f;
        public float radius = 0.4f;
        public float height = 1.2f;
        public int experience = 1;
        [Tooltip("Segundos de partida até começar a aparecer")] public float firstAppears;
        [Tooltip("Peso no sorteio")] public float weight = 1f;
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
