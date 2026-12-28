using System.Collections;
using UnityEngine;

namespace ODM101Draft
{
    public class ProceduralAudio : MonoBehaviour
    {
        public static ProceduralAudio Instance { get; private set; }

        [Header("Custom AudioClip Overrides (Optional — Drag WAV/MP3 Here)")]
        [SerializeField] private AudioClip customGrappleFireClip;
        [SerializeField] private AudioClip customGasBoostLoopClip;
        [SerializeField] private AudioClip customBladeSwingClip;
        [SerializeField] private AudioClip customFleshSliceClip;
        [SerializeField] private AudioClip customNapeKillClip;
        [SerializeField] private AudioClip customGiantFootstepClip;
        [SerializeField] private AudioClip customGiantRoarWarningClip;
        [SerializeField] private AudioClip customPlayerHitClip;
        [SerializeField] private AudioClip customColossalSteamBlastClip;
        [SerializeField] private AudioClip customAmbientWindClip;

        [Header("Volume Controls")]
        [Range(0f, 1f)] public float masterVolume = 0.88f;
        [Range(0f, 1f)] public float grappleVolume = 0.72f;
        [Range(0f, 1f)] public float gasBoostVolume = 0.50f;
        [Range(0f, 1f)] public float bladeSwingVolume = 0.76f;
        [Range(0f, 1f)] public float fleshSliceVolume = 0.90f;
        [Range(0f, 1f)] public float napeKillVolume = 0.96f;
        [Range(0f, 1f)] public float giantFootstepVolume = 0.92f;
        [Range(0f, 1f)] public float giantRoarVolume = 0.90f;
        [Range(0f, 1f)] public float playerHitVolume = 0.95f;
        [Range(0f, 1f)] public float colossalSteamBlastVolume = 0.96f;
        [Range(0f, 1f)] public float ambientWindMaxVolume = 0.42f;

        [Header("3D Spatial Audio Pool Settings")]
        public float footstepMinDistance = 24f;
        public float footstepMaxDistance = 175f;
        public int spatialSourcePoolSize = 10;

        private AudioSource _sfxSource;
        private AudioSource _gasLoopSource;
        private AudioSource _windLoopSource;
        private AudioSource[] _spatialPool;
        private int _spatialPoolIndex;

        private AudioClip _synthGrappleFire;
        private AudioClip _synthGasBoostLoop;
        private AudioClip _synthBladeSwing;
        private AudioClip _synthNapeKill;
        private AudioClip _synthGiantFootstep;
        private AudioClip _synthGiantRoarWarning;
        private AudioClip _synthPlayerHit;
        private AudioClip _synthColossalSteamBlast;
        private AudioClip _synthAmbientWindLoop;

        private bool _gasActive;
        private float _gasCurrentVol;
        private float _targetWindSpeedMs;
        private float _windCurrentVol;

        private AudioClip GrappleClip => customGrappleFireClip != null ? customGrappleFireClip : _synthGrappleFire;
        private AudioClip GasLoopClip => customGasBoostLoopClip != null ? customGasBoostLoopClip : _synthGasBoostLoop;
        private AudioClip BladeSwingClip => customBladeSwingClip != null ? customBladeSwingClip : _synthBladeSwing;
        private AudioClip FleshSliceClip => customFleshSliceClip != null ? customFleshSliceClip : _synthNapeKill;
        private AudioClip NapeKillClip => customNapeKillClip != null ? customNapeKillClip : _synthNapeKill;
        private AudioClip FootstepClip => customGiantFootstepClip != null ? customGiantFootstepClip : _synthGiantFootstep;
        private AudioClip RoarWarningClip => customGiantRoarWarningClip != null ? customGiantRoarWarningClip : _synthGiantRoarWarning;
        private AudioClip PlayerHitClip => customPlayerHitClip != null ? customPlayerHitClip : _synthPlayerHit;
        private AudioClip ColossalSteamBlastClip => customColossalSteamBlastClip != null ? customColossalSteamBlastClip : _synthColossalSteamBlast;
        private AudioClip AmbientWindClip => customAmbientWindClip != null ? customAmbientWindClip : _synthAmbientWindLoop;

