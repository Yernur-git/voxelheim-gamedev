using UnityEngine;

namespace Voxelheim.Enemies
{
    /// <summary>Animator parameter and state names shared by the generated enemy Animator controllers.</summary>
    public static class EnemyAnimator
    {
        public const string SpeedParam = "Speed";
        public const string AttackTrigger = "Attack";
        public const string HitTrigger = "Hit";
        public const string DeathTrigger = "Death";

        public static readonly string[] ClipNames = { "Idle", "Walk", "Attack", "Hit", "Death" };

        public static readonly int Speed = Animator.StringToHash(SpeedParam);
        public static readonly int Attack = Animator.StringToHash(AttackTrigger);
        public static readonly int Hit = Animator.StringToHash(HitTrigger);
        public static readonly int Death = Animator.StringToHash(DeathTrigger);
    }
}
