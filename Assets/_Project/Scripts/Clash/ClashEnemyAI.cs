using System.Collections;
using UnityEngine;

namespace Project.Clash
{
    public class ClashEnemyAI : MonoBehaviour
    {
        [Header("AI Spawn Interval")]
        [SerializeField] private float minSpawnInterval = 4.0f;
        [SerializeField] private float maxSpawnInterval = 6.0f;

        public bool IsPaused { get; set; }

        private void Start()
        {
            StartCoroutine(SpawnLoopRoutine());
        }

        private IEnumerator SpawnLoopRoutine()
        {
            while (IsPaused)
            {
                yield return null;
            }

            yield return new WaitForSeconds(2.0f);

            while (true)
            {
                while (IsPaused)
                {
                    yield return null;
                }

                if (ClashGameManager.Instance != null && !ClashGameManager.Instance.IsGameOver)
                {
                    SpawnRandomRedCard();
                }
                yield return new WaitForSeconds(Random.Range(minSpawnInterval, maxSpawnInterval));
            }
        }

        private void SpawnRandomRedCard()
        {
            float roll = Random.value;
            ClashCardType cardType;
            if (roll < 0.18f) cardType = ClashCardType.Giant;
            else if (roll < 0.38f) cardType = ClashCardType.Knight;
            else if (roll < 0.58f) cardType = ClashCardType.Swarm;
            else if (roll < 0.78f) cardType = ClashCardType.Archer;
            else cardType = ClashCardType.Charger;

            bool leftLane = Random.value < 0.5f;
            float spawnX = (leftLane ? -5f : 5f) + Random.Range(-2.2f, 2.2f);
            float spawnZ = Random.Range(4.0f, 10.5f);

            ClashGameManager.Instance.ExecuteCardSpawn(ClashTeam.Red, cardType, new Vector3(spawnX, 0f, spawnZ));
        }
    }
}
