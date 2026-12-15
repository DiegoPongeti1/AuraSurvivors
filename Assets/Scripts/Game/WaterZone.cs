using System.Collections.Generic;
using AuraSurvivors.Audio;
using UnityEngine;
using Random = UnityEngine.Random;

namespace AuraSurvivors.Game
{
    /// <summary>Lago raso: quem atravessa anda mais devagar e levanta respingos.</summary>
    public sealed class WaterZone : MonoBehaviour
    {
        /// <summary>Quanto da velocidade sobra dentro d'água.</summary>
        public const float Drag = 0.68f;
        private static readonly List<WaterZone> Zones = new List<WaterZone>();

        [SerializeField] private Vector3 center;
        [SerializeField] private float radius;
        [SerializeField] private Material spray;

        private ParticleSystem _drops;

        public Vector3 Center => center;
        public float Radius => radius;
        public float Level => center.y;
        public int Splashes { get; private set; }

        public void Configure(Vector3 middle, float size, Material material)
        {
            center = middle;
            radius = size;
            spray = material;
        }

        private void OnEnable() => Zones.Add(this);

        private void OnDisable() => Zones.Remove(this);

        /// <summary>Profundidade da água sobre um ponto do chão; zero fora d'água.</summary>
        public static float DepthAt(Vector3 position, out WaterZone zone)
        {
            foreach (WaterZone water in Zones)
            {
                float dx = position.x - water.center.x, dz = position.z - water.center.z;
                if (dx * dx + dz * dz > water.radius * water.radius || position.y >= water.center.y) continue;
                zone = water;
                return water.center.y - position.y;
            }
            zone = null;
            return 0f;
        }

        public static float DepthAt(Vector3 position) => DepthAt(position, out _);

        public void Splash(Vector3 position, int count = 14)
        {
            if (_drops == null) _drops = CreateDrops();
            Splashes++;
            position.y = center.y + 0.05f;
            for (int i = 0; i < count; i++)
            {
                Vector2 around = Random.insideUnitCircle;
                _drops.Emit(new ParticleSystem.EmitParams
                {
                    position = position + new Vector3(around.x, 0f, around.y) * 0.3f,
                    velocity = new Vector3(around.x * 1.6f, Random.Range(1.4f, 3.4f), around.y * 1.6f),
                    startSize = Random.Range(0.08f, 0.2f),
                    startColor = new Color(0.65f, 0.85f, 1f, 0.8f),
                    startLifetime = Random.Range(0.3f, 0.55f)
                }, 1);
            }
            GameAudio.Play("agua" + Random.Range(1, 4), 0.45f, 0.12f, 0.12f);
        }

        private ParticleSystem CreateDrops()
        {
            var go = new GameObject("Respingos");
            go.transform.SetParent(transform, false);
            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.startSpeed = 0f;
            main.gravityModifier = 1f;
            main.maxParticles = 300;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = system.emission;
            emission.enabled = false;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = spray;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            system.Play();
            return system;
        }
    }
}
