using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 조작 교범 오버레이.
/// - ESC 일시정지 메뉴 / 타이틀 화면의 "조작 교범"에서 Open()으로 연다 (보는 동안 일시정지)
/// - 게임 시작 작전지령 직후 1회 표시(OpenIntro)도 담당
/// 씬에 하나 배치하고, MissionOrderUI가 OpenIntro로 호출한다.
/// ESC 키 자체는 PauseMenuUI가 담당한다.
/// </summary>
public class ControlsManualUI : MonoBehaviour
{
    [Header("입력")]
    [SerializeField] private float   introMinShow = 5f;   // 게임 시작 표시 시 최소 유지(초)

    [Header("스타일")]
    [SerializeField] private Font  customFont;
    [SerializeField] private Color bgColor        = new Color(0.04f, 0.04f, 0.06f, 0.93f);
    [SerializeField] private Color accentColor    = new Color(0.85f, 0.72f, 0.20f, 1f);
    [SerializeField] private Color headerDimColor = new Color(0.55f, 0.55f, 0.55f, 1f);
    [SerializeField] private Color bodyColor      = new Color(0.88f, 0.88f, 0.88f, 1f);
    [SerializeField] private int   baseFontSize   = 28;
    [SerializeField] [Range(0f, 0.4f)] private float scanlineAlpha = 0.12f;
    [SerializeField] private float fadeDuration = 0.4f;

    private Font          _font;
    private CanvasGroup   _rootCg;
    private RectTransform _panelRect;
    private bool          _open;
    private bool          _busy;        // 페이드 중
    private Action        _onIntroClosed, _onIntroClosing;
    private Image         _darkImg;
    private Text          _hintText;    // 마지막 안내 줄(모드에 따라 문구 변경)
    private float         _prevTimeScale = 1f;   // 일반 열기 전 timeScale (닫을 때 복원)

    /// <summary>교범이 열려 있거나 열고/닫는 중이면 true.</summary>
    public bool IsOpen => _open || _busy;

    private void Awake()
    {
        _font = (customFont != null)
            ? customFont
            : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        BuildCanvas();
        _rootCg.alpha = 0f;
        _rootCg.gameObject.SetActive(false);
    }

    /// <summary>
    /// 게임 시작 작전지령 직후 1회 표시 (완전히 검은 배경). 닫히면 onClosed 호출(게임 재개용).
    /// onClosing: 키를 눌러 닫기 시작하는 순간 호출 (교범이 걷히기 전에 아래에서 시작 컷씬을 준비)
    /// </summary>
    public void OpenIntro(Action onClosed, Action onClosing = null)
    {
        _onIntroClosed = onClosed;
        _onIntroClosing = onClosing;
        StartCoroutine(OpenRoutine(true, null));
    }

    /// <summary>
    /// 일반 열기(일시정지 메뉴·타이틀). ESC 또는 아무 키로 닫히고,
    /// 닫힐 때 열기 전의 timeScale로 복원한 뒤 onClosed를 호출한다.
    /// </summary>
    public void Open(Action onClosed)
    {
        if (_open || _busy) return;
        StartCoroutine(OpenRoutine(false, onClosed));
    }

    private IEnumerator OpenRoutine(bool intro, Action onClosed)
    {
        _busy      = true;
        _open      = true;
        _prevTimeScale = Time.timeScale;
        Time.timeScale = 0f;

        if (_hintText != null)
            _hintText.text = intro
                ? "▸ 아무 키나 눌러 전투 개시 ◂\n<size=18><color=#9A948A>※ 전투 중 ESC → 조작 교범에서 다시 볼 수 있습니다</color></size>"
                : "▸ ESC 또는 아무 키로 닫기 ◂";

        if (_darkImg != null) _darkImg.color = intro ? new Color(0f, 0f, 0f, 1f) : bgColor;   // 게임 시작 때는 완전한 검은 화면
        _rootCg.gameObject.SetActive(true);
        yield return Fade(_rootCg, 0f, 1f, fadeDuration);
        _busy = false;

        if (intro)
        {
            // 게임 시작 표시: 최소 유지 시간 후 아무 키(음성 V 제외)
            float t = 0f;
            while (t < introMinShow) { t += Time.unscaledDeltaTime; yield return null; }
        }
        else
        {
            yield return null;   // 연 프레임의 입력이 바로 닫기로 처리되지 않도록
        }

        while (true)
        {
            if (Input.anyKeyDown && !Input.GetKey(KeyCode.V)) break;
            yield return null;
        }
        if (intro) { var closing = _onIntroClosing; _onIntroClosing = null; closing?.Invoke(); }
        yield return CloseRoutine(intro ? _onIntroClosed : onClosed, intro);
    }

