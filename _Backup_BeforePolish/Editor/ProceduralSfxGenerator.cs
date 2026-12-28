using System;
using System.IO;
using UnityEngine;
using UnityEditor;

namespace ODM101Draft.EditorTools
{
    public static class ProceduralSfxGenerator
    {
        public const string OutputFolder = "Assets/ODM101Draft/Audio";
        public const int SampleRate = 44100;

        [MenuItem("ODM101Draft/Generate Combat & Titan SFX")]
        public static void GenerateAllSfxMenu()
        {
            GenerateAllSfx();
        }

        public static void GenerateAllSfx()
        {
            string fullDir = Path.Combine(Directory.GetCurrentDirectory(), OutputFolder);
            if (!Directory.Exists(fullDir))
            {
                Directory.CreateDirectory(fullDir);
            }

            WriteWav(Path.Combine(fullDir, "SFX_SwordWhoosh.wav"), GenerateSwordWhoosh(0.22f));
            WriteWav(Path.Combine(fullDir, "SFX_FleshSlice.wav"), GenerateFleshSlice(0.28f));
            WriteWav(Path.Combine(fullDir, "SFX_TitanKill_Finish.wav"), GenerateTitanKillFinish(0.95f));
            WriteWav(Path.Combine(fullDir, "SFX_TitanGroan_Low.wav"), GenerateTitanGroanLow(2.80f));
            WriteWav(Path.Combine(fullDir, "SFX_TitanRoar_Windup.wav"), GenerateTitanRoarWindup(1.30f));
            WriteWav(Path.Combine(fullDir, "SFX_Colossal_Rumble.wav"), GenerateColossalRumble(3.40f));

            AssetDatabase.Refresh();
            Debug.Log($"[ProceduralSfxGenerator] Generated 6 high-quality 44.1kHz 16-bit WAV files in {OutputFolder}/");
        }

        // ---------------------------------------------------------------------
        // a) SFX_SwordWhoosh.wav (~0.22s)
        // Razor-sharp high-speed blade air-cut: fast swept bandpass air whoosh
        // + whisper-thin high-frequency steel air glint (ZERO iron clanging!).
        // ---------------------------------------------------------------------
        private static float[] GenerateSwordWhoosh(float duration)
        {
            int n = Mathf.CeilToInt(SampleRate * duration);
            float[] data = new float[n];

            PinkNoise pink = new PinkNoise(1101);
            System.Random whiteRng = new System.Random(1102);

            Biquad bodyBp = new Biquad();
            Biquad edgeBp = new Biquad();
            Biquad hpClean = new Biquad();
            hpClean.SetHighPass(SampleRate, 240f, 0.707f);

            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float u = t / duration;

                float p = pink.Next();
                float w = (float)(whiteRng.NextDouble() * 2.0 - 1.0);

                if ((i & 7) == 0)
                {
                    // Rapid whip arc: peaks fast around u = 0.34 then tapers sharply
                    float arc = Mathf.Sin(Mathf.Pow(Mathf.Clamp01(u), 0.62f) * Mathf.PI);
                    float bodyFreq = Mathf.Lerp(420f, 2650f, arc);
                    float edgeFreq = Mathf.Lerp(2600f, 6800f, arc);
                    bodyBp.SetBandPass(SampleRate, bodyFreq, 1.85f);
                    edgeBp.SetBandPass(SampleRate, edgeFreq, 3.2f);
                }

                float attack = Mathf.Clamp01(t / 0.018f);
                float env = attack * Mathf.Pow(1f - u, 1.45f) * (0.35f + 0.65f * Mathf.Sin(u * Mathf.PI));
                float airWhoosh = bodyBp.Process(p * 1.4f + w * 0.45f) * 3.1f;
                float razorGlint = edgeBp.Process(w) * 0.72f * Mathf.Exp(-Mathf.Abs(u - 0.32f) * 9.5f);

                data[i] = SoftClip(hpClean.Process((airWhoosh + razorGlint) * env));
            }

            ApplyEdgeFades(data, 0.004f, 0.025f);
            NormalizePeak(data, 0.86f);
            return data;
        }

