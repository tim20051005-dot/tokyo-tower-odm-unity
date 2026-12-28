using UnityEngine;

namespace Project.Clash
{
    public class ElixirManager : MonoBehaviour
    {
        public static ElixirManager Instance { get; private set; }

        [Header("Elixir Settings")]
        public float maxElixir = 10f;
        public float startingElixir = 5f;
        public float secondsPerElixir = 1.8f;

        public float CurrentElixir { get; private set; }
        public bool IsPaused { get; set; }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            CurrentElixir = startingElixir;
        }

        private void Update()
        {
            if (IsPaused) return;
            if (ClashGameManager.Instance != null && ClashGameManager.Instance.IsGameOver) return;

            if (CurrentElixir < maxElixir)
            {
                CurrentElixir = Mathf.Min(maxElixir, CurrentElixir + (Time.deltaTime / Mathf.Max(0.1f, secondsPerElixir)));
            }
        }

        public bool CanAfford(int cost)
        {
            return CurrentElixir >= cost;
        }

        public bool TrySpend(int cost)
        {
            if (CurrentElixir < cost) return false;
            CurrentElixir -= cost;
            return true;
        }

        public void AddBonusElixir(float amount)
        {
            CurrentElixir = Mathf.Clamp(CurrentElixir + amount, 0f, maxElixir);
        }
    }
}
