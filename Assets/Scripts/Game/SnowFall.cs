using UnityEngine;

namespace AuraSurvivors.Game
{
    /// <summary>
    /// Mantém a neve caindo em volta da câmera: o emissor anda junto, mas os flocos já soltos
    /// ficam no mundo, então a nevasca parece cobrir o mapa inteiro.
    /// </summary>
    public sealed class SnowFall : MonoBehaviour
    {
        [SerializeField] private float height = 14f;

        private void LateUpdate()
        {
            Camera view = Camera.main;
            if (view == null) return;
            Vector3 at = view.transform.position + view.transform.forward * 10f;
            transform.position = new Vector3(at.x, view.transform.position.y + height, at.z);
        }
    }
}