        // ---------------------------------------------------------------------
        // b) SFX_FleshSlice.wav (~0.28s)
        // Visceral crisp cut into flesh: fast high-freq tearing transient +
        // wet mid-band carving sweep + punchy meaty thud (140Hz -> 48Hz).
        // ---------------------------------------------------------------------
        private static float[] GenerateFleshSlice(float duration)
        {
            int n = Mathf.CeilToInt(SampleRate * duration);
            float[] data = new float[n];

            PinkNoise pink = new PinkNoise(2201);
            BrownNoise brown = new BrownNoise(2202);
            System.Random whiteRng = new System.Random(2203);

            Biquad ripHp = new Biquad(); ripHp.SetHighPass(SampleRate, 2100f, 0.8f);
            Biquad ripBp = new Biquad(); ripBp.SetBandPass(SampleRate, 4100f, 1.3f);
            Biquad wetBp = new Biquad();
            Biquad meatLp = new Biquad(); meatLp.SetLowPass(SampleRate, 320f, 0.9f);

            float thudPhase = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float u = t / duration;

                float p = pink.Next();
                float b = brown.Next();
                float w = (float)(whiteRng.NextDouble() * 2.0 - 1.0);

                if ((i & 7) == 0)
                {
                    // Wet slicing cavity sweeps downward as blade carves deeper
                    float wetFreq = Mathf.Lerp(1550f, 440f, Mathf.Pow(u, 0.55f));
                    wetBp.SetBandPass(SampleRate, wetFreq, 1.9f);
                }

                // 1. Razor skin/tissue entry rip (0..55ms)
                float ripEnv = Mathf.Clamp01(t / 0.002f) * Mathf.Exp(-t * 42f);
                float rip = ripBp.Process(ripHp.Process(w * 0.85f + p * 0.55f)) * 2.8f * ripEnv;

                // 2. Wet fibrous meat carving body (0..180ms)
                float squelchMod = 0.65f + 0.35f * Mathf.Sin(2f * Mathf.PI * 68f * t + 1.8f * Mathf.Sin(2f * Mathf.PI * 19f * t));
                float wetEnv = Mathf.Clamp01(t / 0.005f) * Mathf.Exp(-t * 16.5f);
                float wetSlice = wetBp.Process(p * 1.4f + w * 0.35f) * 2.6f * wetEnv * squelchMod;

                // 3. Dense flesh impact drop: 140Hz -> 48Hz rapid pitch fall
                float thudFreq = 48f + (140f - 48f) * Mathf.Exp(-t * 34f);
                thudPhase += 2f * Mathf.PI * thudFreq / SampleRate;
                float thudEnv = Mathf.Clamp01(t / 0.0025f) * Mathf.Exp(-t * 21f);
                float thud = SoftClip(Mathf.Sin(thudPhase) * 1.45f) * thudEnv * 0.92f;
                float meatBody = meatLp.Process(b) * 1.6f * thudEnv;

                data[i] = SoftClip((rip + wetSlice + thud + meatBody) * 0.92f);
            }