        private void Awake()
        {
            Instance = this;

            _sfxSource = gameObject.AddComponent<AudioSource>();
            _sfxSource.playOnAwake = false;
            _sfxSource.spatialBlend = 0f;

            _gasLoopSource = gameObject.AddComponent<AudioSource>();
            _gasLoopSource.playOnAwake = false;
            _gasLoopSource.loop = true;
            _gasLoopSource.spatialBlend = 0f;
            _gasLoopSource.volume = 0f;

            _windLoopSource = gameObject.AddComponent<AudioSource>();
            _windLoopSource.playOnAwake = false;
            _windLoopSource.loop = true;
            _windLoopSource.spatialBlend = 0f;
            _windLoopSource.volume = 0f;

            _synthGrappleFire = SynthesizeGrappleFire();
            _synthGasBoostLoop = SynthesizeGasBoostLoop();
            _synthBladeSwing = SynthesizeBladeSwing();
            _synthNapeKill = SynthesizeNapeKill();
            _synthGiantFootstep = SynthesizeGiantFootstep();
            _synthGiantRoarWarning = SynthesizeGiantRoarWarning();
            _synthPlayerHit = SynthesizePlayerHit();
            _synthColossalSteamBlast = SynthesizeColossalSteamBlast();
            _synthAmbientWindLoop = SynthesizeAmbientWindLoop();

            _gasLoopSource.clip = GasLoopClip;
            _windLoopSource.clip = AmbientWindClip;
            CreateSpatialPool();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void CreateSpatialPool()
        {
            int count = Mathf.Max(4, spatialSourcePoolSize);
            _spatialPool = new AudioSource[count];
            for (int i = 0; i < count; i++)
            {
                GameObject emitter = new GameObject($"SpatialAudio3D_{i}");
                emitter.transform.SetParent(transform.parent != null ? transform.parent : null, false);
                AudioSource src = emitter.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = false;
                src.spatialBlend = 1.0f;
                src.rolloffMode = AudioRolloffMode.Logarithmic;
                src.minDistance = footstepMinDistance;
                src.maxDistance = footstepMaxDistance;
                src.dopplerLevel = 0f;
                _spatialPool[i] = src;
            }
        }

        private void Update()
        {
            if (_gasLoopSource == null) return;

            if (_gasLoopSource.clip != GasLoopClip)
            {
                bool wasPlaying = _gasLoopSource.isPlaying;
                _gasLoopSource.clip = GasLoopClip;
                if (wasPlaying) _gasLoopSource.Play();
            }

            float targetVol = _gasActive ? gasBoostVolume * masterVolume : 0f;
            _gasCurrentVol = Mathf.MoveTowards(_gasCurrentVol, targetVol, Time.unscaledDeltaTime * 5.0f);
            _gasLoopSource.volume = _gasCurrentVol;

            if (_gasActive && !_gasLoopSource.isPlaying && _gasLoopSource.clip != null)
            {
                _gasLoopSource.pitch = Random.Range(0.95f, 1.05f);
                _gasLoopSource.Play();
            }
            else if (!_gasActive && _gasCurrentVol <= 0.001f && _gasLoopSource.isPlaying)
            {
                _gasLoopSource.Stop();
            }

            UpdateAmbientWindLoop();
        }

        private void UpdateAmbientWindLoop()
        {
            if (_windLoopSource == null) return;

            if (_windLoopSource.clip != AmbientWindClip)
            {
                bool wasPlaying = _windLoopSource.isPlaying;
                _windLoopSource.clip = AmbientWindClip;
                if (wasPlaying) _windLoopSource.Play();
            }

            float windNorm = Mathf.Clamp01(_targetWindSpeedMs / 18.5f);
            float targetVol = Mathf.Lerp(0.03f, ambientWindMaxVolume, Mathf.Pow(windNorm, 0.85f)) * masterVolume;
            if (_targetWindSpeedMs < 0.2f) targetVol = 0f;

            _windCurrentVol = Mathf.MoveTowards(_windCurrentVol, targetVol, Time.unscaledDeltaTime * 0.45f);
            _windLoopSource.volume = _windCurrentVol;
            _windLoopSource.pitch = Mathf.Lerp(0.78f, 1.24f, windNorm);

            if (_windCurrentVol > 0.004f && !_windLoopSource.isPlaying && _windLoopSource.clip != null)
            {
                _windLoopSource.Play();
            }
            else if (_windCurrentVol <= 0.002f && _windLoopSource.isPlaying)
            {
                _windLoopSource.Stop();
            }
        }

        public void SetAmbientWindSpeed(float windSpeedMs)
        {
            _targetWindSpeedMs = Mathf.Max(0f, windSpeedMs);
        }

        public void PlayGrapple() => PlayOneShot2D(GrappleClip, grappleVolume);
        public void SetGasJetActive(bool active) => _gasActive = active;
        public void PlaySlashNormal() => PlayOneShot2DWithPitch(BladeSwingClip, bladeSwingVolume, 0.94f, 1.08f);
        public void PlayFleshSlice() => PlayOneShot2DWithPitch(FleshSliceClip, fleshSliceVolume, 0.94f, 1.06f);
        public void PlayNapeKill() => PlayOneShot2DWithPitch(NapeKillClip, napeKillVolume, 0.96f, 1.04f);
        public void PlayPlayerHit() => PlayOneShot2D(PlayerHitClip, playerHitVolume);

        /// <summary>
        /// Layered nape finisher: crisp flesh slice immediately, followed 0.03s later by heavy kill finish + steam hiss.
        /// </summary>
        public void PlayTitanKillCombo()
        {
            PlayFleshSlice();
            StartCoroutine(DelayedKillFinishRoutine(0.03f));
        }

        private IEnumerator DelayedKillFinishRoutine(float delaySeconds)
        {
            yield return new WaitForSecondsRealtime(delaySeconds);
            PlayNapeKill();
        }

        public void PlayGiantFootstepAt(Vector3 worldPos, float sizeScale = 1f)
        {
            float basePitch = Mathf.Lerp(1.04f, 0.72f, Mathf.Clamp01((sizeScale - 1f) * 0.9f));
            PlayOneShot3D(FootstepClip, worldPos, giantFootstepVolume * Mathf.Clamp(sizeScale, 0.85f, 1.35f),
                footstepMinDistance * Mathf.Clamp(sizeScale, 0.9f, 1.8f),
                footstepMaxDistance * Mathf.Clamp(sizeScale, 1.0f, 1.6f), basePitch);
        }

        public void PlayGiantRoarWarningAt(Vector3 worldPos, bool isColossal)
        {
            float pitch = isColossal ? 0.74f : 1.0f;
            float vol = giantRoarVolume * (isColossal ? 1.15f : 0.95f);
            PlayOneShot3D(RoarWarningClip, worldPos, vol, isColossal ? 48f : 32f, isColossal ? 240f : 165f, pitch);
        }

        public void PlayColossalSteamBlastAt(Vector3 worldPos)
        {
            PlayOneShot3D(ColossalSteamBlastClip, worldPos, colossalSteamBlastVolume, 48f, 260f, 0.96f);
        }

        private void PlayOneShot2D(AudioClip clip, float baseVolume)
        {
            PlayOneShot2DWithPitch(clip, baseVolume, 0.92f, 1.08f);
        }

        private void PlayOneShot2DWithPitch(AudioClip clip, float baseVolume, float minPitch, float maxPitch)
        {
            if (_sfxSource == null || clip == null) return;
            _sfxSource.pitch = Random.Range(minPitch, maxPitch);
            float vol = baseVolume * masterVolume * Random.Range(0.94f, 1.06f);
            _sfxSource.PlayOneShot(clip, Mathf.Clamp01(vol));
        }

        private void PlayOneShot3D(AudioClip clip, Vector3 worldPos, float baseVolume, float minDist, float maxDist, float basePitch)
        {
            if (clip == null || _spatialPool == null || _spatialPool.Length == 0) return;

            AudioSource src = _spatialPool[_spatialPoolIndex];
            _spatialPoolIndex = (_spatialPoolIndex + 1) % _spatialPool.Length;
            if (src == null) return;

            src.transform.position = worldPos;
            src.minDistance = minDist;
            src.maxDistance = maxDist;
            src.pitch = basePitch * Random.Range(0.92f, 1.08f);
            float vol = baseVolume * masterVolume * Random.Range(0.92f, 1.08f);
            src.PlayOneShot(clip, Mathf.Clamp01(vol));
        }

        // =========================================================================
        // DSP HELPERS (Biquad Filters, Pink/Brown Noise, Short Multi-Tap Reverb)
        // =========================================================================

        private struct Biquad
        {
            private float _b0, _b1, _b2, _a1, _a2;
            private float _z1, _z2;

            public void SetLowPass(float sampleRate, float freq, float q)
            {
                freq = Mathf.Clamp(freq, 20f, sampleRate * 0.45f);
                q = Mathf.Max(0.1f, q);
                float w0 = 2f * Mathf.PI * freq / sampleRate;
                float cosW0 = Mathf.Cos(w0);
                float alpha = Mathf.Sin(w0) / (2f * q);
                float a0 = 1f + alpha;
                _b0 = (1f - cosW0) * 0.5f / a0;
                _b1 = (1f - cosW0) / a0;
                _b2 = _b0;
                _a1 = -2f * cosW0 / a0;
                _a2 = (1f - alpha) / a0;
            }

            public void SetHighPass(float sampleRate, float freq, float q)
            {
                freq = Mathf.Clamp(freq, 20f, sampleRate * 0.45f);
                q = Mathf.Max(0.1f, q);
                float w0 = 2f * Mathf.PI * freq / sampleRate;
                float cosW0 = Mathf.Cos(w0);
                float alpha = Mathf.Sin(w0) / (2f * q);
                float a0 = 1f + alpha;
                _b0 = (1f + cosW0) * 0.5f / a0;
                _b1 = -(1f + cosW0) / a0;
                _b2 = _b0;
                _a1 = -2f * cosW0 / a0;
                _a2 = (1f - alpha) / a0;
            }

            public void SetBandPass(float sampleRate, float freq, float q)
            {
                freq = Mathf.Clamp(freq, 20f, sampleRate * 0.45f);
                q = Mathf.Max(0.1f, q);
                float w0 = 2f * Mathf.PI * freq / sampleRate;
                float cosW0 = Mathf.Cos(w0);
                float alpha = Mathf.Sin(w0) / (2f * q);
                float a0 = 1f + alpha;
                _b0 = alpha / a0;
                _b1 = 0f;
                _b2 = -alpha / a0;
                _a1 = -2f * cosW0 / a0;
                _a2 = (1f - alpha) / a0;
            }

            public float Process(float input)
            {
                float output = input * _b0 + _z1;
                _z1 = input * _b1 - output * _a1 + _z2;
                _z2 = input * _b2 - output * _a2;
                return output;
            }
        }

        private struct PinkNoise
        {
            private float _b0, _b1, _b2, _b3, _b4, _b5, _b6;
            private System.Random _rng;

            public PinkNoise(int seed)
            {
                _b0 = _b1 = _b2 = _b3 = _b4 = _b5 = _b6 = 0f;
                _rng = new System.Random(seed);
            }

            public float Next()
            {
                float white = (float)(_rng.NextDouble() * 2.0 - 1.0);
                _b0 = 0.99886f * _b0 + white * 0.0555179f;
                _b1 = 0.99332f * _b1 + white * 0.0750759f;
                _b2 = 0.96900f * _b2 + white * 0.1538520f;
                _b3 = 0.86650f * _b3 + white * 0.3104856f;
                _b4 = 0.55000f * _b4 + white * 0.5329522f;
                _b5 = -0.7616f * _b5 - white * 0.0168980f;
                float pink = _b0 + _b1 + _b2 + _b3 + _b4 + _b5 + _b6 + white * 0.5362f;
                _b6 = white * 0.115926f;
                return pink * 0.14f;
            }
        }

        private struct BrownNoise
        {
            private float _last;
            private System.Random _rng;

            public BrownNoise(int seed)
            {
                _last = 0f;
                _rng = new System.Random(seed);
            }

            public float Next()
            {
                float white = (float)(_rng.NextDouble() * 2.0 - 1.0);
                _last = (_last + 0.035f * white) / 1.035f;
                return _last * 2.8f;
            }
        }

        private static void ApplyShortCanyonReverb(float[] samples, int sampleRate, float wetMix, float lpCutoff)
        {
            int[] tapDelays =
            {
                Mathf.RoundToInt(sampleRate * 0.017f),
                Mathf.RoundToInt(sampleRate * 0.031f),
                Mathf.RoundToInt(sampleRate * 0.053f),
                Mathf.RoundToInt(sampleRate * 0.089f)
            };
            float[] tapGains = { 0.42f, 0.31f, 0.22f, 0.14f };

            float[] wet = new float[samples.Length];
            Biquad damp = new Biquad();
            damp.SetLowPass(sampleRate, lpCutoff, 0.707f);

            for (int i = 0; i < samples.Length; i++)
            {
                float acc = 0f;
                for (int k = 0; k < tapDelays.Length; k++)
                {
                    int idx = i - tapDelays[k];
                    if (idx >= 0) acc += samples[idx] * tapGains[k];
                }
                wet[i] = damp.Process(acc);
            }

            for (int i = 0; i < samples.Length; i++)
            {
                samples[i] = SoftClip(samples[i] + wet[i] * wetMix);
            }
        }

        private static float SoftClip(float x) => (float)System.Math.Tanh(x);

        private static void NormalizePeak(float[] samples, float targetPeak)
        {
            float maxAbs = 0.0001f;
            for (int i = 0; i < samples.Length; i++)
            {
                float a = Mathf.Abs(samples[i]);
                if (a > maxAbs) maxAbs = a;
            }
            float gain = targetPeak / maxAbs;
            for (int i = 0; i < samples.Length; i++) samples[i] *= gain;
        }

        // 1. GrappleFire
        private static AudioClip SynthesizeGrappleFire()
        {
            const int sr = 44100;
            const float dur = 0.30f;
            int n = Mathf.CeilToInt(sr * dur);
            float[] data = new float[n];

            PinkNoise pink = new PinkNoise(1001);
            Biquad latchBp = new Biquad(); latchBp.SetBandPass(sr, 2400f, 1.6f);
            Biquad zipBp = new Biquad();
            Biquad zipHp = new Biquad(); zipHp.SetHighPass(sr, 1100f, 0.8f);

            float[] metalModes = { 1380f, 2245f, 3490f, 4810f };
            float[] metalPhases = new float[metalModes.Length];

            for (int i = 0; i < n; i++)
            {
                float t = (float)i / sr;
                float norm = t / dur;
                float p = pink.Next();

                float latchEnv = Mathf.Exp(-t * 85f);
                float mechNoise = latchBp.Process(p) * 3.0f * latchEnv;

                float metalClack = 0f;
                if (t < 0.08f)
                {
                    float clackEnv = Mathf.Exp(-t * 62f);
                    for (int m = 0; m < metalModes.Length; m++)
                    {
                        metalPhases[m] += 2f * Mathf.PI * metalModes[m] / sr;
                        metalClack += Mathf.Sin(metalPhases[m]) * (0.28f / (m + 1));
                    }
                    metalClack *= clackEnv;
                }

                if ((i & 31) == 0)
                {
                    float sweepFreq = Mathf.Lerp(4400f, 1850f, Mathf.Pow(norm, 0.7f));
                    zipBp.SetBandPass(sr, sweepFreq, 2.2f);
                }
                float zipAttack = Mathf.Clamp01(t / 0.012f);
                float zipEnv = zipAttack * Mathf.Exp(-t * 11.5f);
                float zip = zipHp.Process(zipBp.Process(p)) * 2.8f * zipEnv;

                float thump = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(260f, 90f, Mathf.Clamp01(t / 0.04f)) * t)
                            * Mathf.Exp(-t * 55f) * 0.42f;

                data[i] = SoftClip(mechNoise + metalClack + zip + thump);
            }

            ApplyShortCanyonReverb(data, sr, 0.22f, 3200f);
            NormalizePeak(data, 0.90f);
            AudioClip clip = AudioClip.Create("SFX_GrappleFire", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        // 2. GasBoostLoop
        private static AudioClip SynthesizeGasBoostLoop()
        {
            const int sr = 44100;
            const float dur = 1.80f;
            int n = Mathf.CeilToInt(sr * dur);
            int fadeLen = Mathf.RoundToInt(sr * 0.22f);
            int totalGen = n + fadeLen;
            float[] raw = new float[totalGen];

            BrownNoise brown = new BrownNoise(2002);
            PinkNoise pink = new PinkNoise(2003);
            Biquad subLp = new Biquad(); subLp.SetLowPass(sr, 260f, 0.75f);
            Biquad bodyBp = new Biquad(); bodyBp.SetBandPass(sr, 620f, 0.75f);
            Biquad airLp = new Biquad(); airLp.SetLowPass(sr, 1950f, 0.707f);
            float pulseFreq = 9f / dur;

            for (int i = 0; i < totalGen; i++)
            {
                float t = (float)i / sr;
                float b = brown.Next();
                float p = pink.Next();
                float pulse = 1.0f + 0.12f * Mathf.Sin(2f * Mathf.PI * pulseFreq * t);
                raw[i] = SoftClip((subLp.Process(b) * 1.45f * pulse + bodyBp.Process(p) * 1.35f + airLp.Process(p) * 0.35f) * 0.85f);
            }

            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                if (i < fadeLen)
                {
                    float u = (float)i / fadeLen;
                    data[i] = raw[i] * Mathf.Sin(u * Mathf.PI * 0.5f) + raw[n + i] * Mathf.Cos(u * Mathf.PI * 0.5f);
                }
                else data[i] = raw[i];
            }

            NormalizePeak(data, 0.84f);
            AudioClip clip = AudioClip.Create("SFX_GasBoostLoop", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        // 3. BladeSwing
        private static AudioClip SynthesizeBladeSwing()
        {
            const int sr = 44100;
            const float dur = 0.25f;
            int n = Mathf.CeilToInt(sr * dur);
            float[] data = new float[n];

            PinkNoise pink = new PinkNoise(3003);
            Biquad whooshBp = new Biquad();
            Biquad airLp = new Biquad(); airLp.SetLowPass(sr, 3400f, 0.707f);

            for (int i = 0; i < n; i++)
            {
                float t = (float)i / sr;
                float norm = t / dur;
                float p = pink.Next();
                if ((i & 15) == 0)
                {
                    float arch = Mathf.Sin(Mathf.Pow(norm, 0.72f) * Mathf.PI);
                    whooshBp.SetBandPass(sr, Mathf.Lerp(340f, 1950f, arch), 2.3f);
                }
                float env = Mathf.Pow(Mathf.Sin(Mathf.Clamp01(norm) * Mathf.PI), 0.8f) * Mathf.Exp(-t * 5.2f);
                data[i] = SoftClip(airLp.Process(whooshBp.Process(p)) * 3.4f * env);
            }

            ApplyShortCanyonReverb(data, sr, 0.14f, 2600f);
            NormalizePeak(data, 0.88f);
            AudioClip clip = AudioClip.Create("SFX_BladeSwing", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        // 4. NapeKill fallback (crisp flesh sever + clean sub-bass drop + steam hiss — ZERO metallic clanging!)
        private static AudioClip SynthesizeNapeKill()
        {
            const int sr = 44100;
            const float dur = 0.92f;
            int n = Mathf.CeilToInt(sr * dur);
            float[] data = new float[n];

            PinkNoise pink = new PinkNoise(4004);
            BrownNoise brown = new BrownNoise(4005);
            Biquad tearBp = new Biquad(); tearBp.SetBandPass(sr, 860f, 1.1f);
            Biquad steamBp = new Biquad(); steamBp.SetBandPass(sr, 2100f, 0.85f);
            Biquad steamHp = new Biquad(); steamHp.SetHighPass(sr, 1100f, 0.75f);
            float subPhase = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = (float)i / sr;
                float p = pink.Next();
                float b = brown.Next();

                float subFreq = 32f + (120f - 32f) * Mathf.Exp(-t * 20f);
                subPhase += 2f * Mathf.PI * subFreq / sr;
                float subPunch = SoftClip(Mathf.Sin(subPhase) * 1.55f) * Mathf.Clamp01(t / 0.003f) * Mathf.Exp(-t * 8.5f) * 0.95f;
                float tear = tearBp.Process(p * 1.5f + b * 0.6f) * 2.5f * Mathf.Clamp01(t / 0.003f) * Mathf.Exp(-t * 17f);

                float steam = 0f;
                if (t > 0.05f)
                {
                    float st = t - 0.05f;
                    steam = steamHp.Process(steamBp.Process(p)) * 2.0f * Mathf.Clamp01(st / 0.07f) * Mathf.Exp(-st * 3.0f);
                }

                data[i] = SoftClip(subPunch + tear + steam);
            }

            NormalizePeak(data, 0.90f);
            AudioClip clip = AudioClip.Create("SFX_NapeKill", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        // 5. GiantFootstep
        private static AudioClip SynthesizeGiantFootstep()
        {
            const int sr = 44100;
            const float dur = 0.72f;
            int n = Mathf.CeilToInt(sr * dur);
            float[] data = new float[n];

            BrownNoise brown = new BrownNoise(5005);
            PinkNoise pink = new PinkNoise(5006);
            Biquad rumbleLp = new Biquad(); rumbleLp.SetLowPass(sr, 115f, 0.9f);
            Biquad debrisBp = new Biquad(); debrisBp.SetBandPass(sr, 280f, 1.1f);
            float subPhase = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = (float)i / sr;
                float b = brown.Next();
                float p = pink.Next();

                float freq = 35f + (74f - 35f) * Mathf.Exp(-t * 14f);
                subPhase += 2f * Mathf.PI * freq / sr;
                float subBoom = SoftClip(Mathf.Sin(subPhase) * 1.5f) * Mathf.Clamp01(t / 0.012f) * Mathf.Exp(-t * 6.2f) * 0.95f;
                float rumble = rumbleLp.Process(b) * 2.2f * Mathf.Clamp01(t / 0.025f) * Mathf.Exp(-t * 4.8f);
                float debris = debrisBp.Process(p) * 1.25f * Mathf.Clamp01(t / 0.015f) * Mathf.Exp(-t * 8.5f);

                data[i] = SoftClip(subBoom + rumble + debris);
            }

            ApplyShortCanyonReverb(data, sr, 0.34f, 650f);
            NormalizePeak(data, 0.95f);
            AudioClip clip = AudioClip.Create("SFX_GiantFootstep", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        // 6. GiantRoarWarning: Guttural formant-filtered titan bellow (NO sine beep)
        private static AudioClip SynthesizeGiantRoarWarning()
        {
            const int sr = 44100;
            const float dur = 0.92f;
            int n = Mathf.CeilToInt(sr * dur);
            float[] data = new float[n];

            BrownNoise brown = new BrownNoise(6006);
            PinkNoise pink = new PinkNoise(6007);

            Biquad formant1 = new Biquad();
            Biquad formant2 = new Biquad();
            Biquad chestLp = new Biquad(); chestLp.SetLowPass(sr, 150f, 0.8f);

            float vocalPhase = 0f;
            float raspyPhase = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = (float)i / sr;
                float norm = t / dur;
                float b = brown.Next();
                float p = pink.Next();

                // Throat pitch drops menacingly from 102Hz -> 54Hz with organic tremor
                float tremor = 1f + 0.06f * Mathf.Sin(2f * Mathf.PI * 19f * t);
                float pitchHz = Mathf.Lerp(102f, 54f, Mathf.Pow(norm, 0.65f)) * tremor;
                vocalPhase += 2f * Mathf.PI * pitchHz / sr;
                raspyPhase += 2f * Mathf.PI * (pitchHz * 1.51f) / sr;

                // Glottal pulse mixed with turbulent breath noise
                float glottal = SoftClip((Mathf.Sin(vocalPhase) + 0.55f * Mathf.Sin(vocalPhase * 2f) + 0.35f * Mathf.Sin(raspyPhase)) * 1.4f);
                float breath = p * 1.4f + b * 0.9f;
                float source = glottal * 0.65f + breath * 0.85f;

                if ((i & 31) == 0)
                {
                    formant1.SetBandPass(sr, Mathf.Lerp(290f, 185f, norm), 2.4f);
                    formant2.SetBandPass(sr, Mathf.Lerp(740f, 440f, norm), 2.1f);
                }

                float env = Mathf.Clamp01(t / 0.11f) * Mathf.Exp(-Mathf.Max(0f, t - 0.35f) * 3.8f);
                float f1 = formant1.Process(source) * 2.2f;
                float f2 = formant2.Process(source) * 1.35f;
                float chest = chestLp.Process(glottal + b * 1.2f) * 1.15f;

                data[i] = SoftClip((f1 + f2 + chest) * env);
            }

            ApplyShortCanyonReverb(data, sr, 0.38f, 1400f);
            NormalizePeak(data, 0.94f);
            AudioClip clip = AudioClip.Create("SFX_GiantRoarWarning", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        // 7. PlayerHit: Heavy muffled impact thud + short kinetic knockback crunch
        private static AudioClip SynthesizePlayerHit()
        {
            const int sr = 44100;
            const float dur = 0.42f;
            int n = Mathf.CeilToInt(sr * dur);
            float[] data = new float[n];

            BrownNoise brown = new BrownNoise(7007);
            PinkNoise pink = new PinkNoise(7008);
            Biquad bodyLp = new Biquad(); bodyLp.SetLowPass(sr, 210f, 0.9f);
            Biquad crunchBp = new Biquad(); crunchBp.SetBandPass(sr, 640f, 1.1f);
            float subPhase = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = (float)i / sr;
                float b = brown.Next();
                float p = pink.Next();

                float freq = 36f + (118f - 36f) * Mathf.Exp(-t * 22f);
                subPhase += 2f * Mathf.PI * freq / sr;
                float thud = SoftClip(Mathf.Sin(subPhase) * 1.8f) * Mathf.Clamp01(t / 0.004f) * Mathf.Exp(-t * 10.5f);

                float muffled = bodyLp.Process(b) * 2.4f * Mathf.Exp(-t * 9.5f);
                float crunch = crunchBp.Process(p) * 2.2f * Mathf.Clamp01(t / 0.005f) * Mathf.Exp(-t * 18f);

                data[i] = SoftClip(thud * 1.0f + muffled + crunch);
            }

            ApplyShortCanyonReverb(data, sr, 0.16f, 900f);
            NormalizePeak(data, 0.96f);
            AudioClip clip = AudioClip.Create("SFX_PlayerHit", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        // 8. ColossalSteamBlast: Explosive thermal pressure roar + sweeping steam wave
        private static AudioClip SynthesizeColossalSteamBlast()
        {
            const int sr = 44100;
            const float dur = 1.45f;
            int n = Mathf.CeilToInt(sr * dur);
            float[] data = new float[n];

            BrownNoise brown = new BrownNoise(8008);
            PinkNoise pink = new PinkNoise(8009);

            Biquad blastLp = new Biquad(); blastLp.SetLowPass(sr, 180f, 0.85f);
            Biquad steamBp = new Biquad();
            Biquad steamHp = new Biquad(); steamHp.SetHighPass(sr, 360f, 0.7f);
            float subPhase = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = (float)i / sr;
                float norm = t / dur;
                float b = brown.Next();
                float p = pink.Next();

                // Initial pressure detonation boom (95Hz -> 30Hz)
                float subFreq = 30f + (95f - 30f) * Mathf.Exp(-t * 9f);
                subPhase += 2f * Mathf.PI * subFreq / sr;
                float boom = SoftClip(Mathf.Sin(subPhase) * 1.6f) * Mathf.Clamp01(t / 0.015f) * Mathf.Exp(-t * 4.5f) * 0.95f;

                // Thick thermal turbulence rumble
                float rumble = blastLp.Process(b) * 2.4f * Mathf.Clamp01(t / 0.03f) * Mathf.Exp(-t * 2.3f);

                // Sweeping high-pressure steam roar (2900Hz -> 850Hz)
                if ((i & 31) == 0)
                {
                    steamBp.SetBandPass(sr, Mathf.Lerp(2900f, 850f, Mathf.Pow(norm, 0.65f)), 0.95f);
                }
                float hissEnv = Mathf.Clamp01(t / 0.04f) * Mathf.Exp(-t * 2.1f);
                float hiss = steamHp.Process(steamBp.Process(p)) * 2.5f * hissEnv;

                data[i] = SoftClip(boom + rumble + hiss);
            }

            ApplyShortCanyonReverb(data, sr, 0.35f, 2200f);
            NormalizePeak(data, 0.96f);
            AudioClip clip = AudioClip.Create("SFX_ColossalSteamBlast", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        // 9. AmbientWindLoop: Seamless urban canyon wind shear (filtered pink/brown noise + slow gusts)
        private static AudioClip SynthesizeAmbientWindLoop()
        {
            const int sr = 44100;
            const float dur = 2.40f;
            int n = Mathf.CeilToInt(sr * dur);
            int fadeLen = Mathf.RoundToInt(sr * 0.30f);
            int totalGen = n + fadeLen;
            float[] raw = new float[totalGen];

            BrownNoise brown = new BrownNoise(9009);
            PinkNoise pink = new PinkNoise(9010);

            Biquad lowWindLp = new Biquad(); lowWindLp.SetLowPass(sr, 210f, 0.75f);
            Biquad shearBp = new Biquad();
            Biquad airLp = new Biquad(); airLp.SetLowPass(sr, 1350f, 0.707f);

            // Integer cycles over 2.4s so gust modulation loops seamlessly
            float gustFreq = 2f / dur;

            for (int i = 0; i < totalGen; i++)
            {
                float t = (float)i / sr;
                float b = brown.Next();
                float p = pink.Next();

                float gust = 0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * gustFreq * t);
                if ((i & 63) == 0)
                {
                    shearBp.SetBandPass(sr, Mathf.Lerp(320f, 760f, gust), 1.55f);
                }

                float deep = lowWindLp.Process(b) * 1.3f;
                float howl = airLp.Process(shearBp.Process(p)) * (1.25f + 0.55f * gust);
                raw[i] = SoftClip((deep + howl) * 0.85f);
            }

            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                if (i < fadeLen)
                {
                    float u = (float)i / fadeLen;
                    data[i] = raw[i] * Mathf.Sin(u * Mathf.PI * 0.5f) + raw[n + i] * Mathf.Cos(u * Mathf.PI * 0.5f);
                }
                else data[i] = raw[i];
            }

            NormalizePeak(data, 0.82f);
            AudioClip clip = AudioClip.Create("SFX_AmbientWindLoop", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
