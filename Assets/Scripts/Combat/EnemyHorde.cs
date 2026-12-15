using System;
using System.Collections.Generic;
using AuraSurvivors.Audio;
using AuraSurvivors.Game;
using UnityEngine;
using Random = UnityEngine.Random;

namespace AuraSurvivors.Combat
{
    public sealed class Enemy
    {
        public EnemyType Type;
        public Transform Root, Body, LegL, LegR, ArmL, ArmR;
        public Renderer[] Renderers;
        public Vector3 Position, Push, BodyRest;
        public float Health, Phase, Flash, Rise, Dying, NextAttack, Lunge;
        public bool Alive;
    }

    /// <summary>
    /// Cria, move e anima os inimigos em um único Update. Eles não usam física: perseguem o
    /// jogador, afastam-se uns dos outros e contornam troncos e rochas.
    /// </summary>
    public sealed class EnemyHorde : MonoBehaviour
    {
        public const int MaxAlive = 220;
        private const float CellSize = 2f;
        private static readonly int Emission = Shader.PropertyToID("_EmissionColor");

        private readonly List<Enemy> _active = new List<Enemy>();
        private readonly Dictionary<EnemyType, Stack<Enemy>> _pool = new Dictionary<EnemyType, Stack<Enemy>>();
        private readonly Dictionary<int, List<Enemy>> _grid = new Dictionary<int, List<Enemy>>();
        private MaterialPropertyBlock _flash;
        private CombatAssets _assets;
        private ArenaGround _ground;
        private Transform _player;
        private float _toSpawn;

        public bool SpawningEnabled = true;
        public float Elapsed { get; private set; }
        public int Kills { get; private set; }
        public int AliveCount { get; private set; }

        /// <summary>Um inimigo tocou o jogador.</summary>
        public event Action<float> Attacked;
        /// <summary>Um inimigo morreu: posição e experiência.</summary>
        public event Action<Vector3, int> Killed;

        public void Init(CombatAssets assets, ArenaGround ground, Transform player)
        {
            _assets = assets;
            _ground = ground;
            _player = player;
            _flash = new MaterialPropertyBlock();
            _flash.SetColor(Emission, new Color(0.9f, 0.75f, 0.6f));
        }

        public EnemyType Type(string name) => Array.Find(_assets.enemies, t => t.name == name);

        public void Spawn(EnemyType type, Vector3 position)
        {
            if (!_pool.TryGetValue(type, out Stack<Enemy> stack)) _pool[type] = stack = new Stack<Enemy>();
            Enemy enemy = stack.Count > 0 ? stack.Pop() : Create(type);
            position.y = _ground.Height(position.x, position.z);
            enemy.Position = position;
            enemy.Push = Vector3.zero;
            enemy.Health = type.health * (1f + Elapsed / 150f);
            enemy.Phase = Random.value * 6f;
            enemy.Rise = 0.55f;
            enemy.Dying = enemy.Flash = enemy.Lunge = 0f;
            enemy.NextAttack = 0f;
            enemy.Alive = true;
            enemy.Root.localScale = Vector3.one;
            enemy.Root.position = position + Vector3.down * type.height;
            enemy.Root.gameObject.SetActive(true);
            _active.Add(enemy);
            AliveCount++;
        }

        private Enemy Create(EnemyType type)
        {
            GameObject go = Instantiate(type.prefab, transform);
            var enemy = new Enemy
            {
                Type = type,
                Root = go.transform,
                Body = go.transform.Find("Corpo"),
                LegL = go.transform.Find("PernaE"),
                LegR = go.transform.Find("PernaD"),
                ArmL = go.transform.Find("BracoE"),
                ArmR = go.transform.Find("BracoD"),
                Renderers = go.GetComponentsInChildren<Renderer>()
            };
            enemy.BodyRest = enemy.Body != null ? enemy.Body.localPosition : Vector3.zero;
            return enemy;
        }

        public void Clear()
        {
            for (int i = _active.Count - 1; i >= 0; i--) Release(i);
            AliveCount = 0;
        }

        private void Release(int index)
        {
            Enemy enemy = _active[index];
            SetFlash(enemy, false);
            enemy.Root.gameObject.SetActive(false);
            _pool[enemy.Type].Push(enemy);
            _active[index] = _active[_active.Count - 1];
            _active.RemoveAt(_active.Count - 1);
        }

        // ------------------------------------------------------------ consultas e dano

        /// <summary>Preenche a lista com os inimigos vivos cujo corpo toca o círculo.</summary>
        public void InRadius(Vector3 center, float radius, List<Enemy> result)
        {
            result.Clear();
            foreach (Enemy enemy in _active)
            {
                if (!enemy.Alive) continue;
                float reach = radius + enemy.Type.radius;
                if (FlatSquared(enemy.Position - center) <= reach * reach) result.Add(enemy);
            }
        }

