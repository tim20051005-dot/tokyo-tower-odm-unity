using UnityEngine;

namespace Project.Clash
{
    public static class ClashRagdollFactory
    {
        private static Material _blueBodyMat;
        private static Material _redBodyMat;
        private static Material _headMat;
        private static Material _eyeMat;
        private static Material _hpBgMat;
        private static Material _hpBlueMat;
        private static Material _hpRedMat;

        private static void EnsureMaterials()
        {
            Shader lit = Shader.Find("HDRP/Lit");
            Shader unlit = Shader.Find("HDRP/Unlit") ?? lit;

            if (_blueBodyMat == null)
            {
                _blueBodyMat = new Material(lit);
                _blueBodyMat.SetColor("_BaseColor", new Color(0.16f, 0.48f, 0.92f, 1f));
                _blueBodyMat.SetFloat("_Smoothness", 0.35f);
            }
            if (_redBodyMat == null)
            {
                _redBodyMat = new Material(lit);
                _redBodyMat.SetColor("_BaseColor", new Color(0.90f, 0.22f, 0.20f, 1f));
                _redBodyMat.SetFloat("_Smoothness", 0.35f);
            }
            if (_headMat == null)
            {
                _headMat = new Material(lit);
                _headMat.SetColor("_BaseColor", new Color(0.95f, 0.80f, 0.68f, 1f));
                _headMat.SetFloat("_Smoothness", 0.28f);
            }
            if (_eyeMat == null)
            {
                _eyeMat = new Material(lit);
                _eyeMat.SetColor("_BaseColor", new Color(0.06f, 0.06f, 0.08f, 1f));
                _eyeMat.SetFloat("_Smoothness", 0.8f);
            }
            if (_hpBgMat == null)
            {
                _hpBgMat = new Material(unlit);
                _hpBgMat.SetColor("_UnlitColor", new Color(0.08f, 0.08f, 0.10f, 1f));
                _hpBgMat.SetColor("_BaseColor", new Color(0.08f, 0.08f, 0.10f, 1f));
            }
            if (_hpBlueMat == null)
            {
                _hpBlueMat = new Material(unlit);
                _hpBlueMat.SetColor("_UnlitColor", new Color(0.20f, 0.80f, 1f, 1f));
                _hpBlueMat.SetColor("_BaseColor", new Color(0.20f, 0.80f, 1f, 1f));
            }
            if (_hpRedMat == null)
            {
                _hpRedMat = new Material(unlit);
                _hpRedMat.SetColor("_UnlitColor", new Color(1f, 0.25f, 0.22f, 1f));
                _hpRedMat.SetColor("_BaseColor", new Color(1f, 0.25f, 0.22f, 1f));
            }
        }

