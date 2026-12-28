using UnityEngine;

namespace Project.Clash
{
    public class ClashSoundEffects : MonoBehaviour
    {
        public static ClashSoundEffects Instance { get; private set; }

        private AudioSource _sfxSource;
        private AudioClip _punchClip;
        private AudioClip _spawnClip;
        private AudioClip _fireballClip;
        private AudioClip _towerCollapseClip;
        private AudioClip _victoryClip;
        private AudioClip _defeatClip;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;

            _sfxSource = gameObject.AddComponent<AudioSource>();
            _sfxSource.playOnAwake = false;
            _sfxSource.spatialBlend = 0f;

            _punchClip = CreatePunchSlapClip();
            _spawnClip = CreateCardSpawnClip();
            _fireballClip = CreateFireballExplosionClip();
            _towerCollapseClip = CreateTowerCollapseClip();
            _victoryClip = CreateFanfareClip(true);
            _defeatClip = CreateFanfareClip(false);
        }

        public void PlayPunchHit(bool heavy = false)
        {
            if (_sfxSource == null || _punchClip == null) return;
            _sfxSource.pitch = heavy ? Random.Range(0.72f, 0.88f) : Random.Range(0.85f, 1.15f);
            _sfxSource.PlayOneShot(_punchClip, heavy ? 0.55f : 0.36f);
        }

        public void PlayCardSpawn()
        {
            if (_sfxSource == null || _spawnClip == null) return;
            _sfxSource.pitch = Random.Range(0.92f, 1.10f);
            _sfxSource.PlayOneShot(_spawnClip, 0.42f);
        }

        public void PlayFireballBlast()
        {
            if (_sfxSource == null || _fireballClip == null) return;
            _sfxSource.pitch = Random.Range(0.88f, 1.08f);
            _sfxSource.PlayOneShot(_fireballClip, 0.72f);
        }

        public void PlayTowerCollapse()
        {
            if (_sfxSource == null || _towerCollapseClip == null) return;
            _sfxSource.pitch = Random.Range(0.88f, 1.04f);
            _sfxSource.PlayOneShot(_towerCollapseClip, 0.78f);
        }

        public void PlayMatchResult(bool victory)
        {
            if (_sfxSource == null) return;
            _sfxSource.pitch = 1.0f;
            AudioClip clip = victory ? _victoryClip : _defeatClip;
            if (clip != null) _sfxSource.PlayOneShot(clip, 0.60f);
        }

        private static AudioClip CreatePunchSlapClip()
        {
            int sr = 22050;
            float dur = 0.14f;
            int count = Mathf.CeilToInt(sr * dur);
            float[] data = new float[count];
            System.Random rng = new System.Random(101);

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / sr;
                float norm = (float)i / count;
                // Low thud + crisp high slap crack
                float thud = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(170f, 52f, norm) * t) * Mathf.Pow(1f - norm, 2.2f);
                float slap = ((float)(rng.NextDouble() * 2.0 - 1.0)) * Mathf.Pow(1f - norm, 6.5f) * 0.9f;
                data[i] = Mathf.Clamp((thud * 0.75f + slap * 0.65f), -0.95f, 0.95f);
            }

            AudioClip clip = AudioClip.Create("SFX_PunchSlap", count, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateCardSpawnClip()
        {
            int sr = 22050;
            float dur = 0.18f;
            int count = Mathf.CeilToInt(sr * dur);
            float[] data = new float[count];

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / sr;
                float norm = (float)i / count;
                float freq = norm < 0.45f ? 520f : 780f;
                float env = Mathf.Sin(norm * Mathf.PI) * (1f - norm * 0.35f);
                data[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * env * 0.45f;
            }

            AudioClip clip = AudioClip.Create("SFX_CardSpawn", count, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateFireballExplosionClip()
        {
            int sr = 22050;
            float dur = 0.72f;
            int count = Mathf.CeilToInt(sr * dur);
            float[] data = new float[count];
            System.Random rng = new System.Random(202);
            float lp = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / sr;
                float norm = (float)i / count;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);

                // Brief high whoosh in first 12%, then massive sub-bass boom
                if (norm < 0.12f)
                {
                    float wNorm = norm / 0.12f;
                    float whoosh = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(900f, 220f, wNorm) * t) * 0.3f + white * 0.25f;
                    data[i] = whoosh * wNorm;
                }
                else
                {
                    float bNorm = (norm - 0.12f) / 0.88f;
                    float env = Mathf.Pow(1f - bNorm, 1.8f);
                    lp += 0.10f * (white - lp);
                    float sub = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(105f, 24f, bNorm) * t);
                    data[i] = Mathf.Clamp((sub * 0.85f + lp * 1.6f) * env, -0.98f, 0.98f);
                }
            }

            AudioClip clip = AudioClip.Create("SFX_FireballBlast", count, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateTowerCollapseClip()
        {
            int sr = 22050;
            float dur = 1.15f;
            int count = Mathf.CeilToInt(sr * dur);
            float[] data = new float[count];
            System.Random rng = new System.Random(303);
            float lp = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / sr;
                float norm = (float)i / count;
                float env = Mathf.Pow(1f - norm, 1.4f);
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += 0.07f * (white - lp);

                float rumble = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(78f, 20f, norm) * t);
                float debris = white * (Mathf.Sin(t * 28f) * 0.5f + 0.5f) * 0.35f;
                data[i] = Mathf.Clamp((rumble * 0.8f + lp * 1.7f + debris) * env, -0.98f, 0.98f);
            }

            AudioClip clip = AudioClip.Create("SFX_TowerCollapse", count, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateFanfareClip(bool victory)
        {
            int sr = 22050;
            float dur = 0.85f;
            int count = Mathf.CeilToInt(sr * dur);
            float[] data = new float[count];
            float[] notes = victory ? new float[] { 523.25f, 659.25f, 783.99f, 1046.5f } : new float[] { 392f, 369.99f, 349.23f, 293.66f };

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / sr;
                float norm = (float)i / count;
                int idx = Mathf.Min(notes.Length - 1, Mathf.FloorToInt(norm * notes.Length));
                float local = (norm * notes.Length) - idx;
                float env = Mathf.Sin(Mathf.Clamp01(local) * Mathf.PI) * (1f - norm * 0.25f);
                data[i] = Mathf.Sin(2f * Mathf.PI * notes[idx] * t) * env * 0.45f;
            }

            AudioClip clip = AudioClip.Create(victory ? "SFX_Victory" : "SFX_Defeat", count, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
