using UnityEngine;

namespace AuraSurvivors.Game
{
    /// <summary>
    /// Os três modos de jogo. Cada número multiplica o valor do Médio, que é a referência do
    /// equilíbrio; mude aqui e o combate inteiro acompanha.
    /// </summary>
    public sealed class Difficulty
    {
        public const string Key = "dificuldade";

        public string Name, Description;
        public Color Color;
        /// <summary>Vida, dano e velocidade dos inimigos.</summary>
        public float Health, Damage, Speed;
        /// <summary>Quantos inimigos vêm e em que ritmo.</summary>
        public float Crowd;
        /// <summary>Velocidade com que os inimigos ficam mais fortes ao longo da partida.</summary>
        public float Pace;
        /// <summary>Chance de inimigo de elite e vida dos chefes.</summary>
        public float Elites, Boss;
        /// <summary>Tempo do aviso antes dos golpes fortes (maior é mais fácil de desviar).</summary>
        public float Warning;
        /// <summary>Gasto da aura transformado e chance de o inimigo deixar cura.</summary>
        public float AuraDrain, Healing;

        public static readonly Difficulty[] All =
        {
            new Difficulty
            {
                Name = "FÁCIL", Color = new Color(0.36f, 0.86f, 0.46f),
                Description = "Menos inimigos, golpes mais fracos e mais cura. Para conhecer os personagens.",
                Health = 0.75f, Damage = 0.6f, Speed = 0.92f, Crowd = 0.75f, Pace = 0.85f, Elites = 0.5f, Boss = 0.65f,
                Warning = 1.3f, AuraDrain = 0.7f, Healing = 1.8f
            },
            new Difficulty
            {
                Name = "MÉDIO", Color = new Color(1f, 0.76f, 0.24f),
                Description = "O equilíbrio pensado para o jogo: dá para respirar, mas não para parar.",
                Health = 1f, Damage = 1f, Speed = 1f, Crowd = 1f, Pace = 1f, Elites = 1f, Boss = 1f,
                Warning = 1f, AuraDrain = 1f, Healing = 1f
            },
            new Difficulty
            {
                Name = "DIFÍCIL", Color = new Color(1f, 0.34f, 0.30f),
                Description = "Horda maior, mais rápida e cheia de elites; os chefes avisam menos antes de bater.",
                Health = 1.12f, Damage = 1.15f, Speed = 1.05f, Crowd = 1.12f, Pace = 1.3f, Elites = 2f, Boss = 1.5f,
                Warning = 0.8f, AuraDrain = 1.25f, Healing = 0.75f
            }
        };

        public static int Index
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt(Key, 1), 0, All.Length - 1);
            set => PlayerPrefs.SetInt(Key, Mathf.Clamp(value, 0, All.Length - 1));
        }

        public static Difficulty Current => All[Index];

        // ------------------------------------------------------------ recordes

        /// <summary>Partidas de teste não contam para os melhores tempos do jogador.</summary>
        public static bool Practice;

        private static string RecordKey(string map, int index) => $"recorde_{map}_{index}";

        /// <summary>Melhor tempo, em segundos, naquele mapa e modo (0 se nunca jogou).</summary>
        public static int Record(string map, int index) => PlayerPrefs.GetInt(RecordKey(map, index), 0);

        /// <summary>Guarda o tempo se for o melhor; devolve se bateu o recorde.</summary>
        public static bool Submit(string map, int index, int seconds)
        {
            if (Practice || seconds <= Record(map, index)) return false;
            PlayerPrefs.SetInt(RecordKey(map, index), seconds);
            PlayerPrefs.Save();
            return true;
        }
    }
}
