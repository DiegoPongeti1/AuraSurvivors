using UnityEngine;
using UnityEngine.InputSystem;

namespace AuraSurvivors.Game
{
    /// <summary>
    /// Câmera sempre atrás do personagem: gira junto quando ele vira. Vai da visão panorâmica
    /// (mostra o vulcão) à visão tática, de cima. Roda do mouse aproxima e V alterna.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class FollowCamera : MonoBehaviour
    {
        private const float PanoramicZoom = 0.10f;
        private const float TacticalZoom = 0.85f;
        private const float IntroSeconds = 3.5f;

        private Camera _camera;
        private Transform _target;
        private static readonly int SeeThrough = Shader.PropertyToID("_SeeThroughTarget");

        private InputAction _scroll, _toggle;
        private Vector3 _focus;
        private float _zoom = PanoramicZoom;
        private float _wanted = PanoramicZoom;
        private float _yaw;
        private float _age;
        private float _shake, _shakeFade;

        public float Zoom => _wanted;

        /// <summary>Tremor que se apaga em <paramref name="seconds"/>.</summary>
        public void Shake(float strength, float seconds)
        {
            if (strength < _shake) return;
            _shake = strength;
            _shakeFade = strength / Mathf.Max(0.05f, seconds);
        }

        public void Follow(Transform target)
        {
            // A partida pode chamar isto antes do Awake desta câmera: a ordem não é garantida.
            _camera = GetComponent<Camera>();
            _target = target;
            _focus = target.position;
            _yaw = target.eulerAngles.y;
            Apply();
        }

        private void Awake()
        {
            _camera = GetComponent<Camera>();
            _scroll = new InputAction("Zoom", InputActionType.Value, "<Mouse>/scroll/y");
            _toggle = new InputAction("Visao", InputActionType.Button, "<Keyboard>/v");
            _toggle.AddBinding("<Gamepad>/buttonNorth");
        }

        private void OnEnable()
        {
            _scroll.Enable();
            _toggle.Enable();
        }

        private void OnDisable()
        {
            _scroll.Disable();
            _toggle.Disable();
            Shader.SetGlobalVector(SeeThrough, Vector4.zero);
        }

        private void OnDestroy()
        {
            _scroll.Dispose();
            _toggle.Dispose();
        }

        private void LateUpdate()
        {
            if (_target == null) return;
            float deltaTime = Time.deltaTime;
            _age += deltaTime;
            _shake = Mathf.MoveTowards(_shake, 0f, _shakeFade * deltaTime);

            float wheel = _scroll.ReadValue<float>();
            if (Mathf.Abs(wheel) > 0.01f) _wanted = Mathf.Clamp01(_wanted - Mathf.Sign(wheel) * 0.12f);
            if (deltaTime > 0f && _toggle.WasPressedThisFrame())
                _wanted = _wanted < 0.5f ? TacticalZoom : PanoramicZoom;
            _yaw = Mathf.LerpAngle(_yaw, _target.eulerAngles.y, 1f - Mathf.Exp(-12f * deltaTime));

            _zoom = Mathf.Lerp(_zoom, _wanted, 1f - Mathf.Exp(-7f * deltaTime));
            _focus = Vector3.Lerp(_focus, _target.position, 1f - Mathf.Exp(-12f * deltaTime));
            Apply();
        }

        private void Apply()
        {
            // Abertura: começa mais baixa e distante, apresentando o vulcão.
            float intro = 1f - Mathf.SmoothStep(0f, 1f, _age / IntroSeconds);

            float pitch = Mathf.Lerp(5f, 52f, _zoom) - intro * 3f;
            float distance = Mathf.Lerp(9.5f, 23f, _zoom) + intro * 9f;
            float height = Mathf.Lerp(2.5f, 1f, _zoom) + intro * 2f;
            _camera.fieldOfView = Mathf.Lerp(54f, 38f, _zoom);

            Quaternion rotation = Quaternion.Euler(pitch, _yaw, 0f);
            Vector3 pivot = _focus + Vector3.up * height;
            Vector3 position = pivot - rotation * Vector3.forward * distance;

            // Não deixa a câmera entrar no chão.
            if (Physics.Raycast(position + Vector3.up * 40f, Vector3.down, out RaycastHit hit, 80f,
                    1 << 0, QueryTriggerInteraction.Ignore) && hit.collider.name == "Terreno")
                position.y = Mathf.Max(position.y, hit.point.y + 0.8f);

            if (_shake > 0f)
                position += rotation * new Vector3(Mathf.PerlinNoise(_age * 23f, 0.3f) - 0.5f,
                    Mathf.PerlinNoise(0.7f, _age * 27f) - 0.5f, 0f) * (_shake * GameSettings.Current.shake);

            transform.SetPositionAndRotation(position, rotation);

            // O shader do cenário abre um "furo" no que ficar entre a câmera e o personagem.
            Vector3 chest = _target.position + Vector3.up * 1.1f;
            Shader.SetGlobalVector(SeeThrough, new Vector4(chest.x, chest.y, chest.z, 1f));
        }
    }
}
