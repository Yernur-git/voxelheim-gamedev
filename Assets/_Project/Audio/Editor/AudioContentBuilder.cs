using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Voxelheim.Core;

namespace Voxelheim.Audio.EditorTools
{
    /// <summary>
    /// Builds the audio data assets from the generated clips (Tools/Audio/*.py → Assets/_Project/Audio/Music, Ambience,
    /// SFX) and the Art Direction combat clips: <c>Audio/Data/MusicLibrary.asset</c> (music per mood, ambience per place)
    /// and <c>Audio/Data/SoundCueLibrary.asset</c> (every <see cref="SoundCueIds"/> cue). Re-applies the import rules.
    /// Menu: Voxelheim/Audio/Build Audio Libraries. Part of GameContentBuild (step "Voxelheim.Audio.EditorTools.
    /// AudioContentBuilder.BuildAll"). Fails when a referenced clip is missing.
    /// </summary>
    public static class AudioContentBuilder
    {
        public const string DataFolder = "Assets/_Project/Audio/Data";
        public const string MusicLibraryPath = DataFolder + "/MusicLibrary.asset";
        public const string CueLibraryPath = DataFolder + "/SoundCueLibrary.asset";
        private const string Music = "Assets/_Project/Audio/Music/";
        private const string Amb = "Assets/_Project/Audio/Ambience/";
        private const string Sfx = "Assets/_Project/Audio/SFX/";
        private const string ArtSfx = "Assets/_Project/ArtDirection/Audio/SFX/";

        private sealed class CueSpec
        {
            public string Id;
            public string[] Clips;
            public string[] Dungeon = Array.Empty<string>();
            public float Volume = 0.7f;
            public float Pitch = 0.05f;
            public float VolumeJitter = 0.08f;
            public float Cooldown;
            public int MaxVoices = 3;
            public int Priority;
            public float Spatial = 0.85f;
            public float MinDistance = 3f;
            public float MaxDistance = 40f;
            public bool Loop;
            public string StopWhenMoodNot;
        }

        private static string[] S(params string[] names) => names.Select(n => Sfx + n + ".wav").ToArray();
        private static string A(string name) => ArtSfx + name + ".wav";

