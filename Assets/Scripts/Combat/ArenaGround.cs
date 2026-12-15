using System.Collections.Generic;
using UnityEngine;

namespace AuraSurvivors.Combat
{
    /// <summary>
    /// Altura do terreno e obstáculos da arena, pré-calculados: centenas de inimigos consultam
    /// isto a cada quadro, o que seria caro com raios e colisores.
    /// </summary>
    public sealed class ArenaGround
    {
        public const float Radius = 104f;
        private const int Half = 112;
        private const float Cell = 4f;
        private const float Reach = 2.5f; // maior raio de corpo que consulta os obstáculos

        private readonly float[,] _height = new float[Half * 2 + 1, Half * 2 + 1];
        // Obstáculos (x, z, raio) separados por célula: cada corpo só confere os vizinhos.
        private readonly Dictionary<int, List<Vector3>> _cells = new Dictionary<int, List<Vector3>>();
        private readonly List<Rigidbody> _boulders = new List<Rigidbody>();

        public ArenaGround()
        {
            GameObject terrain = GameObject.Find("Terreno");
            Collider ground = terrain != null ? terrain.GetComponent<Collider>() : null;
            if (ground != null)
                for (int x = -Half; x <= Half; x++)
                    for (int z = -Half; z <= Half; z++)
                        if (ground.Raycast(new Ray(new Vector3(x, 60f, z), Vector3.down), out RaycastHit hit, 120f))
                            _height[x + Half, z + Half] = hit.point.y;

            foreach (CapsuleCollider trunk in Object.FindObjectsByType<CapsuleCollider>(FindObjectsSortMode.None))
                if (trunk.name.StartsWith("Obstaculo"))
                    Add(trunk.transform.position, trunk.radius);
            foreach (MeshCollider rock in Object.FindObjectsByType<MeshCollider>(FindObjectsSortMode.None))
                if (rock.convex)
                    Add(rock.bounds.center, Mathf.Min(rock.bounds.extents.x, rock.bounds.extents.z) * 0.85f);
            _boulders.AddRange(Object.FindObjectsByType<Rigidbody>(FindObjectsSortMode.None));
        }

        private static int Key(int x, int z) => x * 4096 + z;

        private void Add(Vector3 position, float radius)
        {
            if (new Vector2(position.x, position.z).magnitude >= Radius + 3f) return;
            var obstacle = new Vector3(position.x, position.z, radius);
            float span = radius + Reach;
            for (int x = Mathf.FloorToInt((position.x - span) / Cell); x <= Mathf.FloorToInt((position.x + span) / Cell); x++)
                for (int z = Mathf.FloorToInt((position.z - span) / Cell); z <= Mathf.FloorToInt((position.z + span) / Cell); z++)
                {
                    int key = Key(x, z);
                    if (!_cells.TryGetValue(key, out List<Vector3> list)) _cells[key] = list = new List<Vector3>();
                    list.Add(obstacle);
                }
        }

        public float Height(float x, float z)
        {
            x = Mathf.Clamp(x + Half, 0f, Half * 2 - 0.001f);
            z = Mathf.Clamp(z + Half, 0f, Half * 2 - 0.001f);
            int ix = (int)x, iz = (int)z;
            float fx = x - ix, fz = z - iz;
            return Mathf.Lerp(Mathf.Lerp(_height[ix, iz], _height[ix + 1, iz], fx),
                Mathf.Lerp(_height[ix, iz + 1], _height[ix + 1, iz + 1], fx), fz);
        }

        /// <summary>Tira um corpo de raio dado de dentro dos obstáculos e da borda.</summary>
        public Vector3 Resolve(Vector3 position, float radius)
        {
            if (_cells.TryGetValue(Key(Mathf.FloorToInt(position.x / Cell), Mathf.FloorToInt(position.z / Cell)),
                    out List<Vector3> nearby))
                foreach (Vector3 obstacle in nearby)
                    PushOut(ref position, obstacle.x, obstacle.y, obstacle.z + radius);
            foreach (Rigidbody boulder in _boulders)
                if (boulder != null)
                    PushOut(ref position, boulder.position.x, boulder.position.z, 0.5f + radius);

            float distance = Mathf.Sqrt(position.x * position.x + position.z * position.z);
            if (distance > Radius)
            {
                position.x *= Radius / distance;
                position.z *= Radius / distance;
            }
            return position;
        }

        private static void PushOut(ref Vector3 position, float x, float z, float minimum)
        {
            float dx = position.x - x, dz = position.z - z;
            float squared = dx * dx + dz * dz;
            if (squared >= minimum * minimum || squared < 1e-6f) return;
            float scale = minimum / Mathf.Sqrt(squared);
            position.x = x + dx * scale;
            position.z = z + dz * scale;
        }
    }
}
