using System;
using System.Collections.Generic;
using AuraSurvivors.Audio;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace AuraSurvivors.Combat
{
    /// <summary>
    /// Tiros e áreas dos inimigos. Todo golpe forte é avisado: o chão mostra um círculo que se
    /// enche até a batida, e os tiros voam devagar o bastante para sair da frente. Pular na hora
    /// certa também livra das pancadas no chão.
    /// </summary>
    public sealed class EnemyAttacks : MonoBehaviour
    {
        private static readonly Color HotWarning = new Color(1f, 0.22f, 0.05f), ColdWarning = new Color(0.55f, 0.25f, 1f);
        private static readonly Color Hot = new Color(1f, 0.42f, 0.06f), Frosty = new Color(0.55f, 0.85f, 1f);

        private sealed class Missile
        {
            public Transform Root;
            public TrailRenderer Trail;
            public Vector3 Direction;
            public float Speed, Left, Damage, Radius;
            public bool Cold;
        }

        private sealed class Zone
        {
            public GroundDisc Disc;
            public Transform Falling;
            public Vector3 Center, From;
            public float Radius, Age, Delay, Damage, Arc;
            public bool Cold, Active;
            public Enemy Owner;
        }

        private readonly List<Missile> _missiles = new List<Missile>();
        private readonly List<Zone> _zones = new List<Zone>();
        private CombatAssets _assets;
        private ArenaGround _ground;
        private Transform _player;
        private CombatVfx _vfx;
        private Action<float> _hurt;

        public int Fired { get; private set; }
        public int Bursts { get; private set; }

        /// <summary>Tremor pedido pelos golpes pesados: força e duração.</summary>
        public event Action<float, float> Shook;

        public void Init(CombatAssets assets, ArenaGround ground, Transform player, CombatVfx vfx, Action<float> hurt)
        {
            _assets = assets;
            _ground = ground;
            _player = player;
            _vfx = vfx;
            _hurt = hurt;
        }

        public void Clear()
        {
            foreach (Missile missile in _missiles) missile.Root.gameObject.SetActive(false);
            foreach (Zone zone in _zones) End(zone);
        }

        /// <summary>Verdadeiro se o ponto está dentro de uma área marcada ou no caminho de um tiro (usado pelo robô de teste).</summary>
        public float Danger(Vector3 point)
        {
            float danger = 0f;
            foreach (Zone zone in _zones)
                if (zone.Active && Flat(point - zone.Center) < zone.Radius + 0.6f) danger += 1.5f;
            foreach (Missile missile in _missiles)
            {
                if (!missile.Root.gameObject.activeSelf) continue;
                Vector3 to = point - missile.Root.position;
                to.y = 0f;
                float along = Vector3.Dot(to, missile.Direction);
                if (along > 0f && along < 8f && (to - missile.Direction * along).magnitude < missile.Radius + 0.9f) danger += 0.8f;
            }
            return danger;
        }

        // ------------------------------------------------------------ disparos

        /// <summary>Tiro reto na altura do peito: lâmina de gelo ou bola de fogo.</summary>
        public void Shot(Vector3 from, Vector3 direction, float speed, float damage, bool cold, float size)
        {
            Missile missile = _missiles.Find(m => !m.Root.gameObject.activeSelf && m.Cold == cold);
            if (missile == null) _missiles.Add(missile = NewMissile(cold));
            direction.y = 0f;
            missile.Direction = direction.normalized;
            missile.Speed = speed;
            missile.Left = 2.4f;
            missile.Damage = damage;
            missile.Radius = 0.24f * size;
            missile.Root.SetPositionAndRotation(from, Quaternion.LookRotation(missile.Direction));
            missile.Root.localScale = Vector3.one * size;
            missile.Root.gameObject.SetActive(true);
            missile.Trail.Clear();
            missile.Trail.widthMultiplier = 0.34f * size;
            Fired++;
            GameAudio.Play(cold ? "raio" : "lava_cai", 0.28f, 0.2f, 0.1f);
        }

        private Missile NewMissile(bool cold)
        {
            var root = new GameObject(cold ? "LaminaDeGelo" : "BolaDeFogo").transform;
            root.SetParent(transform, false);
            if (cold)
            {
                Transform blade = VfxMeshes.Part(root, "Lamina", VfxMeshes.Crystal, _vfx.IceMaterial);
                blade.localRotation = Quaternion.Euler(90f, 0f, 0f);
                blade.localScale = new Vector3(0.15f, 0.42f, 0.09f);
            }
            else
            {
                VfxMeshes.Tint(VfxMeshes.Part(root, "Miolo", VfxMeshes.Sphere, _assets.orbCore), Hot).localScale = Vector3.one * 0.5f;
                VfxMeshes.Tint(VfxMeshes.Part(root, "Halo", VfxMeshes.Sphere, _assets.orbHalo), Hot).localScale = Vector3.one * 1.3f;
            }
            return new Missile { Root = root, Cold = cold, Trail = Trail(root.gameObject, cold ? Frosty : Hot) };
        }

        private TrailRenderer Trail(GameObject go, Color color)
        {
            var trail = go.AddComponent<TrailRenderer>();
            trail.sharedMaterial = _vfx.BoltMaterial;
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.time = 0.22f;
            trail.minVertexDistance = 0.12f;
            trail.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);
            color.a = 0.8f;
            trail.startColor = color;
            color.a = 0f;
            trail.endColor = color;
            return trail;
        }

        // ------------------------------------------------------------ áreas marcadas

        /// <summary>Pancada no chão: o círculo se enche e estoura. Se o dono cair ou for parado antes, não acontece.</summary>
        public void Area(Vector3 center, float radius, float delay, float damage, bool cold, Enemy owner) =>
            Open(center, radius, delay, damage, cold).Owner = owner;

        /// <summary>Cuspe em arco até o ponto.</summary>
        public void Lob(Vector3 from, Vector3 center, float radius, float delay, float damage, bool cold)
        {
            Zone zone = Open(center, radius, delay, damage, cold);
            Drop(zone, from, 4.5f);
            GameAudio.Play("magma", 0.3f, 0.2f, 0.12f);
        }

        /// <summary>Rocha ou estalactite caindo do céu.</summary>
        public void Rain(Vector3 center, float radius, float delay, float damage, bool cold)
        {
            Zone zone = Open(center, radius, delay, damage, cold);
            Drop(zone, zone.Center + new Vector3(Random.Range(-4f, 4f), 26f, Random.Range(-4f, 4f)), 0f);
        }

        private Zone Open(Vector3 center, float radius, float delay, float damage, bool cold)
        {
            Zone zone = _zones.Find(z => !z.Active && z.Cold == cold);
            if (zone == null) _zones.Add(zone = new Zone { Cold = cold });
            center.y = _ground.Height(center.x, center.z);
            zone.Center = center;
            zone.Radius = radius;
            zone.Delay = delay;
            zone.Damage = damage;
            zone.Age = 0f;
            zone.Owner = null;
            zone.Active = true;
            zone.Disc = _vfx.Warning(center, radius, cold ? ColdWarning : HotWarning, delay);
            if (zone.Falling != null) zone.Falling.gameObject.SetActive(false);
            return zone;
        }

        private void Drop(Zone zone, Vector3 from, float arc)
        {
            if (zone.Falling == null)
            {
                var root = new GameObject("Queda").transform;
                root.SetParent(transform, false);
                if (zone.Cold)
                {
                    VfxMeshes.Part(root, "Estaca", VfxMeshes.Crystal, _vfx.IceMaterial).localScale = new Vector3(0.42f, 0.9f, 0.42f);
                }
                else
                {
                    VfxMeshes.Part(root, "Rocha", VfxMeshes.Cube, _assets.rock).localScale = Vector3.one * 0.55f;
                    VfxMeshes.Tint(VfxMeshes.Part(root, "Halo", VfxMeshes.Sphere, _assets.orbHalo), Hot).localScale = Vector3.one * 2.2f;
                }
                Trail(root.gameObject, zone.Cold ? Frosty : Hot).widthMultiplier = 0.7f;
                zone.Falling = root;
            }
            zone.From = from;
            zone.Arc = arc;
            zone.Falling.position = from;
            zone.Falling.localScale = Vector3.one * Mathf.Clamp(zone.Radius * 0.55f, 0.7f, 1.6f);
            zone.Falling.gameObject.SetActive(true);
            zone.Falling.GetComponent<TrailRenderer>().Clear();
        }

        private static void End(Zone zone)
        {
            zone.Active = false;
            if (zone.Disc != null) zone.Disc.Stop();
            zone.Disc = null;
            if (zone.Falling != null) zone.Falling.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------ simulação

        private void Update()
        {
            float deltaTime = Time.deltaTime;
            if (deltaTime <= 0f || _player == null) return;
            foreach (Missile missile in _missiles)
                if (missile.Root.gameObject.activeSelf) Fly(missile, deltaTime);
            foreach (Zone zone in _zones)
                if (zone.Active) Count(zone, deltaTime);
        }

        private void Fly(Missile missile, float deltaTime)
        {
            Vector3 position = missile.Root.position + missile.Direction * (missile.Speed * deltaTime);
            position.y = Mathf.MoveTowards(position.y, _ground.Height(position.x, position.z) + 1f, 5f * deltaTime);
            missile.Root.position = position;
            missile.Left -= deltaTime;

            Vector3 body = _player.position;
            bool touched = Flat(body - position) < missile.Radius + 0.42f && Mathf.Abs(body.y + 0.95f - position.y) < 1.05f;
            if (touched) _hurt(missile.Damage);
            if (!touched && missile.Left > 0f) return;
            _vfx.Sparks(position, missile.Cold ? Frosty : Hot, 8, 4f, 0.2f);
            missile.Root.gameObject.SetActive(false);
        }

        private void Count(Zone zone, float deltaTime)
        {
            if (zone.Owner != null && (!zone.Owner.Alive || zone.Owner.Gesture == EnemyGesture.None))
            {
                End(zone);
                return;
            }
            zone.Age += deltaTime;
            float t = Mathf.Clamp01(zone.Age / zone.Delay);
            if (zone.Falling != null && zone.Falling.gameObject.activeSelf)
            {
                float along = zone.Arc > 0f ? t : t * t;
                Vector3 position = Vector3.Lerp(zone.From, zone.Center, along) + Vector3.up * (4f * zone.Arc * t * (1f - t));
                zone.Falling.position = position;
                if (!zone.Cold) zone.Falling.Rotate(new Vector3(160f, 230f, 0f) * deltaTime, Space.Self);
            }
            if (t < 1f) return;

            Burst(zone);
            End(zone);
        }

        private void Burst(Zone zone)
        {
            Bursts++;
            Color color = zone.Cold ? Frosty : Hot;
            _vfx.Ring(zone.Center, zone.Radius * 1.15f, color, 0.4f);
            _vfx.Sparks(zone.Center + Vector3.up * 0.3f, color, 14, 7f, 0.3f);
            _vfx.Light(zone.Center + Vector3.up, color * 2.4f, zone.Radius * 2.6f, 0.35f);
            if (zone.Cold) _vfx.Spikes(zone.Center, zone.Radius * 0.85f, Mathf.RoundToInt(5f + zone.Radius * 2f), 0.8f);
            else _vfx.Pool(zone.Center, zone.Radius * 0.75f, new Color(1f, 0.36f, 0.04f, 0.8f), 1.1f);

            Vector3 body = _player.position;
            bool inside = Flat(body - zone.Center) < zone.Radius + 0.15f;
            // Quem está no alto do pulo escapa.
            if (inside && body.y - _ground.Height(body.x, body.z) < 0.75f) _hurt(zone.Damage);

            float distance = Flat(body - zone.Center);
            GameAudio.Play("impacto", Mathf.Lerp(0.7f, 0.15f, distance / 25f), 0.15f, 0.08f);
            if (distance < 14f) Shook?.Invoke(Mathf.Lerp(0.09f, 0.02f, distance / 14f) * zone.Radius, 0.3f);
        }

        private static float Flat(Vector3 v) => Mathf.Sqrt(v.x * v.x + v.z * v.z);
    }

    /// <summary>
    /// Mancha escura sob cada inimigo, numa malha só: dá peso à horda sem custar uma sombra de
    /// verdade por peça do corpo.
    /// </summary>
    public sealed class EnemyShadows : MonoBehaviour
    {
        private const int Limit = EnemyHorde.MaxAlive + 24;

        private readonly Vector3[] _vertices = new Vector3[Limit * 4];
        private readonly Color32[] _colors = new Color32[Limit * 4];
        private Mesh _mesh;
        private Material _material;
        private ArenaGround _ground;
        private List<Enemy> _enemies;

        public void Init(CombatAssets assets, ArenaGround ground, List<Enemy> enemies)
        {
            _ground = ground;
            _enemies = enemies;
            _mesh = new Mesh { name = "Sombras" };
            _mesh.MarkDynamic();
            var uv = new Vector2[Limit * 4];
            var triangles = new int[Limit * 6];
            for (int i = 0; i < Limit; i++)
            {
                int v = i * 4, t = i * 6;
                uv[v] = Vector2.zero; uv[v + 1] = Vector2.right; uv[v + 2] = Vector2.one; uv[v + 3] = Vector2.up;
                triangles[t] = v; triangles[t + 1] = v + 2; triangles[t + 2] = v + 1;
                triangles[t + 3] = v; triangles[t + 4] = v + 3; triangles[t + 5] = v + 2;
            }
            _mesh.vertices = _vertices;
            _mesh.uv = uv;
            _mesh.triangles = triangles;
            _mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1000f);

            _material = new Material(assets.glow);
            _material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            _material.SetFloat("_Softness", 0.9f);
            _material.SetFloat("_Intensity", 1f);
            _material.renderQueue = (int)RenderQueue.Transparent - 40;
            gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var renderer = gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private void LateUpdate()
        {
            if (_mesh == null) return;
            for (int i = 0; i < Limit; i++)
            {
                int v = i * 4;
                if (i >= _enemies.Count)
                {
                    _vertices[v] = _vertices[v + 1] = _vertices[v + 2] = _vertices[v + 3] = Vector3.zero;
                    continue;
                }
                Enemy enemy = _enemies[i];
                float grown = enemy.Alive ? 1f - Mathf.Clamp01(enemy.Rise / 0.55f) : Mathf.Clamp01(enemy.Dying * 4f);
                float half = enemy.Radius * 1.75f;
                Vector3 p = enemy.Position;
                Corner(v, p.x - half, p.z - half);
                Corner(v + 1, p.x + half, p.z - half);
                Corner(v + 2, p.x + half, p.z + half);
                Corner(v + 3, p.x - half, p.z + half);
                var color = new Color32(10, 6, 24, (byte)(170f * grown));
                _colors[v] = _colors[v + 1] = _colors[v + 2] = _colors[v + 3] = color;
            }
            _mesh.vertices = _vertices;
            _mesh.colors32 = _colors;
        }

        private void Corner(int index, float x, float z) =>
            _vertices[index] = new Vector3(x, _ground.Height(x, z) + 0.07f, z);

        private void OnDestroy()
        {
            Destroy(_mesh);
            Destroy(_material);
        }
    }
}
