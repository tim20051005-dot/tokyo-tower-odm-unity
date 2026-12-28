using System.Collections.Generic;
using UnityEngine;

namespace Project.Clash
{
    public class ClashUnit : MonoBehaviour
    {
        public ClashTeam team;
        public float maxHp = 250f;
        public float moveSpeed = 3.2f;
        public float attackDamage = 35f;
        public float attackInterval = 1.0f;
        public float attackRange = 1.4f;
        public bool targetsTowersOnly;
        public bool isRanged;
        public float unitScale = 1.0f;

        public List<Rigidbody> ragdollBodies = new List<Rigidbody>();
        public List<Collider> ragdollColliders = new List<Collider>();
        public List<ConfigurableJoint> limbJoints = new List<ConfigurableJoint>();
        public Transform headSocket;

        public float CurrentHp { get; private set; }
        public bool IsDead { get; private set; }

        private Rigidbody _torsoRb;
        private Rigidbody _headRb;
        private Rigidbody _leftArmRb;
        private Rigidbody _rightArmRb;

        private ConfigurableJoint _legLJoint;
        private ConfigurableJoint _legRJoint;

        private Transform _hpBarRoot;
        private Transform _hpBarFill;
        private float _hpBarWidth = 1.0f;

        private float _nextAttackTime;
        private float _animTime;
        private bool _useLeftPunch;
        private ClashTower _enemyTower;

        // Hit Flash & Rage cache
        private static Material _hitFlashMat;
        private static Material _sparkMat;
        private readonly List<MeshRenderer> _bodyRenderers = new List<MeshRenderer>();
        private readonly List<Material> _originalMaterials = new List<Material>();
        private Coroutine _hitFlashCoroutine;
        private float _rageExpireTime;
        private Light _rageGlowLight;

        public bool IsRaged => Time.time < _rageExpireTime;
        // Desired torso kinematics updated in Update(), applied cleanly in FixedUpdate()
        private Vector3 _desiredTorsoPos;
        private Quaternion _desiredTorsoRot;
        private bool _isWalking;
        private float _torsoHeight;

        public void InitializeStats(
            ClashTeam unitTeam, float hp, float speed, float dmg, float interval,
            float range, bool towerOnly, bool rangedUnit, float scale,
            Rigidbody torsoRb, Rigidbody headRb, Rigidbody leftArmRb, Rigidbody rightArmRb,
            ConfigurableJoint headJoint, ConfigurableJoint armLJoint, ConfigurableJoint armRJoint,
            ConfigurableJoint legLJoint, ConfigurableJoint legRJoint,
            Transform hpRoot, Transform hpFill, float hpWidth)
        {
            team = unitTeam;
            maxHp = hp;
            CurrentHp = hp;
            moveSpeed = speed;
            attackDamage = dmg;
            attackInterval = interval;
            attackRange = range;
            targetsTowersOnly = towerOnly;
            isRanged = rangedUnit;
            unitScale = scale;

            _torsoRb = torsoRb;
            _headRb = headRb;
            _leftArmRb = leftArmRb;
            _rightArmRb = rightArmRb;
            _legLJoint = legLJoint;
            _legRJoint = legRJoint;

            _hpBarRoot = hpRoot;
            _hpBarFill = hpFill;
            _hpBarWidth = hpWidth;

            _torsoHeight = 1.12f * unitScale;
            _desiredTorsoPos = _torsoRb != null ? _torsoRb.position : transform.position + Vector3.up * _torsoHeight;
            _desiredTorsoRot = _torsoRb != null ? _torsoRb.rotation : transform.rotation;

            ConfigureAliveActiveRagdoll();
        }

        private void Start()
        {
            ResolveEnemyTower();
            CacheBodyRenderers();
        }

        private void CacheBodyRenderers()
        {
            _bodyRenderers.Clear();
            _originalMaterials.Clear();
            MeshRenderer[] all = GetComponentsInChildren<MeshRenderer>(false);
            for (int i = 0; i < all.Length; i++)
            {
                if (_hpBarRoot != null && all[i].transform.IsChildOf(_hpBarRoot)) continue;
                _bodyRenderers.Add(all[i]);
                _originalMaterials.Add(all[i].sharedMaterial);
            }
        }

