using UnityEngine;
using UnityEngine.EventSystems;

namespace AuraSurvivors.UI
{
    /// <summary>Arrastar sobre a prévia gira o personagem.</summary>
    public sealed class DragRotate : MonoBehaviour, IDragHandler
    {
        public CharacterPreview Preview { get; set; }

        public void OnDrag(PointerEventData eventData)
        {
            if (Preview != null) Preview.Rotate(-eventData.delta.x * 0.45f);
        }
    }
}
