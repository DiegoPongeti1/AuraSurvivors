using System;
using System.Collections.Generic;
using AuraSurvivors.Audio;
using AuraSurvivors.Game;
using UnityEngine;
using Random = UnityEngine.Random;

namespace AuraSurvivors.Combat
{
    /// <summary>Em que ponto do golpe o inimigo está.</summary>
    public enum EnemyGesture { None, Windup, Dash, Recover }

    public sealed class Enemy
    {
        public EnemyType Type;
        public Transform Root, Body, LegL, LegR, ArmL, ArmR;
        public Renderer[] Renderers;
        public Vector3 Position, Push, BodyRest, Aim;
        public float Health, MaxHealth, Radius, Height, Scale, Damage;
        public float Phase, Flash, Rise, Dying, NextAttack, Lunge;
        public bool Alive, Elite;

        // Golpe em andamento.
        public EnemyGesture Gesture;
        public float GestureTime, GestureLength, Ready, Side;
        public int Step;

        // Estados causados pelos golpes do jogador.
        public float Chill, ChillLeft, Frozen, Stunned, Burn, BurnLeft, BurnTick;
        public int Look;

        public bool Halted => Frozen > 0f || Stunned > 0f;
        public Vector3 Chest => Position + Vector3.up * (Height * 0.55f);
    }

    /// <summary>
    /// Cria, move e anima os inimigos em um único Update. Eles não usam física: perseguem o
    /// jogador, afastam-se uns dos outros e contornam troncos e rochas. Também decide quando cada
    /// um golpeia; os tiros e as áreas marcadas no chão ficam com <see cref="EnemyAttacks"/>.
    /// </summary>
    public sealed class EnemyHorde : MonoBehaviour
    {
        public const int MaxAlive = 200;
        /// <summary>De quanto em quanto tempo vem um chefe e um cerco, em segundos.</summary>
        public const float BossEvery = 180f, SiegeEvery = 60f;
        private const float CellSize = 2f;
        private const float TooFar = 44f; // quem fica para trás reaparece perto

        private static readonly int Overlay = Shader.PropertyToID("_Overlay");
        private static readonly int Rim = Shader.PropertyToID("_RimColor");
        private static readonly int Outline = Shader.PropertyToID("_OutlineColor");

        // Aparências possíveis: cada uma é um bloco pronto, trocado só quando muda.
        private const int Plain = 0, Hit_ = 1, Ice = 2, Cold = 3, Fire = 4, Shock = 5, EliteLook = 6, Warn = 7, BigHit = 8;

        private readonly List<Enemy> _active = new List<Enemy>();
        private readonly Dictionary<EnemyType, Stack<Enemy>> _pool = new Dictionary<EnemyType, Stack<Enemy>>();
        private readonly Dictionary<EnemyType, int> _alive = new Dictionary<EnemyType, int>();
        private readonly Dictionary<int, List<Enemy>> _grid = new Dictionary<int, List<Enemy>>();
        private readonly MaterialPropertyBlock[] _looks = new MaterialPropertyBlock[9];
        private CombatAssets _assets;
        private ArenaGround _ground;
        private Transform _player;
        private Difficulty _mode;
        private EnemyAttacks _attacks;
        private EnemyShadows _shadows;
        private float _toSpawn, _nextBoss = BossEvery, _nextSiege = SiegeEvery;
        private int _bosses;

        public bool SpawningEnabled = true;
        public float Elapsed { get; private set; }
        public int Kills { get; private set; }
        public int BossesDefeated { get; private set; }
        public int AliveCount { get; private set; }
        /// <summary>O chefe vivo, se houver.</summary>
        public Enemy Boss { get; private set; }
        public IReadOnlyList<Enemy> Active => _active;
        public EnemyAttacks Attacks => _attacks;

        /// <summary>Um golpe acertou o jogador.</summary>
        public event Action<float> Attacked;
        /// <summary>Um inimigo morreu.</summary>
        public event Action<Enemy> Killed;
        /// <summary>Um inimigo perdeu vida: quanto, e se foi um golpe crítico.</summary>
        public event Action<Enemy, float, bool> Damaged;
        /// <summary>Algo digno de aviso na tela: chefe ou cerco.</summary>
        public event Action<string, bool> Announced;