        private void Update()
        {
            if (IsDead || _torsoRb == null) return;

            // Keep HP bar floating cleanly above moving torso
            if (_hpBarRoot != null)
            {
                _hpBarRoot.position = _torsoRb.position + Vector3.up * (0.98f * unitScale);
                _hpBarRoot.rotation = Quaternion.identity;
            }

            if (_rageGlowLight != null)
            {
                _rageGlowLight.enabled = IsRaged;
            }

            if (ClashGameManager.Instance != null && ClashGameManager.Instance.IsGameOver)
            {
                _isWalking = false;
                return;
            }

            if (_enemyTower == null) ResolveEnemyTower();

            Vector3 myGroundPos = GetGroundPosition();
            ClashUnit enemyUnit = targetsTowersOnly ? null : FindTargetUnit(myGroundPos);
            Vector3 destination;
            bool inAttackRange = false;

            if (enemyUnit != null)
            {
                Vector3 enemyPos = enemyUnit.GetGroundPosition();
                Vector3 toEnemy = enemyPos - myGroundPos;
                toEnemy.y = 0f;
                float dist = toEnemy.magnitude;
                float effectiveRange = attackRange + (unitScale + enemyUnit.unitScale) * 0.25f;

                if (dist <= effectiveRange)
                {
                    inAttackRange = true;
                    FaceDirection(toEnemy);
                    if (Time.time >= _nextAttackTime)
                    {
                        float effectiveInterval = IsRaged ? (attackInterval / 1.6f) : attackInterval;
                        _nextAttackTime = Time.time + effectiveInterval;
                        Vector3 hitDir = dist > 0.01f ? toEnemy / dist : (_desiredTorsoRot * Vector3.forward);

                        if (isRanged)
                        {
                            FireRangedBoltAtUnit(enemyUnit);
                        }
                        else
                        {
                            PerformPhysicalPunch(hitDir);
                            Vector3 contactPoint = (GetCenterPosition() + enemyUnit.GetCenterPosition()) * 0.5f;
                            SpawnHitSparks(contactPoint);
                            if (ClashSoundEffects.Instance != null)
                            {
                                ClashSoundEffects.Instance.PlayPunchHit(unitScale > 1.3f);
                            }
                            float rageForceMult = IsRaged ? 1.6f : 1.0f;
                            enemyUnit.TakeDamage(attackDamage, (hitDir * 9.5f + Vector3.up * 5.0f) * rageForceMult);
                            if (!enemyUnit.IsDead)
                            {
                                enemyUnit.ApplyHitFlinch(hitDir * rageForceMult);
                            }
                        }
                    }
                }
                destination = enemyPos;
            }
            else if (_enemyTower != null && !_enemyTower.IsDestroyed)
            {
                Vector3 towerPos = _enemyTower.transform.position;
                Vector3 toTower = towerPos - myGroundPos;
                toTower.y = 0f;
                float distToTower = toTower.magnitude;
                float towerAttackRadius = attackRange + 1.9f + unitScale * 0.3f;

                if (distToTower <= towerAttackRadius)
                {
                    inAttackRange = true;
                    FaceDirection(toTower);
                    if (Time.time >= _nextAttackTime)
                    {
                        float effectiveInterval = IsRaged ? (attackInterval / 1.6f) : attackInterval;
                        _nextAttackTime = Time.time + effectiveInterval;
                        Vector3 hitDir = distToTower > 0.01f ? toTower / distToTower : (_desiredTorsoRot * Vector3.forward);

                        if (isRanged)
                        {
                            FireRangedBoltAtTower(_enemyTower);
                        }
                        else
                        {
                            PerformPhysicalPunch(hitDir);
                            SpawnHitSparks(GetCenterPosition() + hitDir * (0.9f * unitScale));
                            if (ClashSoundEffects.Instance != null)
                            {
                                ClashSoundEffects.Instance.PlayPunchHit(unitScale > 1.3f);
                            }
                            if (unitScale > 1.3f && ClashCameraShake.Instance != null)
                            {
                                ClashCameraShake.Instance.Shake(0.12f, 0.12f);
                            }
                            _enemyTower.TakeDamage(attackDamage);
                        }
                    }
                    destination = towerPos;
                }
                else
                {
                    destination = ComputeBridgeWaypoint(myGroundPos, towerPos);
                }
            }
            else
            {
                _isWalking = false;
                return;
            }

            _isWalking = !inAttackRange;
            if (_isWalking)
            {
                AdvanceDesiredPosition(myGroundPos, destination);
            }

            UpdatePhysicalWalkSwing();
        }

