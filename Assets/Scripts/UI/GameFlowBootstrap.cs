using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 씬 파일을 건드리지 않고 일시정지 메뉴를 붙이는 부트스트랩.
/// - 게임 씬(MissionManager가 있는 씬) → PauseMenuUI 생성
/// (타이틀 화면은 별도 TitleScene에 배치 — Tools ▸ Title ▸ Create Title Scene)
/// </summary>
public static class GameFlowBootstrap
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    // 에디터에서 Play를 누를 때 이미 열려 있던 첫 씬은 sceneLoaded 경로를 타지 않을 수 있어서,
    // 첫 씬 로드 직후(Awake 이후, Start 이전)에도 한 번 직접 확인한다. 중복 생성은 Setup에서 막는다.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AfterFirstScene() => Setup("first scene");

    // sceneLoaded는 씬 오브젝트의 Awake/OnEnable 이후, Start 이전에 호출된다.
    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single) return;
        Setup(scene.name);
    }

    private static void Setup(string reason)
    {
        if (Object.FindObjectOfType<MissionManager>() != null &&
            Object.FindObjectOfType<PauseMenuUI>() == null)
        {
            new GameObject("PauseMenu").AddComponent<PauseMenuUI>();
            Debug.Log($"[GameFlow] 일시정지 메뉴 생성 ({reason})");
        }
        // 전차장 카메라 떨림 방지 (해치 위치에서 포탑 추적 시 덜덜 떨리는 것)
        if (Object.FindObjectOfType<MissionManager>() != null)
        {
            var cc = Object.FindObjectOfType<CameraController>();
            if (cc != null && cc.Cam != null && cc.Cam.GetComponent<CommanderCameraStabilizer>() == null)
                cc.Cam.gameObject.AddComponent<CommanderCameraStabilizer>();
        }

        // 1인칭 전차장 몸 (해치에 팔 걸침, 확대 시 쌍안경)
        if (Object.FindObjectOfType<MissionManager>() != null &&
            Object.FindObjectOfType<FirstPersonCommanderBody>() == null)
            new GameObject("FirstPersonCommanderBody").AddComponent<FirstPersonCommanderBody>();

        // 성능: 지형 GPU 인스턴싱·나무 그리는 거리·지형 그림자
        if (Object.FindObjectOfType<MissionManager>() != null &&
            Object.FindObjectOfType<RuntimePerformanceTuner>() == null)
            new GameObject("RuntimePerformanceTuner").AddComponent<RuntimePerformanceTuner>();

        // 끊김 방지: 이펙트·소리·셰이더를 게임 시작 검은 화면 동안 미리 만들어 둠
        if (Object.FindObjectOfType<MissionManager>() != null &&
            Object.FindObjectOfType<GamePrewarm>() == null)
            new GameObject("GamePrewarm").AddComponent<GamePrewarm>();

        // 전차장 해치: 휠로 큐폴라 밖 ↔ 안 (안에서는 관측창으로 보고 소리가 먹먹해짐)
        if (Object.FindObjectOfType<MissionManager>() != null &&
            Object.FindObjectOfType<CommanderHatch>() == null)
            new GameObject("CommanderHatch").AddComponent<CommanderHatch>();

        // 티거 포신의 격파 표시 링 (적 전차를 잡을 때마다 하나씩)
        if (Object.FindObjectOfType<MissionManager>() != null)
            BarrelKillRings.Attach(GameObject.FindWithTag("Player"));
        // 포탑 전술 번호 "300" (505대대 3중대장 전차)
        if (Object.FindObjectOfType<MissionManager>() != null)
            TankNumberDecal.Attach(GameObject.FindWithTag("Player"));
            var pl = GameObject.FindWithTag("Player");
            if (pl != null) MachineGunModules.Ensure(pl.transform);   // 티거 동축·차체 MG34 부품 (엑스레이·피해)
        // 왼쪽 아래 전차 방위 표시 (포탑이 차체 기준으로 얼마나 돌아가 있는지)
        if (Object.FindObjectOfType<MissionManager>() != null)
            TankOrientationHUD.Attach(GameObject.FindWithTag("Player"));

        // 우리 부품이 적 포탄에 손상되면 전차장 피격 대사
        if (Object.FindObjectOfType<MissionManager>() != null &&
            Object.FindObjectOfType<HitDamageVoiceWatcher>() == null)
            new GameObject("HitDamageVoice").AddComponent<HitDamageVoiceWatcher>();

        // 왼쪽 아래 전차 상태 계기(TankStatusHUD)는 사용자 요청으로 끔 — 다시 쓰려면 아래 주석 해제
        // if (Object.FindObjectOfType<MissionManager>() != null &&
        //     Object.FindObjectOfType<TankStatusHUD>() == null)
        //     new GameObject("TankStatusHUD").AddComponent<TankStatusHUD>();
    }

    public static void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}

/// <summary>
/// 플레이어 조작 입력을 막아야 하는지 한 곳에서 판단한다.
/// (전차 내부 오버레이 Tab / ESC 일시정지 메뉴 / 작전 지령·교범 등으로 시간이 멈춘 상태)
/// </summary>
public static class GameplayInput
{
    public static bool Blocked =>
        PlayerCrewInteriorOverlay.IsInputCaptured ||
        PauseMenuUI.IsOpen ||
        BossCutscene.Active ||
        IntroCutscene.Active ||
        Time.timeScale == 0f;
}