        public Enemy Nearest(Vector3 center, float range, List<Enemy> ignore = null)
        {
            Enemy best = null;
            float bestSquared = range * range;
            foreach (Enemy enemy in _active)
            {
                if (!enemy.Alive || (ignore != null && ignore.Contains(enemy))) continue;
                float squared = FlatSquared(enemy.Position - center);
                if (squared < bestSquared)
                {
                    best = enemy;
                    bestSquared = squared;
                }
            }
            return best;
        }

        public void Hit(Enemy enemy, float damage, Vector3 push)
        {
            if (!enemy.Alive) return;
            enemy.Health -= damage;
            enemy.Push += push / Mathf.Max(1f, enemy.Type.radius * enemy.Type.radius * 5f);
            enemy.Flash = 0.09f;
            SetFlash(enemy, true);
            if (enemy.Health > 0f)
            {
                GameAudio.Play("acerto", 0.5f, 0.15f, 0.07f);
                return;
            }
            enemy.Alive = false;
            enemy.Dying = 0.25f;
            AliveCount--;
            Kills++;
            GameAudio.Play("morte", 0.6f, 0.2f, 0.08f);
            Killed?.Invoke(enemy.Position, enemy.Type.experience);
        }

        private void SetFlash(Enemy enemy, bool on)
        {
            foreach (Renderer renderer in enemy.Renderers) renderer.SetPropertyBlock(on ? _flash : null);
        }

        private static float FlatSquared(Vector3 v) => v.x * v.x + v.z * v.z;

        // ------------------------------------------------------------ simulação

        private void Update()
        {
            float deltaTime = Time.deltaTime;
            if (deltaTime <= 0f || _player == null) return;
            if (SpawningEnabled)
            {
                Elapsed += deltaTime;
                SpawnWaves(deltaTime);
            }

            BuildGrid();
            Vector3 target = _player.position;
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                Enemy enemy = _active[i];
                if (enemy.Flash > 0f && (enemy.Flash -= deltaTime) <= 0f) SetFlash(enemy, false);
                if (!enemy.Alive)
                {
                    enemy.Dying -= deltaTime;
                    float left = Mathf.Clamp01(enemy.Dying / 0.25f);
                    enemy.Root.localScale = new Vector3(2f - left, left, 2f - left);
                    if (enemy.Dying <= 0f) Release(i);
                }
                else if (enemy.Rise > 0f)
                {
                    enemy.Rise -= deltaTime;
                    enemy.Root.position = enemy.Position + Vector3.down * (enemy.Type.height * Mathf.Max(0f, enemy.Rise / 0.55f));
                }
                else
                {
                    Move(enemy, target, deltaTime);
                }
            }
        }

        private void Move(Enemy enemy, Vector3 target, float deltaTime)
        {
            Vector3 toPlayer = target - enemy.Position;
            toPlayer.y = 0f;
            float distance = toPlayer.magnitude;
            Vector3 direction = distance > 0.001f ? toPlayer / distance : Vector3.forward;
            float contact = enemy.Type.radius + 0.42f;

            Vector3 position = enemy.Position;
            float walking = 0f;
            if (distance > contact)
            {
                walking = enemy.Type.speed;
                if (WaterZone.DepthAt(enemy.Position) > 0.1f) walking *= WaterZone.Drag; // o lago também atrasa a horda
                position += direction * Mathf.Min(walking * deltaTime, distance - contact);
            }
            position += Separation(enemy) * Mathf.Min(1f, deltaTime * 8f);
            position += enemy.Push * deltaTime;
            enemy.Push = Vector3.MoveTowards(enemy.Push, Vector3.zero, 30f * deltaTime);
            position = _ground.Resolve(position, enemy.Type.radius);

            // Não atravessa o jogador.
            float dx = position.x - target.x, dz = position.z - target.z;
            float squared = dx * dx + dz * dz;
            if (squared < contact * contact && squared > 1e-6f && target.y - position.y < enemy.Type.height)
            {
                float scale = contact / Mathf.Sqrt(squared);
                position.x = target.x + dx * scale;
                position.z = target.z + dz * scale;
            }
            position.y = _ground.Height(position.x, position.z);
            enemy.Position = position;
            enemy.Root.SetPositionAndRotation(position, Quaternion.LookRotation(direction));

            // Pular por cima evita o golpe.
            enemy.NextAttack -= deltaTime;
            if (distance <= contact + 0.25f && enemy.NextAttack <= 0f && target.y - position.y < enemy.Type.height * 0.8f)
            {
                enemy.NextAttack = 1f;
                enemy.Lunge = 0.3f;
                Attacked?.Invoke(enemy.Type.damage);
            }
            Animate(enemy, walking, deltaTime);
        }

