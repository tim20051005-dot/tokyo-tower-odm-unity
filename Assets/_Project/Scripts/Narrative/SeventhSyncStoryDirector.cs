using System.Collections;
using UnityEngine;
using Project.Ragdoll;
using Project.Player;

namespace Project.Narrative
{
    public class SeventhSyncStoryDirector : MonoBehaviour
    {
        [Header("Act 2: First Encounter")]
        public TwitchRagdollController npcDummy01;
        public InteractableTrigger dummy01Trigger;

        [Header("Act 3: Red Beacon Confrontation")]
        public TwitchRagdollController npcSubject03;
        public InteractableTrigger subject03Trigger;
        public Light beaconRedLight;
        public Renderer beaconBulbRenderer;

        private ThirdPersonCamera _playerCamera;

        private void Start()
        {
            _playerCamera = FindFirstObjectByType<ThirdPersonCamera>();
            SetupInitialNPCStates();
            BindTriggers();
            StartCoroutine(Act1OpeningRadioRoutine());
        }

        private Transform FindHeadTransform(TwitchRagdollController npc)
        {
            if (npc == null) return null;
            Transform torso = npc.transform.Find("Torso");
            if (torso != null)
            {
                Transform head = torso.Find("Head");
                if (head != null) return head;
            }
            return npc.transform;
        }

        private void FocusCameraOnNPC(TwitchRagdollController npc, float distance = 1.65f)
        {
            if (_playerCamera == null) _playerCamera = FindFirstObjectByType<ThirdPersonCamera>();
            if (_playerCamera != null && npc != null)
            {
                _playerCamera.FocusOnTarget(FindHeadTransform(npc), distance);
            }
        }

        private void ClearCameraFocus()
        {
            if (_playerCamera != null)
            {
                _playerCamera.ClearFocus();
            }
        }

        private void SetupInitialNPCStates()
        {
            if (npcDummy01 != null)
            {
                npcDummy01.SetState(RagdollState.Stage1_PartialTwitch);
            }

            if (npcSubject03 != null)
            {
                npcSubject03.SetState(RagdollState.Stage1_PartialTwitch);
            }
        }

        private void BindTriggers()
        {
            if (dummy01Trigger != null)
            {
                dummy01Trigger.promptText = "[E] 檢查失步隊員";
                dummy01Trigger.onInteractAction = PlayAct2Encounter;
            }

            if (subject03Trigger != null)
            {
                subject03Trigger.promptText = "[E] 與 3 號隊員對話";
                subject03Trigger.onInteractAction = PlayAct3Confrontation;
            }
        }

        private IEnumerator Act1OpeningRadioRoutine()
        {
            yield return new WaitForSeconds(1.0f);

            if (DialogueManager.Instance == null) yield break;

            DialogueSequence act1 = new DialogueSequence { pausePlayer = true };
            act1.lines.Add(new DialogueLine(
                "無線電頻道 07",
                "[無線電雜訊]……訊號塔異常。沿著前方的紅燈前進，回收 3 號隊員的紀錄器。"
            ));
            act1.lines.Add(new DialogueLine(
                "無線電頻道 07",
                "記住，不管看到什麼，<b>絕對不要看他的臉</b>。"
            ));

            DialogueManager.Instance.StartDialogue(act1);
        }

        private void PlayAct2Encounter()
        {
            if (DialogueManager.Instance == null) return;

            FocusCameraOnNPC(npcDummy01, 1.8f);

            DialogueSequence act2 = new DialogueSequence
            {
                pausePlayer = true,
                onSequenceCompleteAction = ClearCameraFocus
            };
            act2.lines.Add(new DialogueLine(
                "腳邊的紙條",
                "『我的脖子停不下來……霧裡那個不是隊友……』",
                onFinish: () =>
                {
                    ClearCameraFocus();
                    if (npcDummy01 != null)
                    {
                        npcDummy01.SetState(RagdollState.Stage2_FullCollapse);
                    }
                }
            ));

            DialogueManager.Instance.StartDialogue(act2);
        }

        private void PlayAct3Confrontation()
        {
            if (DialogueManager.Instance == null) return;

            FocusCameraOnNPC(npcSubject03, 1.55f);

            DialogueSequence act3 = new DialogueSequence
            {
                pausePlayer = true,
                onSequenceCompleteAction = ClearCameraFocus
            };
            DialogueLine confrontationLine = new DialogueLine(
                "3 號隊員",
                "你終於來了……你還沒發現嗎？我們根本不是來救人的。"
            );

            // Choice A: Execute Recovery
            DialogueChoice choiceA = new DialogueChoice(
                "執行回收（按下紀錄器）",
                onSelect: () => StartCoroutine(EndingARecoveryRoutine()),
                keepLocked: true
            );

            // Choice B: Shut Down Signal Tower
            DialogueChoice choiceB = new DialogueChoice(
                "關閉訊號塔",
                onSelect: () => StartCoroutine(EndingBShutdownRoutine()),
                keepLocked: true
            );

            confrontationLine.choices.Add(choiceA);
            confrontationLine.choices.Add(choiceB);
            act3.lines.Add(confrontationLine);

            DialogueManager.Instance.StartDialogue(act3);
        }

        private IEnumerator EndingARecoveryRoutine()
        {
            ClearCameraFocus();
            if (npcSubject03 != null)
            {
                npcSubject03.SetState(RagdollState.Stage2_FullCollapse);
            }

            DialogueManager dm = DialogueManager.Instance;
            if (dm == null) yield break;

            dm.HideSubtitleDirect();
            yield return new WaitForSeconds(2.0f);

            dm.ShowSubtitleDirect("系統紀錄器", "回收完成。檢測到新載體出現失步反應……", false);
            yield return new WaitForSeconds(2.6f);

            dm.FadeToBlackAndShowEnding("結局 A：第 7 次同步完成\n「回收完成。檢測到新載體出現失步反應……」", 2.0f);
        }

        private IEnumerator EndingBShutdownRoutine()
        {
            ClearCameraFocus();
            if (beaconRedLight != null)
            {
                beaconRedLight.enabled = false;
            }
            if (beaconBulbRenderer != null && beaconBulbRenderer.material != null)
            {
                beaconBulbRenderer.material.SetColor("_EmissiveColor", Color.black);
                beaconBulbRenderer.material.SetColor("_BaseColor", new Color(0.08f, 0.05f, 0.05f, 1f));
            }

            if (npcSubject03 != null)
            {
                npcSubject03.SetState(RagdollState.Stage2_FullCollapse);
            }

            DialogueManager dm = DialogueManager.Instance;
            if (dm == null) yield break;

            dm.ShowSubtitleDirect("訊號塔系統", "同步中斷。一切歸零。", false);
            yield return new WaitForSeconds(2.6f);

            dm.FadeToBlackAndShowEnding("結局 B：同步中斷\n「同步中斷。一切歸零。」", 2.0f);
        }
    }
}