        public static ClashUnit SpawnUnit(ClashTeam team, ClashCardType cardType, Vector3 position)
        {
            EnsureMaterials();

            float scale = 1.0f;
            float hp = 250f;
            float speed = 3.2f;
            float dmg = 35f;
            float interval = 0.95f;
            float range = 1.35f;
            bool towerOnly = false;
            bool isRanged = false;
            bool hasChargeTrail = false;
            string unitLabel = "Knight";

            switch (cardType)
            {
                case ClashCardType.Giant:
                    scale = 1.8f;
                    hp = 600f;
                    speed = 1.95f;
                    dmg = 68f;
                    interval = 1.35f;
                    range = 1.6f;
                    towerOnly = true;
                    unitLabel = "Giant";
                    break;
                case ClashCardType.Knight:
                    scale = 1.0f;
                    hp = 250f;
                    speed = 3.2f;
                    dmg = 38f;
                    interval = 0.9f;
                    range = 1.35f;
                    towerOnly = false;
                    unitLabel = "Knight";
                    break;
                case ClashCardType.Swarm:
                    scale = 0.55f;
                    hp = 50f;
                    speed = 4.6f;
                    dmg = 16f;
                    interval = 0.65f;
                    range = 1.05f;
                    towerOnly = false;
                    unitLabel = "Swarm";
                    break;
                case ClashCardType.Archer:
                    scale = 0.85f;
                    hp = 115f;
                    speed = 3.0f;
                    dmg = 28f;
                    interval = 0.95f;
                    range = 9.0f;
                    towerOnly = false;
                    isRanged = true;
                    unitLabel = "Archer";
                    break;
                case ClashCardType.Charger:
                    scale = 1.15f;
                    hp = 320f;
                    speed = 5.8f;
                    dmg = 56f;
                    interval = 0.72f;
                    range = 1.5f;
                    towerOnly = true;
                    hasChargeTrail = true;
                    unitLabel = "Charger";
                    break;
            }

            Material teamMat = team == ClashTeam.Blue ? _blueBodyMat : _redBodyMat;
            Quaternion spawnRot = Quaternion.Euler(0f, team == ClashTeam.Blue ? 0f : 180f, 0f);
            Vector3 spawnBase = new Vector3(position.x, 0f, position.z);

            // Root container stays stationary so PhysX dynamic limbs never get teleported by parent transform
            GameObject root = new GameObject($"Unit_{team}_{unitLabel}");
            root.transform.position = spawnBase;
            root.transform.rotation = spawnRot;

            ClashUnit unit = root.AddComponent<ClashUnit>();
            float s = scale;
            Vector3 torsoLocalPos = new Vector3(0f, 1.12f * s, 0f);

            // 1. Kinematic Torso (drives stable movement, bridge navigation & turning)
            Rigidbody torsoRb = CreateBoxLimb(
                "Torso", root.transform, torsoLocalPos,
                new Vector3(0.46f * s, 0.56f * s, 0.28f * s), 10f * s, teamMat,
                true, unit
            );

            if (hasChargeTrail)
            {
                TrailRenderer trail = torsoRb.gameObject.AddComponent<TrailRenderer>();
                trail.time = 0.35f;
                trail.startWidth = 0.55f * s;
                trail.endWidth = 0.05f;
                Shader unlit = Shader.Find("HDRP/Unlit") ?? Shader.Find("HDRP/Lit");
                Material trailMat = new Material(unlit);
                Color tc = team == ClashTeam.Blue ? new Color(0.25f, 0.80f, 1.0f, 1f) : new Color(1.0f, 0.42f, 0.15f, 1f);
                trailMat.SetColor("_UnlitColor", tc);
                trailMat.SetColor("_EmissiveColor", tc * 10f);
                trail.material = trailMat;
            }

            // 2. Active-Ragdoll Head (sibling under root, connected to Torso via ConfigurableJoint)
            Rigidbody headRb = CreateSphereLimb(
                "Head", root.transform, torsoLocalPos + new Vector3(0f, 0.44f * s, 0f),
                0.17f * s, new Vector3(0.32f * s, 0.34f * s, 0.32f * s), 2.2f * s, _headMat,
                torsoRb, new Vector3(0f, -0.16f * s, 0f), 16f, 2.2f, 50f, unit, out ConfigurableJoint headJoint
            );

            GameObject headSocket = new GameObject("HeadSocket");
            headSocket.transform.SetParent(headRb.transform, false);
            headSocket.transform.localPosition = Vector3.zero;
            unit.headSocket = headSocket.transform;

            GameObject eyeL = CreateEye("Eye_L", headRb.transform, new Vector3(-0.07f * s, 0.03f * s, 0.14f * s), 0.055f * s);
            GameObject eyeR = CreateEye("Eye_R", headRb.transform, new Vector3( 0.07f * s, 0.03f * s, 0.14f * s), 0.055f * s);

            // Apply custom 3D head prefab if configured in ClashHeadSkinManager
            if (ClashHeadSkinManager.Instance != null)
            {
                HeadSlotConfig headConfig = ClashHeadSkinManager.Instance.GetUnitHeadConfig(team, cardType);
                if (headConfig != null && headConfig.headPrefab != null)
                {
                    ClashHeadSkinManager.AttachCustomHead(headSocket.transform, headConfig, s);

                    // Hide default placeholder head mesh & eyes while preserving Rigidbody, Collider & ConfigurableJoint
                    Transform defaultMesh = headRb.transform.Find("Mesh");
                    if (defaultMesh != null)
                    {
                        MeshRenderer mr = defaultMesh.GetComponent<MeshRenderer>();
                        if (mr != null) mr.enabled = false;
                    }
                    if (eyeL != null) eyeL.SetActive(false);
                    if (eyeR != null) eyeR.SetActive(false);
                }
            }

            // 3. Active-Ragdoll Arms
            Rigidbody armLRb = CreateCapsuleLimb(
                "Arm_L", root.transform, torsoLocalPos + new Vector3(-0.33f * s, 0.04f * s, 0f),
                0.50f * s, 0.075f * s, new Vector3(0.14f * s, 0.25f * s, 0.14f * s), 1.8f * s, teamMat,
                torsoRb, new Vector3(0f, 0.22f * s, 0f), 14f, 2.0f, 65f, unit, out ConfigurableJoint armLJoint
            );
            Rigidbody armRRb = CreateCapsuleLimb(
                "Arm_R", root.transform, torsoLocalPos + new Vector3( 0.33f * s, 0.04f * s, 0f),
                0.50f * s, 0.075f * s, new Vector3(0.14f * s, 0.25f * s, 0.14f * s), 1.8f * s, teamMat,
                torsoRb, new Vector3(0f, 0.22f * s, 0f), 14f, 2.0f, 65f, unit, out ConfigurableJoint armRJoint
            );

            // 4. Active-Ragdoll Legs
            Rigidbody legLRb = CreateCapsuleLimb(
                "Leg_L", root.transform, torsoLocalPos + new Vector3(-0.13f * s, -0.58f * s, 0f),
                0.62f * s, 0.085f * s, new Vector3(0.16f * s, 0.31f * s, 0.16f * s), 2.6f * s, teamMat,
                torsoRb, new Vector3(0f, 0.30f * s, 0f), 22f, 2.8f, 50f, unit, out ConfigurableJoint legLJoint
            );
            Rigidbody legRRb = CreateCapsuleLimb(
                "Leg_R", root.transform, torsoLocalPos + new Vector3( 0.13f * s, -0.58f * s, 0f),
                0.62f * s, 0.085f * s, new Vector3(0.16f * s, 0.31f * s, 0.16f * s), 2.6f * s, teamMat,
                torsoRb, new Vector3(0f, 0.30f * s, 0f), 22f, 2.8f, 50f, unit, out ConfigurableJoint legRJoint
            );

            // Ignore all internal self-collisions between limbs of the same unit
            for (int i = 0; i < unit.ragdollColliders.Count; i++)
            {
                for (int j = i + 1; j < unit.ragdollColliders.Count; j++)
                {
                    if (unit.ragdollColliders[i] != null && unit.ragdollColliders[j] != null)
                    {
                        Physics.IgnoreCollision(unit.ragdollColliders[i], unit.ragdollColliders[j], true);
                    }
                }
            }

            // Floating mini health bar (follows torso smoothly in ClashUnit.Update)
            float barWidth = 0.85f * Mathf.Clamp(s, 0.75f, 1.5f);
            GameObject hpRoot = new GameObject("UnitHPBar");
            hpRoot.transform.SetParent(root.transform, false);
            hpRoot.transform.localPosition = new Vector3(0f, 2.08f * s, 0f);

            GameObject bg = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bg.transform.SetParent(hpRoot.transform, false);
            bg.transform.localScale = new Vector3(barWidth + 0.08f, 0.14f, 0.04f);
            Object.Destroy(bg.GetComponent<Collider>());
            bg.GetComponent<Renderer>().sharedMaterial = _hpBgMat;

            GameObject fill = GameObject.CreatePrimitive(PrimitiveType.Cube);
            fill.transform.SetParent(hpRoot.transform, false);
            fill.transform.localPosition = new Vector3(0f, 0f, -0.03f);
            fill.transform.localScale = new Vector3(barWidth, 0.10f, 0.04f);
            Object.Destroy(fill.GetComponent<Collider>());
            fill.GetComponent<Renderer>().sharedMaterial = team == ClashTeam.Blue ? _hpBlueMat : _hpRedMat;

            unit.InitializeStats(
                team, hp, speed, dmg, interval, range, towerOnly, isRanged, scale,
                torsoRb, headRb, armLRb, armRRb,
                headJoint, armLJoint, armRJoint, legLJoint, legRJoint,
                hpRoot.transform, fill.transform, barWidth
            );

            return unit;
        }

