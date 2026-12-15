using System;
using AuraSurvivors.Audio;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AuraSurvivors.UI
{
    /// <summary>
    /// Uma linha das configurações: acende quando selecionada. Nas linhas de escolha, esquerda e
    /// direita (ou clicar) trocam o valor; nas de barra, quem trata as setas é o próprio Slider.
    /// </summary>
    public sealed class SettingRow : MonoBehaviour, IPointerEnterHandler, ISelectHandler, IDeselectHandler,
        IMoveHandler, IPointerClickHandler, ISubmitHandler
    {
        private static readonly Color Idle = new Color(0.07f, 0.06f, 0.14f, 0.72f);

        private Image _background;
        private Color _lit;
        private Action<int> _step;

        public void Init(Image background, Color accent, Action<int> step)
        {
            _background = background;
            _lit = Color.Lerp(accent, Color.black, 0.62f);
            _step = step;
            _background.color = Idle;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(gameObject);
        }

        public void OnSelect(BaseEventData eventData)
        {
            _background.color = _lit;
            GameAudio.Play("ui_passar", 0.5f);
        }

        public void OnDeselect(BaseEventData eventData) => _background.color = Idle;

        public void OnMove(AxisEventData eventData)
        {
            if (eventData.moveDir == MoveDirection.Left) Step(-1);
            else if (eventData.moveDir == MoveDirection.Right) Step(1);
        }

        public void OnPointerClick(PointerEventData eventData) => Step(1);

        public void OnSubmit(BaseEventData eventData) => Step(1);

        public void Step(int direction)
        {
            if (_step == null) return;
            _step(direction);
            GameAudio.Play("ui_clicar", 0.6f);
        }
    }
}