        public void Init(CombatAssets assets, ArenaGround ground, Transform player, Difficulty mode, CombatVfx vfx)
        {
            _assets = assets;
            _ground = ground;
            _player = player;
            _mode = mode;
            _attacks = gameObject.AddComponent<EnemyAttacks>();
            _attacks.Init(assets, ground, player, vfx, damage => Attacked?.Invoke(damage));
            _shadows = new GameObject("Sombras").AddComponent<EnemyShadows>();
            _shadows.transform.SetParent(transform, false);
            _shadows.Init(assets, ground, _active);

            for (int i = 1; i < _looks.Length; i++) _looks[i] = new MaterialPropertyBlock();
            _looks[Hit_].SetColor(Overlay, new Color(1f, 0.95f, 0.88f, 0.75f));
            // Os grandes apanham sem parar: um clarão forte os deixaria sempre brancos.
            _looks[BigHit].SetColor(Overlay, new Color(1f, 0.72f, 0.5f, 0.07f));
            _looks[Ice].SetColor(Overlay, new Color(0.45f, 0.82f, 1f, 0.68f));
            _looks[Cold].SetColor(Overlay, new Color(0.35f, 0.65f, 1f, 0.32f));
            _looks[Fire].SetColor(Overlay, new Color(1f, 0.34f, 0.05f, 0.40f));
            _looks[Shock].SetColor(Overlay, new Color(0.55f, 1f, 0.95f, 0.45f));
            _looks[EliteLook].SetColor(Rim, new Color(1.1f, 0.12f, 0.75f));
            _looks[EliteLook].SetColor(Outline, new Color(0.55f, 0.02f, 0.38f));
            _looks[Warn].SetColor(Overlay, new Color(1f, 0.25f, 0.1f, 0.30f));
        }

        public EnemyType Type(string name) => Array.Find(_assets.enemies, t => t.name == name);

        private int Alive(EnemyType type) => _alive.TryGetValue(type, out int count) ? count : 0;

        // ------------------------------------------------------------ criação

        /// <summary>Idade da horda: no Difícil ela envelhece mais depressa, no Fácil mais devagar.</summary>
        private float Aged => Elapsed * _mode.Pace;

        /// <summary>A horda endurece com o tempo; depois dos 8 minutos, cada vez mais depressa.</summary>
        private float Toughness => 1f + Aged / 160f + Mathf.Pow(Aged / 330f, 2.8f);
        /// <summary>Nos dois primeiros minutos batem mais fraco, enquanto o jogador só tem um golpe.</summary>
        private float Fierceness => (1f + Aged / 420f + Mathf.Pow(Aged / 700f, 3f)) * Mathf.Lerp(0.6f, 1f, Elapsed / 120f);

        public Enemy Spawn(EnemyType type, Vector3 position, bool elite = false)
        {
            if (!_pool.TryGetValue(type, out Stack<Enemy> stack)) _pool[type] = stack = new Stack<Enemy>();
            Enemy enemy = stack.Count > 0 ? stack.Pop() : Create(type);
            position.y = _ground.Height(position.x, position.z);
            elite &= !type.Boss;
            enemy.Elite = elite;
            enemy.Scale = type.scale * (elite ? 1.4f : Random.Range(0.94f, 1.08f));
            enemy.Radius = type.radius * (elite ? 1.35f : 1f);
            enemy.Height = type.height * (elite ? 1.4f : 1f);
            enemy.Position = position;
            enemy.Push = Vector3.zero;
            enemy.MaxHealth = enemy.Health = type.health * _mode.Health * (elite ? 6f : 1f) *
                (type.Boss ? _mode.Boss / _mode.Health * (1f + Elapsed / 240f) : Toughness);
            enemy.Damage = type.damage * _mode.Damage * (elite ? 1.35f : 1f) * Fierceness;
            enemy.Phase = Random.value * 6f;
            enemy.Side = Random.value < 0.5f ? -1f : 1f;
            enemy.Rise = type.Boss ? 1.4f : 0.55f;
            enemy.Dying = enemy.Flash = enemy.Lunge = 0f;
            enemy.NextAttack = 0f;
            enemy.Gesture = EnemyGesture.None;
            enemy.GestureTime = 0f;
            enemy.Ready = type.Boss ? 1.2f : Random.Range(0.6f, 2f);
            enemy.Step = Random.Range(0, 4);
            enemy.Chill = enemy.ChillLeft = enemy.Frozen = enemy.Stunned = enemy.Burn = enemy.BurnLeft = 0f;
            enemy.Alive = true;
            enemy.Root.localScale = Vector3.one * enemy.Scale;
            enemy.Root.position = position + Vector3.down * enemy.Height;
            enemy.Root.gameObject.SetActive(true);
            enemy.Look = -1;
            Dress(enemy);
            _active.Add(enemy);
            _alive[type] = Alive(type) + 1;
            AliveCount++;
            if (type.Boss) Boss = enemy;
            return enemy;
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
            _attacks.Clear();
            _alive.Clear();
            AliveCount = 0;
            Boss = null;
        }