        private static GameObject CreateEye(string name, Transform parent, Vector3 localPos, float size)
        {
            GameObject eye = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            eye.name = name;
            eye.transform.SetParent(parent, false);
            eye.transform.localPosition = localPos;
            eye.transform.localScale = Vector3.one * size;
            Object.Destroy(eye.GetComponent<Collider>());
            eye.GetComponent<Renderer>().sharedMaterial = _eyeMat;
            return eye;
        }

        private static Rigidbody CreateBoxLimb(
            string name, Transform parent, Vector3 localPos, Vector3 size, float mass,
            Material mat, bool isKinematic, ClashUnit unit)
        {
            GameObject limb = new GameObject(name);
            limb.transform.SetParent(parent, false);
            limb.transform.localPosition = localPos;
            limb.transform.localRotation = Quaternion.identity;

            BoxCollider col = limb.AddComponent<BoxCollider>();
            col.size = size;
            Rigidbody rb = SetupRb(limb, mass, isKinematic);

            GameObject mesh = GameObject.CreatePrimitive(PrimitiveType.Cube);
            mesh.name = "Mesh";
            mesh.transform.SetParent(limb.transform, false);
            mesh.transform.localScale = size;
            Object.Destroy(mesh.GetComponent<Collider>());
            mesh.GetComponent<Renderer>().sharedMaterial = mat;

            unit.ragdollBodies.Add(rb);
            unit.ragdollColliders.Add(col);
            return rb;
        }