        private static List<CueSpec> CueSpecs() => new List<CueSpec>
        {
            // Hero movement (raised by Player & Combat with PlayAt at the hero).
            new CueSpec { Id = SoundCueIds.Footstep, Clips = S("SFX_Footstep_Dirt_01", "SFX_Footstep_Dirt_02", "SFX_Footstep_Dirt_03", "SFX_Footstep_Dirt_04"),
                Dungeon = S("SFX_Footstep_Stone_01", "SFX_Footstep_Stone_02", "SFX_Footstep_Stone_03", "SFX_Footstep_Stone_04"),
                Volume = 0.42f, Pitch = 0.08f, VolumeJitter = 0.15f, Cooldown = 0.08f, MaxVoices = 3, Spatial = 0.7f, MinDistance = 2f, MaxDistance = 25f },
            new CueSpec { Id = SoundCueIds.Jump, Clips = S("SFX_Jump_01", "SFX_Jump_02"), Volume = 0.5f, Cooldown = 0.1f, MaxVoices = 2, Spatial = 0.7f },
            new CueSpec { Id = SoundCueIds.Land, Clips = S("SFX_Land_01", "SFX_Land_02"), Volume = 0.6f, Cooldown = 0.12f, MaxVoices = 2, Spatial = 0.7f },
            new CueSpec { Id = SoundCueIds.Roll, Clips = S("SFX_Roll_01", "SFX_Roll_02"), Volume = 0.55f, Cooldown = 0.15f, MaxVoices = 2, Spatial = 0.7f },
            // Combat (the Art Direction clip of each weapon is one of the variations).
            new CueSpec { Id = SoundCueIds.SwingSword, Clips = new[] { A("SFX_Swing_Sword") }.Concat(S("SFX_Swing_Sword_Alt1", "SFX_Swing_Sword_Alt2")).ToArray(),
                Volume = 0.65f, Pitch = 0.06f, Cooldown = 0.05f, MaxVoices = 3, Priority = 1 },
            new CueSpec { Id = SoundCueIds.SwingAxe, Clips = new[] { A("SFX_Swing_Axe") }.Concat(S("SFX_Swing_Axe_Alt1", "SFX_Swing_Axe_Alt2")).ToArray(),
                Volume = 0.7f, Pitch = 0.05f, Cooldown = 0.05f, MaxVoices = 3, Priority = 1 },
            new CueSpec { Id = SoundCueIds.SwingStaff, Clips = new[] { A("SFX_Swing_Staff") }.Concat(S("SFX_Swing_Staff_Alt1", "SFX_Swing_Staff_Alt2")).ToArray(),
                Volume = 0.65f, Pitch = 0.06f, Cooldown = 0.05f, MaxVoices = 3, Priority = 1 },
            new CueSpec { Id = SoundCueIds.HitFlesh, Clips = S("SFX_Hit_Flesh_01", "SFX_Hit_Flesh_02", "SFX_Hit_Flesh_03").Concat(new[] { A("SFX_Hit_Sword") }).ToArray(),
                Volume = 0.75f, Pitch = 0.07f, Cooldown = 0.03f, MaxVoices = 4, Priority = 2 },
            new CueSpec { Id = SoundCueIds.HitBone, Clips = S("SFX_Hit_Bone_01", "SFX_Hit_Bone_02", "SFX_Hit_Bone_03").Concat(new[] { A("SFX_Hit_Staff") }).ToArray(),
                Volume = 0.75f, Pitch = 0.07f, Cooldown = 0.03f, MaxVoices = 4, Priority = 2 },
            new CueSpec { Id = SoundCueIds.HitHeavy, Clips = S("SFX_Hit_Heavy_01", "SFX_Hit_Heavy_02").Concat(new[] { A("SFX_Hit_Axe") }).ToArray(),
                Volume = 0.85f, Pitch = 0.05f, Cooldown = 0.04f, MaxVoices = 3, Priority = 2 },
            new CueSpec { Id = SoundCueIds.SpellCast, Clips = new[] { A("SFX_Fireball_Cast"), Sfx + "SFX_Spell_Cast_01.wav" },
                Volume = 0.7f, Pitch = 0.04f, Cooldown = 0.1f, MaxVoices = 2, Priority = 2 },
            new CueSpec { Id = SoundCueIds.SpellImpact, Clips = new[] { A("SFX_Fireball_Impact"), Sfx + "SFX_Spell_Impact_01.wav" },
                Volume = 0.8f, Pitch = 0.05f, Cooldown = 0.05f, MaxVoices = 3, Priority = 2 },
            new CueSpec { Id = SoundCueIds.HeroHurt, Clips = new[] { A("SFX_Hero_Hurt") }.Concat(S("SFX_Hero_Hurt_01", "SFX_Hero_Hurt_02")).ToArray(),
                Volume = 0.75f, Pitch = 0.05f, Cooldown = 0.2f, MaxVoices = 1, Priority = 3, Spatial = 0.3f },
            new CueSpec { Id = SoundCueIds.NoMana, Clips = S("SFX_NoMana_01"), Volume = 0.55f, Pitch = 0.02f, Cooldown = 0.4f, MaxVoices = 1, Priority = 3, Spatial = 0f },
            // Progress and world.
            new CueSpec { Id = SoundCueIds.Pickup, Clips = S("SFX_Pickup_01", "SFX_Pickup_02"), Volume = 0.55f, Pitch = 0.03f, Cooldown = 0.06f, MaxVoices = 3, Priority = 2, Spatial = 0.3f },
            new CueSpec { Id = SoundCueIds.Coins, Clips = S("SFX_Coins_01", "SFX_Coins_02", "SFX_Coins_03"), Volume = 0.6f, Pitch = 0.04f, Cooldown = 0.1f, MaxVoices = 2, Priority = 2, Spatial = 0.3f },
            new CueSpec { Id = SoundCueIds.LevelUp, Clips = S("SFX_LevelUp"), Volume = 0.85f, Pitch = 0f, VolumeJitter = 0f, Cooldown = 1f, MaxVoices = 1, Priority = 5, Spatial = 0f },
            new CueSpec { Id = SoundCueIds.QuestUpdate, Clips = S("SFX_Quest_Update"), Volume = 0.7f, Pitch = 0f, VolumeJitter = 0f, Cooldown = 0.5f, MaxVoices = 1, Priority = 4, Spatial = 0f },
            new CueSpec { Id = SoundCueIds.QuestComplete, Clips = S("SFX_Quest_Complete"), Volume = 0.85f, Pitch = 0f, VolumeJitter = 0f, Cooldown = 1f, MaxVoices = 1, Priority = 5, Spatial = 0f },
            // Interface (2D).
            new CueSpec { Id = SoundCueIds.UiClick, Clips = S("SFX_UI_Click_01", "SFX_UI_Click_02"), Volume = 0.55f, Pitch = 0.04f, Cooldown = 0.03f, MaxVoices = 2, Priority = 1, Spatial = 0f },
            new CueSpec { Id = SoundCueIds.UiHover, Clips = S("SFX_UI_Hover"), Volume = 0.35f, Pitch = 0.05f, Cooldown = 0.06f, MaxVoices = 1, Spatial = 0f },
            new CueSpec { Id = SoundCueIds.UiOpen, Clips = S("SFX_UI_Open"), Volume = 0.5f, Pitch = 0.03f, Cooldown = 0.08f, MaxVoices = 1, Priority = 1, Spatial = 0f },
            new CueSpec { Id = SoundCueIds.UiClose, Clips = S("SFX_UI_Close"), Volume = 0.5f, Pitch = 0.03f, Cooldown = 0.08f, MaxVoices = 1, Priority = 1, Spatial = 0f },
            new CueSpec { Id = SoundCueIds.UiError, Clips = S("SFX_UI_Error"), Volume = 0.55f, Pitch = 0f, Cooldown = 0.2f, MaxVoices = 1, Priority = 1, Spatial = 0f },
            new CueSpec { Id = SoundCueIds.UiEquip, Clips = S("SFX_UI_Equip"), Volume = 0.65f, Pitch = 0.03f, Cooldown = 0.1f, MaxVoices = 1, Priority = 1, Spatial = 0f },
            // Main menu camp: looped at the fire while the menu mood lasts (mostly 2D so it is heard from any camera).
            new CueSpec { Id = SoundCueIds.CampfireLoop, Clips = new[] { Amb + "Amb_Campfire_Loop.ogg" }, Volume = 0.75f, Pitch = 0f, VolumeJitter = 0f,
                MaxVoices = 1, Spatial = 0.45f, MinDistance = 4f, MaxDistance = 30f, Loop = true, StopWhenMoodNot = MusicMoods.Menu },
        };

