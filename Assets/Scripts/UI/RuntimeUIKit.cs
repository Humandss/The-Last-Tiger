using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 타이틀 화면 / 일시정지 메뉴 등에서 공용으로 쓰는 런타임 UI 빌더.
/// 기존 UI(브리핑·교범)와 같은 군사 교범 톤(어두운 배경 + 골드 강조)을 유지한다.
/// </summary>
public static class RuntimeUIKit
{
    public static readonly Color Accent   = new Color(0.85f, 0.72f, 0.20f, 1f);
    public static readonly Color Body     = new Color(0.88f, 0.88f, 0.88f, 1f);
    public static readonly Color Dim      = new Color(0.55f, 0.55f, 0.55f, 1f);
    public static readonly Color DarkBg   = new Color(0.04f, 0.04f, 0.06f, 0.93f);

    private static Font _font;
    public static Font DefaultFont
    {
        get
        {
            if (_font == null) _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return _font;
        }
    }

    private static Texture2D _scanTex;

    /// <summary>ScreenSpaceOverlay 캔버스 + CanvasGroup 생성.</summary>
    public static CanvasGroup CreateCanvas(string name, int sortingOrder, Transform parent = null)
    {
        var go = new GameObject(name,
            typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        if (parent != null) go.transform.SetParent(parent, false);

        var canvas          = go.GetComponent<Canvas>();
        canvas.renderMode   = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;

        var scaler                 = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode         = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight  = 0.5f;

        return go.AddComponent<CanvasGroup>();
    }

    /// <summary>버튼 클릭에 필요한 EventSystem이 없으면 만든다.</summary>
    public static void EnsureEventSystem()
    {
        if (EventSystem.current != null) return;
        if (UnityEngine.Object.FindObjectOfType<EventSystem>() != null) return;
        new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
    }

    public static void StretchFull(RectTransform r)
    {
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = Vector2.zero;
        r.offsetMax = Vector2.zero;
    }

    public static Image AddPanel(Transform parent, Color color, bool raycast = true)
    {
        var go = new GameObject("Panel", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        StretchFull(go.GetComponent<RectTransform>());
        var img           = go.GetComponent<Image>();
        img.color         = color;
        img.raycastTarget = raycast;
        return img;
    }

    public static void AddScanlines(Transform parent, float alpha = 0.12f)
    {
        if (alpha <= 0f) return;
        if (_scanTex == null)
        {
            _scanTex = new Texture2D(1, 4, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode   = TextureWrapMode.Repeat
            };
            _scanTex.SetPixels(new[] { Color.white, Color.white, Color.clear, Color.clear });
            _scanTex.Apply();
        }

        var go = new GameObject("Scanline", typeof(RectTransform), typeof(RawImage));
        go.transform.SetParent(parent, false);
        StretchFull(go.GetComponent<RectTransform>());
        var raw           = go.GetComponent<RawImage>();
        raw.texture       = _scanTex;
        raw.uvRect        = new Rect(0f, 0f, 1f, 270f);
        raw.color         = new Color(0f, 0f, 0f, alpha);
        raw.raycastTarget = false;
    }

    /// <summary>중앙 기준 앵커로 텍스트 생성.</summary>
    public static Text AddText(Transform parent, string text, int size, Color color,
                               Vector2 pos, Vector2 boxSize,
                               TextAnchor anchor = TextAnchor.MiddleCenter, bool bold = false)
    {
        var go = new GameObject("Text", typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);

        var r              = go.GetComponent<RectTransform>();
        r.anchorMin        = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
        r.sizeDelta        = boxSize;
        r.anchoredPosition = pos;

        var t                = go.GetComponent<Text>();
        t.font               = DefaultFont;
        t.text               = text;
        t.fontSize           = size;
        t.color              = color;
        t.alignment          = anchor;
        t.fontStyle          = bold ? FontStyle.Bold : FontStyle.Normal;
        t.supportRichText    = true;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow   = VerticalWrapMode.Overflow;
        t.raycastTarget      = false;
        return t;
    }

    /// <summary>테두리 사각형(선 4개).</summary>
    public static void AddBorder(Transform parent, Vector2 size, Color color, float thickness = 2f)
    {
        void Line(Vector2 pos, Vector2 s)
        {
            var go = new GameObject("Border", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var r              = go.GetComponent<RectTransform>();
            r.anchorMin        = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
            r.sizeDelta        = s;
            r.anchoredPosition = pos;
            var img            = go.GetComponent<Image>();
            img.color          = color;
            img.raycastTarget  = false;
        }

        Line(new Vector2(0f,  size.y * 0.5f), new Vector2(size.x, thickness));
        Line(new Vector2(0f, -size.y * 0.5f), new Vector2(size.x, thickness));
        Line(new Vector2(-size.x * 0.5f, 0f), new Vector2(thickness, size.y));
        Line(new Vector2( size.x * 0.5f, 0f), new Vector2(thickness, size.y));
    }

    /// <summary>
    /// 메뉴 버튼. 마우스 오버 시 골드 강조 + "▸ ◂" 표시.
    /// timeScale = 0 에서도 동작한다(UI 이벤트는 unscaled).
    /// </summary>
    public static MenuButton AddMenuButton(Transform parent, string label, Vector2 pos, Action onClick,
                                           int fontSize = 32, float width = 420f, float height = 58f,
                                           bool leftAligned = false)
    {
        var go = new GameObject($"Btn_{label}", typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);

        var r              = go.GetComponent<RectTransform>();
        r.anchorMin        = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
        r.sizeDelta        = new Vector2(width, height);
        r.anchoredPosition = pos;

        var img   = go.GetComponent<Image>();
        img.color = new Color(1f, 1f, 1f, 0f);   // 투명 히트박스

        var btn        = go.GetComponent<Button>();
        btn.transition = Selectable.Transition.None;
        btn.navigation = new Navigation { mode = Navigation.Mode.None };   // 키보드 이동은 MenuList가 담당
        btn.onClick.AddListener(() =>
        {
            // 클릭 후 선택 해제 → Enter/Space가 EventSystem Submit으로 한 번 더 눌리는 것 방지
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            onClick?.Invoke();
        });

        var text = AddText(go.transform, label, fontSize, Body, Vector2.zero, new Vector2(width, height),
                           leftAligned ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter);

        var mb = go.AddComponent<MenuButton>();
        mb.Init(text, label, leftAligned);
        return mb;
    }
}

/// <summary>메뉴 버튼 하이라이트(마우스 오버 / 키보드 선택 공용).</summary>
public class MenuButton : MonoBehaviour, IPointerEnterHandler
{
    private Text   _text;
    private string _label;
    private Button _button;
    private bool   _left;

    public event Action<MenuButton> OnHover;

    public void Init(Text text, string label, bool leftAligned = false)
    {
        _text   = text;
        _label  = label;
        _left   = leftAligned;
        _button = GetComponent<Button>();
        SetHighlighted(false);
    }

    public void SetHighlighted(bool on)
    {
        if (_text == null) return;
        _text.color = on ? RuntimeUIKit.Accent : RuntimeUIKit.Body;
        if (_left) _text.text = on ? $"▸  {_label}" : $"    {_label}";
        else       _text.text = on ? $"▸  {_label}  ◂" : _label;
    }

    public void Click() => _button.onClick.Invoke();

    public void OnPointerEnter(PointerEventData eventData) => OnHover?.Invoke(this);
}

/// <summary>
/// 세로 메뉴의 선택 상태 관리. ↑↓ / W·S 로 이동, Enter / Space 로 실행, 마우스 오버로도 선택.
/// 소유한 MonoBehaviour의 Update에서 HandleInput()을 호출한다.
/// </summary>
public class MenuList
{
    private readonly System.Collections.Generic.List<MenuButton> _items =
        new System.Collections.Generic.List<MenuButton>();
    private int _index;

    public void Add(MenuButton b)
    {
        _items.Add(b);
        b.OnHover += Select;
        Refresh();
    }

    public void Reset() { _index = 0; Refresh(); }

    private void Select(MenuButton b)
    {
        int i = _items.IndexOf(b);
        if (i < 0) return;
        _index = i;
        Refresh();
    }

    private void Refresh()
    {
        for (int i = 0; i < _items.Count; i++)
            _items[i].SetHighlighted(i == _index);
    }

    public void HandleInput()
    {
        if (_items.Count == 0) return;

        if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W))
        {
            _index = (_index - 1 + _items.Count) % _items.Count;
            Refresh();
        }
        else if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S))
        {
            _index = (_index + 1) % _items.Count;
            Refresh();
        }
        else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) ||
                 Input.GetKeyDown(KeyCode.Space))
        {
            _items[_index].Click();
        }
    }
}
