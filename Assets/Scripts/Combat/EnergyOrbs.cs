using System.Collections.Generic;
using AuraSurvivors.Audio;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace AuraSurvivors.Combat
{
    /// <summary>
    /// Orbes de energia, o golpe padrão. A de Kael é cercada por anéis e solta arcos em quem passa
    /// perto; a de Vargo é um núcleo derretido com pedras em órbita, lento e de estouro grande.
    /// </summary>
    public sealed class EnergyOrbs : MonoBehaviour
    {
        private const float ChargeTime = 0.16f;
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private sealed class Orb
        {
            public GameObject Go;
            public Transform Core, Halo, Orbit;
            public TrailRenderer Trail;
            public Enemy Target;
            public Vector3 Direction;
            public float Age, Size, Damage, Splash, NextZap;
            public float Angle;
            public readonly List<Enemy> Zapped = new List<Enemy>();
        }

        private readonly List<Orb> _orbs = new List<Orb>();
        private readonly List<Enemy> _near = new List<Enemy>();
        private Battle _battle;
        private CombatAssets _assets;
        private Mesh _sphere, _cube;
        private bool _electric;
        private string _id;
        private Color _color;

        /// <summary>Orbes no ar e estouros já feitos (usados pelo teste).</summary>
        public int Active => _orbs.FindAll(o => o.Go.activeSelf).Count;
        public int Exploded { get; private set; }

        public void Init(Battle battle, CombatAssets assets, string characterId)
        {
            _battle = battle;
            _assets = assets;
            _id = characterId;
            _electric = characterId == "Kael";
            _color = _electric ? new Color(0.2f, 0.95f, 0.85f) : new Color(1f, 0.4f, 0.05f);
            _sphere = PrimitiveMesh(PrimitiveType.Sphere);
            _cube = PrimitiveMesh(PrimitiveType.Cube);
        }

        private static Mesh PrimitiveMesh(PrimitiveType type)
        {
            GameObject temporary = GameObject.CreatePrimitive(type);
            Mesh mesh = temporary.GetComponent<MeshFilter>().sharedMesh;
            Destroy(temporary);
            return mesh;
        }

        /// <summary>Forma a orbe diante do personagem e a lança no alvo.</summary>
        public void Launch(Enemy target, float damage, float splash, float size)
        {
            Orb orb = _orbs.Find(o => !o.Go.activeSelf);
            if (orb == null) _orbs.Add(orb = Create());
            orb.Target = target;
            orb.Damage = damage;
            orb.Splash = splash;
            orb.Size = size;
            orb.Age = 0f;
            orb.NextZap = 0f;
            orb.Angle = Random.value * 360f;
            orb.Zapped.Clear();
            Vector3 way = target.Position - _battle.Player.position;
            way.y = 0f;
            orb.Direction = way.sqrMagnitude > 0.01f ? way.normalized : _battle.Player.forward;
            orb.Go.transform.position = Hands(orb);
            orb.Go.transform.localScale = Vector3.one * 0.05f;
            orb.Go.SetActive(true);
            orb.Trail.Clear();
            orb.Trail.widthMultiplier = size * 1.3f;
            GameAudio.Character(_id, "orbe", 0.55f, 0.12f);
        }

        private Vector3 Hands(Orb orb) => _battle.Chest + orb.Direction * 0.85f;

        private Transform Part(Transform parent, string name, Mesh mesh, Material material, float scale, Color? color)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one * scale;
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            if (color.HasValue)
            {
                var block = new MaterialPropertyBlock();
                block.SetColor(ColorId, color.Value);
                renderer.SetPropertyBlock(block);
            }
            return go.transform;
        }

        private Orb Create()
        {
            var go = new GameObject("Orbe");
            go.transform.SetParent(transform, false);
            var orb = new Orb { Go = go };
            // A malha da esfera tem diâmetro 1: a escala é o diâmetro.
            orb.Core = Part(go.transform, "Miolo", _sphere, _assets.orbCore, 1.5f, _color);
            orb.Halo = Part(go.transform, "Halo", _sphere, _assets.orbHalo, 3.4f, _color);

            var orbit = new GameObject("Orbita").transform;
            orbit.SetParent(go.transform, false);
            orb.Orbit = orbit;
            if (_electric)
            {
                for (int i = 0; i < 2; i++)
                {
                    var ring = new GameObject("Anel").AddComponent<LineRenderer>();
                    ring.transform.SetParent(orbit, false);
                    ring.transform.localRotation = Quaternion.Euler(i == 0 ? 65f : -65f, 0f, i * 40f);
                    ring.useWorldSpace = false;
                    ring.loop = true;
                    ring.sharedMaterial = _assets.bolt;
                    ring.shadowCastingMode = ShadowCastingMode.Off;
                    ring.startColor = ring.endColor = new Color(0.75f, 1f, 1f);
                    ring.widthMultiplier = 0.07f;
                    ring.positionCount = 28;
                    for (int p = 0; p < 28; p++)
                    {
                        float a = p * Mathf.PI * 2f / 28f;
                        float wobble = 1.15f + (p % 3 == 0 ? 0.14f : 0f);
                        ring.SetPosition(p, new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * wobble);
                    }
                }
            }
            else
            {
                for (int i = 0; i < 5; i++)
                {
                    float a = i * Mathf.PI * 2f / 5f;
                    Transform stone = Part(orbit, "Pedra", _cube, _assets.rock, 0.34f + 0.1f * (i % 2), null);
                    stone.localPosition = new Vector3(Mathf.Cos(a), 0.35f * Mathf.Sin(a * 2f), Mathf.Sin(a)) * 1.15f;
                    stone.localRotation = Random.rotation;
                }
            }

            var trail = go.AddComponent<TrailRenderer>();
            trail.sharedMaterial = _assets.bolt;
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.time = _electric ? 0.16f : 0.3f;
            trail.minVertexDistance = 0.1f;
            trail.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);
            Color tail = _color;
            tail.a = 0.75f;
            trail.startColor = tail;
            tail.a = 0f;
            trail.endColor = tail;
            orb.Trail = trail;
            return orb;
        }

        private void Update()
        {
            float deltaTime = Time.deltaTime;
            if (deltaTime <= 0f || _battle == null) return;
            foreach (Orb orb in _orbs)
                if (orb.Go.activeSelf) Step(orb, deltaTime);
        }

        private void Step(Orb orb, float deltaTime)
        {
            orb.Age += deltaTime;
            orb.Angle += deltaTime * (_electric ? 620f : 260f);
            orb.Orbit.localRotation = Quaternion.Euler(_electric ? orb.Angle * 0.3f : 12f, orb.Angle, 0f);
            float pulse = 1f + 0.08f * Mathf.Sin(orb.Age * 40f);
            Transform body = orb.Go.transform;

            if (orb.Age < ChargeTime)
            {
                body.position = Hands(orb);
                body.localScale = Vector3.one * (orb.Size * Mathf.Lerp(0.15f, 1f, orb.Age / ChargeTime) * pulse);
                orb.Trail.Clear();
                return;
            }
            body.localScale = Vector3.one * (orb.Size * pulse);

            // Persegue o alvo com uma curva suave.
            if (orb.Target != null && orb.Target.Alive)
            {
                Vector3 wanted = orb.Target.Position - body.position;
                wanted.y = 0f;
                if (wanted.sqrMagnitude > 0.04f)
                    orb.Direction = Vector3.RotateTowards(orb.Direction, wanted.normalized, 6f * deltaTime, 0f);
            }
            Vector3 position = body.position + orb.Direction * ((_electric ? 17f : 11f) * deltaTime);
            float height = _battle.Ground.Height(position.x, position.z) + 1f;
            position.y = Mathf.MoveTowards(position.y, height, 5f * deltaTime);
            body.position = position;

            if (_electric && (orb.NextZap -= deltaTime) <= 0f)
            {
                orb.NextZap = 0.09f;
                Enemy passing = _battle.Horde.Nearest(position, 2.6f, orb.Zapped);
                if (passing != null && passing != orb.Target)
                {
                    orb.Zapped.Add(passing);
                    _battle.Vfx.Lightning(position, passing.Position + Vector3.up * 0.6f, new Color(0.55f, 1f, 1f), 0.22f);
                    _battle.Horde.Hit(passing, orb.Damage * 0.4f, Vector3.zero);
                }
            }

            Vector3 floor = position;
            floor.y = _battle.Player.position.y;
            _battle.Horde.InRadius(floor, orb.Size * 0.75f, _near);
            if (_near.Count > 0 || orb.Age > 1.5f) Explode(orb);
        }

        private void Explode(Orb orb)
        {
            Vector3 center = orb.Go.transform.position;
            orb.Go.SetActive(false);
            Exploded++;

            _battle.Horde.InRadius(center, orb.Splash, _near);
            foreach (Enemy enemy in _near)
            {
                Vector3 away = enemy.Position - center;
                away.y = 0f;
                _battle.Horde.Hit(enemy, orb.Damage, away.normalized * (_electric ? 4f : 11f));
            }

            _battle.Vfx.Ring(center, orb.Splash, _color);
            _battle.Vfx.Sparks(center, Color.Lerp(_color, Color.white, 0.35f), _electric ? 16 : 24, 7f, 0.3f);
            if (!_electric) _battle.Vfx.Pool(center, orb.Splash * 0.6f, new Color(1f, 0.35f, 0.04f, 0.6f), 1.2f);
            GameAudio.Character(_id, "estouro", 0.6f, 0.1f);
        }
    }
}
