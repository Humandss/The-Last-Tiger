using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// HUD용 간단한 도형 스프라이트(원·고리·삼각형)를 코드로 만들어 캐시한다.
/// 방위창·거리계·전차 상태 계기에서 공용으로 쓴다.
/// </summary>
public static class HudArt
{
    public static readonly Color Gold      = new Color(0.89f, 0.76f, 0.35f, 1f);
    public static readonly Color GoldDim   = new Color(0.79f, 0.65f, 0.23f, 0.55f);
    public static readonly Color Panel     = new Color(0.04f, 0.06f, 0.09f, 0.80f);
    public static readonly Color Ink       = new Color(0.91f, 0.89f, 0.84f, 1f);
    public static readonly Color InkDim    = new Color(0.60f, 0.59f, 0.53f, 1f);
    public static readonly Color Enemy     = new Color(0.89f, 0.29f, 0.29f, 1f);
    public static readonly Color HullBlue  = new Color(0.50f, 0.64f, 0.78f, 1f);

    private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset() => Cache.Clear();

    /// <summary>꽉 찬 원 (가장자리 부드럽게)</summary>
    public static Sprite Circle(int size = 64) => Get($"circle{size}", size, size, (x, y) =>
    {
        float r = size * 0.5f, d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(r, r));
        return Mathf.Clamp01(r - d);
    });

    /// <summary>고리 (thickness = 픽셀 두께)</summary>
    public static Sprite Ring(int size = 256, float thickness = 3f) => Get($"ring{size}_{thickness}", size, size, (x, y) =>
    {
        float r = size * 0.5f - 1f, d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size * 0.5f, size * 0.5f));
        return Mathf.Clamp01(thickness * 0.5f + 0.5f - Mathf.Abs(d - (r - thickness * 0.5f)));
    });

    /// <summary>위를 가리키는 삼각형 (Image 회전으로 방향 바꿈)</summary>
    public static Sprite TriangleUp(int size = 32) => Get($"tri{size}", size, size, (x, y) =>
    {
        float u = (x + 0.5f) / size, v = (y + 0.5f) / size;      // v: 0 아래 → 1 위
        float half = (1f - v) * 0.5f;                             // 위로 갈수록 좁아짐
        float edge = Mathf.Min(u - (0.5f - half), (0.5f + half) - u) * size;
        return Mathf.Clamp01(Mathf.Min(edge + 0.5f, v * size + 0.5f));
    });

    private static Sprite Get(string key, int w, int h, System.Func<int, int, float> alpha)
    {
        if (Cache.TryGetValue(key, out var s) && s != null) return s;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "HudArt_" + key };
        var px = new Color32[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                px[y * w + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(alpha(x, y)) * 255f));
        tex.SetPixels32(px);
        tex.Apply(false, true);
        s = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
        s.name = key;
        Cache[key] = s;
        return s;
    }

    // ── 작은 UI 헬퍼 ────────────────────────────────────
    public static RectTransform Rect(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var r = (RectTransform)go.transform;
        r.anchorMin = r.anchorMax = anchor;
        r.pivot = pivot;
        r.anchoredPosition = pos;
        r.sizeDelta = size;
        return r;
    }

    public static Image Img(Transform parent, string name, Sprite sprite, Color color, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        var r = Rect(parent, name, anchor, new Vector2(0.5f, 0.5f), pos, size);
        var img = r.gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    /// <summary>금색 얇은 테두리 + 네 모서리 꺾쇠 (부모 RectTransform 크기 기준)</summary>
    public static void Frame(RectTransform parent, Color line, Color corner, float cornerLen = 10f)
    {
        Vector2 s = parent.rect.size;
        if (s.sqrMagnitude < 1f) s = parent.sizeDelta;
        void Bar(Vector2 anchor, Vector2 pivot, Vector2 size, Color c)
        {
            var r = Rect(parent, "Frame", anchor, pivot, Vector2.zero, size);
            var img = r.gameObject.AddComponent<Image>();
            img.color = c; img.raycastTarget = false;
        }
        Bar(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(s.x, 1f), line);
        Bar(new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(s.x, 1f), line);
        Bar(new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(1f, s.y), line);
        Bar(new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, s.y), line);
        foreach (var a in new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) })
        {
            Bar(a, a, new Vector2(cornerLen, 2f), corner);
            Bar(a, a, new Vector2(2f, cornerLen), corner);
        }
    }

    public static Text Label(Transform parent, string text, int size, Color color, Vector2 anchor, Vector2 pos, Vector2 box,
                             TextAnchor align = TextAnchor.MiddleCenter, bool bold = false)
    {
        var r = Rect(parent, "Label", anchor, new Vector2(0.5f, 0.5f), pos, box);
        var t = r.gameObject.AddComponent<Text>();
        t.font = RuntimeUIKit.DefaultFont;
        t.text = text; t.fontSize = size; t.color = color; t.alignment = align;
        t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false; t.supportRichText = true;
        var o = r.gameObject.AddComponent<Outline>();
        o.effectColor = new Color(0f, 0f, 0f, 0.75f); o.effectDistance = new Vector2(1f, -1f);
        return t;
    }
}
