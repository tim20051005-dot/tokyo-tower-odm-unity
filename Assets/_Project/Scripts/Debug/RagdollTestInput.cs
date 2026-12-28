using UnityEngine;
using Project.Ragdoll;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Project.DebugTools
{
    [RequireComponent(typeof(TwitchRagdollController))]
    public class RagdollTestInput : MonoBehaviour
    {
        [SerializeField] private TwitchRagdollController ragdollController;
        [SerializeField] private bool showDebugOverlay = true;

        private void Awake()
        {
            if (ragdollController == null)
            {
                ragdollController = GetComponent<TwitchRagdollController>();
            }
        }

        private void Update()
        {
            if (ragdollController == null) return;

            if (WasKey1Pressed())
            {
                ragdollController.SetState(RagdollState.Normal);
                Debug.Log("[RagdollTestInput] State -> Normal");
            }
            else if (WasKey2Pressed())
            {
                ragdollController.SetState(RagdollState.Stage1_PartialTwitch);
                Debug.Log("[RagdollTestInput] State -> Stage1_PartialTwitch");
            }
            else if (WasKey3Pressed())
            {
                ragdollController.SetState(RagdollState.Stage2_FullCollapse);
                Debug.Log("[RagdollTestInput] State -> Stage2_FullCollapse");
            }
            else if (WasKeyRPressed())
            {
                ragdollController.ResetRagdoll();
                Debug.Log("[RagdollTestInput] Ragdoll Reset");
            }
        }

        private void OnGUI()
        {
            if (!showDebugOverlay || ragdollController == null) return;

            GUI.Box(new Rect(14f, 14f, 340f, 76f), "Ragdoll Debug Controls");
            GUI.Label(new Rect(24f, 38f, 320f, 22f), $"Current State: {ragdollController.CurrentState}");
            GUI.Label(new Rect(24f, 60f, 320f, 22f), "[1] Normal  [2] Stage1 Twitch  [3] Stage2 Collapse  [R] Reset");
        }

        private bool WasKey1Pressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.digit1Key.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.Alpha1);
#endif
        }

        private bool WasKey2Pressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.digit2Key.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.Alpha2);
#endif
        }

        private bool WasKey3Pressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.digit3Key.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.Alpha3);
#endif
        }

        private bool WasKeyRPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.R);
#endif
        }
    }
}
