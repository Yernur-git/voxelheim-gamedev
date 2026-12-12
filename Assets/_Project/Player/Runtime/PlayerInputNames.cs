namespace Voxelheim.Player
{
    /// <summary>Action paths in the project-wide input asset (VoxelheimControls).</summary>
    public static class PlayerInputNames
    {
        public const string Map = "Player";
        public const string Move = "Player/Move";
        public const string Look = "Player/Look";
        public const string Jump = "Player/Jump";
        public const string Sprint = "Player/Sprint";
        public const string Dodge = "Player/Dodge";
        /// <summary>Uses active combat slot 1 / 2 (keys 1 and 2, gamepad West / right shoulder, HUD buttons).</summary>
        public const string CombatSlot1 = "Player/CombatSlot1";
        public const string CombatSlot2 = "Player/CombatSlot2";
        public const string UseHealthPotion = "Player/UseHealthPotion";
        public const string UseManaPotion = "Player/UseManaPotion";
        public const string Interact = "Player/Interact";
        public const string Pause = "Player/Pause";
        public const string Inventory = "Player/Inventory";
    }
}
