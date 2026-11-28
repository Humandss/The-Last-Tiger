using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 전투 중 ESC 일시정지 메뉴. 게임 씬이 로드될 때 GameFlowBootstrap이 자동 생성한다.
/// 메뉴: 계속하기 / 조작 교범 / 처음부터 다시 / 타이틀로 / 게임 종료
///
/// - 다른 연출(작전 지령, 시작 교범 등)이 이미 일시정지 중일 때(timeScale == 0)는 열리지 않는다.
/// - 열려 있는 동안 GameplayInput.Blocked 가 true → 조종/사격/장전/음성 입력이 막힌다.
/// - 메뉴가 열린 채 씬이 바뀌어도 OnDestroy에서 timeScale·오디오를 복구한다.
/// </summary>
public class PauseMenuUI : MonoBehaviour
{
    public static bool IsOpen { get; private set; }

    [SerializeField] private KeyCode toggleKey     = KeyCode.Escape;
    [SerializeField] private string  titleSceneName = "TitleScene";
    [SerializeField] private float   fadeDuration   = 0.15f;

    private CanvasGroup       _cg;
    private readonly MenuList _menu = new MenuList();
    private ControlsManualUI  _manual;
    private bool              _leaving;

    private void Awake()
    {
        IsOpen = false;
        RuntimeUIKit.EnsureEventSystem();
        Build();
        _cg.alpha = 0f;
        _cg.blocksRaycasts = false;
        _cg.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (IsOpen)
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
        }
        IsOpen = false;
    }

    private void Update()
    {
        if (_leaving) return;

        if (IsOpen)
        {
            // 교범이 열려 있으면 교범이 입력을 처리(ESC/아무 키로 닫힘)
            if (_manual != null && _manual.IsOpen) return;

            if (Input.GetKeyDown(toggleKey)) { Resume(); return; }
            _menu.HandleInput();
            return;
        }

        if (!Input.GetKeyDown(toggleKey)) return;

        // 작전 지령 팝업·시작 교범 등 다른 화면이 이미 멈춰 둔 상태면 열지 않음
        if (Time.timeScale == 0f) return;

        Open();
    }

    // ── 열기 / 닫기 ───────────────────────────────────────
    private void Open()
    {
        IsOpen = true;
        Time.timeScale = 0f;
        AudioListener.pause = true;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible   = true;

        _menu.Reset();
        _cg.gameObject.SetActive(true);
        _cg.blocksRaycasts = true;
        StopAllCoroutines();
        StartCoroutine(Fade(_cg.alpha, 1f));
    }

    private void Resume()
    {
        IsOpen = false;
        Time.timeScale = 1f;
        AudioListener.pause = false;

        _cg.blocksRaycasts = false;
        StopAllCoroutines();
        StartCoroutine(FadeAndHide());
    }

    private IEnumerator FadeAndHide()
    {
        yield return Fade(_cg.alpha, 0f);
        _cg.gameObject.SetActive(false);
    }

    private IEnumerator Fade(float from, float to)
    {
        float t = 0f;
        while (t < fadeDuration)
        {
            t += Time.unscaledDeltaTime;
            _cg.alpha = Mathf.Lerp(from, to, t / fadeDuration);
            yield return null;
        }
        _cg.alpha = to;
    }

    // ── 메뉴 동작 ─────────────────────────────────────────
    private void OnResume()
    {
        if (IsOpen && !_leaving) Resume();
    }

    private void OnManual()
    {
        if (_leaving) return;

        if (_manual == null) _manual = FindObjectOfType<ControlsManualUI>();
        if (_manual == null)
        {
            var go = new GameObject("PauseControlsManual");
            go.transform.SetParent(transform, false);
            _manual = go.AddComponent<ControlsManualUI>();
        }

        // 교범을 보는 동안 메뉴는 숨기고 클릭도 막음 → 교범이 닫히면 다시 표시 (timeScale은 0 유지)
        _cg.alpha = 0f;
        _cg.blocksRaycasts = false;
        _manual.Open(() =>
        {
            if (!IsOpen || _cg == null) return;
            _cg.alpha = 1f;
            _cg.blocksRaycasts = true;
        });
    }

    private void OnRestart()
    {
        if (_leaving) return;
        StartCoroutine(LeaveTo(SceneManager.GetActiveScene().name));
    }

    private void OnToTitle()
    {
        if (_leaving) return;
        StartCoroutine(LeaveTo(titleSceneName));
    }

    private void OnQuit()
    {
        if (_leaving) return;
        GameFlowBootstrap.QuitGame();
    }

    /// <summary>검정 페이드 후 씬 전환. 전환 직전에 timeScale·오디오를 정상으로 돌려 놓는다.</summary>
    private IEnumerator LeaveTo(string sceneName)
    {
        _leaving = true;

        var black = RuntimeUIKit.CreateCanvas("PauseLeaveFade", 32760, transform);
        RuntimeUIKit.AddPanel(black.transform, Color.black);
        black.alpha = 0f;

        float t = 0f;
        const float dur = 0.5f;
        while (t < dur)
        {
            t += Time.unscaledDeltaTime;
            black.alpha = Mathf.Clamp01(t / dur);
            yield return null;
        }

        IsOpen = false;
        Time.timeScale = 1f;
        AudioListener.pause = false;
        SceneManager.LoadScene(sceneName);
    }

    // ── 화면 구성 ─────────────────────────────────────────
    private void Build()
    {
        _cg = RuntimeUIKit.CreateCanvas("PauseMenuCanvas", 20000, transform);
        var root = _cg.transform;

        RuntimeUIKit.AddPanel(root, new Color(0.02f, 0.02f, 0.03f, 0.80f));
        RuntimeUIKit.AddScanlines(root, 0.12f);

        var panel = new GameObject("Panel", typeof(RectTransform));
        panel.transform.SetParent(root, false);
        var pr = panel.GetComponent<RectTransform>();
        pr.anchorMin = pr.anchorMax = pr.pivot = new Vector2(0.5f, 0.5f);
        pr.sizeDelta = new Vector2(620f, 640f);

        RuntimeUIKit.AddBorder(panel.transform, new Vector2(600f, 620f),
            new Color(RuntimeUIKit.Accent.r, RuntimeUIKit.Accent.g, RuntimeUIKit.Accent.b, 0.5f));

        RuntimeUIKit.AddText(panel.transform, "작전 일시 중지", 44, RuntimeUIKit.Accent,
            new Vector2(0f, 245f), new Vector2(560f, 60f), bold: true);
        RuntimeUIKit.AddText(panel.transform, "— 전차장 명령 대기 —", 20, RuntimeUIKit.Dim,
            new Vector2(0f, 195f), new Vector2(560f, 30f));

        _menu.Add(RuntimeUIKit.AddMenuButton(panel.transform, "계속하기",       new Vector2(0f,  115f), OnResume));
        _menu.Add(RuntimeUIKit.AddMenuButton(panel.transform, "조작 교범",      new Vector2(0f,   40f), OnManual));
        _menu.Add(RuntimeUIKit.AddMenuButton(panel.transform, "처음부터 다시",  new Vector2(0f,  -35f), OnRestart));
        _menu.Add(RuntimeUIKit.AddMenuButton(panel.transform, "타이틀로",       new Vector2(0f, -110f), OnToTitle));
        _menu.Add(RuntimeUIKit.AddMenuButton(panel.transform, "게임 종료",      new Vector2(0f, -185f), OnQuit));

        RuntimeUIKit.AddText(panel.transform, "ESC 계속하기   ·   ↑↓ 선택   ·   Enter 결정", 18, RuntimeUIKit.Dim,
            new Vector2(0f, -265f), new Vector2(560f, 30f));
    }
}