        private void Release(int index)
        {
            Enemy enemy = _active[index];
            enemy.Alive = false;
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
                float reach = radius + enemy.Radius;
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

        /// <summary>O inimigo com mais vida por perto (chefes e elites primeiro).</summary>
        public Enemy Strongest(Vector3 center, float range)
        {
            Enemy best = null;
            foreach (Enemy enemy in _active)
                if (enemy.Alive && FlatSquared(enemy.Position - center) < range * range &&
                    (best == null || enemy.Health > best.Health))
                    best = enemy;
            return best;
        }

        public void Hit(Enemy enemy, float damage, Vector3 push, bool critical = false)
        {
            if (!enemy.Alive) return;
            enemy.Health -= damage;
            Damaged?.Invoke(enemy, damage, critical);
            if (!enemy.Type.Boss)
            {
                enemy.Push += push / Mathf.Max(1f, enemy.Radius * enemy.Radius * 5f);
                // Um empurrão forte interrompe o golpe de quem é leve.
                if (enemy.Type.attack != EnemyAttack.Slam && push.sqrMagnitude > 49f) Interrupt(enemy);
            }
            enemy.Flash = 0.09f;
            Dress(enemy);
            if (enemy.Health > 0f)
            {
                GameAudio.Play("acerto", 0.5f, 0.15f, 0.07f);
                return;
            }
            Kill(enemy);
        }

        private void Kill(Enemy enemy)
        {
            enemy.Alive = false;
            enemy.Dying = enemy.Type.Boss ? 1.1f : 0.25f;
            enemy.Gesture = EnemyGesture.None;
            _alive[enemy.Type] = Alive(enemy.Type) - 1;
            AliveCount--;
            Kills++;
            if (enemy == Boss)
            {
                Boss = null;
                BossesDefeated++;
            }
            GameAudio.Play("morte", 0.6f, 0.2f, 0.08f);
            Killed?.Invoke(enemy);
        }

        // ------------------------------------------------------------ estados

        /// <summary>Deixa mais lento por um tempo (0,4 = 40% mais lento).</summary>
        public void Chill(Enemy enemy, float amount, float seconds)
        {
            if (!enemy.Alive) return;
            if (enemy.Type.Boss) amount *= 0.4f;
            enemy.Chill = enemy.ChillLeft > 0f ? Mathf.Max(enemy.Chill, amount) : amount;
            enemy.ChillLeft = Mathf.Max(enemy.ChillLeft, seconds);
            Dress(enemy);
        }

        /// <summary>Congela no lugar; chefes só ficam mais lentos.</summary>
        public void Freeze(Enemy enemy, float seconds)
        {
            if (!enemy.Alive) return;
            if (enemy.Type.Boss) { Chill(enemy, 0.7f, seconds); return; }
            enemy.Frozen = Mathf.Max(enemy.Frozen, seconds * (enemy.Elite ? 0.5f : 1f));
            Interrupt(enemy);
            Dress(enemy);
        }

        /// <summary>Choque: fica parado um instante.</summary>
        public void Stun(Enemy enemy, float seconds)
        {
            if (!enemy.Alive || enemy.Type.Boss) return;
            enemy.Stunned = Mathf.Max(enemy.Stunned, seconds * (enemy.Elite ? 0.5f : 1f));
            Interrupt(enemy);
            Dress(enemy);
        }

        /// <summary>Põe fogo: dano por segundo durante um tempo.</summary>
        public void Ignite(Enemy enemy, float perSecond, float seconds)
        {
            if (!enemy.Alive) return;
            enemy.Burn = enemy.BurnLeft > 0f ? Mathf.Max(enemy.Burn, perSecond) : perSecond;
            enemy.BurnLeft = Mathf.Max(enemy.BurnLeft, seconds);
            Dress(enemy);
        }

        private static void Interrupt(Enemy enemy)
        {
            if (enemy.Gesture == EnemyGesture.None) return;
            enemy.Gesture = EnemyGesture.None;
            enemy.Ready = Mathf.Max(enemy.Ready, 1f);
        }

        /// <summary>Escolhe a aparência do momento e só mexe nos materiais quando ela muda.</summary>
        private void Dress(Enemy enemy)
        {
            int look = enemy.Flash > 0f ? (enemy.Type.Boss || enemy.Type.attack == EnemyAttack.Slam ? BigHit : Hit_)
                : enemy.Frozen > 0f ? Ice
                : enemy.Stunned > 0f ? Shock
                : enemy.Gesture == EnemyGesture.Windup ? Warn
                : enemy.BurnLeft > 0f ? Fire
                : enemy.ChillLeft > 0f ? Cold
                : enemy.Elite ? EliteLook : Plain;
            if (look == enemy.Look) return;
            enemy.Look = look;
            foreach (Renderer renderer in enemy.Renderers) renderer.SetPropertyBlock(_looks[look]);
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
                Direct(deltaTime);
            }

            BuildGrid();
            Vector3 target = _player.position;
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                Enemy enemy = _active[i];
                if (enemy.Alive) Suffer(enemy, deltaTime);
                if (!enemy.Alive)
                {
                    float total = enemy.Type.Boss ? 1.1f : 0.25f;
                    enemy.Dying -= deltaTime;
                    float left = Mathf.Clamp01(enemy.Dying / total);
                    enemy.Root.localScale = new Vector3(2f - left, left, 2f - left) * enemy.Scale;
                    if (enemy.Dying <= 0f) Release(i);
                }
                else if (enemy.Rise > 0f)
                {
                    float total = enemy.Type.Boss ? 1.4f : 0.55f;
                    enemy.Rise -= deltaTime;
                    enemy.Root.position = enemy.Position + Vector3.down * (enemy.Height * Mathf.Max(0f, enemy.Rise / total));
                }
                else
                {
                    Move(enemy, target, deltaTime);
                }
            }
        }