        private static List<MusicLibrary.Entry> MusicEntries() => new List<MusicLibrary.Entry>
        {
            Entry(MusicMoods.Menu, Music + "Music_Menu_Campfire.ogg", 0.8f),
            Entry(MusicMoods.Village, Music + "Music_Village_Hearth.ogg", 0.72f),
            Entry(MusicMoods.Overworld, Music + "Music_Overworld_Roads.ogg", 0.72f),
            Entry(MusicMoods.Dungeon, Music + "Music_Dungeon_Ruins.ogg", 0.75f),
            Entry(MusicMoods.Boss, Music + "Music_Boss_Fury.ogg", 0.8f),
            Entry(MusicMoods.Victory, Music + "Music_Victory_Fanfare.ogg", 0.85f, false),
        };

        private static List<MusicLibrary.Entry> AmbienceEntries() => new List<MusicLibrary.Entry>
        {
            Entry(AmbienceKeys.Menu, Amb + "Amb_Overworld_Wind_Birds.ogg", 0.3f),
            Entry(AmbienceKeys.Village, Amb + "Amb_Village_Life.ogg", 0.85f),
            Entry(AmbienceKeys.Overworld, Amb + "Amb_Overworld_Wind_Birds.ogg", 0.85f),
            Entry(AmbienceKeys.Dungeon, Amb + "Amb_Dungeon_Depths.ogg", 0.95f),
        };

        private static MusicLibrary.Entry Entry(string key, string path, float volume, bool loop = true) =>
            new MusicLibrary.Entry { key = key, clip = Clip(path), volume = volume, loop = loop };

