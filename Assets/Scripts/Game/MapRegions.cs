using System;
using UnityEngine;

namespace AuraSurvivors.Game
{
    /// <summary>Os lugares com nome do mapa; o HUD anuncia cada um quando o jogador entra.</summary>
    public sealed class MapRegions : MonoBehaviour
    {
        [Serializable]
        public struct Region
        {
            public string name;
            public Vector2 center;
            public float radius;
        }

        [SerializeField] private string mapName = "VALE DA BRASA";
        [SerializeField] private Region[] regions;

        public Region[] All => regions;
        public string MapName => mapName;

        public void Configure(Region[] list, string name = "VALE DA BRASA")
        {
            regions = list;
            mapName = name;
        }

        /// <summary>Nome do lugar em que o ponto está, ou null em campo aberto.</summary>
        public string At(Vector3 position)
        {
            foreach (Region region in regions)
                if ((new Vector2(position.x, position.z) - region.center).sqrMagnitude <= region.radius * region.radius)
                    return region.name;
            return null;
        }
    }
}
