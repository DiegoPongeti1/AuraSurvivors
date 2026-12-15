using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace AuraSurvivors.Game
{
    /// <summary>
    /// Vegetação do mapa. A cena guarda só onde cada planta fica; as malhas são unidas por setor e
    /// material ao carregar. Assim o projeto não precisa de um arquivo de malha enorme, e a
    /// qualidade gráfica pode reduzir a quantidade de plantas miúdas.
    /// </summary>
    public sealed class VegetationField : MonoBehaviour
    {
        private const float Sector = 36f;

        [Serializable]
        public sealed class Model
        {
            public string name;
            public Mesh mesh;
            public Material[] materials;
            public Matrix4x4 local;
            public bool shadows;
            /// <summary>Plantas miúdas: podem ser rareadas pela qualidade gráfica.</summary>
            public bool thinnable;
        }

        [Serializable]
        public struct Plant
        {
            public Vector3 position;
            public float yaw, scale;
            public int model;
        }

        [SerializeField] private Model[] models;
        [SerializeField] private Plant[] plants;

        private readonly List<GameObject> _patches = new List<GameObject>();
        private float _density = -1f;

        /// <summary>Plantas desenhadas agora (usado pelo teste).</summary>
        public int Shown { get; private set; }
        public int Total => plants.Length;

        public void Configure(Model[] kinds, Plant[] list)
        {
            models = kinds;
            plants = list;
        }

        private void Start() => Refresh();

        private void OnEnable() => GameSettings.Changed += Refresh;

        private void OnDisable() => GameSettings.Changed -= Refresh;

        private void OnDestroy() => Clear();

        private void Refresh()
        {
            float density = GameSettings.VegetationDensity;
            if (Mathf.Approximately(density, _density)) return;
            _density = density;
            Bake();
        }

        private void Clear()
        {
            foreach (GameObject patch in _patches)
            {
                if (patch == null) continue;
                Destroy(patch.GetComponent<MeshFilter>().sharedMesh);
                Destroy(patch);
            }
            _patches.Clear();
        }

        private void Bake()
        {
            Clear();
            Shown = 0;
            var groups = new Dictionary<(int, int, Material, bool), List<CombineInstance>>();
            for (int i = 0; i < plants.Length; i++)
            {
                Plant plant = plants[i];
                Model model = models[plant.model];
                // Sorteio estável: a mesma planta some ou aparece sempre do mesmo jeito.
                if (model.thinnable && (i * 0.6180339887f) % 1f > _density) continue;
                Shown++;

                Matrix4x4 place = Matrix4x4.TRS(plant.position, Quaternion.Euler(0f, plant.yaw, 0f),
                    Vector3.one * plant.scale) * model.local;
                int sectorX = Mathf.FloorToInt(plant.position.x / Sector);
                int sectorZ = Mathf.FloorToInt(plant.position.z / Sector);
                for (int sub = 0; sub < model.mesh.subMeshCount; sub++)
                {
                    var key = (sectorX, sectorZ, model.materials[sub], model.shadows);
                    if (!groups.TryGetValue(key, out List<CombineInstance> list))
                        groups[key] = list = new List<CombineInstance>();
                    list.Add(new CombineInstance { mesh = model.mesh, subMeshIndex = sub, transform = place });
                }
            }

            foreach (var group in groups)
            {
                var mesh = new Mesh { name = "Setor", indexFormat = IndexFormat.UInt32 };
                mesh.CombineMeshes(group.Value.ToArray(), true, true);
                mesh.UploadMeshData(true);
                var patch = new GameObject("Setor", typeof(MeshFilter), typeof(MeshRenderer));
                patch.transform.SetParent(transform, false);
                patch.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = patch.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = group.Key.Item3;
                renderer.shadowCastingMode = group.Key.Item4 ? ShadowCastingMode.On : ShadowCastingMode.Off;
                _patches.Add(patch);
            }
        }
    }
}
