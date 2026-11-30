using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// 최종 보스 IS-2 등장 컷씬 .
///  ① 쌍안경 시점: 게임 속 쌍안경 화면으로, 멀리서 다가오는 IS-2를 점점 줌인 + 우리 전차장 "젠장! 저건 무슨 괴물이야!" (손떨림)
///  ② 궤도: 땅바닥 높이에서 멈춰 선 거대한 궤도를 올려다봄 (아직 시동 전, 정적)
///  ②' 격파 표시: 포탑 옆면에 바짝 붙어, 붉은 별 → 격파 표시 별 → 구호 → 번호를 앞에서 뒤로 천천히 훑음 (말 없이. 이 전차가 잡아 온 것들)
///  ③ 전차장: 큐폴라에 선 소련군 전차장이 쌍안경으로 한번 쓱 훑어보고, 내려놓은 뒤 뚜껑을 당기며 천천히 안으로
///  ④ 포효: 시동이 걸린 뒤에야 출발. 엔진이 으르렁거리며 배기 연기, 화면 흔들림. 낮은 각도에서 포탑이 천천히 이쪽으로 돌아옴 (이름 카드 없이)
/// 소련군 전차장 대사: Resources/Voice/Situations/I-1_is2_crew_1, I-2_is2_crew_2 (러시아어, 무전 효과, 화자 이름 빨간색, 없으면 자막만)
/// 영화식 검은 띠, 채도를 낮춘 색감, 샷 사이 짧은 암전. 컷씬 동안 적 AI 멈춤(전차는 천천히 전진), 플레이어 입력·우리 승무원 무전 막음.
/// Space로 건너뛰기. 전차장 모델: Resources/Cutscene/SovietCrew, 엔진음: Resources/Cutscene/engine_start(시동) + engine_loop(디젤 울림)
/// </summary>
public class BossCutscene : MonoBehaviour
{
    public static bool Active { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { Active = false; PlayerTankSoundController.CutsceneMute = false; }

    private const float SlowMo = 0.6f;
    private const float BarHeight = 135f;     // 2.35:1 화면비 느낌
    // 샷 경계 (실제 초)
    private const float T1 = 5.8f;            // 쌍안경 시점 끝 (멀리서 천천히 줌인)
    private const float T2 = 8.4f;            // 궤도 샷 끝
    private const float TK = 11.4f;           // 격파 표시 샷 끝 (포탑 옆의 별·구호를 천천히 훑음)
    private const float T3 = 18.8f;           // 전차장 샷 끝
    private const float T4 = 27.0f;           // 전체 끝
    private const float DriveSpeed = 1.6f;    // 컷씬 중 전진 속도 (m/s, 게임 시간)
    private const float StartYaw = -40f;      // 처음 포탑이 왼쪽을 보고 있다가 ④에서 이쪽으로 돌아옴

    public static void Play(Transform target, string title, string subtitle, System.Action onDone)
    {
        if (target == null) { onDone?.Invoke(); return; }
        var c = new GameObject("BossCutscene").AddComponent<BossCutscene>();
        c.StartCoroutine(c.Run(target, title, subtitle, onDone));
    }

    private readonly List<Canvas> _hidden = new List<Canvas>();
    private readonly List<Behaviour> _paused = new List<Behaviour>();
    private readonly List<Object> _owned = new List<Object>();
    private NavMeshAgent _agent;

    private IEnumerator Run(Transform tank, string title, string sub, System.Action onDone)
    {
        Active = true;
        PlayerTankSoundController.CutsceneMute = true;
        Camera main = CameraController.cameraInstance != null ? CameraController.cameraInstance.Cam : Camera.main;
        Vector3 viewer = main != null ? main.transform.position : tank.position + tank.forward * 60f + Vector3.up * 2f;
        viewer = ClearViewpoint(viewer, tank);

        // 카메라 (메인 위에 그림)
        var cam = new GameObject("CutsceneCamera").AddComponent<Camera>();
        cam.transform.SetParent(transform, false);
        if (main != null) { cam.CopyFrom(main); cam.depth = main.depth + 10f; }
        cam.nearClipPlane = 0.05f;
        var data = cam.GetUniversalAdditionalCameraData();
        if (data != null) data.renderPostProcessing = true;
        var grade = BuildGrade();

        // HUD 숨김(자막 제외) + 검은 띠 + 쌍안경 가림막 + 암전 + 이름 카드
        foreach (var c in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
        {
            if (!c.enabled || !c.isRootCanvas || c.renderMode != RenderMode.ScreenSpaceOverlay) continue;
            if (c.name == "SubtitleCanvas" || c.GetComponentInParent<CrewSubtitleOverlay>() != null) continue;
            c.enabled = false; _hidden.Add(c);
        }
        var cg = RuntimeUIKit.CreateCanvas("CutsceneCanvas", 25000, transform);
        var subs = CrewSubtitleOverlay.GetOrCreate();
        subs?.ClearAll();                 // 떠 있던 자막 지움 (컷씬 중엔 컷씬 대사만, 우리 승무원 무전은 끝난 뒤로 미룸)
        subs?.SetSortingOrder(26000);   // 자막이 검은 띠·암전 위에 보이게 (띠 안에 흰 글씨)
        cg.blocksRaycasts = false;
        var mask = ZoomScopeOverlay.BuildView(cg.transform, _owned);   // 게임 속 쌍안경 화면 그대로
        var top = Bar(cg.transform, true); var bottom = Bar(cg.transform, false);
        var titleT = RuntimeUIKit.AddText(cg.transform, "", 56, new Color(0.89f, 0.76f, 0.35f), new Vector2(-430f, -300f), new Vector2(900f, 70f), TextAnchor.MiddleLeft, true);
        var subT   = RuntimeUIKit.AddText(cg.transform, "", 22, RuntimeUIKit.Body, new Vector2(-430f, -352f), new Vector2(900f, 34f), TextAnchor.MiddleLeft);
        foreach (var txt in new[] { titleT, subT }) { var o = txt.gameObject.AddComponent<Outline>(); o.effectColor = new Color(0, 0, 0, 0.85f); }
        var skipT = RuntimeUIKit.AddText(cg.transform, "Space  건너뛰기", 16, new Color(1f, 1f, 1f, 0.45f), new Vector2(780f, -505f), new Vector2(300f, 30f), TextAnchor.MiddleRight);
        var fader = Fader(cg.transform);
        // 컷씬 대사 자막: 아래 검은 띠 한가운데에 컷씬이 직접 그림 (다른 자막창에 기대지 않음)
        _line = RuntimeUIKit.AddText(cg.transform, "", 30, Color.white, new Vector2(0f, -472f), new Vector2(1500f, 60f), TextAnchor.MiddleCenter);
        _line.supportRichText = true;
        var lo = _line.gameObject.AddComponent<Outline>(); lo.effectColor = new Color(0, 0, 0, 0.9f); lo.effectDistance = new Vector2(1f, -1f);
        _line.transform.SetAsLastSibling();
        _lineCg = _line.gameObject.AddComponent<CanvasGroup>(); _lineCg.alpha = 0f;   // 색 태그가 있어도 통째로 페이드

        // 적 AI 잠시 멈춤 (전진은 컷씬이 직접)
        foreach (var b in tank.GetComponentsInChildren<MonoBehaviour>())
            if (b.enabled && (b is TankAIController || b is TankAIDriver || b is TankAIGunner)) { b.enabled = false; _paused.Add(b); }
        _agent = tank.GetComponentInChildren<NavMeshAgent>();
        if (_agent != null && _agent.enabled && _agent.isOnNavMesh) _agent.isStopped = true;
        var exhaust = tank.GetComponentInChildren<TankExhaustEffects>();

        float prevScale = Time.timeScale;
        Time.timeScale = SlowMo;

        // 포탑·큐폴라·해치·전차장·쌍안경 준비 (포탑이 차체 정면을 보고 있을 때 계산)
        Vector3 fwd0 = Flat(tank.forward), right0 = Vector3.Cross(Vector3.up, fwd0);
        Transform turret = FindDeep(tank, "IS_2_Turret") ?? FindByContains(tank, "Turret") ?? tank;
        Quaternion turretRest = turret.localRotation;
        var turretMf = turret.GetComponent<MeshFilter>();
        Vector3 turretCenterL = turretMf != null && turretMf.sharedMesh != null ? turretMf.sharedMesh.bounds.center : Vector3.zero;
        Vector3 cupTopL = turret.InverseTransformPoint(CupolaTop(turret, fwd0, right0, out float cupR));
        var hinge = BuildHatch(turret, turret.TransformPoint(cupTopL), cupR, fwd0, out Quaternion lidOpen, out Quaternion lidClosed);
        var crew = BuildCrew(turret, turret.TransformPoint(cupTopL), fwd0, out ArmRig armL, out ArmRig armR, out Transform chest, out Transform head);
        Vector3 crewStartL = crew != null ? turret.InverseTransformPoint(crew.position) : Vector3.zero;
        Quaternion chestRest = chest != null ? chest.localRotation : Quaternion.identity;
        var bino = crew != null ? BuildBinoculars() : null;

        // ④에서 포탑이 돌아갈 각도 (플레이어 쪽)
        float endYaw = Mathf.Clamp(Vector3.SignedAngle(fwd0, Flat(viewer - turret.position), Vector3.up), -90f, 90f);

        float t = 0f;
        bool roared = false, roar2 = false, said0 = false, said1 = false, said2 = false;
        Vector3 s4Base = Vector3.zero, s4Fwd = Vector3.forward, s4Right = Vector3.right; bool s4Set = false;
        Vector3 s2Pos = Vector3.zero, s2Focus = Vector3.zero; bool s2Set = false;
        while (t < T4)
        {
            if (PauseMenuUI.IsOpen) { yield return null; continue; }
            t += Time.unscaledDeltaTime;
            if (tank == null) break;
            if (t > 1f && t < T4 - 0.5f && Input.GetKeyDown(KeyCode.Space)) t = T4 - 0.5f;   // 건너뛰기 → 암전

            Vector3 fwd = Flat(tank.forward), right = Vector3.Cross(Vector3.up, fwd);

            // 천천히 전진 → ④ 시작하면 서서히 멈춤
            // 처음엔 멈춰 있다가, ④에서 시동이 걸린 뒤 천천히 출발
            float drive = Mathf.SmoothStep(0f, 1f, (t - (T3 + 3.3f)) / 2.2f);   // 시동(+1.1초) 뒤 공회전으로 잠시 으르렁대다가 출발
            if (drive > 0f)
            {
                Vector3 step = fwd * (DriveSpeed * drive * Time.deltaTime);
                if (_agent != null && _agent.enabled && _agent.isOnNavMesh) _agent.Move(step); else tank.position += step;
            }
            SettleOnGround(tank);   // 궤도가 지형에 묻히거나 뜨지 않게 (궤도를 가까이서 잡는 샷이 있어서 눈에 띔)

            // 포탑: 왼쪽을 보다가 ④에서 시동이 걸린 뒤 천천히 이쪽으로 (시동 전에는 움직이지 않음)
            float yaw = Mathf.Lerp(StartYaw, endYaw, Mathf.SmoothStep(0f, 1f, (t - (T3 + 3.3f)) / 3.2f));   // 시동이 걸려 한 번 으르렁댄 뒤에야 (출발과 함께) 포탑이 돎
            turret.localRotation = turretRest;
            turret.rotation = Quaternion.AngleAxis(yaw, tank.up) * turret.rotation;
            Vector3 tfwd = Quaternion.AngleAxis(yaw, Vector3.up) * fwd, tright = Vector3.Cross(Vector3.up, tfwd);
            Vector3 cup = turret.TransformPoint(cupTopL);

            // 전차장·해치 (③이 끝날 때까지)
            float ts = t - TK;
            // 쌍안경을 내리며 중얼거림 → 내려가며 지시 (건너뛰면 생략)
            // 쌍안경으로 줌인하며 우리 전차장이 중얼거림
            if (!said0 && t > 2.4f && t < T1) { said0 = true; Say("H-1_is2_monster", "전차장", "젠장! 저건 무슨 괴물이야!", 2.2f, null); }
            if (!said1 && ts > 2.4f && t < T3) { said1 = true; Say("I-1_is2_crew_1", "소련군 전차장", "저기 있군, 마지막 호랑이…", 2.2f, CrewSubtitleOverlay.EnemySpeakerColor); }
            if (!said2 && ts > 4.9f && t < T3) { said2 = true; Say("I-2_is2_crew_2", "소련군 전차장", "전원 전투 준비! 준비 완료되면 보고할 것!", 2.6f, CrewSubtitleOverlay.EnemySpeakerColor); }
            if (t < T3) PoseCommander(ts, turret, crew, crewStartL, chest, chestRest, head, armL, armR, bino, hinge, lidOpen, lidClosed, cup, cupR, tfwd, tright);
            else
            {
                if (crew != null && crew.gameObject.activeSelf) crew.gameObject.SetActive(false);
                if (bino != null && bino.gameObject.activeSelf) bino.gameObject.SetActive(false);
                if (hinge != null) hinge.localRotation = lidClosed;
            }

            Vector3 pos, focus; float fov; float shake = 0f;
            mask.gameObject.SetActive(t < T1);
            if (t < T1)
            {
                // ① 쌍안경 시점: 플레이어 쪽에서 멀리 보이는 IS-2. 넓게 보다가 점점 줌인 (화면 높이 약 60m → 6m)
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.3f) / (T1 - 0.6f)));   // 처음엔 멀리, 점점 가까이
                pos = viewer;
                focus = tank.position + Vector3.up * 1.5f;
                float dist = Vector3.Distance(pos, focus);
                fov = Mathf.Clamp(2f * Mathf.Atan2(Mathf.Lerp(16f, 3.4f, k), dist) * Mathf.Rad2Deg, 2.5f, 60f);
                focus += (Vector3.up * (Mathf.PerlinNoise(t * 0.7f, 3f) - 0.5f) + right * (Mathf.PerlinNoise(5f, t * 0.6f) - 0.5f)) * dist * 0.012f;   // 손떨림
            }
            else if (t < T2)
            {
                // ② 궤도: 차체 왼쪽 앞, 땅바닥 높이에서 다가오는 궤도를 올려다봄
                if (!s2Set)
                {
                    s2Set = true;
                    s2Pos = Ground(tank.position + fwd * 4.2f - right * 2.6f, 0.28f);
                    s2Focus = tank.position + fwd * 1.6f - right * 1.4f + Vector3.up * 0.8f;
                }
                float k = (t - T1) / (T2 - T1);
                pos = s2Pos;
                focus = Vector3.Lerp(s2Focus, tank.position + fwd * 1.2f - right * 1.4f + Vector3.up * 1.1f, k);
                fov = Mathf.Lerp(46f, 40f, k);
                // 시동 전이라 흔들림 없이 정적으로
            }
            else if (t < TK)
            {
                // ②' 격파 표시: 포탑 왼쪽 면에 바짝 붙어 앞 → 뒤로 천천히 미끄러짐 (왼쪽 면의 글씨는 뒤쪽으로 읽힘)
                //   표시 한가운데 = 포탑 메시 중심에서 뒤로 0.25m, 아래로 0.13m, 옆면(±1.1m)
                float k = Mathf.SmoothStep(0f, 1f, (t - T2) / (TK - T2));
                Vector3 mark = turret.TransformPoint(turretCenterL) - tfwd * 0.25f - Vector3.up * 0.13f - tright * 1.1f;
                focus = mark + tfwd * Mathf.Lerp(0.55f, -0.45f, k);
                pos = focus - tright * 2.1f + tfwd * Mathf.Lerp(0.5f, 0.15f, k) + Vector3.up * 0.12f;
                fov = Mathf.Lerp(27f, 24f, k);
            }
            else if (t < T3)
            {
                // ③ 전차장: 포탑 왼쪽 앞에서 올려다보며 천천히 다가감
                float k = (t - TK) / (T3 - TK);
                float down = Mathf.SmoothStep(0f, 1f, (ts - 4.6f) / 2.0f);
                pos = cup - tright * Mathf.Lerp(2.6f, 2.0f, k) + tfwd * Mathf.Lerp(2.1f, 1.7f, k) + Vector3.up * Mathf.Lerp(0.0f, 0.15f, k);
                focus = cup + Vector3.up * Mathf.Lerp(0.6f, 0.2f, down);
                fov = 40f;
            }
            else
            {
                // ④ 포효: 엔진, 배기 연기, 흔들림. 정면 아래에서 올려다보며 천천히 뒤로·옆으로 돌며 포탑이 이쪽을 향함
                float tb = t - T3, k = Mathf.SmoothStep(0f, 1f, tb / (T4 - T3));
                if (!roared && tb > 1.1f) { roared = true; EngineStart(); if (exhaust != null) exhaust.Burst(20, new Color(0.2f, 0.2f, 0.2f, 0.7f), 1.1f); }   // 시동: 연기 조금
                // 흔들림·검은 연기는 엔진 회전수(피치)가 최고조일 때 가장 세게
                float rev = EngineRev(tb - 1.1f);
                if (!roar2 && rev > 0.9f) { roar2 = true; if (exhaust != null) exhaust.Burst(45, new Color(0.1f, 0.1f, 0.1f, 0.9f), 1.6f); }
                if (tb > 1.1f) shake = 0.004f + 0.08f * rev * rev;

                focus = tank.position + Vector3.up * Mathf.Lerp(2.1f, 1.7f, k) + fwd * Mathf.Lerp(1.2f, 0.4f, k);
                if (!s4Set) { s4Set = true; s4Base = tank.position; s4Fwd = fwd; s4Right = right; }   // 카메라는 땅에 고정, 출발한 전차가 다가옴
                pos = Ground(s4Base + s4Fwd * Mathf.Lerp(6.2f, 10.5f, k) - s4Right * Mathf.Lerp(3.0f, -1.2f, k), Mathf.Lerp(0.35f, 0.8f, k));
                if (Physics.Linecast(focus, pos, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore) && !hit.transform.IsChildOf(tank))
                    pos = hit.point + (focus - hit.point).normalized * 0.6f;
                fov = Mathf.Lerp(54f, 40f, k);

                // 이름 카드 없음: 아무 글자 없이 전차만 보여줘서 더 의미심장하게
            }

            if (shake > 0f)
                pos += new Vector3(Mathf.PerlinNoise(t * 23f, 1f) - 0.5f, Mathf.PerlinNoise(2f, t * 21f) - 0.5f, Mathf.PerlinNoise(t * 19f, 7f) - 0.5f) * (2f * shake);
            cam.fieldOfView = fov;
            cam.transform.position = pos;
            cam.transform.rotation = Quaternion.LookRotation(focus - pos, Vector3.up);

            // 검은 띠, 암전(시작·샷 사이·끝), 색감
            float bar = Mathf.Clamp01(t / 0.6f);
            top.sizeDelta = bottom.sizeDelta = new Vector2(0f, BarHeight * Mathf.SmoothStep(0f, 1f, bar));
            float black = Mathf.Max(1f - t / 0.6f, Dip(t, T1), Dip(t, T2), Dip(t, TK), Dip(t, T3), Mathf.Clamp01((t - (T4 - 0.5f)) / 0.45f));
            fader.color = new Color(0f, 0f, 0f, Mathf.Clamp01(black));
            if (grade != null) grade.weight = Mathf.Clamp01(t / 0.6f);
            skipT.enabled = t > 1f && t < T4 - 0.5f;
            UpdateEngineLoop(1f);
            UpdateLine();
            yield return null;
        }

