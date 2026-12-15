using UnityEngine;
using UnityEngine.UI;

namespace AuraSurvivors.UI
{
    /// <summary>Cria os botões animados usados em todas as telas.</summary>
    public static class MenuButtonFactory
    {
        /// <param name="position">Canto superior esquerdo do botão em relação à âncora.</param>
        /// <param name="compact">Botão pequeno, com texto centralizado.</param>
        public static Button Create(Transform parent, string text, Sprite shape, Vector2 size, Vector2 anchor,
            Vector2 position, MenuAmbience ambience, int fontSize = 28, bool compact = false)
        {
            // A área de clique fica parada; só o visual desliza no destaque.
            var hit = UiFactory.Image(text, parent, null, Color.clear, true);
            hit.rectTransform.Place(anchor, new Vector2(0f, 1f), position, size);
            var button = hit.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.targetGraphic = hit;

            var visual = UiFactory.Rect("Visual", hit.transform).Stretch();
            var background = UiFactory.Image("Fundo", visual, shape, Color.clear);
            background.rectTransform.Stretch();
            var accent = UiFactory.Image("Marca", visual, shape, Color.white);
            accent.rectTransform.Place(new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero,
                new Vector2(compact ? 10f : 34f, size.y));
            var label = UiFactory.Label("Texto", visual, text, fontSize, Color.white,
                compact ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft, FontStyle.Bold);
            label.rectTransform.Stretch();
            if (!compact) label.rectTransform.offsetMin = new Vector2(58f, 0f);

            hit.gameObject.AddComponent<MenuButton>()
                .Init(visual, background, accent, label, ambience, compact ? 0f : 28f);
            return button;
        }
    }
}
