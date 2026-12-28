using System.Collections;
using UnityEngine;

namespace Project.Clash
{
    public class ClashTower : MonoBehaviour
    {
        [Header("Tower Settings")]
        public ClashTeam team = ClashTeam.Blue;
        public float maxHp = 1500f;
        public float attackRange = 8.0f;
        public float attackDamage = 45f;
        public float attackInterval = 0.85f;
        public Transform firePoint;
        public Transform kingHeadSocket;

        public float CurrentHp { get; private set; }
        public bool IsDestroyed { get; private set; }

        private float _nextAttackTime;
        private Transform _hpBarFill;
        private float _hpBarFullWidth = 2.6f;
        private GameObject _spawnedKingHead;
        private bool _smokeStarted;

        private void Awake()
        {
            CurrentHp = maxHp;
            if (firePoint == null)
            {
                GameObject fp = new GameObject("FirePoint");
                fp.transform.SetParent(transform, false);
                fp.transform.localPosition = new Vector3(0f, 4.2f, 0f);
                firePoint = fp.transform;
            }
            if (kingHeadSocket == null)
            {
                Transform existingSocket = transform.Find("KingHeadSocket");
                if (existingSocket != null)
                {
                    kingHeadSocket = existingSocket;
                }
                else
                {
                    GameObject sock = new GameObject("KingHeadSocket");
                    sock.transform.SetParent(transform, false);
                    sock.transform.localPosition = new Vector3(0f, 4.75f, 0f);
                    sock.transform.localRotation = Quaternion.Euler(0f, team == ClashTeam.Blue ? 0f : 180f, 0f);
                    kingHeadSocket = sock.transform;
                }
            }
            BuildWorldHealthBar();
        }

        private void Start()
        {
            SpawnKingHeadIfConfigured();
        }

        private void SpawnKingHeadIfConfigured()
        {
            if (kingHeadSocket == null || ClashHeadSkinManager.Instance == null) return;
            HeadSlotConfig config = ClashHeadSkinManager.Instance.GetTowerKingHeadConfig(team);
            if (config != null && config.headPrefab != null)
            {
                _spawnedKingHead = ClashHeadSkinManager.AttachCustomHead(kingHeadSocket, config, 1.0f);
            }
        }

        private void Update()
        {
            if (IsDestroyed) return;
            if (ClashGameManager.Instance != null && ClashGameManager.Instance.IsGameOver) return;

            if (Time.time >= _nextAttackTime)
            {
                ClashUnit target = FindNearestEnemyUnit();
                if (target != null)
                {
                    FireAt(target);
                    _nextAttackTime = Time.time + attackInterval;
                }
            }
        }

        public void TakeDamage(float amount)
        {
            if (IsDestroyed) return;

            CurrentHp = Mathf.Max(0f, CurrentHp - amount);
            UpdateHealthBar();
            FloatingDamageText.Spawn(transform.position + Vector3.up * 4.5f, amount, amount >= 80f);

            if (!_smokeStarted && CurrentHp > 0f && CurrentHp < maxHp * 0.5f)
            {
                _smokeStarted = true;
                SpawnLowHpSmokeAndSparks();
            }

            if (CurrentHp <= 0f)
            {
                IsDestroyed = true;
                if (ClashCameraShake.Instance != null)
                {
                    ClashCameraShake.Instance.Shake(0.65f, 0.6f);
                }
                if (ClashSoundEffects.Instance != null)
                {
                    ClashSoundEffects.Instance.PlayTowerCollapse();
                }
                SpawnCollapseDebrisAndFire();
                LaunchKingHeadRagdoll();
                StartCoroutine(TowerCollapseRoutine());
                if (ClashGameManager.Instance != null)
                {
                    ClashGameManager.Instance.OnTowerDestroyed(team);
                }
            }
        }

        private void SpawnLowHpSmokeAndSparks()
        {
            Shader unlit = Shader.Find("HDRP/Unlit") ?? Shader.Find("HDRP/Lit");

            // Dark Smoke
            GameObject smokeObj = new GameObject("TowerLowHpSmoke");
            smokeObj.transform.SetParent(transform, false);
            smokeObj.transform.localPosition = new Vector3(0f, 3.8f, 0f);
            smokeObj.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            ParticleSystem smoke = smokeObj.AddComponent<ParticleSystem>();
            var smMain = smoke.main;
            smMain.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.4f);
            smMain.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 2.4f);
            smMain.startSize = new ParticleSystem.MinMaxCurve(0.65f, 1.35f);
            smMain.startColor = new Color(0.10f, 0.10f, 0.11f, 0.72f);
            var smEm = smoke.emission;
            smEm.rateOverTime = 14f;
            var smShape = smoke.shape;
            smShape.shapeType = ParticleSystemShapeType.Cone;
            smShape.radius = 0.85f;
            smShape.angle = 22f;
            Material smokeMat = new Material(unlit);
            smokeMat.SetColor("_UnlitColor", new Color(0.10f, 0.10f, 0.11f, 1f));
            smokeObj.GetComponent<ParticleSystemRenderer>().material = smokeMat;