    private IEnumerator CloseRoutine(Action onClosed, bool intro)
    {
        _busy      = true;
        yield return Fade(_rootCg, 1f, 0f, fadeDuration);
        _rootCg.gameObject.SetActive(false);
        _open = false;
        // 인트로는 게임 시작이므로 항상 재개. 일반 열기는 이전 상태(일시정지 메뉴면 0) 유지.
        Time.timeScale = intro ? 1f : _prevTimeScale;
        _busy = false;
        onClosed?.Invoke();
    }

    private IEnumerator Fade(CanvasGroup cg, float from, float to, float dur)
    {
        cg.alpha = from;
        float e = 0f;
        while (e < dur)
        {
            e += Time.unscaledDeltaTime;
            cg.alpha = Mathf.Lerp(from, to, e / dur);
            yield return null;
        }
        cg.alpha = to;
    }

    // ── 캔버스 빌드 (어두운 배경 + 스캔라인 + 교범 패널) ──
    private void BuildCanvas()
    {
        var canvasGo = new GameObject("ControlsManualCanvas",
            typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);

        var canvas          = canvasGo.GetComponent<Canvas>();
        canvas.renderMode   = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 20500;

        var scaler                 = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode         = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight  = 0.5f;

        _rootCg = canvasGo.AddComponent<CanvasGroup>();

        // 어두운 오버레이
        var darkGo = new GameObject("DarkOverlay", typeof(RectTransform), typeof(Image));
        darkGo.transform.SetParent(canvasGo.transform, false);
        StretchFull(darkGo.GetComponent<RectTransform>());
        var darkImg            = darkGo.GetComponent<Image>();
        darkImg.color          = bgColor;
        _darkImg               = darkImg;
        darkImg.raycastTarget  = false;

        // 스캔라인
        if (scanlineAlpha > 0f)
        {
            var slGo = new GameObject("Scanline", typeof(RectTransform), typeof(RawImage));
            slGo.transform.SetParent(canvasGo.transform, false);
            StretchFull(slGo.GetComponent<RectTransform>());
            var raw            = slGo.GetComponent<RawImage>();
            raw.texture        = BuildScanlineTex();
            raw.uvRect         = new Rect(0f, 0f, 1f, 270f);
            raw.color          = new Color(0f, 0f, 0f, scanlineAlpha);
            raw.raycastTarget  = false;
        }

        // 교범 패널
        var panelGo = new GameObject("Panel", typeof(RectTransform));
        panelGo.transform.SetParent(canvasGo.transform, false);
        _panelRect                  = panelGo.GetComponent<RectTransform>();
        _panelRect.anchorMin        = new Vector2(0.5f, 0.5f);
        _panelRect.anchorMax        = new Vector2(0.5f, 0.5f);
        _panelRect.pivot            = new Vector2(0.5f, 0.5f);
        _panelRect.sizeDelta        = new Vector2(1100f, 900f);
        _panelRect.anchoredPosition = Vector2.zero;

        BuildManualPanel();
    }

    private static void StretchFull(RectTransform r)
    {
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = Vector2.zero;
        r.offsetMax = Vector2.zero;
    }