        /// <summary>Balanço das peças: pernas alternadas, braços no contratempo, corpo quicando.</summary>
        private static void Animate(Enemy enemy, float speed, float deltaTime)
        {
            enemy.Phase += deltaTime * (speed > 0f ? speed * 3.2f / Mathf.Max(0.5f, enemy.Type.height) : 2f);
            float swing = Mathf.Sin(enemy.Phase) * (speed > 0f ? 1f : 0.15f);
            enemy.Lunge = Mathf.Max(0f, enemy.Lunge - deltaTime);
            float strike = Mathf.Sin(enemy.Lunge / 0.3f * Mathf.PI) * -75f;

            bool crawler = enemy.ArmL == null;
            if (enemy.LegL != null)
                enemy.LegL.localRotation = crawler ? Quaternion.Euler(0f, swing * 22f, swing * 6f) : Quaternion.Euler(swing * 36f, 0f, 0f);
            if (enemy.LegR != null)
                enemy.LegR.localRotation = crawler ? Quaternion.Euler(0f, -swing * 22f, swing * 6f) : Quaternion.Euler(-swing * 36f, 0f, 0f);
            if (enemy.ArmL != null) enemy.ArmL.localRotation = Quaternion.Euler(-swing * 28f + strike, 0f, 0f);
            if (enemy.ArmR != null) enemy.ArmR.localRotation = Quaternion.Euler(swing * 28f + strike, 0f, 0f);
            if (enemy.Body != null)
            {
                enemy.Body.localPosition = enemy.BodyRest + Vector3.up * (Mathf.Abs(swing) * 0.05f * enemy.Type.height);
                enemy.Body.localRotation = Quaternion.Euler(-strike * 0.2f, 0f, swing * 3f);
            }
        }

        private static int Key(int x, int z) => (x + 512) * 1024 + (z + 512);

        private void BuildGrid()
        {
            foreach (List<Enemy> cell in _grid.Values) cell.Clear();
            foreach (Enemy enemy in _active)
            {
                if (!enemy.Alive) continue;
                int key = Key(Mathf.FloorToInt(enemy.Position.x / CellSize), Mathf.FloorToInt(enemy.Position.z / CellSize));
                if (!_grid.TryGetValue(key, out List<Enemy> cell)) _grid[key] = cell = new List<Enemy>();
                cell.Add(enemy);
            }
        }

        private Vector3 Separation(Enemy enemy)
        {
            Vector3 push = Vector3.zero;
            int cx = Mathf.FloorToInt(enemy.Position.x / CellSize), cz = Mathf.FloorToInt(enemy.Position.z / CellSize);
            for (int x = cx - 1; x <= cx + 1; x++)
                for (int z = cz - 1; z <= cz + 1; z++)
                {
                    if (!_grid.TryGetValue(Key(x, z), out List<Enemy> cell)) continue;
                    foreach (Enemy other in cell)
                    {
                        if (other == enemy) continue;
                        float dx = enemy.Position.x - other.Position.x, dz = enemy.Position.z - other.Position.z;
                        float minimum = enemy.Type.radius + other.Type.radius;
                        float squared = dx * dx + dz * dz;
                        if (squared >= minimum * minimum) continue;
                        if (squared < 1e-4f)
                        {
                            push += new Vector3(Random.value - 0.5f, 0f, Random.value - 0.5f) * 0.2f;
                            continue;
                        }
                        float distance = Mathf.Sqrt(squared);
                        // Os maiores empurram os menores.
                        float share = other.Type.radius / minimum;
                        push += new Vector3(dx, 0f, dz) / distance * ((minimum - distance) * share);
                    }
                }
            return push;
        }

        // ------------------------------------------------------------ ondas

        private void SpawnWaves(float deltaTime)
        {
            if (Elapsed < 2f) return;
            int wanted = Mathf.Min(MaxAlive, Mathf.RoundToInt(10f + Elapsed * 0.9f));
            _toSpawn = Mathf.Min(_toSpawn + deltaTime * (1.5f + Elapsed / 40f), 8f);
            while (_toSpawn >= 1f && AliveCount < wanted)
            {
                _toSpawn -= 1f;
                if (FindSpawnPoint(out Vector3 point)) Spawn(Draw(), point);
            }
        }

        private EnemyType Draw()
        {
            float total = 0f;
            foreach (EnemyType type in _assets.enemies)
                if (Elapsed >= type.firstAppears) total += type.weight;
            float pick = Random.value * total;
            foreach (EnemyType type in _assets.enemies)
            {
                if (Elapsed < type.firstAppears) continue;
                if ((pick -= type.weight) <= 0f) return type;
            }
            return _assets.enemies[0];
        }

        private bool FindSpawnPoint(out Vector3 point)
        {
            for (int attempt = 0; attempt < 8; attempt++)
            {
                float angle = Random.value * Mathf.PI * 2f;
                point = _player.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * Random.Range(17f, 28f);
                if (new Vector2(point.x, point.z).magnitude < ArenaGround.Radius - 1f) return true;
            }
            point = Vector3.zero;
            return false;
        }
    }
}
