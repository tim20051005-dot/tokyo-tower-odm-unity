using UnityEngine;

namespace Project.Clash
{
    public class WaterFlowEffect : MonoBehaviour
    {
        [SerializeField] private Vector2 flowSpeed = new Vector2(0.09f, 0.025f);

        private Material _waterMat;
        private Vector2 _offset;

        private void Awake()
        {
            Renderer r = GetComponent<Renderer>();
            if (r != null)
            {
                _waterMat = r.material;
            }
        }

        private void Update()
        {
            if (_waterMat == null) return;

            _offset += flowSpeed * Time.deltaTime;
            _waterMat.SetTextureOffset("_NormalMap", _offset);
            _waterMat.SetTextureOffset("_BaseColorMap", _offset * 0.5f);
        }
    }
}