        /// <summary>Conta o tempo dos estados e aplica a queimadura.</summary>
        private void Suffer(Enemy enemy, float deltaTime)
        {
            if (enemy.Flash > 0f) enemy.Flash -= deltaTime;
            if (enemy.ChillLeft > 0f) enemy.ChillLeft -= deltaTime;
            if (enemy.Frozen > 0f) enemy.Frozen -= deltaTime;
            if (enemy.Stunned > 0f) enemy.Stunned -= deltaTime;
            if (enemy.BurnLeft > 0f)
            {
                enemy.BurnLeft -= deltaTime;
                enemy.BurnTick -= deltaTime;
                if (enemy.BurnTick <= 0f)
                {
                    enemy.BurnTick = 0.5f;
                    float damage = enemy.Burn * 0.5f;
                    enemy.Health -= damage;
                    Damaged?.Invoke(enemy, damage, false);
                    if (enemy.Health <= 0f) { Kill(enemy); return; }
                }
            }
            Dress(enemy);
        }

        private void Move(Enemy enemy, Vector3 target, float deltaTime)
        {
            Vector3 toPlayer = target - enemy.Position;
            toPlayer.y = 0f;
            float distance = toPlayer.magnitude;
            if (distance > TooFar && SpawningEnabled && !enemy.Type.Boss && FindSpawnPoint(out Vector3 closer))
            {
                closer.y = _ground.Height(closer.x, closer.z);
                enemy.Position = closer;
                enemy.Rise = 0.55f;
                enemy.Gesture = EnemyGesture.None;
                return;
            }
            Vector3 direction = distance > 0.001f ? toPlayer / distance : Vector3.forward;
            float contact = enemy.Radius + 0.42f;

            Vector3 position = enemy.Position, velocity = Vector3.zero;
            if (!enemy.Halted)
            {
                velocity = Behave(enemy, direction, distance, contact, deltaTime);
                if (WaterZone.DepthAt(enemy.Position) > 0.1f) velocity *= WaterZone.Drag; // o lago também atrasa a horda
                position += velocity * deltaTime;
            }
            position += Separation(enemy) * Mathf.Min(1f, deltaTime * 8f);
            position += enemy.Push * deltaTime;
            enemy.Push = Vector3.MoveTowards(enemy.Push, Vector3.zero, 30f * deltaTime);
            position = _ground.Resolve(position, Mathf.Min(enemy.Radius, 1.2f));

            // Não atravessa o jogador.
            float dx = position.x - target.x, dz = position.z - target.z;
            float squared = dx * dx + dz * dz;
            if (squared < contact * contact && squared > 1e-6f && target.y - position.y < enemy.Height)
            {
                float scale = contact / Mathf.Sqrt(squared);
                position.x = target.x + dx * scale;
                position.z = target.z + dz * scale;
            }
            position.y = _ground.Height(position.x, position.z);
            enemy.Position = position;
            Vector3 facing = enemy.Gesture == EnemyGesture.None || enemy.Aim == Vector3.zero ? direction : enemy.Aim;
            enemy.Root.SetPositionAndRotation(position, enemy.Halted ? enemy.Root.rotation : Quaternion.LookRotation(facing));

            // Encostar machuca; pular por cima evita o golpe.
            enemy.NextAttack -= deltaTime;
            if (!enemy.Halted && distance <= contact + 0.25f && enemy.NextAttack <= 0f &&
                target.y - position.y < enemy.Height * 0.8f)
            {
                enemy.NextAttack = 1f;
                enemy.Lunge = 0.3f;
                Attacked?.Invoke(enemy.Damage);
            }
            if (!enemy.Halted) Animate(enemy, velocity.magnitude, deltaTime);
        }

