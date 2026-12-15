using AuraSurvivors.Characters;
using UnityEngine;

namespace AuraSurvivors.UI
{
    /// <summary>Palco 3D fora de cena que filma o personagem para uma textura usada na interface.</summary>
    public sealed class CharacterPreview : MonoBehaviour
    {
        private static readonly Vector3 StageOrigin = new Vector3(500f, 0f, 0f);

        private Transform _turntable;
        private GameObject _model;
        private float _yaw;

        public RenderTexture Texture { get; private set; }
        public Animator Animator { get; private set; }
        public Transform Model => _model != null ? _model.transform : null;

        public void Build(int width, int height)
        {
            transform.position = StageOrigin;
            Texture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };

            var cameraObject = new GameObject("CameraPrevia");
            cameraObject.transform.SetParent(transform, false);
            cameraObject.transform.localPosition = new Vector3(0f, 1.12f, 4.9f);
            cameraObject.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            var view = cameraObject.AddComponent<Camera>();
            view.fieldOfView = 27f;
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = new Color(0f, 0f, 0f, 0f);
            view.allowHDR = false; // mantém o canal alfa para o fundo ficar transparente
            view.targetTexture = Texture;

            var lightObject = new GameObject("LuzPrevia");
            lightObject.transform.SetParent(transform, false);
            lightObject.transform.localRotation = Quaternion.Euler(32f, 148f, 0f);
            var key = lightObject.AddComponent<Light>();
            key.type = LightType.Directional;

            _turntable = new GameObject("Plataforma").transform;
            _turntable.SetParent(transform, false);
        }

        public void Show(CharacterDefinition character)
        {
            if (_model != null) Destroy(_model);
            _yaw = -20f;
            _turntable.localRotation = Quaternion.Euler(0f, _yaw, 0f);
            _model = Instantiate(character.prefab, _turntable, false);
            _model.transform.localPosition = Vector3.zero;
            Animator = _model.GetComponent<Animator>();
        }

        public void Play(string state)
        {
            if (Animator != null) Animator.CrossFadeInFixedTime(state, 0.12f, 0, 0f);
        }

        /// <summary>Verdadeiro se o estado está tocando ou entrando em cena.</summary>
        public bool IsPlaying(string state) =>
            Animator != null &&
            (Animator.GetCurrentAnimatorStateInfo(0).IsName(state) ||
             (Animator.IsInTransition(0) && Animator.GetNextAnimatorStateInfo(0).IsName(state)));

        public void Rotate(float degrees)
        {
            _yaw += degrees;
            _turntable.localRotation = Quaternion.Euler(0f, _yaw, 0f);
        }

        private void OnDestroy()
        {
            if (Texture != null) Texture.Release();
        }
    }
}