        [MenuItem("Voxelheim/Audio/Build Audio Libraries")]
        public static void BuildAll()
        {
            ReimportGeneratedClips();
            if (!AssetDatabase.IsValidFolder(DataFolder)) AssetDatabase.CreateFolder("Assets/_Project/Audio", "Data");

            var music = LoadOrCreate<MusicLibrary>(MusicLibraryPath);
            music.Set(MusicEntries(), AmbienceEntries());
            EditorUtility.SetDirty(music);

            var cues = LoadOrCreate<SoundCueLibrary>(CueLibraryPath);
            cues.SetCues(CueSpecs().Select(ToCue));
            EditorUtility.SetDirty(cues);

            AssetDatabase.SaveAssets();
            var missing = MissingCueIds(cues).ToList();
            if (missing.Count > 0) throw new InvalidOperationException("SoundCueLibrary misses cues: " + string.Join(", ", missing));
            Debug.Log($"AUDIO_BUILD ok: {music.Music.Count} music, {music.Ambience.Count} ambience, {cues.Cues.Count} cues, " +
                      $"{cues.Cues.Sum(c => c.clips.Length + c.dungeonClips.Length)} clip references");
        }

        /// <summary>Batch: <c>-executeMethod Voxelheim.Audio.EditorTools.AudioContentBuilder.BuildAllBatch</c>.</summary>
        public static void BuildAllBatch()
        {
            try
            {
                BuildAll();
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogError("AUDIO_BUILD_FAILED " + e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>Every public constant of <see cref="SoundCueIds"/>.</summary>
        public static IEnumerable<string> AllCueIds() =>
            typeof(SoundCueIds).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
                .Where(f => f.IsLiteral && f.FieldType == typeof(string)).Select(f => (string)f.GetRawConstantValue());

        /// <summary>Every public constant of <see cref="MusicMoods"/>.</summary>
        public static IEnumerable<string> AllMoods() =>
            typeof(MusicMoods).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
                .Where(f => f.IsLiteral && f.FieldType == typeof(string)).Select(f => (string)f.GetRawConstantValue());

        public static IEnumerable<string> MissingCueIds(SoundCueLibrary library) =>
            AllCueIds().Where(id => library.Find(id) == null || library.Find(id).clips.Length == 0 || library.Find(id).clips.Any(c => c == null));

        private static SoundCueLibrary.Cue ToCue(CueSpec s) => new SoundCueLibrary.Cue
        {
            id = s.Id,
            clips = s.Clips.Select(Clip).ToArray(),
            dungeonClips = s.Dungeon.Select(Clip).ToArray(),
            volume = s.Volume,
            volumeJitter = s.VolumeJitter,
            pitchJitter = s.Pitch,
            cooldown = s.Cooldown,
            maxVoices = s.MaxVoices,
            priority = s.Priority,
            spatialBlend = s.Spatial,
            minDistance = s.MinDistance,
            maxDistance = s.MaxDistance,
            loop = s.Loop,
            stopWhenMoodNot = s.StopWhenMoodNot,
        };

        private static AudioClip Clip(string path)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (clip == null) throw new InvalidOperationException("Missing audio clip " + path + " (run Tools/Audio/*.py)");
            return clip;
        }

        private static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        private static void ReimportGeneratedClips()
        {
            foreach (var folder in new[] { Music, Amb, Sfx })
            {
                var dir = folder.TrimEnd('/');
                if (!Directory.Exists(dir)) continue;
                foreach (var guid in AssetDatabase.FindAssets("t:AudioClip", new[] { dir }))
                {
                    var path = AssetDatabase.GUIDToAssetPath(guid);
                    var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                    if (importer == null) continue;
                    var before = importer.defaultSampleSettings;
                    var mono = importer.forceToMono;
                    if (path.StartsWith(AudioImportRules.MusicFolder)) AudioImportRules.ApplyMusic(importer, path);
                    else if (path.StartsWith(AudioImportRules.AmbienceFolder)) AudioImportRules.ApplyAmbience(importer);
                    else AudioImportRules.ApplySfx(importer, path);
                    var after = importer.defaultSampleSettings;
                    if (before.loadType != after.loadType || before.compressionFormat != after.compressionFormat ||
                        !Mathf.Approximately(before.quality, after.quality) || mono != importer.forceToMono)
                    {
                        importer.SaveAndReimport();
                    }
                }
            }
        }
    }
}