        // ------------------------------------------------------------ golpes

        /// <summary>Decide o que fazer e devolve a velocidade desejada.</summary>
        private Vector3 Behave(Enemy enemy, Vector3 direction, float distance, float contact, float deltaTime)
        {
            // No primeiro minuto e meio todos andam mais devagar: dá tempo de entender o jogo.
            float warmUp = Mathf.Lerp(0.82f, 1f, Elapsed / 90f);
            float speed = enemy.Type.speed * _mode.Speed * warmUp * (enemy.ChillLeft > 0f ? 1f - enemy.Chill : 1f);
            enemy.Ready -= deltaTime * (enemy.ChillLeft > 0f ? 1f - enemy.Chill * 0.5f : 1f);

            if (enemy.Gesture != EnemyGesture.None)
            {
                enemy.GestureTime -= deltaTime;
                bool over = enemy.GestureTime <= 0f;
                switch (enemy.Gesture)
                {
                    case EnemyGesture.Windup:
                        if (over) Strike(enemy, direction);
                        return Vector3.zero;
                    case EnemyGesture.Dash:
                        if (over) Begin(enemy, EnemyGesture.Recover, 0.45f);
                        return enemy.Aim * (enemy.Type.Boss ? 13f : 12f);
                    default:
                        if (over) enemy.Gesture = EnemyGesture.None;
                        return Vector3.zero;
                }
            }
            if (enemy.Ready <= 0f && Prepare(enemy, direction, distance)) return Vector3.zero;

            if (enemy.Type.Ranged)
            {
                // Mantém distância e circula em volta do jogador.
                if (distance > 11f) return direction * speed;
                if (distance < 6f) return direction * (-speed * 0.75f);
                return new Vector3(-direction.z, 0f, direction.x) * (enemy.Side * speed * 0.45f);
            }
            return distance > contact ? direction * Mathf.Min(speed, (distance - contact) / Mathf.Max(deltaTime, 0.001f)) : Vector3.zero;
        }

        private static void Begin(Enemy enemy, EnemyGesture gesture, float seconds)
        {
            enemy.Gesture = gesture;
            enemy.GestureTime = enemy.GestureLength = seconds;
        }

        /// <summary>Começa o golpe se o jogador estiver ao alcance: é aqui que o aviso aparece.</summary>
        private bool Prepare(Enemy enemy, Vector3 direction, float distance)
        {
            EnemyType type = enemy.Type;
            switch (type.attack)
            {
                case EnemyAttack.Leap when distance > 2.4f && distance < 6.5f:
                    Begin(enemy, EnemyGesture.Windup, 0.42f * _mode.Warning);
                    break;
                case EnemyAttack.Shoot when distance < 13f:
                    Begin(enemy, EnemyGesture.Windup, 0.6f * _mode.Warning);
                    break;
                case EnemyAttack.Lob when distance < 14f:
                    Begin(enemy, EnemyGesture.Windup, 0.5f * _mode.Warning);
                    break;
                case EnemyAttack.Slam when distance < enemy.Radius + 2.6f:
                {
                    float delay = 0.95f * _mode.Warning;
                    Begin(enemy, EnemyGesture.Windup, delay);
                    _attacks.Area(enemy.Position + direction * (enemy.Radius + 0.9f), enemy.Radius + 2.1f, delay,
                        enemy.Damage, type.cold, enemy);
                    break;
                }
                case EnemyAttack.Boss:
                    return PrepareBoss(enemy, direction, distance);
                default:
                    return false;
            }
            enemy.Aim = direction;
            Dress(enemy);
            return true;
        }

