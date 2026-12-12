using System;
using UnityEngine;

namespace Voxelheim.Core
{
    /// <summary>
    /// Stable IDs of sound cues and music moods. Any system raises a cue by ID through <see cref="SoundCues"/>; the
    /// audio system (UI &amp; Services, Audio/) decides which clip plays and at what volume.
    /// </summary>
    public static class SoundCueIds
    {
        // Hero movement (Player & Combat)
        public const string Footstep = "sfx.footstep";
        public const string Jump = "sfx.jump";
        public const string Land = "sfx.land";
        public const string Roll = "sfx.roll";

        // Combat (Player & Combat, Enemies)
        public const string SwingSword = "sfx.swing.sword";
        public const string SwingAxe = "sfx.swing.axe";
        public const string SwingStaff = "sfx.swing.staff";
        public const string HitFlesh = "sfx.hit.flesh";
        public const string HitBone = "sfx.hit.bone";
        public const string HitHeavy = "sfx.hit.heavy";
        public const string SpellCast = "sfx.spell.cast";
        public const string SpellImpact = "sfx.spell.impact";
        public const string HeroHurt = "sfx.hero.hurt";
        public const string NoMana = "sfx.nomana";

        // Progress and world
        public const string Pickup = "sfx.pickup";
        public const string Coins = "sfx.coins";
        public const string LevelUp = "sfx.levelup";
        public const string QuestUpdate = "sfx.quest.update";
        public const string QuestComplete = "sfx.quest.complete";

        // Interface (UI & Services)
        public const string UiClick = "sfx.ui.click";
        public const string UiHover = "sfx.ui.hover";
        public const string UiOpen = "sfx.ui.open";
        public const string UiClose = "sfx.ui.close";
        public const string UiError = "sfx.ui.error";
        public const string UiEquip = "sfx.ui.equip";

        // Main menu camp
        public const string CampfireLoop = "amb.campfire";
    }

    /// <summary>Music and ambience moods (see <see cref="SoundCues.SetMood"/>).</summary>
    public static class MusicMoods
    {
        public const string Menu = "music.menu";
        public const string Village = "music.village";
        public const string Overworld = "music.overworld";
        public const string Dungeon = "music.dungeon";
        public const string Boss = "music.boss";
        public const string Victory = "music.victory";
    }

    /// <summary>
    /// Fire-and-forget sound requests. Raising a cue with no audio system listening does nothing (tests, test scenes).
    /// Listeners must not throw.
    /// </summary>
    public static class SoundCues
    {
        /// <summary>Cue ID, world position (ignored when <c>positional</c> is false), positional flag.</summary>
        public static event Action<string, Vector3, bool> Played;

        /// <summary>A mood was requested explicitly (menu, victory...); null clears the override.</summary>
        public static event Action<string> MoodRequested;

        public static string RequestedMood { get; private set; }

        /// <summary>A 2D (interface) sound.</summary>
        public static void Play(string cueId)
        {
            if (!string.IsNullOrEmpty(cueId)) Played?.Invoke(cueId, Vector3.zero, false);
        }

        /// <summary>A 3D sound at a world position.</summary>
        public static void PlayAt(string cueId, Vector3 position)
        {
            if (!string.IsNullOrEmpty(cueId)) Played?.Invoke(cueId, position, true);
        }

        /// <summary>
        /// Overrides the automatic music mood (the audio system picks village/overworld/dungeon/boss by itself).
        /// Pass null to return to the automatic choice.
        /// </summary>
        public static void SetMood(string mood)
        {
            if (RequestedMood == mood) return;
            RequestedMood = mood;
            MoodRequested?.Invoke(mood);
        }

        /// <summary>For tests: forget the mood override (listeners stay subscribed).</summary>
        public static void ResetForTests() => RequestedMood = null;
    }
}
