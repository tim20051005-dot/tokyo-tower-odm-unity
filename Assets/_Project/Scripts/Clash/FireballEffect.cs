using System.Collections;
using UnityEngine;

namespace Project.Clash
{
    public class FireballEffect : MonoBehaviour
    {
        private static AudioClip _boomClip;

        public static void Cast(ClashTeam casterTeam, Vector3 targetPos, float radius = 4.5f, float damage = 180f, float explosionForce = 180f)
        {
            GameObject fx = new GameObject("Fireball_Blast");
            fx.transform.position = targetPos + Vector3.up * 0.2f;
            FireballEffect comp = fx.AddComponent<FireballEffect>();
            comp.Trigger(casterTeam, targetPos, radius, damage, explosionForce);
        }

        private void Trigger(ClashTeam casterTeam, Vector3 targetPos, float radius, float damage, float explosionForce)
        {
            // Damage & Ragdoll blast all enemy units in radius
            ClashUnit[] units = FindObjectsByType<ClashUnit>(FindObjectsSortMode.None);
            for (int i = 0; i < units.Length; i++)
            {
                ClashUnit u = units[i];
                if (u == null || u.IsDead || u.team == casterTeam) continue;

                float dist = Vector3.Distance(targetPos, u.GetGroundPosition());
                if (dist <= radius)
                {
                    u.TakeDamage(damage, Vector3.zero, targetPos, explosionForce, radius * 1.4f);
                }
            }

            // Chip damage to enemy tower if inside blast radius
            ClashTower[] towers = FindObjectsByType<ClashTower>(FindObjectsSortMode.None);
            for (int i = 0; i < towers.Length; i++)
            {
                ClashTower t = towers[i];
                if (t == null || t.IsDestroyed || t.team == casterTeam) continue;

                float dist = Vector3.Distance(targetPos, t.transform.position);
                if (dist <= radius + 1.8f)
                {
                    t.TakeDamage(damage * 0.5f);
                }
            }

            // Camera shake + Hit-Stop + Procedural Fireball Boom
            if (ClashCameraShake.Instance != null)
            {
                ClashCameraShake.Instance.Shake(0.45f, 0.35f);
                ClashCameraShake.Instance.TriggerHitStop(0.05f);
            }

            if (ClashSoundEffects.Instance != null)
            {
                ClashSoundEffects.Instance.PlayFireballBlast();
            }
            else
            {
                PlayBoomSound();
            }

            StartCoroutine(ScorchMarkRoutine(targetPos, radius));
            StartCoroutine(ExplosionVisualRoutine(radius));
        }

        private IEnumerator ScorchMarkRoutine(Vector3 pos, float radius)
        {
            GameObject scorch = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            scorch.name = "FireballScorchMark";
            scorch.transform.position = new Vector3(pos.x, 0.04f, pos.z);
            scorch.transform.localScale = new Vector3(radius * 1.65f, 0.02f, radius * 1.65f);
            Destroy(scorch.GetComponent<Collider>());

            Shader unlit = Shader.Find("HDRP/Unlit") ?? Shader.Find("HDRP/Lit");
            Material mat = new Material(unlit);
            mat.SetFloat("_SurfaceType", 1f);
            mat.SetFloat("_BlendMode", 0f);
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            mat.SetColor("_UnlitColor", new Color(0.04f, 0.03f, 0.02f, 0.80f));
            scorch.GetComponent<Renderer>().material = mat;

            yield return new WaitForSeconds(3.0f);

            float fade = 1.0f;
            float elapsed = 0f;
            while (elapsed < fade)
            {
                elapsed += Time.deltaTime;
                float a = Mathf.Lerp(0.80f, 0f, elapsed / fade);
                mat.SetColor("_UnlitColor", new Color(0.04f, 0.03f, 0.02f, a));
                yield return null;
            }
            Destroy(scorch);
        }

        private IEnumerator ExplosionVisualRoutine(float radius)
        {
            GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.transform.SetParent(transform, false);
            Destroy(sphere.GetComponent<Collider>());

            Shader lit = Shader.Find("HDRP/Lit");
            Material mat = new Material(lit);
            mat.SetColor("_BaseColor", new Color(1.0f, 0.35f, 0.05f, 1f));
            mat.EnableKeyword("_EMISSIVE_COLOR_MAP");
            mat.SetColor("_EmissiveColor", new Color(1.0f, 0.38f, 0.06f) * 35f);
            sphere.GetComponent<Renderer>().material = mat;

            // Expanding orange-red shockwave ring on the ground
            GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "ShockwaveRing";
            ring.transform.SetParent(transform, false);
            ring.transform.localPosition = Vector3.zero;
            Destroy(ring.GetComponent<Collider>());
            Material ringMat = new Material(lit);
            ringMat.SetColor("_BaseColor", new Color(1.0f, 0.30f, 0.05f, 1f));
            ringMat.EnableKeyword("_EMISSIVE_COLOR_MAP");
            ringMat.SetColor("_EmissiveColor", new Color(1.0f, 0.32f, 0.05f) * 28f);
            ring.GetComponent<Renderer>().material = ringMat;

            Light flash = gameObject.AddComponent<Light>();
            flash.type = LightType.Point;
            flash.color = new Color(1.0f, 0.42f, 0.08f);
            flash.range = radius * 3.0f;
            flash.intensity = 14000f;

            float elapsed = 0f;
            float duration = 0.42f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float ease = 1f - Mathf.Pow(1f - t, 3f);
                float scale = Mathf.Lerp(0.8f, radius * 2.0f, ease);
                sphere.transform.localScale = Vector3.one * scale;
                ring.transform.localScale = new Vector3(Mathf.Lerp(1.0f, radius * 2.35f, ease), Mathf.Lerp(0.18f, 0.02f, t), Mathf.Lerp(1.0f, radius * 2.35f, ease));
                flash.intensity = Mathf.Lerp(14000f, 0f, t);
                mat.SetColor("_EmissiveColor", new Color(1.0f, 0.38f, 0.06f) * Mathf.Lerp(35f, 0f, t));
                ringMat.SetColor("_EmissiveColor", new Color(1.0f, 0.32f, 0.05f) * Mathf.Lerp(28f, 0f, t));
                yield return null;
            }

            Destroy(sphere);
            Destroy(ring);
            Destroy(flash);
            yield return new WaitForSeconds(4.2f);
            Destroy(gameObject);
        }

        private void PlayBoomSound()
        {
            if (_boomClip == null)
            {
                _boomClip = CreateProceduralBoomClip();
            }

            AudioSource src = gameObject.AddComponent<AudioSource>();
            src.spatialBlend = 0f;
            src.volume = 0.55f;
            src.PlayOneShot(_boomClip);
        }

        private static AudioClip CreateProceduralBoomClip()
        {
            int sampleRate = 22050;
            float duration = 0.55f;
            int count = Mathf.CeilToInt(sampleRate * duration);
            float[] data = new float[count];
            System.Random rng = new System.Random(42);
            float lp = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / sampleRate;
                float norm = (float)i / count;
                float env = Mathf.Pow(1f - norm, 2.0f);

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += 0.12f * (white - lp);
                float sub = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(110f, 28f, norm) * t);

                data[i] = Mathf.Clamp((sub * 0.7f + lp * 1.4f) * env, -0.95f, 0.95f);
            }

            AudioClip clip = AudioClip.Create("ProceduralFireballBoom", count, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
