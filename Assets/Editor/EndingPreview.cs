#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools ▸ Title ▸ Preview Ending
/// 게임을 끝까지 하지 않고 엔딩 에필로그만 바로 확인: MapScene을 열고 Play → 브리핑 대신 에필로그 재생.
/// (끝나면 원래 흐름대로 타이틀로 이동)
/// </summary>
public static class EndingPreview
{
    private const string MapPath = "Assets/Scenes/MapScene.unity";

    [MenuItem("Tools/Title/Preview Ending")]
    public static void PreviewEnding() => Preview(MapSceneUI.PreviewEndingKey);

    /// <summary>우리 전차 격파 시 나오는 "방어선 돌파" 패배 장면만 바로 보기</summary>
    [MenuItem("Tools/Title/Preview Defeat")]
    public static void PreviewDefeat() => Preview(MapSceneUI.PreviewDefeatKey);

    private static void Preview(string key)
    {
        if (EditorApplication.isPlaying)
        {
            EditorUtility.DisplayDialog("Preview", "Play 모드를 먼저 끝낸 뒤 다시 눌러 주세요.", "확인");
            return;
        }
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(MapPath) == null)
        {
            EditorUtility.DisplayDialog("Preview",
                "MapScene이 없습니다. 먼저 Tools ▸ Title ▸ Create Title Scene 을 실행해 주세요.", "확인");
            return;
        }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        EditorSceneManager.OpenScene(MapPath, OpenSceneMode.Single);
        PlayerPrefs.SetInt(key, 1);
        PlayerPrefs.Save();
        EditorApplication.isPlaying = true;
    }
}
#endif
