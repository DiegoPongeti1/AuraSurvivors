using System;
using System.Collections;
using System.Linq;
using AuraSurvivors.Audio;
using AuraSurvivors.Characters;
using AuraSurvivors.Combat;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace AuraSurvivors.Game
{
    /// <summary>Materiais usados pela transformação; o montador do mapa os preenche.</summary>
    [Serializable]
    public sealed class TransformationAssets
    {
        public Material crack, aura, rock, bolt;
    }

    /// <summary>
    /// T passa para a próxima forma e, depois da última, volta à base. A aura cresce a cada forma;
    /// só na última o chão racha onde o personagem pisa.
    /// Ficar transformado gasta a barra de aura, mais depressa nas formas altas; na base ela volta
    /// com o tempo e a cada inimigo abatido. Vazia, o personagem volta à base sozinho.
    /// Enquanto a maestria não existir, todas as formas ficam liberadas.
    /// </summary>
    public sealed class PlayerTransformation : MonoBehaviour
    {
        private static readonly float[] AuraRate = { 0f, 22f, 50f, 100f };
        /// <summary>Quantos segundos a barra cheia dura em cada forma, no Médio.</summary>
        private static readonly float[] Endurance = { 0f, 42f, 30f, 21f };
        /// <summary>Aura mínima para despertar a partir da base.</summary>
        public const float Threshold = 0.25f;
        /// <summary>Quem fica de cabelo dourado, com raios e aura de chamas ao se transformar.</summary>
        private static readonly string[] Golden = { "Bonk", "Iris" };
        private static readonly Color GoldAura = new Color(1f, 0.84f, 0.3f);

        private CharacterDefinition _character;
        private PlayerController _player;
        private GroundCracks _cracks;
        private ParticleSystem _aura;
        private SuperForm _super;
        private InputAction _transform;
        private Vector3 _lastPosition;
        private float _walked, _airTime, _duration;
        private bool _leftFoot;
        private Hero _hero;
        private Difficulty _mode;

        public int Form { get; private set; }
        public int LastForm => _character.transformations.Length - 1;
        public string FormName => _character.transformations[Form].name;
        public int CracksMade => _cracks.Total;
        /// <summary>Forma dourada (só Bonk e Iris); nula nos outros.</summary>
        public SuperForm Super => _super;
        public event Action Changed;
        /// <summary>Barra de aura, de 0 a 1.</summary>
        public float Aura { get; private set; } = 1f;
        public bool Ready => Form > 0 || Aura >= Threshold || GameSettings.Current.endlessAura;
        /// <summary>T foi apertado sem aura suficiente.</summary>
        public event Action Refused;

        /// <summary>Liga a barra ao combate: o modo de jogo e as melhorias mudam o gasto.</summary>
        public void Bind(Hero hero, Difficulty mode)
        {
            _hero = hero;
            _mode = mode;
        }

        /// <summary>Recarrega a barra; transformado, rende menos da metade.</summary>
        public void Charge(float amount) => Aura = Mathf.Clamp01(Aura + amount * (Form > 0 ? 0.4f : 1f));

        public void Init(CharacterDefinition character, PlayerController player, Animator animator,
            TransformationAssets assets)
        {
            _character = character;
            _player = player;
            AnimationClip clip = animator.runtimeAnimatorController.animationClips
                .FirstOrDefault(c => c.name == "Transform");
            _duration = clip != null ? clip.length : 1.5f;

            _cracks = new GameObject("Rachaduras").AddComponent<GroundCracks>();
            _cracks.Init(assets.crack, assets.rock, character.auraColor);
            _aura = CreateAura(assets.aura);
            if (Array.IndexOf(Golden, character.id) >= 0)
            {
                _super = gameObject.AddComponent<SuperForm>();
                _super.Init(assets.bolt != null ? assets.bolt : assets.aura, assets.aura);
                var main = _aura.main;
                main.startColor = GoldAura;
            }
            _lastPosition = transform.position;
        }

        private void Awake()
        {
            _transform = new InputAction("Transformar", InputActionType.Button, "<Keyboard>/t");
            _transform.AddBinding("<Gamepad>/buttonWest");
        }

        private void OnEnable() => _transform.Enable();

        private void OnDisable() => _transform.Disable();

        private void OnDestroy()
        {
            _transform.Dispose();
            GameAudio.Aura(null, 0);
        }

        private void Update()
        {
            float deltaTime = Time.deltaTime;
            if (deltaTime <= 0f || _player == null) return;

            if (_transform.WasPressedThisFrame()) Advance();
            Spend(deltaTime);
            Footsteps(deltaTime);
        }

        private void Spend(float deltaTime)
        {
            if (_hero == null || _hero.Dead) return;
            if (GameSettings.Current.endlessAura) Aura = 1f;
            else if (Form == 0) Aura = Mathf.Min(1f, Aura + deltaTime / 90f);
            else if (!_player.Busy) // a animação do despertar não conta
            {
                Aura -= deltaTime * _mode.AuraDrain * _hero.AuraSpending / Endurance[Mathf.Min(Form, Endurance.Length - 1)];
                if (Aura <= 0f)
                {
                    Aura = 0f;
                    Enter(0);
                }
            }
        }

        /// <summary>O que a tecla T faz: próxima forma, ou de volta à base depois da última.</summary>
        public void Advance()
        {
            if (!_player.Grounded || _player.Busy) return;
            if (Ready) Next();
            else Refused?.Invoke();
        }

        private void Next() => Enter((Form + 1) % _character.transformations.Length);

        private void Enter(int form)
        {
            Form = form;
            SetAura();
            if (_super != null) _super.SetForm(Form, LastForm);
            GameAudio.Aura(_character.id, Form);
            if (Form == 0) GameAudio.Character(_character.id, "destransformar", 0.7f);
            if (Form > 0)
            {
                _player.Perform("Transform", _duration);
                GameAudio.Character(_character.id, "transformar", 1f);
                if (Form == LastForm) StartCoroutine(Burst());
            }
            Changed?.Invoke();
        }

        /// <summary>No auge do despertar, o chão arrebenta em volta.</summary>
        private IEnumerator Burst()
        {
            yield return new WaitForSeconds(_duration * 0.4f);
            _cracks.Open(transform.position, 9f, 9f, 60);
            yield return new WaitForSeconds(_duration * 0.2f);
            _cracks.Open(transform.position, 6f, 8f, 28);
        }

        private void Footsteps(float deltaTime)
        {
            Vector3 moved = transform.position - _lastPosition;
            _lastPosition = transform.position;
            moved.y = 0f;
            if (moved.magnitude > 2f) moved = Vector3.zero; // teleporte

            bool landed = _player.Grounded && _airTime > 0.3f;
            _airTime = _player.Grounded ? 0f : _airTime + deltaTime;
            if (Form != LastForm || !_player.Grounded || _player.Busy) return;

            if (landed)
            {
                _cracks.Open(transform.position, 5.5f, 8f, 26);
                _walked = 0f;
                return;
            }

            _walked += moved.magnitude;
            float stride = _player.State == "Run" ? 1.6f : 0.95f;
            if (_walked < stride) return;
            _walked -= stride;
            _leftFoot = !_leftFoot;
            Vector3 foot = transform.position + transform.right * (_leftFoot ? -0.22f : 0.22f);
            _cracks.Open(foot, UnityEngine.Random.Range(2.8f, 3.4f), 6f, 7);
        }

        private void SetAura()
        {
            var emission = _aura.emission;
            emission.rateOverTime = AuraRate[Mathf.Min(Form, AuraRate.Length - 1)];
            var main = _aura.main;
            float size = 0.2f + 0.09f * Form;
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size * 1.4f);
        }

        private ParticleSystem CreateAura(Material material)
        {
            var go = new GameObject("Aura");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0.15f, 0f);
            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = system.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
            main.startSpeed = 0f;
            main.startColor = _character.auraColor;
            main.maxParticles = 200;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = system.emission;
            emission.rateOverTime = 0f;
            var shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.55f;
            shape.radiusThickness = 0.5f;
            shape.rotation = new Vector3(90f, 0f, 0f);
            var rise = system.velocityOverLifetime;
            rise.enabled = true;
            rise.space = ParticleSystemSimulationSpace.World;
            rise.x = new ParticleSystem.MinMaxCurve(0f, 0f);
            rise.y = new ParticleSystem.MinMaxCurve(1.8f, 3.8f);
            rise.z = new ParticleSystem.MinMaxCurve(0f, 0f);

            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.55f, 0.2f), new GradientAlphaKey(0f, 1f) });
            var color = system.colorOverLifetime;
            color.enabled = true;
            color.color = gradient;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            system.Play();
            return system;
        }
    }
}