    // ── 교범 내용 ──
    private void BuildManualPanel()
    {
        const string K = "#D9B23A";
        var prect = _panelRect;
        Color body = bodyColor;
        Color dim  = headerDimColor;

        // 배치 (테두리 1060×860, 가운데 기준): 위 제목 → 두 단(왼쪽: 차체·장전·내부 / 오른쪽: 주포·시점·음성) → 구분선 → 안내
        AddManualBorder(prect, 1060f, 860f, new Color(accentColor.r, accentColor.g, accentColor.b, 0.5f));

        AddManualText(prect, "기밀 · 제505중전차대대 — 기갑 승무원 제식 교범", dim,
                      baseFontSize - 8, TextAnchor.UpperCenter,
                      new Vector2(0f, 400f), new Vector2(1000f, 26f));

        AddManualText(prect, "Panzerkampfwagen VI Tiger    교범", accentColor,
                      baseFontSize + 4, TextAnchor.UpperCenter,
                      new Vector2(0f, 370f), new Vector2(1000f, 44f), bold: true);

        AddManualDivider(prect, new Vector2(0f, 330f), 1000f, accentColor);

        // 표처럼 정렬: 왼쪽·오른쪽 두 단, 각 단은 위에서부터 항목을 쌓음
        //  항목 = 제목(왼쪽 정렬, 밑줄) + 줄마다 [키(오른쪽 정렬, 금색) | 설명(왼쪽 정렬)] → 키·설명의 세로선이 딱 맞음
        float colL = -495f, colR = 25f, top = 305f;
        float yL = top, yR = top;
        yL = AddSection(prect, colL, yL, "차체 기동", null, new[] {
            ("W / S", "전·후진"),
            ("A / D", "좌·우 선회"),
            ("Space", "급정지"),
            ("Shift / Ctrl", "속도 높이기 · 낮추기") });
        yR = AddSection(prect, colR, yR, "주포 · 사격", null, new[] {
            ("F", "조준"),
            ("좌클릭", "사격"),
            ("E / Q", "사거리 늘리기 · 줄이기"),
            ("휠 클릭", "목표 지정"),
            ("T", "사격 중지"),
            ("Y", "차체를 포탑 방향으로 정렬") });
        yL = AddSection(prect, colL, yL, "장전", null, new[] {
            ("1", "철갑탄 (AP)"),
            ("2", "고폭탄 (HE)"),
            ("R", "직전 탄종 재장전") });
        yR = AddSection(prect, colR, yR, "시점 · 해치", null, new[] {
            ("우클릭", "쌍안경 · 관측창 확대"),
            ("휠 ↓", "해치 안으로 · 몸 숙이기"),
            ("휠 ↑", "해치 밖으로"),
            ("쌍안경 중 휠", "배율 조절") });
        yL = AddSection(prect, colL, yL, "전차 내부", null, new[] {
            ("Tab", "승무원 · 부품 상태"),
            ("승무원 클릭", "치료 · 교대 · 소화"),
            ("부품 클릭", "수리 지정") });
        yR = AddSection(prect, colR, yR, "음성 지휘", "(선택)", new[] {
            ("V 누른 채", "말하기"),
            ("", "<color=#9A948A>예) \"포수, 사격\" · \"철갑탄 장전\"</color>") });

        // 두 단 사이 세로선
        float bottom = Mathf.Min(yL, yR) + 10f;
        var vl = new GameObject("MVDiv", typeof(RectTransform), typeof(Image));
        vl.transform.SetParent(prect, false);
        var vr = vl.GetComponent<RectTransform>();
        vr.anchorMin = vr.anchorMax = new Vector2(0.5f, 0.5f);
        vr.pivot = new Vector2(0.5f, 1f);
        vr.sizeDelta = new Vector2(1f, top - bottom);
        vr.anchoredPosition = new Vector2(0f, top);
        var vimg = vl.GetComponent<Image>();
        vimg.color = new Color(dim.r, dim.g, dim.b, 0.35f); vimg.raycastTarget = false;

        AddManualDivider(prect, new Vector2(0f, -330f), 1000f, new Color(accentColor.r, accentColor.g, accentColor.b, 0.5f));

        _hintText = AddManualText(prect, "▸ ESC 또는 아무 키로 닫기 ◂", dim,
                      baseFontSize - 6, TextAnchor.UpperCenter,
                      new Vector2(0f, -345f), new Vector2(1000f, 70f));
    }

    // ── 항목 하나 (제목 + 키·설명 줄들). 왼쪽 위 (x, y)에서 시작, 다음 항목이 올 y를 돌려줌 ──
    private const float ColW = 470f, KeyW = 165f, Gap = 22f, RowH = 33f;
    private float AddSection(RectTransform parent, float x, float y, string title, string note, (string key, string desc)[] rows)
    {
        string K = "#" + ColorUtility.ToHtmlStringRGB(accentColor);
        string head = $"<b>{title}</b>" + (note != null ? $"  <size={baseFontSize - 10}><color=#9A948A>{note}</color></size>" : "");
        AddLeftText(parent, head, accentColor, baseFontSize - 2, TextAnchor.LowerLeft, new Vector2(x, y), new Vector2(ColW, 34f));
        // 제목 밑줄
        var ul = new GameObject("MUnder", typeof(RectTransform), typeof(Image));
        ul.transform.SetParent(parent, false);
        var r = ul.GetComponent<RectTransform>();
        r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
        r.pivot = new Vector2(0f, 0.5f);
        r.sizeDelta = new Vector2(ColW, 1f);
        r.anchoredPosition = new Vector2(x, y - 40f);
        var img = ul.GetComponent<Image>();
        img.color = new Color(accentColor.r, accentColor.g, accentColor.b, 0.35f); img.raycastTarget = false;

        float ry = y - 50f;
        int fs = baseFontSize - 5;
        foreach (var (key, desc) in rows)
        {
            if (!string.IsNullOrEmpty(key))
                AddLeftText(parent, $"<color={K}>{key}</color>", bodyColor, fs, TextAnchor.MiddleRight, new Vector2(x, ry), new Vector2(KeyW, RowH));
            AddLeftText(parent, desc, bodyColor, fs, TextAnchor.MiddleLeft, new Vector2(x + KeyW + Gap, ry), new Vector2(ColW - KeyW - Gap, RowH));
            ry -= RowH;
        }
        return ry - 26f;   // 항목 사이 여백
    }

