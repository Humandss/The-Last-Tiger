#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Tools ▸ Title ▸ Create Title Scene
/// 1. Assets/Scenes/TitleScene.unity 생성 (카메라 + TitleScreenUI), 출격 → MapScene
/// 2. Assets/Scenes/MapScene.unity 생성 (카메라 + MapSceneUI, 작전 지도)
/// 3. Build Settings 순서: TitleScene → MapScene → BriefingScene → SampleScene
/// 4. 전투 씬의 패배(PlayerDeathHandler)·작전 완료(MissionManager) 복귀 씬을 TitleScene으로 변경
/// 여러 번 실행해도 안전 (이미 있으면 덮어쓰지 않고 설정만 맞춤).
/// </summary>
public static class TitleSceneSetup
{
    private const string TitlePath    = "Assets/Scenes/TitleScene.unity";
    private const string MapPath      = "Assets/Scenes/MapScene.unity";
    private const string BriefingPath = "Assets/Scenes/BriefingScene.unity";
    private const string GamePath     = "Assets/Scenes/SampleScene.unity";

    [MenuItem("Tools/Title/Create Title Scene")]
    public static void Run()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        TitleArtGenerator.CreateStageConfig();   // 3D 타이틀 무대 설정(나무·잔해 등) 갱신
        CreateTitleScene();
        CreateMapScene();
        SetBuildOrder();
        int changed = PointReturnsToTitle();
        var radio = ReadCrewRadioSettings();
        var sound = ReadBriefingSound();
        bool radioCopied = ApplyToTitle(radio, sound);
        ApplyToMap(sound, radio);

