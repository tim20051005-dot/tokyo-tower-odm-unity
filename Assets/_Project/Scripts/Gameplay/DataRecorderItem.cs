using UnityEngine;
using Project.Narrative;

namespace Project.Gameplay
{
    [RequireComponent(typeof(InteractableTrigger))]
    public class DataRecorderItem : MonoBehaviour
    {
        [Header("Visuals")]
        public Light glowLight;
        public GameObject visualRoot;

        public bool IsCollected { get; private set; }

        private InteractableTrigger _trigger;
        private Vector3 _basePos;

        private void Awake()
        {
            _trigger = GetComponent<InteractableTrigger>();
            _trigger.promptText = "[E] 回收紀錄器";
            _trigger.oneShot = true;
            _trigger.onInteractAction = Collect;
            _basePos = transform.position;
        }

        private void Update()
        {
            if (IsCollected) return;

            // Subtle floating pulse so it feels uncanny and noticeable at close range
            if (visualRoot != null)
            {
                visualRoot.transform.Rotate(Vector3.up, 35f * Time.deltaTime, Space.World);
                Vector3 p = visualRoot.transform.localPosition;
                p.y = Mathf.Sin(Time.time * 2.4f + _basePos.x) * 0.06f;
                visualRoot.transform.localPosition = p;
            }
        }

        public void Collect()
        {
            if (IsCollected) return;
            IsCollected = true;

            if (glowLight != null) glowLight.enabled = false;
            if (visualRoot != null) visualRoot.SetActive(false);

            Collider col = GetComponent<Collider>();
            if (col != null) col.enabled = false;

            if (FlashlightAndRadar.Instance != null)
            {
                FlashlightAndRadar.Instance.OnRecorderCollected(this);
            }
        }
    }
}
