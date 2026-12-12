using UnityEditor;
using UnityEngine;

namespace Voxelheim.Audio.EditorTools
{
    /// <summary>
    /// Android-friendly import settings for the generated audio (applied on every import, so the .meta files always
    /// carry them):
    /// <list type="bullet">
    /// <item>Music (<c>Audio/Music</c>): Vorbis, Streaming, background loading (the short victory fanfare: Compressed In
    /// Memory so it starts instantly).</item>
    /// <item>Ambience (<c>Audio/Ambience</c>): Vorbis, Compressed In Memory (short loops), background loading.</item>
    /// <item>SFX (<c>Audio/SFX</c>): mono; ADPCM + Decompress On Load for short clips, Vorbis Compressed In Memory for the
    /// longer jingles.</item>
    /// </list>
    /// Only these folders are touched (the Art Direction clips keep their owner's settings).
    /// </summary>
    public sealed class AudioImportRules : AssetPostprocessor
    {
        public const string Root = "Assets/_Project/Audio/";
        public const string MusicFolder = Root + "Music/";
        public const string AmbienceFolder = Root + "Ambience/";
        public const string SfxFolder = Root + "SFX/";

        /// <summary>SFX longer than this (seconds) stay compressed in memory.</summary>
        public const float ShortSfxSeconds = 1.5f;

        private void OnPreprocessAudio()
        {
            var importer = (AudioImporter)assetImporter;
            var path = assetPath.Replace('\\', '/');
            if (path.StartsWith(MusicFolder)) ApplyMusic(importer, path);
            else if (path.StartsWith(AmbienceFolder)) ApplyAmbience(importer);
            else if (path.StartsWith(SfxFolder)) ApplySfx(importer, path);
        }

        public static bool IsFanfare(string path) => path.Contains("Victory");

        public static void ApplyMusic(AudioImporter importer, string path)
        {
            importer.forceToMono = false;
            importer.loadInBackground = true;
            var s = importer.defaultSampleSettings;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = 0.6f;
            s.loadType = IsFanfare(path) ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.Streaming;
            s.preloadAudioData = IsFanfare(path);
            s.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            importer.defaultSampleSettings = s;
        }

        public static void ApplyAmbience(AudioImporter importer)
        {
            importer.forceToMono = false;
            importer.loadInBackground = true;
            var s = importer.defaultSampleSettings;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = 0.45f;
            s.loadType = AudioClipLoadType.CompressedInMemory;
            s.preloadAudioData = false;
            s.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            importer.defaultSampleSettings = s;
        }

        public static void ApplySfx(AudioImporter importer, string path)
        {
            importer.forceToMono = true;
            importer.loadInBackground = false;
            var s = importer.defaultSampleSettings;
            var longClip = path.Contains("LevelUp") || path.Contains("Quest_");
            s.compressionFormat = longClip ? AudioCompressionFormat.Vorbis : AudioCompressionFormat.ADPCM;
            s.quality = 0.7f;
            s.loadType = longClip ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
            s.preloadAudioData = true;
            s.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            importer.defaultSampleSettings = s;
        }
    }
}
