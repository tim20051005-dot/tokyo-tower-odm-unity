using UnityEngine;

namespace Project.Clash
{
    public class ClashProjectile : MonoBehaviour
    {
        private ClashUnit _targetUnit;
        private ClashTower _targetTower;
        private float _damage;
        private float _speed = 18f;
        private Vector3 _lastTargetPos;

        public void Initialize(ClashUnit target, float damage, Color color, float speed = 18f)
        {
            _targetUnit = target;
            _targetTower = null;
            _damage = damage;
            _speed = speed;
            if (target != null)
            {
                _lastTargetPos = target.GetCenterPosition();
            }
            ApplyColor(color);
        }

        public void InitializeTowerTarget(ClashTower tower, float damage, Color color, float speed = 18f)
        {
            _targetUnit = null;
            _targetTower = tower;
            _damage = damage;
            _speed = speed;
            if (tower != null)
            {
                _lastTargetPos = tower.transform.position + Vector3.up * 2.2f;
            }
            ApplyColor(color);
        }

        private void ApplyColor(Color color)
        {
            Renderer r = GetComponent<Renderer>();
            if (r != null && r.material != null)
            {
                r.material.SetColor("_BaseColor", color);
                r.material.EnableKeyword("_EMISSIVE_COLOR_MAP");
                r.material.SetColor("_EmissiveColor", color * 14f);
            }
        }

        private void Update()
        {
            if (_targetUnit != null && !_targetUnit.IsDead)
            {
                _lastTargetPos = _targetUnit.GetCenterPosition();
            }
            else if (_targetTower != null && !_targetTower.IsDestroyed)
            {
                _lastTargetPos = _targetTower.transform.position + Vector3.up * 2.2f;
            }

            Vector3 toTarget = _lastTargetPos - transform.position;
            float dist = toTarget.magnitude;
            float step = _speed * Time.deltaTime;

            if (dist <= step + 0.18f)
            {
                Vector3 dir = dist > 0.01f ? toTarget / dist : transform.forward;
                if (_targetUnit != null && !_targetUnit.IsDead)
                {
                    _targetUnit.TakeDamage(_damage, dir * 8f + Vector3.up * 4.5f);
                    if (!_targetUnit.IsDead)
                    {
                        _targetUnit.ApplyHitFlinch(dir);
                    }
                }
                else if (_targetTower != null && !_targetTower.IsDestroyed)
                {
                    _targetTower.TakeDamage(_damage);
                }
                Destroy(gameObject);
                return;
            }

            Vector3 moveDir = toTarget / dist;
            transform.position += moveDir * step;
            transform.rotation = Quaternion.LookRotation(moveDir, Vector3.up);
        }
    }
}
