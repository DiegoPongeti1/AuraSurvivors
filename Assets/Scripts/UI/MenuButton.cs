using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AuraSurvivors.UI
{
    /// <summary>Animação de destaque de um botão (mouse, teclado e gamepad).</summary>
    public sealed class MenuButton : MonoBehaviour, IPointerEnterHandler, ISelectHandler, IDeselectHandler
    {
        private static readonly Color Idle = new Color(0.07f, 0.06f, 0.14f, 0.72f);

        private RectTransform _visual;
        private Image _background;
        private Image _accent;
        private Text _label;
        private MenuAmbience _ambience;
        private Selectable _selectable;
        private bool _selected;
        private float _weight;

        public void Init(RectTransform visual, Image background, Image accent, Text label, MenuAmbience ambience)
        {
            _visual = visual;
            _background = background;
            _accent = accent;
            _label = label;
            _ambience = ambience;
            _selectable = GetComponent<Selectable>();
        }

        // Passar o mouse move a seleção: só um botão fica destacado por vez.
        public void OnPointerEnter(PointerEventData eventData)
        {
            if (_selectable != null && _selectable.IsInteractable() && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(gameObject);
        }

        public void OnSelect(BaseEventData eventData) => _selected = true;

        public void OnDeselect(BaseEventData eventData) => _selected = false;

        private void Update()
        {
            if (_visual == null) return;
            _weight = Mathf.MoveTowards(_weight, _selected ? 1f : 0f, Time.unscaledDeltaTime * 8f);
            float eased = Mathf.SmoothStep(0f, 1f, _weight);

            Color aura = _ambience.Aura;
            Color lit = Color.Lerp(aura, Color.black, 0.15f);
            lit.a = 0.95f;

            _visual.anchoredPosition = new Vector2(eased * 28f, 0f);
            _background.color = Color.Lerp(Idle, lit, eased);
            _accent.color = Color.Lerp(aura, Color.white, eased);
            _label.color = Color.Lerp(new Color(0.90f, 0.90f, 0.96f), new Color(0.05f, 0.03f, 0.08f), eased);
        }
    }
}