        private bool PrepareBoss(Enemy boss, Vector3 direction, float distance)
        {
            // A pancada precisa de alguém perto; de longe, no lugar dela vem a investida.
            boss.Step = (boss.Step + Random.Range(1, 4)) % 4;
            boss.Aim = direction;
            bool angry = boss.Health < boss.MaxHealth * 0.5f;
            switch (boss.Step)
            {
                case 0: // leque de tiros
                    Begin(boss, EnemyGesture.Windup, 0.75f * _mode.Warning);
                    break;
                case 1: // pancada ou investida
                    if (distance < boss.Radius + 6f)
                    {
                        float delay = 1.15f * _mode.Warning;
                        Begin(boss, EnemyGesture.Windup, delay);
                        _attacks.Area(boss.Position + direction * 1.5f, boss.Radius + (angry ? 6f : 5f), delay,
                            boss.Damage * 1.2f, boss.Type.cold, boss);
                    }
                    else
                    {
                        Begin(boss, EnemyGesture.Windup, 0.8f * _mode.Warning);
                    }
                    break;
                case 2: // chuva em volta do jogador
                    Begin(boss, EnemyGesture.Windup, 0.7f * _mode.Warning);
                    break;
                default: // chama reforço
                    Begin(boss, EnemyGesture.Windup, 0.9f);
                    break;
            }
            Dress(boss);
            return true;
        }

        /// <summary>O fim da preparação: o golpe sai.</summary>
        private void Strike(Enemy enemy, Vector3 direction)
        {
            EnemyType type = enemy.Type;
            enemy.Lunge = 0.3f;
            Begin(enemy, EnemyGesture.Recover, 0.4f);
            Vector3 hand = enemy.Position + Vector3.up * (enemy.Height * 0.6f) + direction * (enemy.Radius + 0.3f);
            switch (type.attack)
            {
                case EnemyAttack.Leap:
                    Begin(enemy, EnemyGesture.Dash, 0.42f);
                    enemy.Ready = Random.Range(2.6f, 4.5f);
                    break;
                case EnemyAttack.Shoot:
                    enemy.Aim = direction;
                    _attacks.Shot(hand, direction, 11.5f, enemy.Damage, type.cold, enemy.Elite ? 1.5f : 1f);
                    enemy.Ready = Random.Range(2.8f, 4f);
                    break;
                case EnemyAttack.Lob:
                    enemy.Aim = direction;
                    _attacks.Lob(hand, Ahead(0.55f), 1.75f * (enemy.Elite ? 1.4f : 1f), 1.15f * _mode.Warning,
                        enemy.Damage, type.cold);
                    enemy.Ready = Random.Range(3f, 4.4f);
                    break;
                case EnemyAttack.Slam:
                    enemy.Ready = Random.Range(2.6f, 3.6f);
                    Begin(enemy, EnemyGesture.Recover, 0.7f);
                    break;
                case EnemyAttack.Boss:
                    StrikeBoss(enemy, direction, hand);
                    break;
            }
            Dress(enemy);
        }

