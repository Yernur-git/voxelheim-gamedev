using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Enemies
{
    /// <summary>
    /// One enemy archetype (enemy.goblin_raider, enemy.skeleton_guard, later bosses). Immutable design
    /// data: stats, reward, movement, senses, attack and the prefab. Never written at runtime.
    /// A mini-boss or boss reuses the same AI with another definition (more HP/defense, bigger ranges,
    /// slower but stronger attacks) and its own prefab.
    /// </summary>
    [CreateAssetMenu(menuName = "Voxelheim/Enemies/Enemy Definition", fileName = "enemy_")]
    public sealed class EnemyDefinition : GameDefinition
    {
        [Header("Text")]
        [SerializeField] private string nameKey;
        [SerializeField] private string descriptionKey;
        [SerializeField] private string defaultName;

        [Header("Stats (CharacterStats)")]
        [SerializeField, Min(1f)] private float maxHealth = 40f;
        [SerializeField, Min(0f)] private float physicalPower = 5f;
        [SerializeField, Min(0f)] private float magicPower;
        [SerializeField, Min(0f)] private float defense = 2f;
        [SerializeField, Min(0.1f)] private float moveSpeedMultiplier = 1f;

        [Header("Reward")]
        [SerializeField, Min(0)] private int xpReward = 25;

        [Header("Display")]
        [SerializeField, Min(1), Tooltip("Level shown in the HUD target frame (display only, no effect on stats).")]
        private int level = 1;

        [Header("Movement (m/s, multiplied by the move speed multiplier)")]
        [SerializeField, Min(0.1f)] private float patrolSpeed = 1.5f;
        [SerializeField, Min(0.1f)] private float chaseSpeed = 3.5f;
        [SerializeField, Min(0f)] private float patrolRadius = 5f;
        [SerializeField, Min(0f)] private float patrolWaitSeconds = 2f;

        [Header("Senses (m)")]
        [SerializeField, Min(0.5f)] private float detectRange = 9f;
        [SerializeField, Min(0.5f), Tooltip("Chase is given up beyond this distance to the target.")]
        private float loseRange = 14f;
        [SerializeField, Min(1f), Tooltip("Chase is given up when this far from the spawn point.")]
        private float leashRange = 20f;

        [Header("Attack")]
        [SerializeField, Min(0.3f)] private float attackRange = 1.4f;
        [SerializeField, Min(0f)] private float attackBaseDamage = 4f;
        [SerializeField] private DamageType attackDamageType = DamageType.Physical;
        [SerializeField, Min(0.1f)] private float attackCooldown = 1.2f;
        [SerializeField, Min(0f), Tooltip("Seconds from the start of the Attack clip to the moment the hit lands.")]
        private float attackHitDelay = 0.4f;

        [Header("Presentation")]
        [SerializeField] private GameObject prefab;
        [SerializeField, Min(0f), Tooltip("Seconds after death before the body returns to the pool (>= Death clip).")]
        private float despawnDelay = 2.5f;

        public override string IdCategory => StableId.Enemy;

        public string NameKey => nameKey;
        public string DescriptionKey => descriptionKey;
        public string DefaultName => defaultName;

        public CharacterStats Stats => new CharacterStats(maxHealth, 0f, physicalPower, magicPower, moveSpeedMultiplier, defense);
        public int XpReward => xpReward;
        public int Level => Mathf.Max(1, level);

        public float PatrolSpeed => patrolSpeed * moveSpeedMultiplier;
        public float ChaseSpeed => chaseSpeed * moveSpeedMultiplier;
        public float PatrolRadius => patrolRadius;
        public float PatrolWaitSeconds => patrolWaitSeconds;

        public float DetectRange => detectRange;
        public float LoseRange => Mathf.Max(loseRange, detectRange);
        public float LeashRange => leashRange;

        public float AttackRange => attackRange;
        public float AttackBaseDamage => attackBaseDamage;
        public DamageType AttackDamageType => attackDamageType;
        public float AttackCooldown => attackCooldown;
        public float AttackHitDelay => attackHitDelay;

        public GameObject Prefab => prefab;
        public float DespawnDelay => despawnDelay;

        public AI.EnemyBrainSettings CreateBrainSettings()
        {
            return new AI.EnemyBrainSettings(DetectRange, LoseRange, AttackRange, LeashRange, AttackCooldown);
        }

#if UNITY_EDITOR
        /// <summary>Editor-only setup used by the data builder.</summary>
        public void EditorSetup(string newNameKey, string newDescriptionKey, string newDefaultName,
            CharacterStats stats, int xp, float patrol, float chase, float radius, float wait,
            float detect, float lose, float leash, float range, float baseDamage, DamageType damageType,
            float cooldown, float hitDelay, GameObject newPrefab, float despawn)
        {
            nameKey = newNameKey;
            descriptionKey = newDescriptionKey;
            defaultName = newDefaultName;
            maxHealth = stats.MaxHealth;
            physicalPower = stats.PhysicalPower;
            magicPower = stats.MagicPower;
            defense = stats.Defense;
            moveSpeedMultiplier = stats.MoveSpeedMultiplier;
            xpReward = xp;
            patrolSpeed = patrol;
            chaseSpeed = chase;
            patrolRadius = radius;
            patrolWaitSeconds = wait;
            detectRange = detect;
            loseRange = lose;
            leashRange = leash;
            attackRange = range;
            attackBaseDamage = baseDamage;
            attackDamageType = damageType;
            attackCooldown = cooldown;
            attackHitDelay = hitDelay;
            prefab = newPrefab;
            despawnDelay = despawn;
        }
#endif
    }
}
