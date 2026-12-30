using UnityEditor;
using UnityEngine;

namespace MineYourBusiness.Audio.EditorTools
{
    // The same import settings for every recording in Audio/Resources/GameSounds and every sound of the intro (fx_*),
    // set when the file comes in.
    internal sealed class SoundImport : AssetPostprocessor
    {
        private void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith("Assets/_Game/Audio/Resources/GameSounds/") &&
                !assetPath.StartsWith("Assets/_Game/World/CaveTest/Resources/CaveTest/Intro/fx_")) return;
            var importer = (AudioImporter)assetImporter;
            if (!importer.importSettingsMissing) return;   // somebody has set it by hand
            importer.forceToMono = true;
            importer.loadInBackground = true;
            var settings = importer.defaultSampleSettings;
            bool tune = assetPath.Contains("menu_music");
            settings.loadType = tune ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad;
            settings.compressionFormat = AudioCompressionFormat.Vorbis;
            settings.quality = .75f;
            settings.preloadAudioData = !tune;
            importer.defaultSampleSettings = settings;
        }
    }
}