        private void StrikeBoss(Enemy boss, Vector3 direction, Vector3 hand)
        {
            bool angry = boss.Health < boss.MaxHealth * 0.5f;
            boss.Ready = angry ? 1.3f : 2.2f;
            Begin(boss, EnemyGesture.Recover, 0.6f);
            float distance = Vector3.Distance(boss.Position, _player.position);
            switch (boss.Step)
            {
                case 0:
                {
                    int shots = angry ? 9 : 6;
                    for (int i = 0; i < shots; i++)
                    {
                        float spread = (i / (shots - 1f) - 0.5f) * (angry ? 110f : 75f);
                        _attacks.Shot(hand, Quaternion.Euler(0f, spread, 0f) * direction, 10.5f, boss.Damage * 0.7f,
                            boss.Type.cold, 1.7f);
                    }
                    break;
                }
                case 1:
                    if (distance >= boss.Radius + 6f)
                    {
                        boss.Aim = direction;
                        Begin(boss, EnemyGesture.Dash, Mathf.Clamp(distance / 13f, 0.35f, 0.9f));
                    }
                    break;
                case 2:
                {
                    int drops = angry ? 11 : 7;
                    for (int i = 0; i < drops; i++)
                    {
                        Vector2 off = Random.insideUnitCircle * 7f;
                        Vector3 point = i == 0 ? Ahead(0.4f) : _player.position + new Vector3(off.x, 0f, off.y);
                        _attacks.Rain(point, 2.1f, (1.05f + i * 0.13f) * _mode.Warning, boss.Damage * 0.8f, boss.Type.cold);
                    }
                    break;
                }
                default:
                {
                    int help = angry ? 12 : 8;
                    for (int i = 0; i < help && AliveCount < MaxAlive; i++)
                    {
                        float angle = i * Mathf.PI * 2f / help;
                        Spawn(_assets.enemies[i % 3 == 0 ? 1 : 0], boss.Position +
                            new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (boss.Radius + 2.5f));
                    }
                    break;
                }
            }
        }

        private Vector3 _lastPlayer, _playerVelocity;

        /// <summary>Onde o jogador estará daqui a pouco se continuar no mesmo passo.</summary>
        private Vector3 Ahead(float seconds) => _player.position + _playerVelocity * seconds;

        private void LateUpdate()
        {
            if (_player == null || Time.deltaTime <= 0f) return;
            Vector3 velocity = (_player.position - _lastPlayer) / Time.deltaTime;
            velocity.y = 0f;
            _lastPlayer = _player.position;
            if (velocity.sqrMagnitude < 400f) _playerVelocity = Vector3.Lerp(_playerVelocity, velocity, 0.2f);
        }

