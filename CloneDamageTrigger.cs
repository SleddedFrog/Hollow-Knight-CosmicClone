using System;
using System.Collections.Generic;
using UnityEngine;
using GlobalEnums;

namespace CosmicClone
{
    public sealed class CloneDamageTrigger : MonoBehaviour
    {
        private Collider2D _collider;
        private int _damage = 1;
        private bool _singleHitPerSwing;
        private bool _hasHitPlayerThisSwing;
        private bool _damageEnemies;
        private AttackTypes _attackType = AttackTypes.Nail;
        private readonly HashSet<HealthManager> _hitEnemiesThisAttack = new HashSet<HealthManager>();

        public void Initialize(Collider2D collider) { _collider = collider; }
        public void SetDamage(int amount) { _damage = amount; }
        public void BeginSwing()
        {
            _singleHitPerSwing = true;
            _hasHitPlayerThisSwing = false;
            _hitEnemiesThisAttack.Clear();
        }
        public void EnableEnemyDamage(AttackTypes attackType) { _damageEnemies = true; _attackType = attackType; }

        private void OnTriggerEnter2D(Collider2D other) { TryDamage(other); TryDamageEnemy(other); }
        private void OnTriggerStay2D(Collider2D other) { TryDamage(other); TryDamageEnemy(other); }

        private void TryDamage(Collider2D other)
        {
            var hero = HeroController.instance;
            if (hero == null || !gameObject.activeInHierarchy || other == null || other.gameObject != hero.gameObject) return;
            if (_singleHitPerSwing && _hasHitPlayerThisSwing) return;
            if (hero.cState.invulnerable || hero.parryInvulnTimer > 0f) return;
            hero.TakeDamage(gameObject, CollisionSide.other, _damage, 1);
            if (_singleHitPerSwing) _hasHitPlayerThisSwing = true;
        }

        private void TryDamageEnemy(Collider2D other)
        {
            if (!_damageEnemies || other == null) return;
            var health = other.GetComponentInParent<HealthManager>();
            if (health == null || !_hitEnemiesThisAttack.Add(health)) return;
            CloneEnemyCombat.Apply(gameObject, health, _damage, _attackType);
        }
    }

    internal static class CloneEnemyCombat
    {
        internal static AudioClip ImpactClip;

        internal static void Apply(GameObject source, HealthManager health, int cloneDamage, AttackTypes attackType)
        {
            if (health == null || PlayerData.instance == null) return;
            int damage = Math.Max(1, PlayerData.instance.nailDamage * Math.Max(1, cloneDamage));
            Vector2 direction = (Vector2)(health.transform.position - source.transform.position);
            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
            var hit = new HitInstance
            {
                Source = source,
                AttackType = attackType,
                DamageDealt = damage,
                Direction = angle,
                Multiplier = 1f
            };
            HitTaker.Hit(health.gameObject, hit);
            if (ImpactClip != null) AudioSource.PlayClipAtPoint(ImpactClip, health.transform.position, 0.65f);
        }
    }
}
