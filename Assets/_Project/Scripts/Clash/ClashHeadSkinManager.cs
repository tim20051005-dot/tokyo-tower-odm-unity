using System;
using UnityEngine;

namespace Project.Clash
{
    [Serializable]
    public class HeadSlotConfig
    {
        public GameObject headPrefab;
        public Vector3 positionOffset = Vector3.zero;
        public Vector3 rotationOffset = Vector3.zero;
        public float scaleMultiplier = 1f;
    }

    public class ClashHeadSkinManager : MonoBehaviour
    {
        public static ClashHeadSkinManager Instance { get; private set; }

        [Header("藍方（玩家）頭像插槽")]
        public HeadSlotConfig blueGiantHead = new HeadSlotConfig();
        public HeadSlotConfig blueKnightHead = new HeadSlotConfig();
        public HeadSlotConfig blueSwarmHead = new HeadSlotConfig();
        public HeadSlotConfig blueArcherHead = new HeadSlotConfig();
        public HeadSlotConfig blueChargerHead = new HeadSlotConfig();
        public HeadSlotConfig blueTowerKingHead = new HeadSlotConfig();

        [Header("紅方（朋友 / AI）頭像插槽")]
        public HeadSlotConfig redGiantHead = new HeadSlotConfig();
        public HeadSlotConfig redKnightHead = new HeadSlotConfig();
        public HeadSlotConfig redSwarmHead = new HeadSlotConfig();
        public HeadSlotConfig redArcherHead = new HeadSlotConfig();
        public HeadSlotConfig redChargerHead = new HeadSlotConfig();
        public HeadSlotConfig redTowerKingHead = new HeadSlotConfig();

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
        }

        public HeadSlotConfig GetUnitHeadConfig(ClashTeam team, ClashCardType cardType)
        {
            bool isBlue = team == ClashTeam.Blue;
            switch (cardType)
            {
                case ClashCardType.Giant:
                    return isBlue ? blueGiantHead : redGiantHead;
                case ClashCardType.Knight:
                    return isBlue ? blueKnightHead : redKnightHead;
                case ClashCardType.Swarm:
                    return isBlue ? blueSwarmHead : redSwarmHead;
                case ClashCardType.Archer:
                    HeadSlotConfig archer = isBlue ? blueArcherHead : redArcherHead;
                    return (archer != null && archer.headPrefab != null) ? archer : (isBlue ? blueSwarmHead : redSwarmHead);
                case ClashCardType.Charger:
                    HeadSlotConfig charger = isBlue ? blueChargerHead : redChargerHead;
                    return (charger != null && charger.headPrefab != null) ? charger : (isBlue ? blueKnightHead : redKnightHead);
                default:
                    return null;
            }
        }

        public HeadSlotConfig GetTowerKingHeadConfig(ClashTeam team)
        {
            return team == ClashTeam.Blue ? blueTowerKingHead : redTowerKingHead;
        }

        public static GameObject AttachCustomHead(Transform socket, HeadSlotConfig config, float baseUnitScale = 1f)
        {
            if (socket == null || config == null || config.headPrefab == null) return null;

            GameObject instance = Instantiate(config.headPrefab, socket);
            instance.name = $"CustomHead_{config.headPrefab.name}";
            instance.transform.localPosition = config.positionOffset * baseUnitScale;
            instance.transform.localRotation = Quaternion.Euler(config.rotationOffset);

            float mult = config.scaleMultiplier > 0.001f ? config.scaleMultiplier : 1f;
            instance.transform.localScale = Vector3.one * (mult * baseUnitScale);

            StripPhysicsComponents(instance);
            return instance;
        }

        public static void StripPhysicsComponents(GameObject root)
        {
            if (root == null) return;

            // Remove Joints first so Rigidbodies can be destroyed cleanly without dependency warnings
            Joint[] joints = root.GetComponentsInChildren<Joint>(true);
            for (int i = 0; i < joints.Length; i++)
            {
                Destroy(joints[i]);
            }

            Rigidbody[] rbs = root.GetComponentsInChildren<Rigidbody>(true);
            for (int i = 0; i < rbs.Length; i++)
            {
                Destroy(rbs[i]);
            }

            Collider[] cols = root.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++)
            {
                cols[i].enabled = false;
                Destroy(cols[i]);
            }
        }
    }
}