        private void FixedUpdate()
        {
            if (IsDead || _torsoRb == null || !_torsoRb.isKinematic) return;

            // Subtle comedic waddle bob on the kinematic torso so dynamic head & limbs bounce naturally
            float bob = _isWalking ? Mathf.Abs(Mathf.Sin(_animTime)) * 0.09f * unitScale : 0f;
            Vector3 targetPos = new Vector3(_desiredTorsoPos.x, _torsoHeight + bob, _desiredTorsoPos.z);

            _torsoRb.MovePosition(targetPos);
            _torsoRb.MoveRotation(_desiredTorsoRot);
        }

        public Vector3 GetGroundPosition()
        {
            if (_torsoRb != null)
            {
                Vector3 p = _torsoRb.position;
                return new Vector3(p.x, 0f, p.z);
            }
            return new Vector3(transform.position.x, 0f, transform.position.z);
        }

        public Vector3 GetCenterPosition()
        {
            if (_torsoRb != null) return _torsoRb.position;
            return transform.position + Vector3.up * _torsoHeight;
        }

        public void ApplyHitFlinch(Vector3 hitDir)
        {
            if (IsDead) return;
            hitDir.y = 0f;
            if (hitDir.sqrMagnitude < 0.001f) hitDir = Vector3.forward;
            hitDir.Normalize();

            // Amplified slap knockback on head & arms for comedic TABS impact
            if (_headRb != null && !_headRb.isKinematic)
            {
                _headRb.AddForce(hitDir * (9.5f * unitScale) + Vector3.up * (3.4f * unitScale), ForceMode.VelocityChange);
                _headRb.AddTorque(Random.onUnitSphere * 16f, ForceMode.VelocityChange);
            }
            if (_leftArmRb != null && !_leftArmRb.isKinematic)
            {
                _leftArmRb.AddForce((hitDir + Random.onUnitSphere * 0.7f) * (7.2f * unitScale), ForceMode.VelocityChange);
            }
            if (_rightArmRb != null && !_rightArmRb.isKinematic)
            {
                _rightArmRb.AddForce((hitDir + Random.onUnitSphere * 0.7f) * (7.2f * unitScale), ForceMode.VelocityChange);
            }
        }

        public void TakeDamage(float amount, Vector3 knockbackImpulse, Vector3 explosionOrigin = default, float explosionForce = 0f, float explosionRadius = 0f)
        {
            if (IsDead) return;

            CurrentHp = Mathf.Max(0f, CurrentHp - amount);
            UpdateHealthBar();

            bool isCrit = explosionForce > 0f;
            FloatingDamageText.Spawn(GetCenterPosition() + Vector3.up * (0.95f * unitScale), amount, isCrit);
            TriggerHitFlash();

            if (CurrentHp <= 0f)
            {
                DieWithRagdoll(knockbackImpulse, explosionOrigin, explosionForce, explosionRadius);
            }
            else if (explosionForce > 0f)
            {
                // Shove surviving heavy unit away & wobble its active ragdoll limbs
                Vector3 push = GetGroundPosition() - explosionOrigin;
                push.y = 0f;
                if (push.sqrMagnitude > 0.01f)
                {
                    Vector3 pushDir = push.normalized;
                    _desiredTorsoPos += pushDir * Mathf.Clamp(1.6f / Mathf.Max(0.8f, unitScale), 0.5f, 1.8f);
                    _desiredTorsoPos.x = Mathf.Clamp(_desiredTorsoPos.x, -9.2f, 9.2f);
                    _desiredTorsoPos.z = Mathf.Clamp(_desiredTorsoPos.z, -15.0f, 15.0f);
                    ApplyHitFlinch(pushDir * 1.6f);
                }
            }
        }

