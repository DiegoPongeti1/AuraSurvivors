using AuraSurvivors.Audio;
using AuraSurvivors.Characters;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AuraSurvivors.Game
{
    /// <summary>
    /// Movimento com CharacterController: A/D viram o personagem (a câmera acompanha) e
    /// W/S vão para frente e para trás. Tem gravidade, pulo, encostas e empurrão em corpos soltos.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerController : MonoBehaviour
    {
        [SerializeField] private float walkSpeed = 3f;
        [SerializeField] private float runSpeed = 7f;
        [SerializeField] private float acceleration = 45f;
        [SerializeField] private float turnSpeed = 150f;
        [SerializeField] private float jumpHeight = 1.5f;
        [SerializeField] private float gravity = -26f;

        private CharacterController _controller;
        private Animator _animator;
        private string _id;
        private InputAction _drive, _turn, _walk, _jump;
        private Vector3 _planar;
        private float _vertical;
        private float _busy, _flourish, _stride, _airTime;
        private string _state = "Idle";

        public bool Grounded => _controller.isGrounded;
        public float RunSpeed => runSpeed;
        public string State => _state;
        public bool Busy => _busy > 0f;
        public bool Wading => WaterZone.DepthAt(transform.position) > 0.1f;
        /// <summary>Multiplicador de velocidade das melhorias.</summary>
        public float SpeedScale { get; set; } = 1f;

        /// <summary>Quem dirige no lugar do teclado: x vira, y anda (usado pela simulação de equilíbrio).</summary>
        public System.Func<Vector2> Autopilot { get; set; }

        /// <summary>Gesto de ataque quando está parado; não impede de andar.</summary>
        public void Flourish(string state, float seconds)
        {
            if (Busy || _state != "Idle" && _state != state) return;
            _flourish = seconds;
            _state = state;
            _animator.speed = 1.3f;
            _animator.CrossFadeInFixedTime(state, 0.08f, 0, 0f);
        }

        /// <summary>Toca uma animação inteira; o personagem não anda enquanto isso.</summary>
        public void Perform(string state, float seconds)
        {
            _busy = seconds;
            _state = state;
            _animator.speed = 1f;
            _animator.CrossFadeInFixedTime(state, 0.1f, 0);
        }

        /// <summary>Duração da animação (0 se o personagem não tem esse clipe).</summary>
        public float ClipLength(string state)
        {
            if (_animator == null || _animator.runtimeAnimatorController == null) return 0f;
            foreach (AnimationClip clip in _animator.runtimeAnimatorController.animationClips)
                if (clip.name == state) return clip.length;
            return 0f;
        }

        public void Init(Animator animator, CharacterDefinition character)
        {
            _animator = animator;
            _id = character.id;
            // Atributo de velocidade: cada personagem corre de um jeito.
            runSpeed = 4.5f + character.speed * 0.35f;
        }

        /// <summary>Muda o jogador de lugar (o CharacterController precisa ser desligado).</summary>
        public void Teleport(Vector3 position, float yaw = 0f)
        {
            _controller.enabled = false;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            _controller.enabled = true;
            _planar = Vector3.zero;
            _vertical = 0f;
        }

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();

            // Eixos separados: andar e virar ao mesmo tempo não reduz um nem outro.
            _drive = new InputAction("Avancar", InputActionType.Value);
            _drive.AddCompositeBinding("1DAxis").With("Negative", "<Keyboard>/s").With("Positive", "<Keyboard>/w");
            _drive.AddCompositeBinding("1DAxis")
                .With("Negative", "<Keyboard>/downArrow").With("Positive", "<Keyboard>/upArrow");
            _drive.AddBinding("<Gamepad>/leftStick/y", processors: "axisDeadzone(min=0.15)");
            _turn = new InputAction("Virar", InputActionType.Value);
            _turn.AddCompositeBinding("1DAxis").With("Negative", "<Keyboard>/a").With("Positive", "<Keyboard>/d");
            _turn.AddCompositeBinding("1DAxis")
                .With("Negative", "<Keyboard>/leftArrow").With("Positive", "<Keyboard>/rightArrow");
            _turn.AddBinding("<Gamepad>/leftStick/x", processors: "axisDeadzone(min=0.15)");
            _turn.AddBinding("<Gamepad>/rightStick/x", processors: "axisDeadzone(min=0.15)");
            _walk = new InputAction("Andar", InputActionType.Button);
            _walk.AddBinding("<Keyboard>/leftShift");
            _walk.AddBinding("<Gamepad>/leftShoulder");
            _jump = new InputAction("Pular", InputActionType.Button);
            _jump.AddBinding("<Keyboard>/space");
            _jump.AddBinding("<Gamepad>/buttonSouth");
        }

        private void OnEnable()
        {
            _drive.Enable();
            _turn.Enable();
            _walk.Enable();
            _jump.Enable();
        }

        private void OnDisable()
        {
            _drive.Disable();
            _turn.Disable();
            _walk.Disable();
            _jump.Disable();
        }

        private void OnDestroy()
        {
            _drive.Dispose();
            _turn.Dispose();
            _walk.Dispose();
            _jump.Dispose();
        }

        private void Update()
        {
            float deltaTime = Time.deltaTime;
            if (deltaTime <= 0f) return; // jogo pausado

            float turn = _turn.ReadValue<float>();
            float drive = _drive.ReadValue<float>();
            if (Autopilot != null)
            {
                Vector2 wanted = Autopilot();
                turn = wanted.x;
                drive = wanted.y;
            }
            bool busy = Busy;
            if (busy)
            {
                _busy -= deltaTime;
                turn = drive = 0f;
            }
            transform.Rotate(0f, turn * turnSpeed * GameSettings.Current.turn * deltaTime, 0f);
            // De ré é sempre mais devagar.
            float speed = (_walk.IsPressed() || drive < 0f ? walkSpeed : runSpeed) * SpeedScale;
            if (Wading) speed *= WaterZone.Drag;
            _planar = Vector3.MoveTowards(_planar, transform.forward * (drive * speed), acceleration * deltaTime);

            if (_controller.isGrounded && _airTime > 0.3f)
            {
                GameAudio.Character(_id, "queda", 0.75f);
                if (WaterZone.DepthAt(transform.position, out WaterZone pool) > 0.1f) pool.Splash(transform.position, 40);
            }
            _airTime = _controller.isGrounded ? 0f : _airTime + deltaTime;

            if (_controller.isGrounded)
            {
                _vertical = -5f; // mantém o contato ao descer encostas
                if (!busy && _jump.WasPressedThisFrame())
                {
                    _vertical = Mathf.Sqrt(-2f * gravity * jumpHeight);
                    GameAudio.Character(_id, "pulo", 0.7f);
                }
            }
            else
            {
                if (_vertical < -4.9f && _vertical > -5.1f) _vertical = 0f; // saiu de uma borda
                _vertical = Mathf.Max(_vertical + gravity * deltaTime, -40f);
            }

            CollisionFlags flags = _controller.Move((_planar + Vector3.up * _vertical) * deltaTime);
            if ((flags & CollisionFlags.Above) != 0 && _vertical > 0f) _vertical = 0f;

            if (!busy) Animate(Mathf.Abs(turn) > 0.1f);
        }

        private void Animate(bool turning)
        {
            if (_animator == null) return;
            Vector3 velocity = _controller.velocity;
            velocity.y = 0f;
            float speed = velocity.magnitude;
            bool backwards = speed >= 0.3f && Vector3.Dot(velocity, transform.forward) < 0f;
            string next = speed < 0.3f ? (turning ? "Walk" : "Idle")
                : !backwards && speed > walkSpeed + 0.6f ? "Run" : "Walk";
            _animator.SetFloat("Ritmo", backwards ? -1f : 1f); // de ré, o passo toca ao contrário
            Footsteps(speed, next == "Run");
            if (_flourish > 0f)
            {
                _flourish -= Time.deltaTime;
                if (next == "Idle") return;
                _flourish = 0f;
            }
            if (next != _state)
            {
                _state = next;
                _animator.CrossFadeInFixedTime(next, 0.15f, 0);
            }
            // Ajusta o ritmo das pernas à velocidade real.
            _animator.speed = next == "Idle" ? 1f : Mathf.Clamp(speed / (next == "Run" ? 6.5f : 2.6f), 0.7f, 1.35f);
        }

        private void Footsteps(float speed, bool running)
        {
            if (!_controller.isGrounded || speed < 0.3f) return;
            _stride += speed * Time.deltaTime;
            float length = running ? 1.9f : 1.15f;
            if (_stride < length) return;
            _stride -= length;
            if (WaterZone.DepthAt(transform.position, out WaterZone water) > 0.1f) water.Splash(transform.position);
            else GameAudio.Character(_id, "passo", running ? 0.55f : 0.35f);
        }

        // Pedras soltas são empurradas; o resto do cenário é sólido.
        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            Rigidbody body = hit.collider.attachedRigidbody;
            if (body == null || body.isKinematic || hit.moveDirection.y < -0.35f) return;

            Vector3 push = new Vector3(hit.moveDirection.x, 0f, hit.moveDirection.z).normalized;
            float wanted = Mathf.Max(1.5f, _planar.magnitude * 0.75f);
            float current = Vector3.Dot(body.linearVelocity, push);
            if (current < wanted) body.AddForce(push * (wanted - current), ForceMode.VelocityChange);
        }
    }
}