        private static Rigidbody CreateSphereLimb(
            string name, Transform parent, Vector3 localPos, float radius, Vector3 visualScale, float mass,
            Material mat, Rigidbody connected, Vector3 anchor,
            float springFactor, float damperFactor, float angularLimit,
            ClashUnit unit, out ConfigurableJoint joint)
        {
            GameObject limb = new GameObject(name);
            limb.transform.SetParent(parent, false);
            limb.transform.localPosition = localPos;
            limb.transform.localRotation = Quaternion.identity;

            SphereCollider col = limb.AddComponent<SphereCollider>();
            col.radius = radius;
            Rigidbody rb = SetupRb(limb, mass, false);

            GameObject mesh = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            mesh.name = "Mesh";
            mesh.transform.SetParent(limb.transform, false);
            mesh.transform.localScale = visualScale;
            Object.Destroy(mesh.GetComponent<Collider>());
            mesh.GetComponent<Renderer>().sharedMaterial = mat;

            joint = SetupConfigurableJoint(limb, connected, anchor, mass * springFactor, mass * damperFactor, angularLimit);
            unit.limbJoints.Add(joint);
            unit.ragdollBodies.Add(rb);
            unit.ragdollColliders.Add(col);
            return rb;
        }

        private static Rigidbody CreateCapsuleLimb(
            string name, Transform parent, Vector3 localPos, float height, float radius, Vector3 visualScale, float mass,
            Material mat, Rigidbody connected, Vector3 anchor,
            float springFactor, float damperFactor, float angularLimit,
            ClashUnit unit, out ConfigurableJoint joint)
        {
            GameObject limb = new GameObject(name);
            limb.transform.SetParent(parent, false);
            limb.transform.localPosition = localPos;
            limb.transform.localRotation = Quaternion.identity;

            CapsuleCollider col = limb.AddComponent<CapsuleCollider>();
            col.height = height;
            col.radius = radius;
            col.direction = 1;
            Rigidbody rb = SetupRb(limb, mass, false);

            GameObject mesh = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            mesh.name = "Mesh";
            mesh.transform.SetParent(limb.transform, false);
            mesh.transform.localScale = visualScale;
            Object.Destroy(mesh.GetComponent<Collider>());
            mesh.GetComponent<Renderer>().sharedMaterial = mat;

            joint = SetupConfigurableJoint(limb, connected, anchor, mass * springFactor, mass * damperFactor, angularLimit);
            unit.limbJoints.Add(joint);
            unit.ragdollBodies.Add(rb);
            unit.ragdollColliders.Add(col);
            return rb;
        }

        private static Rigidbody SetupRb(GameObject obj, float mass, bool isKinematic)
        {
            Rigidbody rb = obj.AddComponent<Rigidbody>();
            rb.mass = mass;
            rb.linearDamping = 0.6f;
            rb.angularDamping = 1.5f;
            rb.isKinematic = isKinematic;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            return rb;
        }

        private static ConfigurableJoint SetupConfigurableJoint(
            GameObject obj, Rigidbody connected, Vector3 anchor,
            float spring, float damper, float limitDeg)
        {
            ConfigurableJoint j = obj.AddComponent<ConfigurableJoint>();
            j.connectedBody = connected;
            j.anchor = anchor;
            j.autoConfigureConnectedAnchor = true;

            j.xMotion = ConfigurableJointMotion.Locked;
            j.yMotion = ConfigurableJointMotion.Locked;
            j.zMotion = ConfigurableJointMotion.Locked;

            j.angularXMotion = ConfigurableJointMotion.Limited;
            j.angularYMotion = ConfigurableJointMotion.Limited;
            j.angularZMotion = ConfigurableJointMotion.Limited;

            j.lowAngularXLimit = new SoftJointLimit { limit = -limitDeg };
            j.highAngularXLimit = new SoftJointLimit { limit = limitDeg };
            j.angularYLimit = new SoftJointLimit { limit = limitDeg * 0.7f };
            j.angularZLimit = new SoftJointLimit { limit = limitDeg * 0.85f };

            j.rotationDriveMode = RotationDriveMode.Slerp;
            j.slerpDrive = new JointDrive
            {
                positionSpring = spring,
                positionDamper = damper,
                maximumForce = 1000f * Mathf.Max(1f, spring * 0.05f)
            };

            j.enableCollision = false;
            j.projectionMode = JointProjectionMode.PositionAndRotation;
            j.projectionDistance = 0.05f;
            j.projectionAngle = 15f;

            return j;
        }
    }
}
