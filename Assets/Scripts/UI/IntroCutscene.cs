using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// 게임 시작 컷씬 (작전 지령 → 검은 화면의 조작 교범 → 이 컷씬 → 인게임).
///  ① 해치: 닫혀 있던 큐폴라 뚜껑이 열리고 우리 티거 전차장이 천천히 올라옴
///  ② 쌍안경: 쌍안경을 눈에 대고 전장을 한번 스윽 훑어봄
///  ③ 무전: 한 손은 쌍안경을 쥔 채, 다른 손으로 헤드셋을 누르며 "전원 전투 준비" (무전 효과)
///  ④ 전환: 카메라가 전차장 눈높이(인게임 1인칭 시점)로 천천히 들어가며 검은 띠가 걷히고 그대로 게임 시작
/// 컷씬 동안 적 AI 멈춤, 플레이어 입력·다른 자막·승무원 무전 막음. 끝나면 나머지 승무원 "준비 완료" 보고가 이어짐.
/// 전차장 모델: Resources/Title/CommanderFP (인게임 1인칭 몸과 같은 모델). Space로 건너뛰기.
/// </summary>
public class IntroCutscene : MonoBehaviour
{
    public static bool Active { get; private set; }
    /// <summary>컷씬에서 전차장의 "전투 준비" 대사를 이미 했는지 (시작 보고 순서에서 중복 재생 안 함)</summary>
    public static bool CommanderLineDone { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { Active = false; CommanderLineDone = false; }

    private const float BarHeight = 120f;
    private const float FadeIn = 0.9f;
    private const float ShotB = 4.0f;    // 쌍안경 샷 시작
    private const float ShotC = 8.2f;    // 무전 샷 시작
    private const float GlideTime = 2.2f;

    /// <summary>플레이어 전차가 있으면 컷씬을 시작하고 true. 처음부터 화면은 검게(교범 아래에서 시작해 교범이 걷히면 보임)</summary>
    public static bool Play(System.Action onDone)
    {
        var player = GameObject.FindWithTag("Player");
        if (player == null || Active) return false;
        Active = true;
        var c = new GameObject("IntroCutscene").AddComponent<IntroCutscene>();
        c.StartCoroutine(c.Run(player.transform, onDone));
        return true;
    }

    private readonly List<Canvas> _hidden = new List<Canvas>();
    private readonly List<Behaviour> _paused = new List<Behaviour>();
    private readonly List<NavMeshAgent> _agents = new List<NavMeshAgent>();
    private readonly List<Object> _owned = new List<Object>();
    private bool _debugHudWasShown;
    private Text _line; private CanvasGroup _lineCg; private float _lineFrom, _lineUntil;

    private class ArmRig
    {
        public Transform upper, fore, hand, end;
        public Quaternion upperRest, foreRest;
        public float side;
        public Vector3 fingerLocal = Vector3.up, palmLocal = Vector3.forward;   // 손 뼈 기준 손가락 방향·손바닥 방향
    }

    private IEnumerator Run(Transform tank, System.Action onDone)
    {
        PlayerTankSoundController.CutsceneMute = true;
        FirstPersonCommanderBody.HiddenByCutscene = true;

        // 화면: 검은 화면에서 시작 (교범 바로 아래 순서 → 교범이 걷히면 이 검은 화면이 보임)
        var cg = RuntimeUIKit.CreateCanvas("IntroCutsceneCanvas", 20400, transform);
        cg.blocksRaycasts = false;
        var top = Bar(cg.transform, true); var bottom = Bar(cg.transform, false);
        _line = RuntimeUIKit.AddText(cg.transform, "", 30, Color.white, new Vector2(0f, -480f), new Vector2(1500f, 60f), TextAnchor.MiddleCenter);
        _line.supportRichText = true;
        var lo = _line.gameObject.AddComponent<Outline>(); lo.effectColor = new Color(0, 0, 0, 0.9f); lo.effectDistance = new Vector2(1f, -1f);
        _lineCg = _line.gameObject.AddComponent<CanvasGroup>(); _lineCg.alpha = 0f;
        var skipT = RuntimeUIKit.AddText(cg.transform, "Space  건너뛰기", 16, new Color(1f, 1f, 1f, 0.45f), new Vector2(780f, -505f), new Vector2(300f, 30f), TextAnchor.MiddleRight);
        var fader = Fader(cg.transform);
        top.sizeDelta = bottom.sizeDelta = new Vector2(0f, BarHeight);

        // 교범·자막 외 화면 UI 숨김, 디버그 표시 끔
        foreach (var c in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
        {
            if (!c.enabled || !c.isRootCanvas || c.renderMode != RenderMode.ScreenSpaceOverlay) continue;
            if (c.transform.IsChildOf(transform) || c.GetComponentInParent<ControlsManualUI>() != null) continue;
            c.enabled = false; _hidden.Add(c);
        }
        if (ModuleDebugHUD.Instance != null) { _debugHudWasShown = ModuleDebugHUD.Instance.show; ModuleDebugHUD.Instance.show = false; }
        CrewSubtitleOverlay.Instance?.ClearAll();

        // 적 AI 멈춤
        foreach (var b in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            if (b.enabled && (b is TankAIController || b is TankAIDriver || b is TankAIGunner)) { b.enabled = false; _paused.Add(b); }
        foreach (var a in FindObjectsByType<NavMeshAgent>(FindObjectsSortMode.None))
            if (a.enabled && a.isOnNavMesh && !a.transform.IsChildOf(tank)) { a.isStopped = true; _agents.Add(a); }

        // 카메라 (메인 위에 그림)
        var cc = CameraController.cameraInstance != null ? CameraController.cameraInstance : FindAnyObjectByType<CameraController>();
        Camera main = cc != null ? cc.Cam : Camera.main;
        var cam = new GameObject("IntroCamera").AddComponent<Camera>();
        cam.transform.SetParent(transform, false);
        if (main != null) { cam.CopyFrom(main); cam.depth = main.depth + 10f; }
        cam.nearClipPlane = 0.05f;
        var data = cam.GetUniversalAdditionalCameraData();
        if (data != null) data.renderPostProcessing = true;

        // 기준: 인게임 1인칭 카메라(= 해치에 선 전차장 눈)
        var gunner = tank.GetComponentInChildren<GunnerController>() ?? FindAnyObjectByType<GunnerController>();
        Transform turret = gunner != null && gunner.TurretTransform != null ? gunner.TurretTransform : tank;
        Vector3 eyeW = main != null ? main.transform.position : tank.position + Vector3.up * 3.3f;
        Vector3 fwd = Flat(main != null ? main.transform.forward : tank.forward), right = Vector3.Cross(Vector3.up, fwd);
        // 실제 큐폴라(포탑 메시에서 가장 높이 솟은 원통) 중심·윗면을 찾음 → 전차장을 그 한가운데에
        Vector3 rim;
        float cupR = 0.31f;
        if (!FindCupola(tank, eyeW, out rim, out cupR)) rim = new Vector3(eyeW.x, RimHeight(turret, eyeW), eyeW.z);
        Vector3 rimL = turret.InverseTransformPoint(rim);
        Vector3 fwdL = turret.InverseTransformDirection(fwd);

        var hinge = BuildHatch(turret, rim, fwd, Mathf.Min(cupR, 0.27f), out Quaternion lidOpen, out Quaternion lidClosed);
        var cmd = BuildCommander(turret, fwd, out ArmRig armL, out ArmRig armR, out Transform chest, out Transform head, out Vector3 eyeOffset, out Vector3 hipsOffset);
        Quaternion chestRest = chest != null ? chest.localRotation : Quaternion.identity;
        var bino = BuildBinoculars();

        // 대사 (컷씬 대사 = 시작 보고의 전차장 "전원 전투 준비")
        var snd = FindAnyObjectByType<PlayerTankSoundController>();
        AudioClip lineClip = snd != null ? snd.CommanderReadyClip : null;
        string speaker = "전차장", lineText = "전원 전투 준비!";
        var subMgr = FindAnyObjectByType<CrewSubtitleManager>();
        if (subMgr != null && subMgr.TryGetLine(CrewSubtitleCue.CommanderReady, out var sp, out var ln)) { speaker = sp; lineText = ln; }
        const float earAt = 8.4f, sayAt = 8.95f;
        float lineEnd = sayAt + 0.15f + (lineClip != null ? lineClip.length : 2.0f);
        float glideAt = Mathf.Max(11.6f, lineEnd + 0.7f);
        float total = glideAt + GlideTime;

        float t = 0f; bool said = false, engineStarted = false;
        Vector3 glideFromPos = Vector3.zero; Quaternion glideFromRot = Quaternion.identity; float glideFromFov = 40f; bool glideSet = false;
        while (t < total)
        {
            if (PauseMenuUI.IsOpen) { yield return null; continue; }
            t += Time.unscaledDeltaTime;
            if (tank == null) break;
            if (t > 1.5f && t < glideAt && Input.GetKeyDown(KeyCode.Space)) { t = glideAt; said = true; }
            if (!engineStarted && t > 0.2f) { engineStarted = true; PlayerTankSoundController.HoldEngineStart = false; }   // 컷씬 초반 시동

            Vector3 rimW = turret.TransformPoint(rimL);
            Vector3 f = Flat(turret.TransformDirection(fwdL)), r = Vector3.Cross(Vector3.up, f);

            // ── 전차장 연기 ──
            float rise = S(t, 1.1f, 3.4f);                                    // 해치에서 올라옴
            float lift = S(t, ShotB + 0.3f, ShotB + 0.9f) * (1f - S(t, ShotC - 0.5f, ShotC + 0.1f) * 0.75f);   // 눈으로 → 가슴께(한 손으로 쥠)
            float scan = Mathf.Lerp(-28f, 26f, S(t, ShotB + 1.0f, ShotB + 3.6f)) * S(t, ShotB + 0.6f, ShotB + 1.2f) * (1f - S(t, ShotC - 0.6f, ShotC));
            float ear = S(t, earAt, earAt + 0.45f) * (1f - S(t, lineEnd + 0.15f, lineEnd + 0.6f));   // 오른손 헤드셋
            float twoHands = 1f - S(t, ShotC - 0.5f, ShotC);                  // 쌍안경을 두 손 → 한 손
            float grabBino = S(t, ShotB, ShotB + 0.35f);

            if (hinge != null)
            {
                float open = S(t, 0.55f, 1.35f);
                float bounce = Mathf.Sin(Mathf.Clamp01((t - 1.35f) / 0.35f) * Mathf.PI) * 0.05f;
                hinge.localRotation = Quaternion.SlerpUnclamped(lidClosed, lidOpen, open - bounce);
            }
            if (cmd != null)
            {
                Vector3 eyeNow = main != null ? main.transform.position : eyeW;   // 전차가 흔들려도 인게임 눈높이를 따라감
                cmd.rotation = Quaternion.LookRotation(f, Vector3.up);
                // 허리는 해치 한가운데, 눈높이는 인게임 시점과 같게
                Vector3 hipW = cmd.rotation * hipsOffset, eyeO = cmd.rotation * eyeOffset;
                Vector3 pc = new Vector3(rimW.x - hipW.x, eyeNow.y - eyeO.y, rimW.z - hipW.z);
                cmd.position = pc - Vector3.up * (1.45f * (1f - rise));

                Vector3 look = Quaternion.AngleAxis(scan, Vector3.up) * f, lookR = Vector3.Cross(Vector3.up, look);
                if (chest != null)
                {
                    chest.localRotation = chestRest;
                    chest.rotation = Quaternion.AngleAxis(scan * 0.85f, Vector3.up) * chest.rotation;
                }
                if (head != null && bino != null)
                {
                    Vector3 eyes = head.position + Vector3.up * 0.13f + look * 0.10f;
                    Vector3 atEyes = eyes + look * 0.09f;
                    Vector3 atChest = (chest != null ? chest.position : head.position - Vector3.up * 0.4f) + look * 0.2f + Vector3.up * 0.05f - lookR * 0.1f;
                    bino.gameObject.SetActive(grabBino > 0.01f);
                    bino.position = Vector3.Lerp(atChest, atEyes, lift);
                    bino.rotation = Quaternion.LookRotation(Vector3.Slerp(Quaternion.AngleAxis(-35f, lookR) * look, look, lift), Vector3.up);

                    Vector3 rimHandR = rimW + r * (cupR * 0.95f) + f * (cupR * 0.4f) + Vector3.up * 0.03f;
                    Vector3 rimHandL = rimW - r * (cupR * 0.95f) + f * (cupR * 0.4f) + Vector3.up * 0.03f;
                    Vector3 gripL = bino.position - lookR * 0.07f - Vector3.up * 0.03f - look * 0.03f;
                    Vector3 gripR = bino.position + lookR * 0.07f - Vector3.up * 0.03f - look * 0.03f;
                    Vector3 earR = head.position + lookR * 0.11f + Vector3.up * 0.03f - look * 0.02f;

                    // 왼손: 테두리 → 쌍안경 (계속 쥠)
                    Vector3 tL = Vector3.Lerp(rimHandL, gripL, grabBino);
                    // 오른손: 테두리 → 쌍안경 → (한 손으로 넘김) 테두리 → 헤드셋 → 테두리
                    Vector3 tR = Vector3.Lerp(rimHandR, gripR, grabBino * twoHands);
                    tR = Vector3.Lerp(tR, earR, ear);
                    // 팔꿈치: 타이틀 전차장처럼 아래로, 몸 가까이 (옆으로 날개처럼 벌리지 않게)
                    Vector3 poleDown(float side) => -Vector3.up + lookR * side * 0.3f + look * 0.15f;
                    // 헤드셋 누를 때만 팔꿈치가 살짝 옆·아래로
                    Vector3 poleEar(float side) => -Vector3.up * 0.8f + lookR * side * 0.55f + look * 0.1f;
                    if (armL != null) PoseArm(armL, tL, poleDown(armL.side));
                    if (armR != null) PoseArm(armR, tR, Vector3.Lerp(poleDown(armR.side), poleEar(armR.side), ear));

                    // 손바닥: 테두리는 아래로 짚고, 쌍안경은 양쪽에서 안쪽으로 감싸고, 헤드셋은 귀 쪽으로
                    Vector3 palmBinoL = (lookR * 0.8f + Vector3.up * 0.3f).normalized, palmBinoR = (-lookR * 0.8f + Vector3.up * 0.3f).normalized;
                    if (armL != null) RollForearm(armL, Vector3.Slerp(Vector3.down, palmBinoL, grabBino));
                    if (armR != null)
                    {
                        float hold = grabBino * twoHands;
                        Vector3 pr = Vector3.Slerp(Vector3.down, palmBinoR, hold);
                        RollForearm(armR, Vector3.Slerp(pr, -lookR, ear));
                    }

                }
            }
            if (!said && t >= sayAt)
            {
                said = true;
                CommanderLineDone = true;
                if (lineClip != null && snd != null) snd.PlayRadioLineDirect(lineClip, speaker, null, null);
                ShowLine(speaker, lineText, 0.15f, (lineClip != null ? lineClip.length : 2.0f) + 0.3f);
            }

            // ── 카메라 ──
            Vector3 pos, focus; float fov;
            Vector3 headP = head != null ? head.position : rimW + Vector3.up * 0.8f;
            if (t < ShotB)
            {
                // ① 포탑 왼쪽 앞 낮은 곳에서 해치를 올려다봄
                float k = t / ShotB;
                pos = rimW + f * Mathf.Lerp(2.4f, 2.1f, k) - r * Mathf.Lerp(2.3f, 2.0f, k) + Vector3.up * Mathf.Lerp(-0.15f, 0.05f, k);
                focus = rimW + Vector3.up * Mathf.Lerp(0.15f, 0.65f, rise);
                fov = 42f;
            }
            else if (t < ShotC)
            {
                // ② 오른쪽 앞에서 천천히 돌며 쌍안경으로 훑는 모습
                float k = (t - ShotB) / (ShotC - ShotB);
                Vector3 dir = Quaternion.AngleAxis(Mathf.Lerp(48f, 32f, k), Vector3.up) * f;
                pos = rimW + dir * Mathf.Lerp(3.8f, 3.3f, k) + Vector3.up * Mathf.Lerp(0.75f, 0.6f, k);
                focus = headP - Vector3.up * 0.05f;
                fov = Mathf.Lerp(38f, 34f, k);
            }
            else if (t < glideAt)
            {
                // ③ 정면 조금 왼쪽에서 다가가며 헤드셋을 누르고 명령
                float k = (t - ShotC) / (glideAt - ShotC);
                pos = rimW + f * Mathf.Lerp(1.9f, 1.5f, k) - r * Mathf.Lerp(0.8f, 0.6f, k) + Vector3.up * Mathf.Lerp(0.45f, 0.5f, k);
                focus = headP - Vector3.up * 0.12f;
                fov = 36f;
            }
            else
            {
                // ④ 전차장 눈높이(인게임 시점)로 들어감
                if (!glideSet) { glideSet = true; glideFromPos = cam.transform.position; glideFromRot = cam.transform.rotation; glideFromFov = cam.fieldOfView; }
                float k = Mathf.SmoothStep(0f, 1f, (t - glideAt) / GlideTime);
                Vector3 toPos = main != null ? main.transform.position : eyeW;
                Quaternion toRot = main != null ? main.transform.rotation : Quaternion.LookRotation(f);
                // 뒤 위로 살짝 돌아 들어가게 (전차장 머리를 통과하지 않게)
                Vector3 arc = (Vector3.up * 0.6f - f * 0.9f) * Mathf.Sin(k * Mathf.PI) * 0.8f;
                cam.transform.position = Vector3.Lerp(glideFromPos, toPos, k) + arc;
                cam.transform.rotation = Quaternion.Slerp(glideFromRot, toRot, k);
                cam.fieldOfView = Mathf.Lerp(glideFromFov, main != null ? main.fieldOfView : 60f, k);
                // 카메라가 전차장 머리에 거의 들어가면 1인칭 몸으로 바꿈
                if (k > 0.72f && cmd != null && cmd.gameObject.activeSelf)
                {
                    cmd.gameObject.SetActive(false);
                    if (bino != null) bino.gameObject.SetActive(false);
                    FirstPersonCommanderBody.HiddenByCutscene = false;
                }
                float barK = 1f - k;
                top.sizeDelta = bottom.sizeDelta = new Vector2(0f, BarHeight * barK);
                UpdateLine();
                skipT.enabled = false;
                fader.color = new Color(0f, 0f, 0f, 0f);
                yield return null;
                continue;
            }
            cam.fieldOfView = fov;
            cam.transform.position = pos;
            cam.transform.rotation = Quaternion.LookRotation(focus - pos, Vector3.up);

            fader.color = new Color(0f, 0f, 0f, 1f - Mathf.Clamp01(t / FadeIn) * Mathf.Clamp01(1f - Dip(t, ShotB) - Dip(t, ShotC)));
            skipT.enabled = t > 1.5f;
            UpdateLine();
            yield return null;
        }

        if (!said) CommanderLineDone = true;
        PlayerTankSoundController.HoldEngineStart = false;
        if (cmd != null) Destroy(cmd.gameObject);
        if (bino != null) Destroy(bino.gameObject);
        if (hinge != null) Destroy(hinge.gameObject);   // 1인칭으로 넘어간 뒤엔 뚜껑을 없앰
        Destroy(cam.gameObject);
        Restore();
        onDone?.Invoke();
        Destroy(gameObject);
    }

    // ── 대사 자막 (아래 검은 띠 한가운데) ─────────────────
    private void ShowLine(string speaker, string line, float delay, float duration)
    {
        string hex = ColorUtility.ToHtmlStringRGB(new Color(0.10f, 0.90f, 0.75f));
        _line.text = $"<color=#{hex}>{speaker}:</color> {line}";
        _lineFrom = Time.unscaledTime + delay;
        _lineUntil = _lineFrom + duration;
    }
    private void UpdateLine()
    {
        if (_lineCg == null) return;
        float now = Time.unscaledTime;
        _lineCg.alpha = Mathf.Clamp01((now - _lineFrom) / 0.15f) * Mathf.Clamp01((_lineUntil - now) / 0.3f);
    }

    // ── 만들기 ──────────────────────────────────────────
    /// <summary>해치 테두리 높이: 카메라 바로 아래 포탑 표면. 못 찾으면 눈높이 - 0.75m</summary>
    private static float RimHeight(Transform turret, Vector3 eye)
    {
        float best = float.MinValue;
        foreach (var h in Physics.RaycastAll(eye + Vector3.up * 2f, Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore))
            if (h.collider.transform.IsChildOf(turret.root) && h.point.y < eye.y - 0.3f && h.point.y > best) best = h.point.y;
        if (best == float.MinValue || best < eye.y - 1.2f) best = eye.y - 0.75f;
        return best;
    }

    private Transform BuildHatch(Transform turret, Vector3 rim, Vector3 fwd, float r, out Quaternion open, out Quaternion closed)
    {
        var hinge = new GameObject("IntroHatchHinge").transform;
        hinge.SetPositionAndRotation(rim + Vector3.up * 0.006f - fwd * r, Quaternion.LookRotation(fwd, Vector3.up));
        hinge.SetParent(turret, true);
        closed = hinge.localRotation;
        open = closed * Quaternion.Euler(-125f, 0f, 0f);   // 뒤로 많이 젖힘
        hinge.localRotation = closed;
        var lid = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        lid.name = "Lid";
        Destroy(lid.GetComponent<Collider>());
        lid.transform.SetParent(hinge, false);
        lid.transform.localPosition = new Vector3(0f, 0f, r);
        lid.transform.localScale = new Vector3(r * 1.96f, 0.008f, r * 1.96f);
        var tr = turret.GetComponentInChildren<MeshRenderer>();
        if (tr != null) lid.GetComponent<MeshRenderer>().sharedMaterial = tr.sharedMaterial;
        return hinge;
    }

    private static readonly string[] WeaponMeshes =
        { "Flammenwerfer", "K98", "Luger_P08", "MG42", "MP40", "Panzerfaust_launcher", "PanzerSchreck", "STG44" };

    private Transform BuildCommander(Transform turret, Vector3 fwd, out ArmRig armL, out ArmRig armR, out Transform chest, out Transform head, out Vector3 eyeOffset, out Vector3 hipsOffset)
    {
        armL = armR = null; chest = head = null; eyeOffset = new Vector3(0f, 1.0f, 0.1f); hipsOffset = Vector3.zero;
        var prefab = Resources.Load<GameObject>("Title/CommanderFP");
        if (prefab == null) return null;
        var go = Instantiate(prefab);
        go.name = "IntroCommander";
        foreach (var an in go.GetComponentsInChildren<Animator>(true)) an.enabled = false;
        foreach (var c in go.GetComponentsInChildren<Collider>(true)) Destroy(c);
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        foreach (var rr in go.GetComponentsInChildren<Renderer>(true))
        {
            if (System.Array.IndexOf(WeaponMeshes, rr.name) >= 0 || rr.name == "Helmet") { rr.enabled = false; continue; }
            if (rr is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;
            var mats = rr.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
                if (mats[i] != null && lit != null && !mats[i].shader.name.StartsWith("Universal Render Pipeline")) mats[i] = ToUrp(mats[i], lit);
            rr.sharedMaterials = mats;
        }
        var root = go.transform;
        root.SetPositionAndRotation(Vector3.zero, Quaternion.LookRotation(fwd, Vector3.up));
        chest = FindExact(root, "Bone.002");
        head = FindExact(root, "Bone.025") ?? FindExact(root, "Bone.024");
        var hips = FindExact(root, "Bone");
        if (hips != null) hipsOffset = Quaternion.Inverse(root.rotation) * (hips.position - root.position);
        var a = MakeArm(root, chest, "Bone.004", "Bone.006", "Bone.008");
        var b = MakeArm(root, chest, "Bone.005", "Bone.007", "Bone.009");
        if (a != null && b != null) { if (a.side > 0f) { armR = a; armL = b; } else { armR = b; armL = a; } }
        if (head != null)
        {
            Vector3 eye = head.position + Vector3.up * 0.07f + fwd * 0.09f;
            eyeOffset = Quaternion.Inverse(root.rotation) * (eye - root.position);
        }
        root.SetParent(turret, true);
        return root;
    }

    private static ArmRig MakeArm(Transform root, Transform chest, string upper, string fore, string hand)
    {
        var arm = new ArmRig { upper = FindExact(root, upper), fore = FindExact(root, fore), hand = FindExact(root, hand) };
        if (arm.upper == null || arm.fore == null || arm.hand == null || chest == null) return null;
        arm.upperRest = arm.upper.localRotation; arm.foreRest = arm.fore.localRotation;
        arm.side = Mathf.Sign(Vector3.Dot(arm.upper.position - chest.position, root.right));
        arm.end = FindExact(root, hand + "_end");
        // T자세(팔을 옆으로 뻗고 손바닥이 아래)에서 손가락·손바닥 방향을 손 뼈 기준으로 기억
        Vector3 finger = arm.end != null ? (arm.end.position - arm.hand.position) : (arm.hand.position - arm.fore.position);
        if (finger.sqrMagnitude > 1e-8f) arm.fingerLocal = Quaternion.Inverse(arm.hand.rotation) * finger.normalized;
        arm.palmLocal = arm.side > 0f ? Vector3.right : Vector3.left;
        return arm;
    }

    /// <summary>두 뼈 IK (타이틀 전차장과 같은 방식)</summary>
    private static void PoseArm(ArmRig arm, Vector3 target, Vector3 poleDir)
    {
        arm.upper.localRotation = arm.upperRest;
        arm.fore.localRotation = arm.foreRest;
        Vector3 S = arm.upper.position, E = arm.fore.position, W = arm.hand.position;
        float L1 = (E - S).magnitude, L2 = (W - E).magnitude;
        Vector3 toT = target - S;
        float d = Mathf.Clamp(toT.magnitude, 0.05f, L1 + L2 - 0.001f);
        Vector3 dir = toT.normalized;
        float a = (L1 * L1 + d * d - L2 * L2) / (2f * d);
        float h = Mathf.Sqrt(Mathf.Max(0f, L1 * L1 - a * a));
        Vector3 pole = Vector3.ProjectOnPlane(poleDir, dir).normalized;
        Vector3 elbow = S + dir * a + pole * h;
        arm.upper.rotation = Quaternion.FromToRotation(E - S, elbow - S) * arm.upper.rotation;
        E = arm.fore.position; W = arm.hand.position;
        arm.fore.rotation = Quaternion.FromToRotation(W - E, (S + dir * d) - E) * arm.fore.rotation;
    }

    /// <summary>아래팔을 팔꿈치→손목 축으로 굴려 손바닥이 palmDir 쪽을 보게 함. 손목·팔꿈치 위치는 그대로 (최대 ±110°)</summary>
    private static void RollForearm(ArmRig arm, Vector3 palmDir)
    {
        Vector3 axis = arm.hand.position - arm.fore.position;
        if (axis.sqrMagnitude < 1e-6f) return;
        axis.Normalize();
        Vector3 cur = Vector3.ProjectOnPlane(arm.hand.rotation * arm.palmLocal, axis);
        Vector3 want = Vector3.ProjectOnPlane(palmDir, axis);
        if (cur.sqrMagnitude < 1e-6f || want.sqrMagnitude < 1e-6f) return;
        float ang = Mathf.Clamp(Vector3.SignedAngle(cur, want, axis), -110f, 110f);
        arm.fore.rotation = Quaternion.AngleAxis(ang, axis) * arm.fore.rotation;
    }

    /// <summary>(사용 안 함) 손목을 직접 돌리는 방식 — 소매가 크게 꼬여서 뺌</summary>
    private static void OrientHand(ArmRig arm, Vector3 fingerDir, Vector3 palmDir)
    {
        Vector3 forearm = (arm.hand.position - arm.fore.position).normalized;
        Vector3 want = Vector3.Slerp(forearm, fingerDir.normalized, 0.7f);
        Vector3 cur = arm.hand.rotation * arm.fingerLocal;
        arm.hand.rotation = Quaternion.FromToRotation(cur, want) * arm.hand.rotation;
        Vector3 palm = Vector3.ProjectOnPlane(arm.hand.rotation * arm.palmLocal, want);
        Vector3 wantPalm = Vector3.ProjectOnPlane(palmDir, want);
        if (palm.sqrMagnitude > 1e-6f && wantPalm.sqrMagnitude > 1e-6f)
            arm.hand.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(palm, wantPalm, want), want) * arm.hand.rotation;
    }

    /// <summary>눈 위치 주변(±0.9m)에서 포탑 메시 콜라이더에 위에서 광선을 쏴, 가장 높이 솟은 부분(큐폴라 윗면)의 중심·높이·반지름을 구함</summary>
    private static bool FindCupola(Transform tank, Vector3 eye, out Vector3 top, out float radius)
    {
        top = eye; radius = 0.31f;
        var cols = new List<MeshCollider>();
        foreach (var mc in tank.GetComponentsInChildren<MeshCollider>())
            if (mc.enabled && mc.sharedMesh != null && mc.name.IndexOf("turret", System.StringComparison.OrdinalIgnoreCase) >= 0) cols.Add(mc);
        if (cols.Count == 0) return false;
        const int N = 40; const float half = 0.9f;
        var hits = new List<Vector3>(); float maxH = float.MinValue;
        for (int i = 0; i < N; i++)
            for (int j = 0; j < N; j++)
            {
                var o = new Vector3(eye.x + Mathf.Lerp(-half, half, i / (N - 1f)), eye.y + 1.5f, eye.z + Mathf.Lerp(-half, half, j / (N - 1f)));
                float best = float.MinValue; Vector3 bp = Vector3.zero;
                foreach (var c in cols)
                    if (c.Raycast(new Ray(o, Vector3.down), out RaycastHit h, 4f) && h.point.y > best && h.point.y < eye.y - 0.2f) { best = h.point.y; bp = h.point; }
                if (best > float.MinValue) { hits.Add(bp); if (best > maxH) maxH = best; }
            }
        if (hits.Count == 0) return false;
        Vector3 sum = Vector3.zero; int n = 0;
        foreach (var h in hits) if (h.y > maxH - 0.08f) { sum += h; n++; }
        Vector3 c0 = sum / n;
        float cell = (2f * half / (N - 1f)) * (2f * half / (N - 1f));
        radius = Mathf.Clamp(Mathf.Sqrt(n * cell / Mathf.PI), 0.26f, 0.38f);
        top = new Vector3(c0.x, maxH, c0.z);
        Debug.Log($"[IntroCutscene] 큐폴라 중심 {top}, 반지름 {radius:0.00}, 눈에서 {new Vector2(c0.x - eye.x, c0.z - eye.z).magnitude:0.00}m");
        return new Vector2(c0.x - eye.x, c0.z - eye.z).magnitude < 0.7f;   // 너무 멀면 다른 돌출부로 보고 무시
    }

    private Transform BuildBinoculars()
    {
        var root = new GameObject("IntroBinoculars").transform;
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
            tube.transform.localScale = new Vector3(0.045f, 0.065f, 0.045f);
            if (m != null) tube.GetComponent<MeshRenderer>().sharedMaterial = m;
        }
        root.gameObject.SetActive(false);
        return root;
    }

    private Material ToUrp(Material src, Shader lit)
    {
        var m = new Material(lit) { name = src.name + "_Intro" };
        if (src.HasProperty("_MainTex") && src.mainTexture != null) m.SetTexture("_BaseMap", src.mainTexture);
        if (src.HasProperty("_BumpMap") && src.GetTexture("_BumpMap") != null) { m.SetTexture("_BumpMap", src.GetTexture("_BumpMap")); m.EnableKeyword("_NORMALMAP"); }
        m.SetColor("_BaseColor", (src.HasProperty("_Color") ? src.color : Color.white) * 0.85f);
        m.SetFloat("_Smoothness", 0.15f); m.SetFloat("_Metallic", 0f);
        _owned.Add(m);
        return m;
    }

    // ── 공통 ────────────────────────────────────────────
    private static float S(float t, float a, float b) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - a) / (b - a)));
    private static float Dip(float t, float cut) => 1f - Mathf.Clamp01(Mathf.Abs(t - cut) / 0.2f);
    private static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward; }

    private static Transform FindExact(Transform root, string name)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
        return null;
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

    private static Image Fader(Transform parent)
    {
        var go = new GameObject("Fader", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var r = (RectTransform)go.transform;
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.sizeDelta = Vector2.zero;
        var img = go.GetComponent<Image>(); img.color = Color.black; img.raycastTarget = false;
        return img;
    }

    private void Restore()
    {
        foreach (var c in _hidden) if (c != null) c.enabled = true;
        _hidden.Clear();
        foreach (var b in _paused) if (b != null) b.enabled = true;
        _paused.Clear();
        foreach (var a in _agents) if (a != null && a.enabled && a.isOnNavMesh) a.isStopped = false;
        _agents.Clear();
        if (ModuleDebugHUD.Instance != null && _debugHudWasShown) ModuleDebugHUD.Instance.show = true;
        PlayerTankSoundController.CutsceneMute = false;
        FirstPersonCommanderBody.HiddenByCutscene = false;
        Active = false;
    }

    private void OnDestroy()
    {
        if (Active) Restore();
        foreach (var o in _owned) if (o != null) Destroy(o);
    }
}
