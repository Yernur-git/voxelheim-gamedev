using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.UI.Testing
{
    /// <summary>
    /// Test stand-in for an Enemy &amp; Progression boss (<see cref="IBossTarget"/>), a plain object: register it with
    /// <see cref="CombatTargets.Register"/> and remove it again with <see cref="CombatTargets.Unregister"/>.
    /// </summary>
    public sealed class StubBossTarget : IBossTarget
    {
        public string NameKey { get; set; } = "enemy.ruins_guardian.name";
        public string DefaultName { get; set; } = "Ruins Guardian";
        public int Level { get; set; } = 10;
        public float Health { get; set; } = 1500f;
        public float MaxHealth { get; set; } = 2000f;
        public bool IsAlive => Health > 0f;
        public bool IsEngaged { get; set; } = true;
        public float LastDamagedTime { get; set; } = -1f;
        public Vector3 LabelPosition { get; set; }
        public bool IsFinalBoss { get; set; } = true;
        public int Phase { get; set; } = 1;
    }
}