        public void ApplyRage(float duration)
        {
            if (IsDead) return;
            _rageExpireTime = Mathf.Max(_rageExpireTime, Time.time + duration);

            if (_rageGlowLight == null && _torsoRb != null)
            {
                GameObject glowObj = new GameObject("RageGlow");
                glowObj.transform.SetParent(_torsoRb.transform, false);
                glowObj.transform.localPosition = Vector3.up * (0.4f * unitScale);
                _rageGlowLight = glowObj.AddComponent<Light>();
                _rageGlowLight.type = LightType.Point;
                _rageGlowLight.color = new Color(1.0f, 0.25f, 0.90f, 1f);
                _rageGlowLight.range = 3.2f * unitScale;
                _rageGlowLight.intensity = 320f;
            }
        }

        private void FireRangedBoltAtUnit(ClashUnit target)
        {
            ClashProjectile proj = SpawnRangedBolt();
            Color c = team == ClashTeam.Blue ? new Color(0.25f, 0.85f, 1.0f) : new Color(1.0f, 0.35f, 0.22f);
            proj.Initialize(target, attackDamage, c, 20f);
        }

        private void FireRangedBoltAtTower(ClashTower tower)
        {
            ClashProjectile proj = SpawnRangedBolt();
            Color c = team == ClashTeam.Blue ? new Color(0.25f, 0.85f, 1.0f) : new Color(1.0f, 0.35f, 0.22f);
            proj.InitializeTowerTarget(tower, attackDamage, c, 20f);
        }

        private ClashProjectile SpawnRangedBolt()
        {
            GameObject bolt = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bolt.name = "ArcherBolt";
            bolt.transform.position = GetCenterPosition() + Vector3.up * (0.25f * unitScale);
            bolt.transform.localScale = new Vector3(0.10f, 0.10f, 0.65f);
            Destroy(bolt.GetComponent<Collider>());

            Shader lit = Shader.Find("HDRP/Lit");
            if (lit != null) bolt.GetComponent<Renderer>().material = new Material(lit);

            return bolt.AddComponent<ClashProjectile>();
        }

        private void PerformPhysicalPunch(Vector3 forwardDir)
        {
            Rigidbody punchArm = _useLeftPunch ? _leftArmRb : _rightArmRb;
            _useLeftPunch = !_useLeftPunch;

            if (punchArm == null || punchArm.isKinematic) return;

            float rageMult = IsRaged ? 1.6f : 1.0f;
            Vector3 punchImpulse = (forwardDir.normalized * (12.5f * unitScale) + Vector3.up * (3.5f * unitScale)) * rageMult;
            punchArm.AddForce(punchImpulse, ForceMode.VelocityChange);
            punchArm.AddTorque(Vector3.Cross(Vector3.up, forwardDir) * (18f * rageMult), ForceMode.VelocityChange);
        }

        private void ConfigureAliveActiveRagdoll()
        {
            // Disable colliders while alive so units never jam on narrow bridges;
            // Torso stays kinematic while Head & Limbs are full dynamic Rigidbodies!
            for (int i = 0; i < ragdollColliders.Count; i++)
            {
                if (ragdollColliders[i] != null)
                {
                    ragdollColliders[i].enabled = false;
                }
            }

            for (int i = 0; i < ragdollBodies.Count; i++)
            {
                Rigidbody rb = ragdollBodies[i];
                if (rb == null) continue;
                rb.isKinematic = (rb == _torsoRb);
            }
        }

        private void DieWithRagdoll(Vector3 knockbackImpulse, Vector3 explosionOrigin, float explosionForce, float explosionRadius)
        {
            IsDead = true;

            if (_hpBarRoot != null)
            {
                _hpBarRoot.gameObject.SetActive(false);
            }

            // Enable all colliders (internal self-collisions remain ignored)
            for (int i = 0; i < ragdollColliders.Count; i++)
            {
                if (ragdollColliders[i] != null)
                {
                    ragdollColliders[i].enabled = true;
                }
            }

            // Soften all joint springs so the corpse goes completely limp
            for (int i = 0; i < limbJoints.Count; i++)
            {
                ConfigurableJoint j = limbJoints[i];
                if (j == null) continue;
                j.slerpDrive = new JointDrive
                {
                    positionSpring = 1.2f,
                    positionDamper = 0.4f,
                    maximumForce = 200f
                };
            }

            // Release torso to full physics and launch every limb
            for (int i = 0; i < ragdollBodies.Count; i++)
            {
                Rigidbody rb = ragdollBodies[i];
                if (rb == null) continue;

                rb.isKinematic = false;
                rb.linearDamping = 0.2f;
                rb.angularDamping = 0.5f;

                if (explosionForce > 0f)
                {
                    rb.AddExplosionForce(explosionForce, explosionOrigin, explosionRadius, 2.6f, ForceMode.Impulse);
                    rb.AddTorque(Random.onUnitSphere * 24f, ForceMode.VelocityChange);
                }
                else
                {
                    float weight = (rb == _torsoRb) ? 1.0f : 0.72f;
                    rb.AddForce(knockbackImpulse * weight, ForceMode.VelocityChange);
                    rb.AddTorque(Random.onUnitSphere * 15f, ForceMode.VelocityChange);
                }
            }

            Destroy(gameObject, 5.0f);
        }