        /// <summary>Balanço das peças: pernas alternadas, braços no contratempo, corpo quicando.</summary>
        private static void Animate(Enemy enemy, float speed, float deltaTime)
        {
            float pace = Mathf.Min(speed, 6f);
            enemy.Phase += deltaTime * (pace > 0.05f ? pace * 3.2f / Mathf.Max(0.5f, enemy.Height) : 2f);
            float swing = Mathf.Sin(enemy.Phase) * (pace > 0.05f ? 1f : 0.15f);
            enemy.Lunge = Mathf.Max(0f, enemy.Lunge - deltaTime);
            float strike = Mathf.Sin(enemy.Lunge / 0.3f * Mathf.PI) * -75f;

            // Preparando o golpe, os braços sobem e o corpo recua; ao bater, descem de uma vez.
            float raise = 0f, lean = 0f, crouch = 0f;
            if (enemy.Gesture == EnemyGesture.Windup)
            {
                float t = 1f - enemy.GestureTime / Mathf.Max(0.01f, enemy.GestureLength);
                raise = Mathf.SmoothStep(0f, 1f, t * 1.6f);
                lean = -14f * raise;
                crouch = raise * 0.12f + Mathf.Sin(t * 60f) * 0.012f;
                strike = 0f;
            }
            else if (enemy.Gesture == EnemyGesture.Dash)
            {
                lean = 26f;
            }

            bool crawler = enemy.ArmL == null;
            if (enemy.LegL != null)
                enemy.LegL.localRotation = crawler ? Quaternion.Euler(0f, swing * 22f, swing * 6f) : Quaternion.Euler(swing * 36f, 0f, 0f);
            if (enemy.LegR != null)
                enemy.LegR.localRotation = crawler ? Quaternion.Euler(0f, -swing * 22f, swing * 6f) : Quaternion.Euler(-swing * 36f, 0f, 0f);
            if (enemy.ArmL != null) enemy.ArmL.localRotation = Quaternion.Euler(-swing * 28f + strike - 150f * raise, 0f, 0f);
            if (enemy.ArmR != null) enemy.ArmR.localRotation = Quaternion.Euler(swing * 28f + strike - 150f * raise, 0f, 0f);
            if (enemy.Body != null)
            {
                float jump = enemy.Gesture == EnemyGesture.Dash
                    ? Mathf.Sin((1f - enemy.GestureTime / enemy.GestureLength) * Mathf.PI) * 0.7f : 0f;
                enemy.Body.localPosition = enemy.BodyRest +
                    Vector3.up * ((Mathf.Abs(swing) * 0.05f - crouch) * enemy.Type.height + jump);
                enemy.Body.localRotation = Quaternion.Euler(-strike * 0.2f + lean, 0f, swing * 3f);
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
                        float minimum = enemy.Radius + other.Radius;
                        float squared = dx * dx + dz * dz;
                        if (squared >= minimum * minimum) continue;
                        if (squared < 1e-4f)
                        {
                            push += new Vector3(Random.value - 0.5f, 0f, Random.value - 0.5f) * 0.2f;
                            continue;
                        }
                        float distance = Mathf.Sqrt(squared);
                        // Os maiores empurram os menores.
                        float share = other.Radius / minimum;
                        push += new Vector3(dx, 0f, dz) / distance * ((minimum - distance) * share);
                    }
                }
            return push;
        }

        // ------------------------------------------------------------ ondas

        /// <summary>Dita o ritmo da partida: fluxo constante, um cerco por minuto e um chefe a cada três.</summary>
        private void Direct(float deltaTime)
        {
            if (Elapsed < 1.5f) return;
            if (Elapsed >= _nextBoss)
            {
                _nextBoss += BossEvery;
                _nextSiege = Mathf.Max(_nextSiege, Elapsed + 30f);
                SummonBoss();
            }
            else if (Elapsed >= _nextSiege)
            {
                _nextSiege += SiegeEvery;
                if (_nextSiege % BossEvery < 1f) _nextSiege += SiegeEvery; // esse minuto é do chefe
                Siege();
            }

            float calm = Boss != null ? 0.55f : 1f; // com o chefe em campo, a horda abre espaço
            int wanted = Mathf.Min(MaxAlive, Mathf.RoundToInt((9f + Elapsed * 0.40f) * _mode.Crowd * calm));
            _toSpawn = Mathf.Min(_toSpawn + deltaTime * (1.3f + Elapsed / 42f) * _mode.Crowd * calm, 8f);
            while (_toSpawn >= 1f && AliveCount < wanted)
            {
                _toSpawn -= 1f;
                if (!FindSpawnPoint(out Vector3 point)) continue;
                float chance = Elapsed < 75f ? 0f : Mathf.Min(0.012f + Elapsed / 26000f, 0.04f) * _mode.Elites;
                Spawn(Draw(), point, Random.value < chance);
            }
        }

        /// <summary>Faz o chefe do mapa aparecer diante do jogador.</summary>
        public void SummonBoss()
        {
            EnemyType type = Array.Find(_assets.enemies, t => t.Boss);
            if (type == null || Boss != null) return;
            Vector3 ahead = _player.position + _player.forward * 15f;
            if (new Vector2(ahead.x, ahead.z).magnitude > ArenaGround.Radius - 4f) ahead = _player.position * 0.75f;
            Enemy boss = Spawn(type, _ground.Resolve(ahead, 1.5f));
            // Cada novo chefe da mesma partida vem mais forte.
            boss.MaxHealth = boss.Health = boss.Health * (1f + 0.75f * _bosses);
            _bosses++;
            Announced?.Invoke(type.title, true);
        }

        private void Siege()
        {
            int count = Mathf.RoundToInt((12f + Elapsed / 20f) * _mode.Crowd);
            for (int i = 0; i < count && AliveCount < MaxAlive; i++)
            {
                float angle = i * Mathf.PI * 2f / count;
                Vector3 point = _player.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 17f;
                if (new Vector2(point.x, point.z).magnitude < ArenaGround.Radius - 1f) Spawn(_assets.enemies[0], point);
            }
            Announced?.Invoke("CERCO!", false);
        }

        private EnemyType Draw()
        {
            float total = 0f;
            foreach (EnemyType type in _assets.enemies)
                if (Allowed(type)) total += type.weight;
            float pick = Random.value * total;
            foreach (EnemyType type in _assets.enemies)
            {
                if (!Allowed(type)) continue;
                if ((pick -= type.weight) <= 0f) return type;
            }
            return _assets.enemies[0];
        }

        private bool Allowed(EnemyType type) =>
            !type.Boss && Elapsed >= type.firstAppears && (type.limit <= 0 || Alive(type) < type.limit * _mode.Crowd);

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
