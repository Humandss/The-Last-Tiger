#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools ▸ Cutscene ▸ Preview IS-2 Entrance
/// 게임을 처음부터 하지 않고 IS-2 등장 컷씬만 바로 확인: SampleScene을 열고 Play → 작전 명령서·1~3단계를 건너뛰고 지령·컷씬부터.
/// 컷씬이 끝나면 그대로 IS-2와 싸울 수 있음 (격파하면 원래 흐름대로 작전 완료).
/// </summary>
public static class CutscenePreview
{
    private const string ScenePath = "Assets/Scenes/SampleScene.unity";

    [MenuItem("Tools/Cutscene/Preview Game Start")]
    public static void PreviewIntro() => Run(MissionManager.PreviewIntroKey);

    [MenuItem("Tools/Cutscene/Preview IS-2 Entrance")]
    public static void PreviewIS2() => Run(MissionManager.PreviewBossKey);

    private static void Run(string key)
    {
        if (EditorApplication.isPlaying)
        {
            EditorUtility.DisplayDialog("Preview", "Play 모드를 먼저 끝낸 뒤 다시 눌러 주세요.", "확인");
            return;
        }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        PlayerPrefs.SetInt(key, 1);
        PlayerPrefs.Save();
        EditorApplication.isPlaying = true;
    }
}
#endif
