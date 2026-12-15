using System;
using System.Collections.Generic;
using AuraSurvivors.Audio;
using UnityEngine;
using UnityEngine.Rendering;

namespace AuraSurvivors.Combat
{
    /// <summary>Cristais deixados pelos inimigos; voam até o jogador quando ele chega perto.</summary>
    public sealed class ExperienceGems : MonoBehaviour
    {
        private const int Limit = 250;

        private sealed class Gem
        {
            public Transform Transform;
            public int Value;
            public float Speed;
            public bool Flying;
        }

        private readonly List<Gem> _active = new List<Gem>();
        private readonly Stack<Gem> _pool = new Stack<Gem>();
        private Material _material;
        private ArenaGround _ground;
        private Transform _player;
        private Hero _hero;
        private Mesh _mesh;

        public int Count => _active.Count;
        public event Action<int> Collected;

        public void Init(Material material, ArenaGround ground, Transform player, Hero hero)
        {
            _material = material;
            _ground = ground;
            _player = player;
            _hero = hero;
            _mesh = Octahedron();
        }

        public void Drop(Vector3 position, int value)
        {
            // Com muitos no chão, o valor vai para um cristal que já existe.
            if (_active.Count >= Limit)
            {
                _active[UnityEngine.Random.Range(0, _active.Count)].Value += value;
                return;
            }
            Gem gem = _pool.Count > 0 ? _pool.Pop() : Create();
            gem.Value = value;
            gem.Speed = 0f;
            gem.Flying = false;
            gem.Transform.position = new Vector3(position.x, _ground.Height(position.x, position.z) + 0.35f, position.z);
            gem.Transform.localScale = Vector3.one * (value >= 10 ? 0.38f : value > 1 ? 0.27f : 0.2f);
            gem.Transform.gameObject.SetActive(true);
            _active.Add(gem);
        }

        private Gem Create()
        {
            var go = new GameObject("Cristal", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(transform, false);
            go.GetComponent<MeshFilter>().sharedMesh = _mesh;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return new Gem { Transform = go.transform };
        }

        private void Update()
        {
            float deltaTime = Time.deltaTime;
            if (deltaTime <= 0f || _player == null || _hero.Dead) return;
            Vector3 target = _player.position + Vector3.up * 0.9f;
            float reach = _hero.PickupRadius * _hero.PickupRadius;
            var spin = Quaternion.Euler(0f, Time.time * 140f, 0f);

            for (int i = _active.Count - 1; i >= 0; i--)
            {
                Gem gem = _active[i];
                Vector3 position = gem.Transform.position;
                if (!gem.Flying)
                {
                    float dx = position.x - target.x, dz = position.z - target.z;
                    gem.Flying = dx * dx + dz * dz < reach;
                }
                if (gem.Flying)
                {
                    gem.Speed += 40f * deltaTime;
                    position = Vector3.MoveTowards(position, target, gem.Speed * deltaTime);
                    if ((position - target).sqrMagnitude < 0.09f)
                    {
                        gem.Transform.gameObject.SetActive(false);
                        _pool.Push(gem);
                        _active[i] = _active[_active.Count - 1];
                        _active.RemoveAt(_active.Count - 1);
                        GameAudio.Play("cristal", 0.5f, 0.12f, 0.06f);
                        Collected?.Invoke(gem.Value);
                        continue;
                    }
                }
                gem.Transform.SetPositionAndRotation(position, spin);
            }
        }

        private void OnDestroy() => Destroy(_mesh);

        private static Mesh Octahedron()
        {
            Vector3[] p =
            {
                new Vector3(0f, 1.4f, 0f), new Vector3(1f, 0f, 0f), new Vector3(0f, 0f, 1f),
                new Vector3(-1f, 0f, 0f), new Vector3(0f, 0f, -1f), new Vector3(0f, -1.4f, 0f)
            };
            int[] faces = { 0, 2, 1, 0, 3, 2, 0, 4, 3, 0, 1, 4, 5, 1, 2, 5, 2, 3, 5, 3, 4, 5, 4, 1 };
            var vertices = new Vector3[faces.Length];
            var triangles = new int[faces.Length];
            for (int i = 0; i < faces.Length; i++)
            {
                vertices[i] = p[faces[i]];
                triangles[i] = i;
            }
            var mesh = new Mesh { name = "Cristal", vertices = vertices, triangles = triangles };
            mesh.uv = new Vector2[vertices.Length];
            mesh.RecalculateNormals();
            return mesh;
        }
    }
}