        EditorSceneManager.OpenScene(TitlePath, OpenSceneMode.Single);
        string msg = $"TitleScene 준비 완료.\n\n" +
                     $"· Build Settings: TitleScene → BriefingScene → SampleScene\n" +
                     $"· 패배/작전 완료 후 복귀 씬 → TitleScene ({changed}곳 변경)\n\n" +
                     $"지금 열린 TitleScene에서 Play를 누르면 타이틀이 나옵니다.";
        Debug.Log("[TitleSetup] " + msg.Replace("\n", " "));
        if (!Application.isBatchMode) EditorUtility.DisplayDialog("Title Scene", msg, "확인");
    }

    public static void RunBatch()
    {
        try { Run(); EditorApplication.Exit(0); }
        catch (System.Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }

    private static void CreateTitleScene()
    {
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(TitlePath) != null)
        {
            Debug.Log("[TitleSetup] TitleScene 이미 있음 — 그대로 사용");
            return;
        }

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // 화면용 카메라: 타이틀 UI는 오버레이 캔버스, 3D 배경은 TitleStage3D 전용 카메라가 그린다.
        // 이 카메라는 바탕(검정)과 오디오 리스너 역할만.
        var camGo = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
        camGo.tag = "MainCamera";
        var cam = camGo.GetComponent<Camera>();
        cam.clearFlags      = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.black;
        cam.cullingMask     = 0;     // 아무것도 그리지 않음 (3D 무대와 겹치지 않게)
        camGo.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = false;

        new GameObject("TitleScreen", typeof(TitleScreenUI));

        EditorSceneManager.SaveScene(scene, TitlePath);
        Debug.Log("[TitleSetup] TitleScene 생성: " + TitlePath);
    }

    /// <summary>전투 씬 PlayerTankSoundController의 승무원 무전 설정 (믹서 그룹, 클릭음, 간격)</summary>
    private class RadioSettings
    {
        public UnityEngine.Audio.AudioMixerGroup group;
        public Object[] on, off;
        public float onVol = 1f, offVol = 1f, startDelay = 0.15f;
        public AudioClip engineStart;
    }

    private static RadioSettings ReadCrewRadioSettings()
    {
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(GamePath) == null) return null;
        var scene = EditorSceneManager.OpenScene(GamePath, OpenSceneMode.Single);
        foreach (var root in scene.GetRootGameObjects())
        foreach (var snd in root.GetComponentsInChildren<PlayerTankSoundController>(true))
        {
            var so = new SerializedObject(snd);
            var r = new RadioSettings();
            var src = so.FindProperty("radioSource")?.objectReferenceValue as AudioSource;
            r.group      = src != null ? src.outputAudioMixerGroup : null;
            r.on         = ReadArray(so.FindProperty("radioOn"));
            r.off        = ReadArray(so.FindProperty("radioOff"));
            r.onVol      = so.FindProperty("radioOnVolume")?.floatValue ?? 1f;
            r.offVol     = so.FindProperty("radioOffVolume")?.floatValue ?? 1f;
            r.startDelay = so.FindProperty("crewVoiceStartDelay")?.floatValue ?? 0.15f;
            r.engineStart = so.FindProperty("engineStartClip")?.objectReferenceValue as AudioClip;
            return r;
        }
        return null;
    }

    private static Object[] ReadArray(SerializedProperty p)
    {
        if (p == null || !p.isArray) return new Object[0];
        var arr = new Object[p.arraySize];
        for (int i = 0; i < arr.Length; i++) arr[i] = p.GetArrayElementAtIndex(i).objectReferenceValue;
        return arr;
    }

    private static void WriteArray(SerializedProperty p, Object[] values)
    {
        if (p == null || values == null) return;
        p.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
    }

    /// <summary>브리핑 씬의 MissionBriefingData에서 배경음 (BGM이 있으면 BGM, 없으면 앰비언스)</summary>
    private static AudioClip ReadBriefingSound()
    {
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(BriefingPath) == null) return null;
        var scene = EditorSceneManager.OpenScene(BriefingPath, OpenSceneMode.Single);
        foreach (var root in scene.GetRootGameObjects())
        foreach (var ui in root.GetComponentsInChildren<MissionBriefingUI>(true))
        {
            var data = ui.Data;
            if (data == null) continue;
            return data.bgmClip != null ? data.bgmClip : data.ambientClip;
        }
        return null;
    }

    private static void ApplyToMap(AudioClip sound, RadioSettings radio)
    {
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(MapPath) == null) return;
        var scene = EditorSceneManager.OpenScene(MapPath, OpenSceneMode.Single);
        foreach (var root in scene.GetRootGameObjects())
        foreach (var map in root.GetComponentsInChildren<MapSceneUI>(true))
        {
            var so = new SerializedObject(map);
            var prop = so.FindProperty("ambience");
            if (sound != null && prop != null && prop.objectReferenceValue == null) prop.objectReferenceValue = sound;   // 직접 넣은 음악은 유지
            if (radio != null)
            {
                so.FindProperty("radioGroup").objectReferenceValue = radio.group;
                WriteArray(so.FindProperty("radioOn"),  radio.on);
                WriteArray(so.FindProperty("radioOff"), radio.off);
                so.FindProperty("radioOnVolume").floatValue       = radio.onVol;
                so.FindProperty("radioOffVolume").floatValue      = radio.offVol;
                so.FindProperty("crewVoiceStartDelay").floatValue = radio.startDelay;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
        }
        EditorSceneManager.SaveScene(scene);
    }

    /// <summary>타이틀: "출격" → 작전 지도 씬, 출격 음성 무전 설정을 전투 씬과 같게. 무전 설정을 복사했으면 true.</summary>
    private static bool ApplyToTitle(RadioSettings radio, AudioClip sound)
    {
        var scene = EditorSceneManager.OpenScene(TitlePath, OpenSceneMode.Single);
        bool copied = false;
        foreach (var root in scene.GetRootGameObjects())
        foreach (var ui in root.GetComponentsInChildren<TitleScreenUI>(true))
        {
            var so = new SerializedObject(ui);
            so.FindProperty("nextSceneName").stringValue = "MapScene";
            var music = so.FindProperty("titleMusic");
            if (sound != null && music != null && music.objectReferenceValue == null) music.objectReferenceValue = sound;   // 직접 넣은 음악은 유지
            if (radio != null)
            {
                so.FindProperty("radioGroup").objectReferenceValue = radio.group;
                WriteArray(so.FindProperty("radioOn"),  radio.on);
                WriteArray(so.FindProperty("radioOff"), radio.off);
                so.FindProperty("radioOnVolume").floatValue       = radio.onVol;
                so.FindProperty("radioOffVolume").floatValue      = radio.offVol;
                so.FindProperty("crewVoiceStartDelay").floatValue = radio.startDelay;
                so.FindProperty("engineStartClip").objectReferenceValue = radio.engineStart;
                copied = radio.group != null;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
        }
        EditorSceneManager.SaveScene(scene);
        return copied;
    }

    private static void CreateMapScene()
    {
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(MapPath) != null)
        {
            Debug.Log("[TitleSetup] MapScene 이미 있음 — 그대로 사용");
            return;
        }
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var camGo = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
        camGo.tag = "MainCamera";
        var cam = camGo.GetComponent<Camera>();
        cam.clearFlags      = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.black;
        cam.cullingMask     = 0;
        camGo.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = false;

        new GameObject("OperationMap", typeof(MapSceneUI));
        EditorSceneManager.SaveScene(scene, MapPath);
        Debug.Log("[TitleSetup] MapScene 생성: " + MapPath);
    }

    private static void SetBuildOrder()
    {
        var order = new List<string> { TitlePath, MapPath, BriefingPath, GamePath };
        var others = EditorBuildSettings.scenes
            .Where(s => !order.Contains(s.path))
            .ToList();

        var list = order
            .Where(p => AssetDatabase.LoadAssetAtPath<SceneAsset>(p) != null)
            .Select(p => new EditorBuildSettingsScene(p, true))
            .Concat(others)
            .ToArray();
        EditorBuildSettings.scenes = list;
    }

    /// <summary>전투 씬에서 "BriefingScene"으로 돌아가던 곳을 "TitleScene"으로.</summary>
    private static int PointReturnsToTitle()
    {
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(GamePath) == null) return 0;

        var scene = EditorSceneManager.OpenScene(GamePath, OpenSceneMode.Single);
        int changed = 0;
        foreach (var root in scene.GetRootGameObjects())
        {
            foreach (var mb in root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (!(mb is PlayerDeathHandler) && !(mb is MissionManager)) continue;
                var so = new SerializedObject(mb);
                var prop = so.FindProperty("briefingSceneName");
                if (prop == null || prop.stringValue == "TitleScene") continue;
                prop.stringValue = "TitleScene";
                so.ApplyModifiedPropertiesWithoutUndo();
                changed++;
            }
        }
        if (changed > 0)
        {
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
        return changed;
    }
}
#endif
