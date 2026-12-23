using AuraSurvivors.Audio;
using UnityEngine;
using UnityEngine.EventSystems;

namespace AuraSurvivors.UI
{
    /// <summary>
    /// Entrada e destaque de uma carta: aparece crescendo, uma depois da outra, e sobe um pouco
    /// quando está escolhida. Só o visual se mexe; a área de clique fica parada.
    /// </summary>
    public sealed class CardMotion : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
    {
        private RectTransform _visual;
        private CanvasGroup _group;
        private CanvasGroup _glow;
        private float _age, _delay, _weight;
        private bool _hover, _selected;

        public void Init(RectTransform visual, CanvasGroup glow)
        {
            _visual = visual;
            _group = visual.gameObject.AddComponent<CanvasGroup>();
            _glow = glow;
        }

        public void Enter(float delay)
        {
            _age = 0f;
            _delay = delay;
            _weight = 0f;
            _hover = _selected = false;
            Apply();
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            _hover = true;
            GameAudio.Play("ui_passar", 0.5f);
        }

        public void OnPointerExit(PointerEventData eventData) => _hover = false;
        public void OnSelect(BaseEventData eventData) => _selected = true;
        public void OnDeselect(BaseEventData eventData) => _selected = false;

        private void Update()
        {
            _age += Time.unscaledDeltaTime;
            _weight = Mathf.MoveTowards(_weight, _hover || _selected ? 1f : 0f, Time.unscaledDeltaTime * 9f);
            Apply();
        }

        private void Apply()
        {
            float t = Mathf.Clamp01((_age - _delay) / 0.22f);
            // Passa um pouco do tamanho e volta.
            float pop = 1f + 1.7f * Mathf.Pow(t - 1f, 3f) + 0.7f * Mathf.Pow(t - 1f, 2f);
            float lit = Mathf.SmoothStep(0f, 1f, _weight);
            _group.alpha = t;
            _visual.localScale = Vector3.one * (Mathf.LerpUnclamped(0.7f, 1f, pop) * (1f + 0.045f * lit));
            _visual.anchoredPosition = new Vector2(0f, (1f - t) * -60f + lit * 12f);
            if (_glow != null) _glow.alpha = 0.25f + 0.75f * lit;
        }
    }
}
