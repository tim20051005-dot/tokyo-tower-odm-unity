using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace Project.Clash
{
    public class RageZoneEffect : MonoBehaviour
    {
        private ClashTeam _casterTeam;
        private float _radius = 4.5f;
        private float _duration = 6.0f;

        public static void Cast(ClashTeam casterTeam, Vector3 centerPos, float radius = 4.5f, float duration = 6.0f)
        {
            GameObject obj = new GameObject("RageZone_Spell");
            obj.transform.position = new Vector3(centerPos.x, 0.05f, centerPos.z);

            RageZoneEffect comp = obj.AddComponent<RageZoneEffect>();
            comp.Init(casterTeam, radius, duration);
        }

        private void Init(ClashTeam casterTeam, float radius, float duration)
        {
            _casterTeam = casterTeam;
            _radius = radius;
            _duration = duration;

            if (ClashSoundEffects.Instance != null)
            {
                ClashSoundEffects.Instance.PlayCardSpawn();
            }

            StartCoroutine(RageZoneRoutine());
        }

        private IEnumerator RageZoneRoutine()
        {
            Shader unlit = Shader.Find("HDRP/Unlit") ?? Shader.Find("HDRP/Lit");

            // Glowing pink-purple spell circle on ground
            GameObject disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name = "RageCircle";
            disc.transform.SetParent(transform, false);
            disc.transform.localScale = new Vector3(_radius * 2f, 0.03f, _radius * 2f);
            Destroy(disc.GetComponent<Collider>());

            Material mat = new Material(unlit);
            mat.SetFloat("_SurfaceType", 1f);
            mat.SetFloat("_BlendMode", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
            Color basePink = new Color(0.95f, 0.22f, 0.88f, 0.42f);
            mat.SetColor("_UnlitColor", basePink);
            mat.SetColor("_EmissiveColor", new Color(0.95f, 0.22f, 0.88f) * 6f);
            disc.GetComponent<Renderer>().material = mat;

            // Subtle pink-purple light
            Light pt = gameObject.AddComponent<Light>();
            pt.type = LightType.Point;
            pt.color = new Color(1.0f, 0.28f, 0.90f, 1f);
            pt.range = _radius * 1.8f;
            pt.intensity = 1200f;

            // Rising pink sparkle particles
            GameObject psObj = new GameObject("RageSparkles");
            psObj.transform.SetParent(transform, false);
            psObj.transform.localPosition = Vector3.up * 0.1f;
            psObj.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            ParticleSystem ps = psObj.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 2.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.10f, 0.22f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.35f, 0.95f), new Color(0.75f, 0.18f, 1f));
            var em = ps.emission;
            em.rateOverTime = 26f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = _radius;
            Material sparkMat = new Material(unlit);
            sparkMat.SetColor("_UnlitColor", new Color(1f, 0.35f, 0.95f, 1f));
            sparkMat.SetColor("_EmissiveColor", new Color(1f, 0.35f, 0.95f) * 12f);
            psObj.GetComponent<ParticleSystemRenderer>().material = sparkMat;

            float elapsed = 0f;
            float nextBuffTick = 0f;
            Vector3 centerFlat = new Vector3(transform.position.x, 0f, transform.position.z);

            while (elapsed < _duration)
            {
                elapsed += Time.deltaTime;
                float pulse = 0.34f + 0.10f * Mathf.Sin(elapsed * 7f);
                float fadeOut = elapsed > (_duration - 0.8f) ? Mathf.Clamp01((_duration - elapsed) / 0.8f) : 1f;

                mat.SetColor("_UnlitColor", new Color(0.95f, 0.22f, 0.88f, pulse * fadeOut));
                pt.intensity = 1200f * fadeOut;

                if (elapsed >= nextBuffTick)
                {
                    nextBuffTick = elapsed + 0.15f;
                    ApplyRageToFriendlyUnits(centerFlat);
                }

                yield return null;
            }

            Destroy(gameObject);
        }

        private void ApplyRageToFriendlyUnits(Vector3 centerFlat)
        {
            ClashUnit[] units = FindObjectsByType<ClashUnit>(FindObjectsSortMode.None);
            for (int i = 0; i < units.Length; i++)
            {
                ClashUnit u = units[i];
                if (u == null || u.IsDead || u.team != _casterTeam) continue;

                if (Vector3.Distance(centerFlat, u.GetGroundPosition()) <= _radius)
                {
                    u.ApplyRage(0.45f);
                }
            }
        }
    }
}