        private ClashUnit FindTargetUnit(Vector3 myPos)
        {
            ClashUnit[] units = FindObjectsByType<ClashUnit>(FindObjectsSortMode.None);
            ClashUnit best = null;
            float bestDist = isRanged ? Mathf.Max(attackRange + 1.0f, 9.5f) : 6.2f;

            for (int i = 0; i < units.Length; i++)
            {
                ClashUnit u = units[i];
                if (u == null || u.IsDead || u.team == team) continue;

                Vector3 otherPos = u.GetGroundPosition();
                if (!isRanged)
                {
                    bool acrossRiver = (myPos.z < -1.0f && otherPos.z > 1.0f) ||
                                       (myPos.z > 1.0f && otherPos.z < -1.0f);
                    if (acrossRiver) continue;
                }

                float d = Vector3.Distance(myPos, otherPos);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = u;
                }
            }
            return best;
        }

        private Vector3 ComputeBridgeWaypoint(Vector3 myPos, Vector3 finalTarget)
        {
            bool needCrossBridge = (team == ClashTeam.Blue && myPos.z < 0.8f) ||
                                   (team == ClashTeam.Red && myPos.z > -0.8f);
            if (!needCrossBridge) return finalTarget;

            float bridgeX = myPos.x < 0f ? -5f : 5f;
            float exitZ = team == ClashTeam.Blue ? 1.4f : -1.4f;

            if ((team == ClashTeam.Blue && myPos.z < -1.4f) ||
                (team == ClashTeam.Red && myPos.z > 1.4f))
            {
                float entryZ = team == ClashTeam.Blue ? -1.2f : 1.2f;
                return new Vector3(bridgeX, 0f, entryZ);
            }

            return new Vector3(bridgeX, 0f, exitZ);
        }

        private void AdvanceDesiredPosition(Vector3 myPos, Vector3 targetPos)
        {
            Vector3 toTarget = targetPos - myPos;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude < 0.001f) return;

            Vector3 dir = toTarget.normalized;
            Vector3 separation = ComputeSoftSeparation(myPos);
            Vector3 moveDir = (dir + separation * 0.45f).normalized;

            float effectiveSpeed = IsRaged ? (moveSpeed * 1.6f) : moveSpeed;
            Vector3 next = myPos + moveDir * (effectiveSpeed * Time.deltaTime);
            next.x = Mathf.Clamp(next.x, -9.2f, 9.2f);
            next.z = Mathf.Clamp(next.z, -15.0f, 15.0f);
            _desiredTorsoPos = new Vector3(next.x, _torsoHeight, next.z);