            // Rising Sparks
            GameObject sparkObj = new GameObject("TowerLowHpSparks");
            sparkObj.transform.SetParent(transform, false);
            sparkObj.transform.localPosition = new Vector3(0f, 3.6f, 0f);
            sparkObj.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            ParticleSystem sparks = sparkObj.AddComponent<ParticleSystem>();
            var spMain = sparks.main;
            spMain.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.2f);
            spMain.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 4.5f);
            spMain.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
            spMain.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.78f, 0.2f), new Color(1f, 0.25f, 0.05f));
            var spEm = sparks.emission;
            spEm.rateOverTime = 18f;
            var spShape = sparks.shape;
            spShape.shapeType = ParticleSystemShapeType.Cone;
            spShape.radius = 0.9f;
            spShape.angle = 30f;
            Material sparkMat = new Material(unlit);
            sparkMat.SetColor("_UnlitColor", new Color(1f, 0.58f, 0.12f, 1f));
            sparkMat.SetColor("_EmissiveColor", new Color(1f, 0.50f, 0.08f) * 16f);
            sparkObj.GetComponent<ParticleSystemRenderer>().material = sparkMat;
        }

        private void SpawnCollapseDebrisAndFire()
        {
            Shader lit = Shader.Find("HDRP/Lit");
            Shader unlit = Shader.Find("HDRP/Unlit") ?? lit;

            Material stoneMat = new Material(lit);
            stoneMat.SetColor("_BaseColor", new Color(0.36f, 0.35f, 0.33f, 1f));

            // 10 physical bouncing stone chunks
            for (int i = 0; i < 10; i++)
            {
                GameObject chunk = GameObject.CreatePrimitive(PrimitiveType.Cube);
                chunk.name = "TowerDebris";
                chunk.transform.position = transform.position + new Vector3(Random.Range(-1.2f, 1.2f), Random.Range(1.2f, 3.8f), Random.Range(-1.2f, 1.2f));
                chunk.transform.localScale = Vector3.one * Random.Range(0.38f, 0.82f);
                chunk.GetComponent<Renderer>().sharedMaterial = stoneMat;

                Rigidbody rb = chunk.AddComponent<Rigidbody>();
                rb.mass = 2.5f;
                Vector3 dir = (chunk.transform.position - transform.position).normalized + Vector3.up * Random.Range(0.8f, 1.8f);
                rb.AddForce(dir.normalized * Random.Range(7f, 14f), ForceMode.VelocityChange);
                rb.AddTorque(Random.onUnitSphere * 18f, ForceMode.VelocityChange);
                Destroy(chunk, 4.5f);
            }

            // Fiery explosion burst
            GameObject fireObj = new GameObject("TowerCollapseFire");
            fireObj.transform.position = transform.position + Vector3.up * 2.5f;
            ParticleSystem ps = fireObj.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.duration = 0.6f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(4f, 10f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.85f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.72f, 0.16f), new Color(0.95f, 0.22f, 0.04f));
            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 36) });
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 1.4f;
            Material fireMat = new Material(unlit);
            fireMat.SetColor("_UnlitColor", new Color(1f, 0.45f, 0.08f, 1f));
            fireMat.SetColor("_EmissiveColor", new Color(1f, 0.42f, 0.06f) * 20f);
            fireObj.GetComponent<ParticleSystemRenderer>().material = fireMat;
            Destroy(fireObj, 2.0f);
        }

        private void LaunchKingHeadRagdoll()
        {
            if (_spawnedKingHead == null) return;

            _spawnedKingHead.transform.SetParent(null, true);
            SphereCollider col = _spawnedKingHead.AddComponent<SphereCollider>();
            col.radius = 0.45f;

            Rigidbody rb = _spawnedKingHead.AddComponent<Rigidbody>();
            rb.mass = 3.0f;
            rb.linearDamping = 0.15f;
            rb.angularDamping = 0.4f;

            Vector3 launchDir = new Vector3(Random.Range(-0.8f, 0.8f), 1.6f, team == ClashTeam.Blue ? -0.6f : 0.6f).normalized;
            rb.AddForce(launchDir * 16f, ForceMode.VelocityChange);
            rb.AddTorque(Random.onUnitSphere * 24f, ForceMode.VelocityChange);
        }

        private ClashUnit FindNearestEnemyUnit()
        {
            ClashUnit[] units = FindObjectsByType<ClashUnit>(FindObjectsSortMode.None);
            ClashUnit best = null;
            float bestDist = attackRange;

            for (int i = 0; i < units.Length; i++)
            {
                ClashUnit u = units[i];
                if (u == null || u.IsDead || u.team == team) continue;

                float d = Vector3.Distance(transform.position, u.GetGroundPosition());
                if (d <= bestDist)
                {
                    bestDist = d;
                    best = u;
                }
            }
            return best;
        }

        private void FireAt(ClashUnit target)
        {
            GameObject orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            orb.name = "TowerOrb";
            orb.transform.position = firePoint.position;
            orb.transform.localScale = Vector3.one * 0.42f;
            Destroy(orb.GetComponent<Collider>());

            Shader hdrpLit = Shader.Find("HDRP/Lit");
            if (hdrpLit != null)
            {
                orb.GetComponent<Renderer>().material = new Material(hdrpLit);
            }

            Color c = team == ClashTeam.Blue ? new Color(0.2f, 0.7f, 1f) : new Color(1f, 0.25f, 0.2f);
            ClashProjectile proj = orb.AddComponent<ClashProjectile>();
            proj.Initialize(target, attackDamage, c);
        }

        private void BuildWorldHealthBar()
        {
            GameObject barRoot = new GameObject("TowerHPBar");
            barRoot.transform.SetParent(transform, false);
            barRoot.transform.localPosition = new Vector3(0f, 5.4f, 0f);

            Shader unlit = Shader.Find("HDRP/Unlit");
            if (unlit == null) unlit = Shader.Find("HDRP/Lit");

            GameObject bg = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bg.name = "HP_BG";
            bg.transform.SetParent(barRoot.transform, false);
            bg.transform.localScale = new Vector3(_hpBarFullWidth + 0.14f, 0.34f, 0.08f);
            Destroy(bg.GetComponent<Collider>());
            Material bgMat = new Material(unlit);
            bgMat.SetColor("_UnlitColor", new Color(0.08f, 0.08f, 0.10f, 1f));
            bgMat.SetColor("_BaseColor", new Color(0.08f, 0.08f, 0.10f, 1f));
            bg.GetComponent<Renderer>().material = bgMat;

            GameObject fill = GameObject.CreatePrimitive(PrimitiveType.Cube);
            fill.name = "HP_Fill";
            fill.transform.SetParent(barRoot.transform, false);
            fill.transform.localPosition = new Vector3(0f, 0f, -0.05f);
            fill.transform.localScale = new Vector3(_hpBarFullWidth, 0.24f, 0.08f);
            Destroy(fill.GetComponent<Collider>());
            Material fillMat = new Material(unlit);
            Color barColor = team == ClashTeam.Blue ? new Color(0.18f, 0.72f, 1f, 1f) : new Color(0.95f, 0.22f, 0.20f, 1f);
            fillMat.SetColor("_UnlitColor", barColor);
            fillMat.SetColor("_BaseColor", barColor);
            fill.GetComponent<Renderer>().material = fillMat;

            _hpBarFill = fill.transform;
        }

        private void UpdateHealthBar()
        {
            if (_hpBarFill == null) return;
            float ratio = Mathf.Clamp01(CurrentHp / Mathf.Max(1f, maxHp));
            Vector3 s = _hpBarFill.localScale;
            s.x = Mathf.Max(0.001f, _hpBarFullWidth * ratio);
            _hpBarFill.localScale = s;

            Vector3 p = _hpBarFill.localPosition;
            p.x = -(_hpBarFullWidth - s.x) * 0.5f;
            _hpBarFill.localPosition = p;
        }

        private IEnumerator TowerCollapseRoutine()
        {
            Vector3 startPos = transform.position;
            Quaternion startRot = transform.rotation;
            Quaternion endRot = startRot * Quaternion.Euler(team == ClashTeam.Blue ? -75f : 75f, 15f, 12f);

            float elapsed = 0f;
            while (elapsed < 0.75f)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / 0.75f);
                transform.position = startPos + Vector3.down * (t * 2.2f);
                transform.rotation = Quaternion.Slerp(startRot, endRot, t * t);
                yield return null;
            }
        }
    }
}
