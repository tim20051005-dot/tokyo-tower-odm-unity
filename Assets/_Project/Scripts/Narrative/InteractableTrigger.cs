using System;
using UnityEngine;
using UnityEngine.Events;
using Project.Player;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Project.Narrative
{
    public class InteractableTrigger : MonoBehaviour
    {
        [Header("Interaction Settings")]
        public string promptText = "[E] 互動";
        public float interactDistance = 3.0f;
        public bool oneShot = true;

        [Header("Events")]
        public UnityEvent onInteract = new UnityEvent();
        [NonSerialized] public Action onInteractAction;

        private Transform _playerTransform;
        private bool _hasTriggered;
        private bool _isPromptShowing;

        private void Start()
        {
            ThirdPersonController player = FindFirstObjectByType<ThirdPersonController>();
            if (player != null)
            {
                _playerTransform = player.transform;
            }
        }

        private void Update()
        {
            if (_hasTriggered && oneShot) return;

            if (_playerTransform == null)
            {
                ThirdPersonController player = FindFirstObjectByType<ThirdPersonController>();
                if (player != null) _playerTransform = player.transform;
                else return;
            }

            DialogueManager dm = DialogueManager.Instance;
            if (dm == null) return;

            if (dm.IsDialogueActive)
            {
                if (_isPromptShowing)
                {
                    _isPromptShowing = false;
                    dm.HideInteractPrompt();
                }
                return;
            }

            // Compare horizontal + vertical distance cleanly
            float dist = Vector3.Distance(_playerTransform.position, transform.position);
            bool inRange = dist <= interactDistance;

            if (inRange)
            {
                if (!_isPromptShowing)
                {
                    _isPromptShowing = true;
                    dm.ShowInteractPrompt(promptText);
                }

                if (WasInteractKeyPressed())
                {
                    TriggerInteraction();
                }
            }
            else if (_isPromptShowing)
            {
                _isPromptShowing = false;
                dm.HideInteractPrompt();
            }
        }

        private void OnDisable()
        {
            if (_isPromptShowing && DialogueManager.Instance != null)
            {
                _isPromptShowing = false;
                DialogueManager.Instance.HideInteractPrompt();
            }
        }

        private void TriggerInteraction()
        {
            if (oneShot)
            {
                _hasTriggered = true;
            }

            if (_isPromptShowing && DialogueManager.Instance != null)
            {
                _isPromptShowing = false;
                DialogueManager.Instance.HideInteractPrompt();
            }

            onInteract?.Invoke();
            onInteractAction?.Invoke();
        }

        private bool WasInteractKeyPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.E);
#endif
        }
    }
}