            ApplyEdgeFades(data, 0.002f, 0.030f);
            NormalizePeak(data, 0.88f);
            return data;
        }

        // ---------------------------------------------------------------------
        // c) SFX_TitanKill_Finish.wav (~0.95s)
        // Decisive nape-kill finisher: heavy flesh-sever carve + tight sub-bass
        // impact tail + high-temperature Titan vaporization steam hiss fadeout.
        // ZERO metallic clanging!
        // ---------------------------------------------------------------------
        private static float[] GenerateTitanKillFinish(float duration)
        {
            int n = Mathf.CeilToInt(SampleRate * duration);
            float[] data = new float[n];

            PinkNoise pink = new PinkNoise(3301);
            BrownNoise brown = new BrownNoise(3302);
            System.Random whiteRng = new System.Random(3303);

            Biquad severBp = new Biquad(); severBp.SetBandPass(SampleRate, 920f, 1.15f);
            Biquad severHp = new Biquad(); severHp.SetHighPass(SampleRate, 2600f, 0.8f);
            Biquad steamHp = new Biquad(); steamHp.SetHighPass(SampleRate, 1150f, 0.75f);
            Biquad steamBp = new Biquad();
            Biquad subLp = new Biquad(); subLp.SetLowPass(SampleRate, 145f, 0.85f);

            float subPhase = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float u = t / duration;

                float p = pink.Next();
                float b = brown.Next();
                float w = (float)(whiteRng.NextDouble() * 2.0 - 1.0);

                if ((i & 15) == 0)
                {
                    float steamFreq = Mathf.Lerp(3200f, 1450f, Mathf.Clamp01((t - 0.06f) / 0.85f));
                    steamBp.SetBandPass(SampleRate, steamFreq, 0.85f);
                }

                // 1. Heavy deep flesh sever (0..180ms)
                float severEnv = Mathf.Clamp01(t / 0.003f) * Mathf.Exp(-t * 17f);
                float severCrack = severHp.Process(w) * 1.35f * Mathf.Exp(-t * 36f);
                float severMeat = severBp.Process(p * 1.5f + b * 0.6f) * 2.5f * severEnv;

                // 2. Tight authoritative sub-bass drop (115Hz -> 30Hz, clean weight, no ringing!)
                float subFreq = 30f + (115f - 30f) * Mathf.Exp(-t * 20f);
                subPhase += 2f * Mathf.PI * subFreq / SampleRate;
                float subEnv = Mathf.Clamp01(t / 0.004f) * Mathf.Exp(-t * 8.2f);
                float subDrop = SoftClip(Mathf.Sin(subPhase) * 1.55f) * subEnv * 0.95f
                              + subLp.Process(b) * 1.25f * Mathf.Exp(-t * 9.5f);

                // 3. High-temperature Titan evaporation steam hiss (0.05s..0.95s)
                float steam = 0f;
                if (t > 0.045f)
                {
                    float st = t - 0.045f;
                    float steamAttack = Mathf.Clamp01(st / 0.075f);
                    float steamDecay = Mathf.Exp(-st * 2.85f) * Mathf.Clamp01((duration - t) / 0.14f);
                    float steamRaw = steamBp.Process(steamHp.Process(w * 0.55f + p * 0.95f));
                    steam = steamRaw * 2.35f * steamAttack * steamDecay;
                }

                data[i] = SoftClip((severCrack + severMeat + subDrop + steam) * 0.90f);
            }

            ApplyEdgeFades(data, 0.003f, 0.060f);
            NormalizePeak(data, 0.88f);
            return data;
        }

        // ---------------------------------------------------------------------
        // d) SFX_TitanGroan_Low.wav (~2.80s)
        // Eerie oppressive low Titan groan (45-85Hz sawtooth/sub blend, slow
        // LFO throat flutter, dual vocal formant filters + heavy raspy breath).
        // ---------------------------------------------------------------------
        private static float[] GenerateTitanGroanLow(float duration)
        {
            int n = Mathf.CeilToInt(SampleRate * duration);
            float[] data = new float[n];

            BrownNoise brown = new BrownNoise(4401);
            PinkNoise pink = new PinkNoise(4402);

            Biquad formant1 = new Biquad();
            Biquad formant2 = new Biquad();
            Biquad chestLp = new Biquad(); chestLp.SetLowPass(SampleRate, 135f, 0.85f);
            Biquad breathBp = new Biquad(); breathBp.SetBandPass(SampleRate, 460f, 1.1f);

            float sawPhase = 0f;
            float subPhase = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float u = t / duration;

                float b = brown.Next();
                float p = pink.Next();

                // Slow haunting pitch contour 68Hz -> 52Hz -> 60Hz -> 46Hz with throat LFO tremor
                float lfo = 1f + 0.055f * Mathf.Sin(2f * Mathf.PI * 3.8f * t) + 0.025f * Mathf.Sin(2f * Mathf.PI * 11.5f * t);
                float baseHz = (66f - 18f * u + 7f * Mathf.Sin(u * Mathf.PI * 2.2f)) * lfo;
                baseHz = Mathf.Clamp(baseHz, 44f, 86f);

                sawPhase = (sawPhase + baseHz / SampleRate) % 1f;
                subPhase += 2f * Mathf.PI * (baseHz * 0.5f) / SampleRate;

                // Soft glottal sawtooth + sub fundamental
                float saw = (2f * sawPhase - 1f);
                float glottal = SoftClip(saw * 1.4f + Mathf.Sin(2f * Mathf.PI * sawPhase) * 0.6f) * 0.65f;
                float sub = Mathf.Sin(subPhase) * 0.45f;

                if ((i & 31) == 0)
                {
                    float f1 = Mathf.Lerp(290f, 195f, u) + 25f * Mathf.Sin(2f * Mathf.PI * 1.3f * t);
                    float f2 = Mathf.Lerp(680f, 470f, u) + 45f * Mathf.Cos(2f * Mathf.PI * 0.9f * t);
                    formant1.SetBandPass(SampleRate, f1, 2.8f);
                    formant2.SetBandPass(SampleRate, f2, 3.6f);
                }

                float env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / 0.18f))
                          * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - u) / 0.28f));
                float vocalAmp = env * (0.78f + 0.22f * Mathf.Sin(2f * Mathf.PI * 2.1f * t));

                float vocalSource = glottal + p * 0.22f;
                float throat = formant1.Process(vocalSource) * 2.3f + formant2.Process(vocalSource) * 1.25f;
                float chest = chestLp.Process(sub + b * 0.45f) * 1.55f;
                float breath = breathBp.Process(p) * 0.55f * env;

                data[i] = SoftClip((throat + chest + breath) * vocalAmp * 0.95f);
            }

            ApplyEdgeFades(data, 0.08f, 0.16f);
            NormalizePeak(data, 0.85f);
            return data;
        }

        // ---------------------------------------------------------------------
        // e) SFX_TitanRoar_Windup.wav (~1.30s)
        // Menacing attack windup roar: mid-low pitch dropping slightly with
        // aggressive gritty vocal cord rasp & heavy resonant snarl.
        // ---------------------------------------------------------------------
        private static float[] GenerateTitanRoarWindup(float duration)
        {
            int n = Mathf.CeilToInt(SampleRate * duration);
            float[] data = new float[n];

            BrownNoise brown = new BrownNoise(5501);
            PinkNoise pink = new PinkNoise(5502);

            Biquad formant1 = new Biquad();
            Biquad formant2 = new Biquad();
            Biquad gritBp = new Biquad(); gritBp.SetBandPass(SampleRate, 1150f, 1.4f);
            Biquad chestLp = new Biquad(); chestLp.SetLowPass(SampleRate, 185f, 0.9f);

            float vocalPhase = 0f;
            float fryPhase = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float u = t / duration;

                float b = brown.Next();
                float p = pink.Next();

                // Fierce pitch starts ~116Hz, snarls down to ~62Hz with aggressive tremor
                float rasp = 1f + 0.08f * Mathf.Sin(2f * Mathf.PI * 24f * t) + 0.04f * Mathf.Sin(2f * Mathf.PI * 7.5f * t);
                float pitchHz = Mathf.Lerp(116f, 62f, Mathf.Pow(u, 0.72f)) * rasp;

                vocalPhase = (vocalPhase + pitchHz / SampleRate) % 1f;
                fryPhase += 2f * Mathf.PI * (pitchHz * 0.5f) / SampleRate;

                float saw = 2f * vocalPhase - 1f;
                float subFry = Mathf.Sin(fryPhase);
                float rawVoice = SoftClip((saw * 1.85f + subFry * 0.95f + p * 0.55f) * 1.25f);

                if ((i & 15) == 0)
                {
                    float f1 = Mathf.Lerp(390f, 235f, u);
                    float f2 = Mathf.Lerp(940f, 560f, u);
                    formant1.SetBandPass(SampleRate, f1, 2.3f);
                    formant2.SetBandPass(SampleRate, f2, 2.9f);
                }

                float attack = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.095f));
                float decay = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((duration - t) / 0.36f));
                float env = attack * decay;

                float body = formant1.Process(rawVoice) * 2.1f + formant2.Process(rawVoice) * 1.45f;
                float snarl = gritBp.Process(p * (0.7f + 0.5f * Mathf.Abs(saw))) * 1.35f;
                float chest = chestLp.Process(subFry * 0.85f + b * 0.65f) * 1.55f;

                data[i] = SoftClip((body + snarl + chest) * env * 0.92f);
            }

            ApplyEdgeFades(data, 0.015f, 0.090f);
            NormalizePeak(data, 0.88f);
            return data;
        }

        // ---------------------------------------------------------------------
        // f) SFX_Colossal_Rumble.wav (~3.40s)
        // 105m Colossal Titan exclusive subterranean throat rumble (30-55Hz
        // deep sub-vibration + massive pressurized volcanic steam rush).
        // ---------------------------------------------------------------------
        private static float[] GenerateColossalRumble(float duration)
        {
            int n = Mathf.CeilToInt(SampleRate * duration);
            float[] data = new float[n];

            BrownNoise brown = new BrownNoise(6601);
            PinkNoise pink = new PinkNoise(6602);

            Biquad subFormant = new Biquad();
            Biquad chestLp = new Biquad(); chestLp.SetLowPass(SampleRate, 110f, 0.9f);
            Biquad steamBp = new Biquad(); steamBp.SetBandPass(SampleRate, 1250f, 0.75f);
            Biquad steamHp = new Biquad(); steamHp.SetHighPass(SampleRate, 420f, 0.7f);

            float sawPhase = 0f;
            float subPhase = 0f;

            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float u = t / duration;

                float b = brown.Next();
                float p = pink.Next();

                // Massive 30-55Hz tectonic throat vibration
                float lfo = 1f + 0.06f * Mathf.Sin(2f * Mathf.PI * 2.4f * t) + 0.03f * Mathf.Sin(2f * Mathf.PI * 6.8f * t);
                float hz = Mathf.Clamp((50f - 16f * u + 4.5f * Mathf.Sin(u * Mathf.PI * 2f)) * lfo, 30f, 56f);

                sawPhase = (sawPhase + hz / SampleRate) % 1f;
                subPhase += 2f * Mathf.PI * hz / SampleRate;

                float saw = (2f * sawPhase - 1f);
                float subSine = Mathf.Sin(subPhase);

                if ((i & 31) == 0)
                {
                    float f1 = Mathf.Lerp(210f, 135f, u) + 18f * Mathf.Sin(2f * Mathf.PI * 0.8f * t);
                    subFormant.SetBandPass(SampleRate, f1, 2.4f);
                }

                float env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / 0.20f))
                          * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - u) / 0.28f));

                float deepThroat = subFormant.Process(SoftClip(saw * 1.5f) + b * 0.4f) * 2.0f;
                float tectonicSub = chestLp.Process(subSine * 1.15f + b * 0.85f) * 1.85f;
                float heavySteam = steamHp.Process(steamBp.Process(p)) * 1.25f * (0.72f + 0.28f * Mathf.Sin(2f * Mathf.PI * 1.1f * t));

                data[i] = SoftClip((deepThroat + tectonicSub + heavySteam) * env * 0.92f);
            }

            ApplyEdgeFades(data, 0.12f, 0.22f);
            NormalizePeak(data, 0.86f);
            return data;
        }

        // ---------------------------------------------------------------------
        // WAV 16-bit PCM Writer & DSP Utilities
        // ---------------------------------------------------------------------
        private static void WriteWav(string fullFilePath, float[] samples)
        {
            const short channels = 1;
            const short bitsPerSample = 16;
            int dataBytes = samples.Length * channels * (bitsPerSample / 8);

            using (FileStream fs = new FileStream(fullFilePath, FileMode.Create, FileAccess.Write))
            using (BinaryWriter bw = new BinaryWriter(fs))
            {
                bw.Write(new[] { 'R', 'I', 'F', 'F' });
                bw.Write(36 + dataBytes);
                bw.Write(new[] { 'W', 'A', 'V', 'E' });

                bw.Write(new[] { 'f', 'm', 't', ' ' });
                bw.Write(16);
                bw.Write((short)1); // PCM
                bw.Write(channels);
                bw.Write(SampleRate);
                bw.Write(SampleRate * channels * (bitsPerSample / 8));
                bw.Write((short)(channels * (bitsPerSample / 8)));
                bw.Write(bitsPerSample);

                bw.Write(new[] { 'd', 'a', 't', 'a' });
                bw.Write(dataBytes);

                for (int i = 0; i < samples.Length; i++)
                {
                    float clamped = Mathf.Clamp(samples[i], -1f, 1f);
                    short pcm = (short)Mathf.RoundToInt(clamped * 32767f);
                    bw.Write(pcm);
                }
            }
        }

        private static void ApplyEdgeFades(float[] samples, float fadeInSec, float fadeOutSec)
        {
            int fadeIn = Mathf.Min(samples.Length / 2, Mathf.RoundToInt(fadeInSec * SampleRate));
            int fadeOut = Mathf.Min(samples.Length / 2, Mathf.RoundToInt(fadeOutSec * SampleRate));
            for (int i = 0; i < fadeIn; i++)
            {
                samples[i] *= (float)i / Mathf.Max(1, fadeIn);
            }
            for (int i = 0; i < fadeOut; i++)
            {
                int idx = samples.Length - 1 - i;
                samples[idx] *= (float)i / Mathf.Max(1, fadeOut);
            }
        }

        private static float SoftClip(float x) => (float)Math.Tanh(x);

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

        private struct Biquad
        {
            private float _b0, _b1, _b2, _a1, _a2, _z1, _z2;

            public void SetLowPass(float sr, float freq, float q)
            {
                freq = Mathf.Clamp(freq, 20f, sr * 0.45f);
                q = Mathf.Max(0.1f, q);
                float w0 = 2f * Mathf.PI * freq / sr;
                float c = Mathf.Cos(w0);
                float a = Mathf.Sin(w0) / (2f * q);
                float a0 = 1f + a;
                _b0 = (1f - c) * 0.5f / a0; _b1 = (1f - c) / a0; _b2 = _b0;
                _a1 = -2f * c / a0; _a2 = (1f - a) / a0;
            }

            public void SetHighPass(float sr, float freq, float q)
            {
                freq = Mathf.Clamp(freq, 20f, sr * 0.45f);
                q = Mathf.Max(0.1f, q);
                float w0 = 2f * Mathf.PI * freq / sr;
                float c = Mathf.Cos(w0);
                float a = Mathf.Sin(w0) / (2f * q);
                float a0 = 1f + a;
                _b0 = (1f + c) * 0.5f / a0; _b1 = -(1f + c) / a0; _b2 = _b0;
                _a1 = -2f * c / a0; _a2 = (1f - a) / a0;
            }

            public void SetBandPass(float sr, float freq, float q)
            {
                freq = Mathf.Clamp(freq, 20f, sr * 0.45f);
                q = Mathf.Max(0.1f, q);
                float w0 = 2f * Mathf.PI * freq / sr;
                float c = Mathf.Cos(w0);
                float a = Mathf.Sin(w0) / (2f * q);
                float a0 = 1f + a;
                _b0 = a / a0; _b1 = 0f; _b2 = -a / a0;
                _a1 = -2f * c / a0; _a2 = (1f - a) / a0;
            }

            public float Process(float input)
            {
                float y = input * _b0 + _z1;
                _z1 = input * _b1 - y * _a1 + _z2;
                _z2 = input * _b2 - y * _a2;
                return y;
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
                float w = (float)(_rng.NextDouble() * 2.0 - 1.0);
                _b0 = 0.99886f * _b0 + w * 0.0555179f;
                _b1 = 0.99332f * _b1 + w * 0.0750759f;
                _b2 = 0.96900f * _b2 + w * 0.1538520f;
                _b3 = 0.86650f * _b3 + w * 0.3104856f;
                _b4 = 0.55000f * _b4 + w * 0.5329522f;
                _b5 = -0.7616f * _b5 - w * 0.0168980f;
                float pink = _b0 + _b1 + _b2 + _b3 + _b4 + _b5 + _b6 + w * 0.5362f;
                _b6 = w * 0.115926f;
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
                float w = (float)(_rng.NextDouble() * 2.0 - 1.0);
                _last = (_last + 0.035f * w) / 1.035f;
                return _last * 2.8f;
            }
        }
    }
}
