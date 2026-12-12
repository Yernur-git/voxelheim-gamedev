namespace Voxelheim.Combat
{
    /// <summary>
    /// Mana regenerates only outside combat: no damage dealt or taken for <see cref="OutOfCombatDelay"/> seconds.
    /// </summary>
    public sealed class OutOfCombatRegen
    {
        public float OutOfCombatDelay { get; set; }
        public float ManaPerSecond { get; set; }

        private float _lastCombatTime = float.NegativeInfinity;

        public OutOfCombatRegen(float outOfCombatDelay, float manaPerSecond)
        {
            OutOfCombatDelay = outOfCombatDelay;
            ManaPerSecond = manaPerSecond;
        }

        public void MarkCombat(float now) => _lastCombatTime = now;

        public bool IsInCombat(float now) => now - _lastCombatTime < OutOfCombatDelay;

        /// <summary>Returns the mana restored this tick (0 in combat, when dead or when full).</summary>
        public float Tick(VitalsModel vitals, float now, float deltaTime)
        {
            if (vitals == null || !vitals.IsAlive || deltaTime <= 0f || IsInCombat(now)) return 0f;
            return vitals.RestoreMana(ManaPerSecond * deltaTime);
        }

        public void Reset() => _lastCombatTime = float.NegativeInfinity;
    }
}
