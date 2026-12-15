using AuraSurvivors.Game;
using UnityEngine;
using UnityEngine.UI;

namespace AuraSurvivors.UI
{
    /// <summary>Contador de quadros por segundo, ligado nas configurações.</summary>
    public sealed class FpsOverlay : MonoBehaviour
    {
        private GameObject _root;
        private Text _text;
        private int _frames;
        private float _since;

        public static void Create() => DontDestroyOnLoad(new GameObject("Contador", typeof(FpsOverlay)));

        private void Awake()
        {
            RectTransform root = UiFactory.CreateCanvas(transform);
            root.GetComponentInParent<Canvas>().sortingOrder = 100;
            _root = root.gameObject;
            var corner = new Vector2(1f, 1f);
            _text = UiFactory.Label("Fps", root, "", 22, new Color(0.7f, 1f, 0.7f), TextAnchor.UpperRight, FontStyle.Bold);
            _text.rectTransform.Place(corner, corner, new Vector2(-40f, -112f), new Vector2(260f, 30f));
            _text.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1f, -2f);
        }

        private void Update()
        {
            bool show = GameSettings.Current.showFps;
            if (_root.activeSelf != show) _root.SetActive(show);
            _frames++;
            float elapsed = Time.unscaledTime - _since;
            if (elapsed < 0.5f) return;
            _text.text = $"{_frames / elapsed:0} FPS";
            _frames = 0;
            _since = Time.unscaledTime;
        }
    }
}
