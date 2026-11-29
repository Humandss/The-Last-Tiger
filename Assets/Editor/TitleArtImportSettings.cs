using UnityEditor;
using UnityEngine;

/// <summary>
/// Assets/Resources/Title/ 에 넣는 이미지는 자동으로 타이틀용 설정으로 임포트
/// (밉맵 끔, 최대 4096, 고품질 압축, 하늘만 Repeat). 그림을 교체해도 따로 설정할 필요 없음.
/// </summary>
public class TitleArtImportSettings : AssetPostprocessor
{
    /// <summary>타이틀 배경음악(title_bgm): 길어서 메모리에 다 풀지 않고 스트리밍</summary>
    private void OnPreprocessAudio()
    {
        bool titleBgm = assetPath.StartsWith("Assets/Resources/Title/") && assetPath.Contains("title_bgm");
        bool music = assetPath.StartsWith("Assets/Resources/Music/");
        if (!titleBgm && !music) return;
        var ai = (AudioImporter)assetImporter;
        var s = ai.defaultSampleSettings;
        s.loadType = AudioClipLoadType.Streaming;
        s.compressionFormat = AudioCompressionFormat.Vorbis;
        s.quality = 0.7f;
        ai.defaultSampleSettings = s;
        ai.loadInBackground = true;
    }

    private void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith("Assets/Resources/Title/")) return;

        var ti = (TextureImporter)assetImporter;
        ti.textureType        = TextureImporterType.Default;
        ti.mipmapEnabled      = false;
        ti.npotScale          = TextureImporterNPOTScale.None;
        ti.maxTextureSize     = 4096;
        ti.textureCompression = TextureImporterCompression.CompressedHQ;

        bool isSky = assetPath.EndsWith("title_sky.png");
        ti.wrapMode            = isSky ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
        ti.alphaIsTransparency = !isSky && !assetPath.Contains("title_keyart");
    }
}