    // 왼쪽 위 기준 라벨 (pivot 0,1)
    private Text AddLeftText(Transform parent, string content, Color color, int fontSize, TextAnchor anchor, Vector2 topLeft, Vector2 size)
    {
        var t = AddManualText(parent, content, color, fontSize, anchor, topLeft, size);
        var rect = t.rectTransform;
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = topLeft;
        return t;
    }

    // ── 단일 리치텍스트 라벨 (pivot 상단 = anchoredPos.y가 글자 상단) ──
    private Text AddManualText(Transform parent, string content, Color color,
                               int fontSize, TextAnchor anchor,
                               Vector2 anchoredPos, Vector2 size, bool bold = false)
    {
        var go = new GameObject("MText", typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);

        var rect              = go.GetComponent<RectTransform>();
        rect.anchorMin        = new Vector2(0.5f, 0.5f);
        rect.anchorMax        = new Vector2(0.5f, 0.5f);
        rect.pivot            = new Vector2(0.5f, 1f);
        rect.sizeDelta        = size;
        rect.anchoredPosition = anchoredPos;

        var t                = go.GetComponent<Text>();
        t.text               = content;
        t.font               = _font;
        t.fontSize           = fontSize;
        t.color              = color;
        t.alignment          = anchor;
        t.supportRichText    = true;
        t.fontStyle          = bold ? FontStyle.Bold : FontStyle.Normal;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow   = VerticalWrapMode.Overflow;
        t.raycastTarget      = false;

        var ol            = go.AddComponent<Outline>();
        ol.effectColor    = new Color(0f, 0f, 0f, 0.85f);
        ol.effectDistance = new Vector2(1f, -1f);
        return t;
    }

    private void AddManualDivider(Transform parent, Vector2 anchoredPos, float width, Color color)
    {
        var go = new GameObject("MDiv", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var rect              = go.GetComponent<RectTransform>();
        rect.anchorMin        = new Vector2(0.5f, 0.5f);
        rect.anchorMax        = new Vector2(0.5f, 0.5f);
        rect.pivot            = new Vector2(0.5f, 0.5f);
        rect.sizeDelta        = new Vector2(width, 1.5f);
        rect.anchoredPosition = anchoredPos;
        var img           = go.GetComponent<Image>();
        img.color         = color;
        img.raycastTarget = false;
    }

    private void AddManualBorder(Transform parent, float w, float h, Color color)
    {
        const float thick = 1.5f;
        void Bar(Vector2 pos, Vector2 sz)
        {
            var go = new GameObject("MBorder", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var r              = go.GetComponent<RectTransform>();
            r.anchorMin        = new Vector2(0.5f, 0.5f);
            r.anchorMax        = new Vector2(0.5f, 0.5f);
            r.pivot            = new Vector2(0.5f, 0.5f);
            r.sizeDelta        = sz;
            r.anchoredPosition = pos;
            var img           = go.GetComponent<Image>();
            img.color         = color;
            img.raycastTarget = false;
        }
        Bar(new Vector2(0f, h * 0.5f),  new Vector2(w, thick));
        Bar(new Vector2(0f, -h * 0.5f), new Vector2(w, thick));
        Bar(new Vector2(-w * 0.5f, 0f), new Vector2(thick, h));
        Bar(new Vector2(w * 0.5f, 0f),  new Vector2(thick, h));
    }

    private static Texture2D BuildScanlineTex()
    {
        var tex        = new Texture2D(1, 4, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Point;
        tex.wrapMode   = TextureWrapMode.Repeat;
        tex.SetPixel(0, 0, new Color(0f, 0f, 0f, 1f));
        tex.SetPixel(0, 1, new Color(0f, 0f, 0f, 1f));
        tex.SetPixel(0, 2, Color.clear);
        tex.SetPixel(0, 3, Color.clear);
        tex.Apply();
        return tex;
    }
}