            FaceDirection(moveDir);
        }

        private Vector3 ComputeSoftSeparation(Vector3 myPos)
        {
            ClashUnit[] units = FindObjectsByType<ClashUnit>(FindObjectsSortMode.None);
            Vector3 push = Vector3.zero;
            float minSep = 0.85f * unitScale;

            for (int i = 0; i < units.Length; i++)
            {
                ClashUnit other = units[i];
                if (other == null || other == this || other.IsDead) continue;

                Vector3 diff = myPos - other.GetGroundPosition();
                diff.y = 0f;
                float sqr = diff.sqrMagnitude;
                if (sqr > 0.0001f && sqr < minSep * minSep)
                {
                    push += diff.normalized * (1f - Mathf.Sqrt(sqr) / minSep);
                }
            }
            return push;
        }

        private void FaceDirection(Vector3 dir)
        {
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.001f) return;
            Quaternion targetRot = Quaternion.LookRotation(dir.normalized, Vector3.up);
            _desiredTorsoRot = Quaternion.Slerp(_desiredTorsoRot, targetRot, 10f * Time.deltaTime);
        }

        private void UpdatePhysicalWalkSwing()
        {
            float speedMult = IsRaged ? 1.6f : 1.0f;
            _animTime += Time.deltaTime * (_isWalking ? moveSpeed * speedMult * 3.4f : 2.5f);
            float legSwing = _isWalking ? Mathf.Sin(_animTime) * 38f : 0f;

            // Drive physical legs via ConfigurableJoint targetRotation for springy TABS stride
            if (_legLJoint != null) _legLJoint.targetRotation = Quaternion.Euler(legSwing, 0f, 0f);
            if (_legRJoint != null) _legRJoint.targetRotation = Quaternion.Euler(-legSwing, 0f, 0f);
        }

        private void UpdateHealthBar()
        {
            if (_hpBarFill == null) return;
            float ratio = Mathf.Clamp01(CurrentHp / Mathf.Max(1f, maxHp));
            Vector3 s = _hpBarFill.localScale;
            s.x = Mathf.Max(0.001f, _hpBarWidth * ratio);
            _hpBarFill.localScale = s;

            Vector3 p = _hpBarFill.localPosition;
            p.x = -(_hpBarWidth - s.x) * 0.5f;
            _hpBarFill.localPosition = p;
        }

        private void ResolveEnemyTower()
        {
            ClashTower[] towers = FindObjectsByType<ClashTower>(FindObjectsSortMode.None);
            for (int i = 0; i < towers.Length; i++)
            {
                if (towers[i] != null && towers[i].team != team)
                {
                    _enemyTower = towers[i];
                    break;
                }
            }
        }

        private void TriggerHitFlash()
        {
            if (!gameObject.activeInHierarchy || _bodyRenderers.Count == 0) return;
            if (_hitFlashCoroutine != null) StopCoroutine(_hitFlashCoroutine);
            _hitFlashCoroutine = StartCoroutine(HitFlashRoutine());
        }

        private System.Collections.IEnumerator HitFlashRoutine()
        {
            if (_hitFlashMat == null)
            {
                Shader unlit = Shader.Find("HDRP/Unlit") ?? Shader.Find("HDRP/Lit");
                _hitFlashMat = new Material(unlit);
                _hitFlashMat.SetColor("_UnlitColor", Color.white);
                _hitFlashMat.SetColor("_BaseColor", Color.white);
                _hitFlashMat.SetColor("_EmissiveColor", Color.white * 8f);
            }

            for (int i = 0; i < _bodyRenderers.Count; i++)
            {
                if (_bodyRenderers[i] != null) _bodyRenderers[i].sharedMaterial = _hitFlashMat;
            }

            yield return new WaitForSeconds(0.08f);

            for (int i = 0; i < _bodyRenderers.Count && i < _originalMaterials.Count; i++)
            {
                if (_bodyRenderers[i] != null) _bodyRenderers[i].sharedMaterial = _originalMaterials[i];
            }
            _hitFlashCoroutine = null;
        }

        private static void SpawnHitSparks(Vector3 pos)
        {
            if (_sparkMat == null)
            {
                Shader unlit = Shader.Find("HDRP/Unlit") ?? Shader.Find("HDRP/Lit");
                _sparkMat = new Material(unlit);
                _sparkMat.SetColor("_UnlitColor", new Color(1f, 0.78f, 0.22f, 1f));
                _sparkMat.SetColor("_EmissiveColor", new Color(1f, 0.65f, 0.12f) * 14f);
            }

            GameObject fx = new GameObject("HitSparks");
            fx.transform.position = pos;
            ParticleSystem ps = fx.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.duration = 0.25f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.15f, 0.32f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 6.0f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.18f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.92f, 0.35f), new Color(1f, 0.45f, 0.10f));
            main.gravityModifier = 0.8f;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 12) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.12f;

            ParticleSystemRenderer psr = fx.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = _sparkMat;

            Destroy(fx, 0.6f);
        }
    }
}