        // 마무리: 포탑을 정면 각도로, 해치 닫힘, 전차장 제거
        if (turret != null && tank != null)
        {
            turret.localRotation = turretRest;
            turret.rotation = Quaternion.AngleAxis(endYaw, tank.up) * turret.rotation;
        }
        if (hinge != null) hinge.localRotation = lidClosed;
        if (crew != null) Destroy(crew.gameObject);
        if (bino != null) Destroy(bino.gameObject);
        if (!PauseMenuUI.IsOpen) Time.timeScale = prevScale > 0f ? prevScale : 1f;
        Destroy(cam.gameObject);
        if (grade != null) grade.weight = 0f;
        top.sizeDelta = bottom.sizeDelta = Vector2.zero;
        titleT.enabled = subT.enabled = skipT.enabled = false;
        if (_line != null) _line.enabled = false;
        Restore();
        onDone?.Invoke();

        // 암전에서 게임 화면으로
        for (float f = 0f; f < 0.6f; f += Time.unscaledDeltaTime)
        {
            fader.color = new Color(0f, 0f, 0f, 1f - f / 0.6f);
            UpdateEngineLoop(1f - f / 0.6f);   // 게임 화면으로 돌아오며 컷씬 엔진음은 잦아듦
            yield return null;
        }
        Destroy(gameObject);
    }

    // ── 전차장 연기 ─────────────────────────────────────
    // ts(③ 시작 기준 초): 0.2~0.6 손을 가슴의 쌍안경으로 → 0.6~1.1 눈으로 → 1.1~2.6 좌우로 쓱 훑어봄 → 2.6~3.0 가슴께로 내림
    //                     (2.4~ "저기 있군, 마지막 호랑이…") 4.2~4.6 오른손은 뚜껑 손잡이, 왼손은 테두리로
    //                     4.6~6.6 천천히 내려가며 뚜껑을 당겨 닫음 (4.9~ "전원 전투 준비! …") → ④ 대사가 끝날 즈음 시동
    private static void PoseCommander(float ts, Transform turret, Transform crew, Vector3 crewStartL, Transform chest, Quaternion chestRest, Transform head,
        ArmRig armL, ArmRig armR, Transform bino, Transform hinge, Quaternion lidOpen, Quaternion lidClosed, Vector3 cup, float cupR, Vector3 tfwd, Vector3 tright)
    {
        float grab = S(ts, 0.2f, 0.6f);
        float lift = S(ts, 0.6f, 1.1f) * (1f - S(ts, 2.6f, 3.0f));
        float scan = Mathf.Lerp(-16f, 14f, S(ts, 1.1f, 2.6f)) * lift;
        float release = S(ts, 4.2f, 4.6f);
        float down = S(ts, 4.6f, 6.6f);
        float close = S(ts, 4.9f, 6.8f);

        if (hinge != null) hinge.localRotation = Quaternion.Slerp(lidOpen, lidClosed, close);
        if (crew == null) return;
        bool hide = ts > 6.75f;
        if (crew.gameObject.activeSelf == hide) crew.gameObject.SetActive(!hide);
        if (bino != null && bino.gameObject.activeSelf == hide) bino.gameObject.SetActive(!hide);
        if (hide) return;

        crew.position = turret.TransformPoint(crewStartL) - Vector3.up * (1.25f * down);

        Vector3 look = Quaternion.AngleAxis(scan, Vector3.up) * tfwd;
        if (chest != null)
        {
            chest.localRotation = chestRest;
            chest.rotation = Quaternion.AngleAxis(scan * 0.8f, Vector3.up) * chest.rotation;
        }

        // 쌍안경: 가슴에 매달려 있다가 눈으로
        if (bino != null && chest != null && head != null)
        {
            Vector3 hang = chest.position + look * 0.2f - Vector3.up * 0.05f;
            Vector3 eyes = head.position + Vector3.up * 0.08f + look * 0.13f;
            bino.position = Vector3.Lerp(hang, eyes, lift);
            bino.rotation = Quaternion.Slerp(Quaternion.LookRotation(Vector3.down, look), Quaternion.LookRotation(look, Vector3.up), lift);
        }

        if (armL == null || armR == null) return;
        Vector3 lookR = Vector3.Cross(Vector3.up, look);
        Vector3 rimR = cup + tright * (cupR * 0.95f) + tfwd * (cupR * 0.35f) + Vector3.up * 0.03f;
        Vector3 rimL = cup - tright * (cupR * 0.95f) + tfwd * (cupR * 0.35f) + Vector3.up * 0.03f;
        Vector3 handle = hinge != null ? hinge.TransformPoint(new Vector3(0f, -0.03f, cupR * 1.55f)) : rimR;

        Vector3 baseR = Vector3.Lerp(rimR, handle, release);
        Vector3 baseL = rimL;
        float hold = grab * (1f - release);
        if (bino != null)
        {
            Vector3 bR = bino.TransformPoint(new Vector3(0.06f, -0.03f, -0.03f));
            Vector3 bL = bino.TransformPoint(new Vector3(-0.06f, -0.03f, -0.03f));
            baseR = Vector3.Lerp(baseR, bR, hold);
            baseL = Vector3.Lerp(baseL, bL, hold);
        }
        PoseArm(armR, baseR, +1f, lookR, look);
        PoseArm(armL, baseL, -1f, lookR, look);
    }

    /// <summary>컷씬 대사: 우리 승무원 대사와 같은 무전 효과. color가 있으면 화자 이름 색(적은 빨간색). 음성 파일이 없으면 자막만</summary>
    private Text _line;
    private CanvasGroup _lineCg;
    private float _lineFrom, _lineUntil;

    /// <summary>컷씬 대사: 소리는 우리 승무원 대사와 같은 무전 효과, 자막은 아래 검은 띠에 직접. color = 화자 이름 색 (적은 빨간색)</summary>
    private void Say(string file, string speaker, string line, float fallback, Color? color)
    {
        var clip = Resources.Load<AudioClip>("Voice/Situations/" + file);
        float delay = clip != null ? 0.15f : 0f;   // 무전 켜짐 클릭만큼
        if (_line != null)
        {
            string hex = ColorUtility.ToHtmlStringRGB(color ?? new Color(0.10f, 0.90f, 0.75f));
            _line.text = $"<color=#{hex}>{speaker}:</color> {line}";
            _lineFrom = Time.unscaledTime + delay;
            _lineUntil = _lineFrom + (clip != null ? clip.length + 0.3f : fallback);
        }
        if (clip == null) return;
        try
        {
            var snd = FindAnyObjectByType<PlayerTankSoundController>();
            if (snd != null && snd.isActiveAndEnabled) { snd.PlayRadioLineDirect(clip, speaker, null, color); return; }
        }
        catch (System.Exception ex) { Debug.LogWarning("[BossCutscene] 무전 재생 실패, 일반 재생으로: " + ex.Message); }
        var src = new GameObject("CutsceneVoice").AddComponent<AudioSource>();
        src.spatialBlend = 0f; src.PlayOneShot(clip, 1f);
        Destroy(src.gameObject, clip.length + 0.5f);
    }

    private void UpdateLine()
    {
        if (_line == null) return;
        float now = Time.unscaledTime;
        float a = Mathf.Clamp01((now - _lineFrom) / 0.15f) * Mathf.Clamp01((_lineUntil - now) / 0.3f);
        if (_lineCg != null) _lineCg.alpha = a;
    }

    private static float S(float t, float a, float b) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - a) / (b - a)));
    private static float Dip(float t, float cut) => 1f - Mathf.Clamp01(Mathf.Abs(t - cut) / 0.2f);
    private static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward; }

    /// <summary>
    /// 전차 밑바닥(궤도 아랫면 = 전차 원점)을 실제 지형 높이에 맞춤.
    /// 길찾기 지도(네브 메쉬)는 지형을 대충 본뜬 것이라 실제 땅보다 10~20cm 높거나 낮을 수 있고, 전차는 그 높이를 따라가서
    /// 궤도가 땅에 묻히거나 떠 보임 → 지형 높이와의 차이만큼 길찾기 높이 보정값을 고침 (길찾기가 꺼져 있으면 위치를 직접)
    /// </summary>
    private void SettleOnGround(Transform tank)
    {
        if (tank == null) return;
        Vector3 pos = tank.position;
        float groundY = float.NaN;
        foreach (var terrain in Terrain.activeTerrains)
        {
            if (terrain == null || terrain.terrainData == null) continue;
            Vector3 o = terrain.transform.position, size = terrain.terrainData.size;
            if (pos.x < o.x || pos.z < o.z || pos.x > o.x + size.x || pos.z > o.z + size.z) continue;
            groundY = terrain.SampleHeight(pos) + o.y;
            break;
        }
        if (float.IsNaN(groundY)) return;
        float err = Mathf.Clamp(groundY - pos.y, -0.5f, 0.5f);
        if (Mathf.Abs(err) < 0.004f) return;
        if (_agent != null && _agent.enabled && _agent.isOnNavMesh) _agent.baseOffset += err;
        else tank.position = pos + Vector3.up * err;
    }

    private static Vector3 Ground(Vector3 p, float height)
    {
        if (Physics.Raycast(p + Vector3.up * 30f, Vector3.down, out RaycastHit h, 60f, ~0, QueryTriggerInteraction.Ignore))
            return new Vector3(p.x, h.point.y + height, p.z);
        return p + Vector3.up * height;
    }

    // 시동(engine_start) 뒤로 디젤 엔진 울림(engine_loop)이 이어짐. 타이거·T-34와 다른 소리
    private AudioSource _engineLoop;
    private float _loopStartAt = -1f, _loopT;

    private void EngineStart()
    {
        const float pitch = 0.8f;   // 중전차라 낮고 묵직하게
        var clip = Resources.Load<AudioClip>("Cutscene/engine_start");
        if (clip != null)
        {
            var src = new GameObject("CutsceneEngine").AddComponent<AudioSource>();
            src.spatialBlend = 0f; src.volume = 1f; src.pitch = pitch;
            src.PlayOneShot(clip);
            Destroy(src.gameObject, clip.length / pitch + 0.5f);
        }
        var loop = Resources.Load<AudioClip>("Cutscene/engine_loop");
        if (loop == null) return;
        _engineLoop = gameObject.AddComponent<AudioSource>();
        _engineLoop.clip = loop; _engineLoop.loop = true; _engineLoop.spatialBlend = 0f;
        _engineLoop.volume = 0f; _engineLoop.pitch = 0.6f;
        _loopStartAt = clip != null ? clip.length / pitch * 0.6f : 0f;
        _loopT = 0f;
    }

    /// <summary>디젤 울림: 시동이 걸릴 즈음 커지며 회전수가 올라갔다가(으르렁) 묵직하게 가라앉음. fade = 0~1 바깥 페이드</summary>
    private static float RevCurve(float lt) => lt < 0f ? 0f : Mathf.Exp(-Mathf.Pow((lt - 0.9f) / 0.7f, 2f));

    /// <summary>시동 후 sinceStart초 지점의 엔진 회전수(0~1). 디젤 울림 소리가 있으면 그 피치와 같은 곡선, 없으면 비슷한 시점으로</summary>
    private float EngineRev(float sinceStart)
    {
        if (sinceStart < 0f) return 0f;
        float loopAt = _engineLoop != null ? _loopStartAt : 1.5f;
        return RevCurve(sinceStart - loopAt);
    }

    private void UpdateEngineLoop(float fade)
    {
        if (_engineLoop == null) return;
        _loopT += Time.unscaledDeltaTime;
        float lt = _loopT - _loopStartAt;
        if (lt < 0f) return;
        if (!_engineLoop.isPlaying) _engineLoop.Play();
        float rev = RevCurve(lt);      // 한 번 으르렁
        _engineLoop.pitch = 0.62f + 0.22f * rev;
        _engineLoop.volume = Mathf.Clamp01(lt / 0.5f) * (0.7f + 0.3f * rev) * fade;
    }

    /// <summary>
    /// 쌍안경 시점에서 IS-2가 건물·나무에 가려지면 시점을 조금씩 높여(최대 +16m) 보이는 자리를 찾음.
    /// 우리 전차 자신은 건너뛰도록 5m 앞에서부터 확인. 끝까지 가려지면 가장 높은 자리.
    /// </summary>
    private static Vector3 ClearViewpoint(Vector3 viewer, Transform tank)
    {
        Vector3 target = tank.position + Vector3.up * 1.8f;
        for (float h = 0f; h <= 16f; h += 2f)
        {
            Vector3 from = viewer + Vector3.up * h;
            Vector3 dir = (target - from).normalized;
            if (!Physics.Linecast(from + dir * 5f, target, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore) || hit.transform.IsChildOf(tank))
                return from;
        }
        return viewer + Vector3.up * 16f;
    }

    // ── 큐폴라·해치 ─────────────────────────────────────
    /// <summary>포탑 콜라이더에 위에서 광선을 쏴서 왼쪽 뒤에서 가장 높이 솟은 곳(큐폴라 윗면)을 찾음 (월드 좌표)</summary>
    private static Vector3 CupolaTop(Transform turret, Vector3 fwd, Vector3 right, out float radius)
    {
        radius = 0.3f;
        var col = turret.GetComponent<MeshCollider>();
        if (col != null && col.enabled && col.sharedMesh != null)
        {
            Bounds b = col.bounds;
            float half = Mathf.Max(b.extents.x, b.extents.z);
            const int N = 44;
            var hits = new List<Vector3>();
            float maxH = float.MinValue;
            for (int i = 0; i < N; i++)
                for (int j = 0; j < N; j++)
                {
                    float u = Mathf.Lerp(-1f, 0.1f, i / (N - 1f));     // 왼쪽~가운데
                    float v = Mathf.Lerp(-1f, 0.35f, j / (N - 1f));    // 뒤~가운데 조금 앞
                    Vector3 p = b.center + right * (u * half) + fwd * (v * half) + Vector3.up * (b.extents.y + 1f);
                    if (col.Raycast(new Ray(p, Vector3.down), out RaycastHit h, b.size.y + 2f))
                    {
                        hits.Add(h.point);
                        if (h.point.y > maxH) maxH = h.point.y;
                    }
                }
            if (hits.Count > 0)
            {
                Vector3 sum = Vector3.zero; int n = 0;
                foreach (var h in hits) if (h.y > maxH - 0.1f) { sum += h; n++; }
                Vector3 c = sum / n;
                float cell = (1.1f * half / (N - 1f)) * (1.35f * half / (N - 1f));
                radius = Mathf.Clamp(Mathf.Sqrt(n * cell / Mathf.PI), 0.24f, 0.36f);
                // 높이는 가장 높이 튀어나온 점(잠망경 등)이 아니라 뚜껑이 놓일 가운데 표면에 맞춤 → 공중에 뜨지 않게
                float y = maxH;
                if (col.Raycast(new Ray(new Vector3(c.x, b.max.y + 1f, c.z), Vector3.down), out RaycastHit mid, b.size.y + 2f)) y = mid.point.y;
                else
                {
                    var ys = new List<float>();
                    foreach (var h in hits) if (h.y > maxH - 0.1f && (new Vector2(h.x - c.x, h.z - c.z)).magnitude < radius) ys.Add(h.y);
                    if (ys.Count > 0) { ys.Sort(); y = ys[ys.Count / 2]; }
                }
                return new Vector3(c.x, y, c.z);
            }
        }
        // 콜라이더가 없으면 메시 범위로 추정
        var mf = turret.GetComponent<MeshFilter>();
        if (mf == null || mf.sharedMesh == null) return turret.TransformPoint(new Vector3(-0.45f, 0.75f, -0.4f));
        var mb = mf.sharedMesh.bounds;
        return turret.TransformPoint(new Vector3(mb.min.x + mb.size.x * 0.3f, mb.max.y, mb.center.z - mb.size.z * 0.18f));
    }

    private Transform BuildHatch(Transform turret, Vector3 cupTop, float r, Vector3 fwd, out Quaternion open, out Quaternion closed)
    {
        var hinge = new GameObject("CutsceneHatchHinge").transform;
        hinge.SetPositionAndRotation(cupTop + Vector3.up * 0.006f - fwd * r, Quaternion.LookRotation(fwd, Vector3.up));   // 큐폴라 뒤쪽 가장자리
        hinge.SetParent(turret, true);
        closed = hinge.localRotation;
        open = closed * Quaternion.Euler(-100f, 0f, 0f);    // 뒤로 젖혀 세운 상태
        hinge.localRotation = open;

        var lid = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        lid.name = "Lid";
        Destroy(lid.GetComponent<Collider>());
        lid.transform.SetParent(hinge, false);
        lid.transform.localPosition = new Vector3(0f, 0f, r);
        lid.transform.localScale = new Vector3(r * 1.96f, 0.006f, r * 1.96f);   // 두께 1.2cm, 아랫면이 표면에 닿음
        // 뚜껑 가운데 볼록한 판 + 손잡이
        var boss = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Destroy(boss.GetComponent<Collider>());
        boss.transform.SetParent(lid.transform, false);
        boss.transform.localPosition = new Vector3(0f, 2.4f, 0f);
        boss.transform.localScale = new Vector3(0.6f, 1.6f, 0.6f);
        var grip = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(grip.GetComponent<Collider>());
        grip.transform.SetParent(hinge, false);
        grip.transform.localPosition = new Vector3(0f, -0.018f, r * 1.55f);
        grip.transform.localScale = new Vector3(0.12f, 0.025f, 0.025f);

        var tr = turret.GetComponent<MeshRenderer>();
        if (tr != null)
            foreach (var mr in hinge.GetComponentsInChildren<MeshRenderer>()) mr.sharedMaterial = tr.sharedMaterial;
        return hinge;   // 컷씬 뒤에도 닫힌 채로 남김 (IS-2 모델에 뚜껑이 따로 없음)
    }

    // ── 전차장 ──────────────────────────────────────────
    private class ArmRig { public Transform upper, fore, hand; public Quaternion upperRest, foreRest; }

    private Transform BuildCrew(Transform turret, Vector3 cupTop, Vector3 fwd, out ArmRig armL, out ArmRig armR, out Transform chest, out Transform head)
    {
        armL = armR = null; chest = head = null;
        var prefab = Resources.Load<GameObject>("Cutscene/SovietCrew");
        if (prefab == null) return null;
        var go = Instantiate(prefab);
        go.name = "CutsceneSovietCommander";
        foreach (var an in go.GetComponentsInChildren<Animator>(true)) an.enabled = false;
        foreach (var c in go.GetComponentsInChildren<Collider>(true)) Destroy(c);
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
                if (mats[i] != null && lit != null && !mats[i].shader.name.StartsWith("Universal Render Pipeline")) mats[i] = ToUrp(mats[i], lit);
            r.sharedMaterials = mats;
        }

        var root = go.transform;
        Transform hips = FindDeep(root, "Spine1");
        chest = FindDeep(root, "Spine4") ?? FindDeep(root, "Spine3");
        head = FindDeep(root, "Head");
        armL = MakeArm(root, "L"); armR = MakeArm(root, "R");

        // 모델이 바라보는 방향 = (오른어깨 - 왼어깨) × 위. 그 방향을 포탑 정면에 맞춤 (모델 축이 어떻든 앞을 보게)
        root.rotation = Quaternion.identity;
        if (armL != null && armR != null)
        {
            Vector3 face = Flat(Vector3.Cross(armR.upper.position - armL.upper.position, Vector3.up));
            root.rotation = Quaternion.FromToRotation(face, fwd) * root.rotation;
        }
        else root.rotation = Quaternion.LookRotation(fwd, Vector3.up);
        // 가슴 위만 해치 밖으로 (허리를 큐폴라 윗면보다 0.5m 아래)
        if (hips != null) root.position += (cupTop - Vector3.up * 0.5f) - hips.position;
        root.SetParent(turret, true);
        if (armL != null) { armL.upperRest = armL.upper.localRotation; armL.foreRest = armL.fore.localRotation; }
        if (armR != null) { armR.upperRest = armR.upper.localRotation; armR.foreRest = armR.fore.localRotation; }
        return root;
    }

    private Transform BuildBinoculars()
    {
        var root = new GameObject("CutsceneBinoculars").transform;
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        Material m = null;
        if (lit != null) { m = new Material(lit); m.SetColor("_BaseColor", new Color(0.07f, 0.07f, 0.06f)); m.SetFloat("_Smoothness", 0.35f); _owned.Add(m); }
        foreach (float x in new[] { -0.036f, 0.036f })
        {
            var tube = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(tube.GetComponent<Collider>());
            tube.transform.SetParent(root, false);
            tube.transform.localPosition = new Vector3(x, 0f, 0f);
            tube.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            tube.transform.localScale = new Vector3(0.05f, 0.06f, 0.05f);
            if (m != null) tube.GetComponent<MeshRenderer>().sharedMaterial = m;
        }
        var bridge = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(bridge.GetComponent<Collider>());
        bridge.transform.SetParent(root, false);
        bridge.transform.localScale = new Vector3(0.07f, 0.02f, 0.06f);
        if (m != null) bridge.GetComponent<MeshRenderer>().sharedMaterial = m;
        return root;
    }

    private static ArmRig MakeArm(Transform root, string side)
    {
        var a = new ArmRig { upper = FindDeep(root, "Upperarm." + side), fore = FindDeep(root, "Lowerarm." + side), hand = FindDeep(root, "Hand." + side) };
        if (a.upper == null || a.fore == null || a.hand == null) return null;
        return a;
    }

    /// <summary>
    /// 두 뼈 IK. 모델이 T자 자세라 그대로 당기면 팔이 꼬이므로, 먼저 팔을 몸 옆으로 내린 자세로 만든 뒤 목표로 뻗음.
    /// 팔꿈치는 아래·바깥·조금 뒤로.
    /// </summary>
    private static void PoseArm(ArmRig arm, Vector3 target, float side, Vector3 bodyRight, Vector3 bodyFwd)
    {
        arm.upper.localRotation = arm.upperRest;
        arm.fore.localRotation = arm.foreRest;
        Vector3 outward = bodyRight * side;
        Vector3 hangDir = (Vector3.down * 0.9f + outward * 0.3f + bodyFwd * 0.15f).normalized;
        Vector3 S = arm.upper.position, E = arm.fore.position, W = arm.hand.position;
        arm.upper.rotation = Quaternion.FromToRotation(E - S, hangDir) * arm.upper.rotation;
        E = arm.fore.position; W = arm.hand.position;
        arm.fore.rotation = Quaternion.FromToRotation(W - E, hangDir) * arm.fore.rotation;

        S = arm.upper.position; E = arm.fore.position; W = arm.hand.position;
        float L1 = (E - S).magnitude, L2 = (W - E).magnitude;
        Vector3 toT = target - S;
        float d = Mathf.Clamp(toT.magnitude, 0.05f, L1 + L2 - 0.001f);
        Vector3 dir = toT.normalized;
        float a = (L1 * L1 + d * d - L2 * L2) / (2f * d);
        float h = Mathf.Sqrt(Mathf.Max(0f, L1 * L1 - a * a));
        Vector3 pole = Vector3.ProjectOnPlane(Vector3.down + outward * 0.7f - bodyFwd * 0.2f, dir).normalized;
        Vector3 elbow = S + dir * a + pole * h;
        arm.upper.rotation = Quaternion.FromToRotation(E - S, elbow - S) * arm.upper.rotation;
        E = arm.fore.position; W = arm.hand.position;
        arm.fore.rotation = Quaternion.FromToRotation(W - E, (S + dir * d) - E) * arm.fore.rotation;
    }

    private Material ToUrp(Material src, Shader lit)
    {
        var m = new Material(lit) { name = src.name + "_Cutscene" };
        if (src.HasProperty("_MainTex") && src.mainTexture != null) m.SetTexture("_BaseMap", src.mainTexture);
        if (src.HasProperty("_BumpMap") && src.GetTexture("_BumpMap") != null) { m.SetTexture("_BumpMap", src.GetTexture("_BumpMap")); m.EnableKeyword("_NORMALMAP"); }
        m.SetColor("_BaseColor", src.HasProperty("_Color") ? src.color : Color.white);
        m.SetFloat("_Smoothness", 0.2f); m.SetFloat("_Metallic", 0f);
        _owned.Add(m);
        return m;
    }

    // ── 화면 연출 ───────────────────────────────────────
    /// <summary>채도를 낮추고 대비를 올린 묵직한 색감 + 비네트</summary>
    private Volume BuildGrade()
    {
        var vol = gameObject.AddComponent<Volume>();
        vol.isGlobal = true; vol.priority = 100f; vol.weight = 0f;
        var prof = ScriptableObject.CreateInstance<VolumeProfile>();
        _owned.Add(prof);
        var ca = prof.Add<ColorAdjustments>(true);
        ca.saturation.Override(-45f); ca.contrast.Override(22f); ca.postExposure.Override(-0.2f);
        ca.colorFilter.Override(new Color(1f, 0.95f, 0.86f));
        var vg = prof.Add<Vignette>(true);
        vg.intensity.Override(0.42f); vg.smoothness.Override(0.5f);
        vol.sharedProfile = prof;
        return vol;
    }

    private static Image Fader(Transform parent)
    {
        var go = new GameObject("Fader", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var r = (RectTransform)go.transform;
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.sizeDelta = Vector2.zero;
        var img = go.GetComponent<Image>(); img.color = Color.black; img.raycastTarget = false;
        return img;
    }

    // ── 공통 ────────────────────────────────────────────
    private static Transform FindDeep(Transform root, string name)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
        return null;
    }
    private static Transform FindByContains(Transform root, string part)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name.Contains(part) && t.GetComponent<MeshFilter>() != null) return t;
        return null;
    }

    private static string Type(string s, float time, float cps)
    {
        if (string.IsNullOrEmpty(s) || time <= 0f) return "";
        return s.Substring(0, Mathf.Clamp(Mathf.FloorToInt(time * cps), 0, s.Length));
    }

    private static RectTransform Bar(Transform parent, bool top)
    {
        var go = new GameObject(top ? "BarTop" : "BarBottom", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var r = (RectTransform)go.transform;
        r.anchorMin = new Vector2(0f, top ? 1f : 0f); r.anchorMax = new Vector2(1f, top ? 1f : 0f);
        r.pivot = new Vector2(0.5f, top ? 1f : 0f); r.sizeDelta = Vector2.zero;
        var img = go.GetComponent<Image>(); img.color = Color.black; img.raycastTarget = false;
        return r;
    }

    private void Restore()
    {
        foreach (var c in _hidden) if (c != null) c.enabled = true;
        _hidden.Clear();
        foreach (var b in _paused) if (b != null) b.enabled = true;
        _paused.Clear();
        if (_agent != null && _agent.enabled && _agent.isOnNavMesh) _agent.isStopped = false;
        PlayerTankSoundController.CutsceneMute = false;
        if (CrewSubtitleOverlay.Instance != null) CrewSubtitleOverlay.Instance.SetSortingOrder(20000);   // 씬 닫힐 때 새로 만들지 않게
        Active = false;
    }

    private void OnDestroy()
    {
        if (Active)
        {
            if (Time.timeScale == SlowMo) Time.timeScale = 1f;
            Restore();
        }
        foreach (var o in _owned) if (o != null) Destroy(o);
    }
}
