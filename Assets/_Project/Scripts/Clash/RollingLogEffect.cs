using System.Collections.Generic;
using UnityEngine;

namespace Project.Clash
{
    public class RollingLogEffect : MonoBehaviour
    {
        private ClashTeam _casterTeam;
        private Vector3 _rollDir;
        private float _rollSpeed = 13.5f;
        private float _maxDistance = 12.0f;
        private float _damage = 115f;
        private float _hitHalfWidth = 2.05f;

        private float _traveled;
        private Transform _logCylinder;
        private readonly HashSet<ClashUnit> _hitUnits = new HashSet<ClashUnit>();
        private bool _hitTower;

        private static Material _cachedWoodMat;

        public static void Cast(ClashTeam casterTeam, Vector3 startPos)
        {
            GameObject obj = new GameObject("RollingLog_Spell");
            obj.transform.position = new Vector3(startPos.x, 0.45f, startPos.z);

            RollingLogEffect comp = obj.AddComponent<RollingLogEffect>();
            comp.Init(casterTeam);
        }

        private void Init(ClashTeam casterTeam)
        {
            _casterTeam = casterTeam;
            _rollDir = casterTeam == ClashTeam.Blue ? Vector3.forward : Vector3.back;

            if (_cachedWoodMat == null)
            {
                GameObject bridgePlank = GameObject.Find("Plank_0");
                if (bridgePlank != null && bridgePlank.GetComponent<Renderer>() != null)
                {
                    _cachedWoodMat = bridgePlank.GetComponent<Renderer>().sharedMaterial;
                }
                else
                {
                    Shader lit = Shader.Find("HDRP/Lit");
                    _cachedWoodMat = new Material(lit);
                    _cachedWoodMat.SetColor("_BaseColor", new Color(0.42f, 0.25f, 0.12f, 1f));
                    _cachedWoodMat.SetFloat("_Smoothness", 0.25f);
                }
            }

            GameObject cyl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cyl.name = "LogMesh";
            cyl.transform.SetParent(transform, false);
            cyl.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            cyl.transform.localScale = new Vector3(0.82f, 1.9f, 0.82f);
            Destroy(cyl.GetComponent<Collider>());
            cyl.GetComponent<Renderer>().sharedMaterial = _cachedWoodMat;
            _logCylinder = cyl.transform;

            if (ClashSoundEffects.Instance != null)
            {
                ClashSoundEffects.Instance.PlayCardSpawn();
            }
        }

        private void Update()
        {
            float step = _rollSpeed * Time.deltaTime;
            transform.position += _rollDir * step;
            _traveled += step;

            if (_logCylinder != null)
            {
                float spinDir = _casterTeam == ClashTeam.Blue ? 1f : -1f;
                _logCylinder.Rotate(Vector3.right * (540f * spinDir * Time.deltaTime), Space.World);
            }

            CheckHits();

            if (_traveled >= _maxDistance || Mathf.Abs(transform.position.z) > 15.6f)
            {
                ShatterAndDestroy();
            }
        }

        private void CheckHits()
        {
            ClashUnit[] units = FindObjectsByType<ClashUnit>(FindObjectsSortMode.None);
            Vector3 myPos = transform.position;

            for (int i = 0; i < units.Length; i++)
            {
                ClashUnit u = units[i];
                if (u == null || u.IsDead || u.team == _casterTeam) continue;
                if (_hitUnits.Contains(u)) continue;

                Vector3 uPos = u.GetGroundPosition();
                if (Mathf.Abs(uPos.x - myPos.x) <= _hitHalfWidth && Mathf.Abs(uPos.z - myPos.z) <= 0.95f)
                {
                    _hitUnits.Add(u);
                    Vector3 launch = _rollDir * 14.5f + Vector3.up * 8.5f;
                    u.TakeDamage(_damage, launch, myPos, 110f, 3.0f);
                    if (!u.IsDead)
                    {
                        u.ApplyHitFlinch(_rollDir * 1.8f);
                    }

                    if (ClashSoundEffects.Instance != null)
                    {
                        ClashSoundEffects.Instance.PlayPunchHit(true);
                    }
                    if (ClashCameraShake.Instance != null)
                    {
                        ClashCameraShake.Instance.Shake(0.14f, 0.14f);
                    }
                }
            }

            if (!_hitTower)
            {
                ClashTower[] towers = FindObjectsByType<ClashTower>(FindObjectsSortMode.None);
                for (int i = 0; i < towers.Length; i++)
                {
                    ClashTower t = towers[i];
                    if (t == null || t.IsDestroyed || t.team == _casterTeam) continue;

                    if (Vector3.Distance(new Vector3(myPos.x, 0f, myPos.z), t.transform.position) <= 2.4f)
                    {
                        _hitTower = true;
                        t.TakeDamage(_damage * 0.5f);
                        if (ClashSoundEffects.Instance != null)
                        {
                            ClashSoundEffects.Instance.PlayPunchHit(true);
                        }
                        break;
                    }
                }
            }
        }

        private void ShatterAndDestroy()
        {
            for (int i = 0; i < 6; i++)
            {
                GameObject splinter = GameObject.CreatePrimitive(PrimitiveType.Cube);
                splinter.name = "LogSplinter";
                splinter.transform.position = transform.position + new Vector3(Random.Range(-1.4f, 1.4f), Random.Range(0.1f, 0.5f), Random.Range(-0.3f, 0.3f));
                splinter.transform.localScale = new Vector3(Random.Range(0.25f, 0.6f), 0.18f, 0.22f);
                Destroy(splinter.GetComponent<Collider>());
                splinter.GetComponent<Renderer>().sharedMaterial = _cachedWoodMat;

                Rigidbody rb = splinter.AddComponent<Rigidbody>();
                rb.AddForce((_rollDir * 4f + Vector3.up * Random.Range(3f, 6f) + Random.onUnitSphere * 2f), ForceMode.VelocityChange);
                rb.AddTorque(Random.onUnitSphere * 16f, ForceMode.VelocityChange);
                Destroy(splinter, 1.2f);
            }

            Destroy(gameObject);
        }
    }
}
