using System;
using UnityEngine;

namespace AuraSurvivors.Characters
{
    [Serializable]
    public struct AbilityInfo
    {
        public string name;
        public string description;
    }

    [Serializable]
    public struct TransformationInfo
    {
        public string name;
        [Min(1)] public int masteryLevel;
    }

    /// <summary>Dados de um personagem jogável. Editável pelo Inspector.</summary>
    [CreateAssetMenu(menuName = "Aura Survivors/Personagem", fileName = "Personagem")]
    public sealed class CharacterDefinition : ScriptableObject
    {
        public string id;
        public int order;
        public string displayName;
        public string title;
        [TextArea] public string description;
        public Color auraColor = Color.white;
        public GameObject prefab;

        [Header("Atributos (1 a 10)")]
        [Range(1, 10)] public int vitality = 5;
        [Range(1, 10)] public int strength = 5;
        [Range(1, 10)] public int speed = 5;
        [Range(1, 10)] public int energy = 5;

        public AbilityInfo[] abilities;
        public TransformationInfo[] transformations;
    }
}
