using UnityEngine;

namespace Project.Clash
{
    public class FloatingDamageText : MonoBehaviour
    {
        private TextMesh _textMesh;
        private Color _baseColor;
        private float _elapsed;
        private float _duration = 0.85f;
        private Vector3 _velocity;
        private Camera _cam;

        public static void Spawn(Vector3 worldPos, float damage, bool isCritical = false)
        {
            GameObject obj = new GameObject("DmgText");
            obj.transform.position = worldPos + new Vector3(Random.Range(-0.25f, 0.25f), 0.2f, Random.Range(-0.25f, 0.25f));

            FloatingDamageText comp = obj.AddComponent<FloatingDamageText>();
            comp.Init(damage, isCritical);
        }

        private void Init(float damage, bool isCritical)
        {
            _cam = Camera.main;
            _textMesh = gameObject.AddComponent<TextMesh>();
            _textMesh.anchor = TextAnchor.MiddleCenter;
            _textMesh.alignment = TextAlignment.Center;
            _textMesh.fontStyle = FontStyle.Bold;
            _textMesh.fontSize = isCritical ? 64 : 44;
            _textMesh.characterSize = isCritical ? 0.14f : 0.10f;

            int dmgInt = Mathf.RoundToInt(damage);
            _textMesh.text = isCritical ? $"-{dmgInt}!" : $"-{dmgInt}";

            _baseColor = isCritical ? new Color(1.0f, 0.34f, 0.10f, 1f) : Color.white;
            _textMesh.color = _baseColor;
            _duration = isCritical ? 1.05f : 0.80f;
            _velocity = new Vector3(Random.Range(-0.35f, 0.35f), isCritical ? 2.4f : 1.7f, 0f);
        }

        private void Update()
        {
            _elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(_elapsed / _duration);

            transform.position += _velocity * (Time.deltaTime * (1f - t * 0.6f));
            if (_cam != null)
            {
                transform.rotation = _cam.transform.rotation;
            }

            // Pop-in scale then fade out
            float scale = t < 0.18f ? Mathf.Lerp(0.5f, 1.15f, t / 0.18f) : Mathf.Lerp(1.15f, 0.9f, (t - 0.18f) / 0.82f);
            transform.localScale = Vector3.one * scale;

            if (_textMesh != null)
            {
                Color c = _baseColor;
                c.a = t > 0.55f ? Mathf.Lerp(1f, 0f, (t - 0.55f) / 0.45f) : 1f;
                _textMesh.color = c;
            }

            if (_elapsed >= _duration)
            {
                Destroy(gameObject);
            }
        }
    }
}
