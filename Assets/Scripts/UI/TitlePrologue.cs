using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 게임을 켜면 메인 타이틀 전에 한 번 나오는 도입부 (검은 화면).
///  1) "THE LAST TIGER" 로고 + "아무 키나 누르세요"
///  2) 아무 키 → 도입부 카드 4장 (동부전선 → 티거 → 티거를 잡는 무기 → 1944년 여름)
///     - 문단이 하나씩 천천히 나타나고, 읽을 시간(6~13초)이 지나면 저절로 다음 장. 키를 누르면 바로 다음으로
///     - ESC = 남은 카드 건너뛰기
///  3) 마지막 카드가 끝나면 이 화면이 서서히 걷히며 메인 타이틀이 밝아짐 (TitleScreenUI가 ReadyForTitle을 기다림)
/// 앱을 켠 뒤 처음 한 번만 (게임 오버·작전 완료 뒤 타이틀로 돌아올 때는 바로 타이틀).
/// 문구 출처·근거: docs/exhibition_description.md "게임 도입부 카드"
/// </summary>
public class TitlePrologue : MonoBehaviour
{
    public static bool Played { get; private set; }

    /// <summary>타이틀을 밝히기 시작해도 될 때 true (이후 이 화면은 스스로 걷히고 사라짐)</summary>
    public bool ReadyForTitle { get; private set; }

    /// <summary>제목 다음 첫 카드가 나타나기 시작했으면 true (타이틀 음악을 이때 켬)</summary>
    public bool CardsStarted { get; private set; }

    private struct Card { public string header, date; public string[] paras; }

    private static readonly Card[] Cards =
    {
        new Card
        {
            header = "동부전선", date = "1941년 ~ 1945년",
            paras = new[]
            {
                "1941년 6월 22일, 독일과 동맹군 300만 명 이상이 소련을 침공합니다.",
                "발트해에서 흑해까지 수천 km에 걸친 전선에서,\n인류 역사상 가장 크고 가장 참혹한 지상전이 시작되었습니다.",
            }
        },
        new Card
        {
            paras = new[]
            {
                "1942년 가을, 동부전선에 처음 모습을 드러낸 티거는\n소련군 전차병들에게 공포 그 자체였습니다.",
                "두꺼운 장갑은 T-34의 76mm 포탄을 정면에서 튕겨 냈고,\n88mm 주포는 먼 거리에서도 T-34를 한 발에 멈춰 세웠습니다.\n티거가 나타난 전장마다 불타는 소련 전차가 늘어 갔습니다.",
            }
        },
        new Card
        {
            paras = new[]
            {
                "<b>하지만 소련군은 멈추지 않았습니다.</b>",
                "1943년, 티거를 잡기 위한 152mm 자주포 SU-152가 '맹수 사냥꾼'이라는 별명을 얻었고,\n1944년 봄에는 85mm 포를 단 T-34-85가 전선에 쏟아지기 시작했습니다.\n그리고 122mm 포로 티거의 정면 장갑마저 꿰뚫는 중전차 IS-2가 나타났습니다.",
                "전쟁 내내 독일이 만들어 낸 티거는 1,347대에 불과했습니다.\n그사이 소련의 공장에서는 5만 대가 넘는 T-34가 쏟아져 나왔습니다.",
            }
        },
        new Card
        {
            header = "벨라루스", date = "1944년 여름",
            paras = new[]
            {
                "1944년 6월 22일, 침공으로부터 꼭 3년이 되는 날.\n소련군이 '바그라티온 작전'을 시작합니다.",
                "병사 170만 명 이상, 전차와 자주포 5,000여 대, 항공기 5,300여 대.\n벨라루스를 지키던 독일 중부집단군보다 병력은 네 배, 전차는 여덟 배가 넘었습니다.",
                "<b>한때 전장을 지배하던 맹수는,\n이제 더 강하고 더 많은 적과 마주해야 합니다.</b>",
            }
        },
    };

    // 읽기 쉬운 한글 글꼴 (윈도우 맑은 고딕). 없으면 기본 글꼴
    private static Font _font;
    private static Font KFont
    {
        get
        {
            if (_font == null)
            {
                try { _font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Noto Sans KR", "Apple SD Gothic Neo" }, 32); }
                catch { _font = null; }
                if (_font == null) _font = RuntimeUIKit.DefaultFont;
            }
            return _font;
        }
    }
    private static readonly Color Ink = new Color(0.96f, 0.95f, 0.92f, 1f);   // 검은 바탕에 또렷한 흰색 (살짝 따뜻하게)

    private CanvasGroup _root;
    private RectTransform _rt;
    private Text _hint;
    private bool _skipAll;

    /// <summary>처음이면 도입부를 만들어 돌려줌. 이미 봤으면 null (바로 타이틀)</summary>
    public static TitlePrologue PlayOnce()
    {
        if (Played) return null;
        Played = true;
        var go = new GameObject("TitlePrologue");
        return go.AddComponent<TitlePrologue>();
    }

    private void Awake()
    {
        _root = RuntimeUIKit.CreateCanvas("TitlePrologueCanvas", 31000, transform);   // 타이틀(30000) 위
        _rt = (RectTransform)_root.transform;
        RuntimeUIKit.AddPanel(_rt, Color.black, raycast: true);
        _hint = RuntimeUIKit.AddText(_rt, "", 20, RuntimeUIKit.Dim, new Vector2(0f, -470f), new Vector2(1400f, 40f));
        _hint.font = KFont;
        StartCoroutine(Run());
    }

    private void Update()
    {
        if (_hint != null && _hint.text.Length > 0)
        {
            float a = 0.35f + 0.3f * Mathf.Sin(Time.unscaledTime * 2.2f);
            _hint.color = new Color(RuntimeUIKit.Dim.r, RuntimeUIKit.Dim.g, RuntimeUIKit.Dim.b, a);
        }
    }

    private static bool AnyKey() => Input.anyKeyDown;

    private IEnumerator Run()
    {
        yield return null;   // 첫 프레임(로딩 직후)의 입력은 무시

        // ── 1) 제목 ──
        var title = Group("Title");
        var logoTex = Resources.Load<Texture2D>("Title/title_logo");
        if (logoTex != null)
        {
            var go = new GameObject("Logo", typeof(RectTransform), typeof(RawImage));
            go.transform.SetParent(title.transform, false);
            var raw = go.GetComponent<RawImage>();
            raw.texture = logoTex; raw.raycastTarget = false;
            var r = raw.rectTransform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
            float w = 1100f;
            r.sizeDelta = new Vector2(w, w * logoTex.height / logoTex.width);
            r.anchoredPosition = new Vector2(0f, 40f);
            // 부제 "최후의 티거"는 메인 타이틀과 똑같이: 로고 왼쪽 아래 "THE" 밑줄 바로 밑에 왼쪽 정렬로 붙임
            // (메인: 로고 폭 880, 부제 34pt, 로고 왼쪽에서 8px 안쪽, 로고 아래 끝에서 18px 당겨 올림 → 여기선 폭 1100이라 1.25배)
            float k = w / 880f, logoBottom = 40f - r.sizeDelta.y * 0.5f, boxH = 50f * k, boxW = 1000f;
            var sub = RuntimeUIKit.AddText(title.transform, "최후의 티거", Mathf.RoundToInt(34f * k), RuntimeUIKit.Body,
                new Vector2(-w * 0.5f + 8f * k + boxW * 0.5f, logoBottom + 18f * k - boxH * 0.5f), new Vector2(boxW, boxH), TextAnchor.MiddleLeft);
            var sh = sub.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0f, 0f, 0.7f); sh.effectDistance = new Vector2(2f, -2f);
        }
        else
        {
            RuntimeUIKit.AddText(title.transform, "THE LAST TIGER", 110, RuntimeUIKit.Body, new Vector2(0f, 60f), new Vector2(1600f, 140f), bold: true);
            RuntimeUIKit.AddText(title.transform, "최후의 티거", 34, RuntimeUIKit.Body, new Vector2(0f, -40f), new Vector2(1000f, 50f));
        }
        yield return Fade(title, 0f, 1f, 1.8f);
        _hint.text = "아무 키나 누르세요";
        while (!AnyKey()) yield return null;
        _hint.text = "";
        yield return Fade(title, 1f, 0f, 0.9f);
        Destroy(title.gameObject);
        yield return Wait(0.4f);

        // ── 2) 도입부 카드 ──
        CardsStarted = true;
        for (int i = 0; i < Cards.Length && !_skipAll; i++)
            yield return ShowCard(Cards[i], i == Cards.Length - 1);

        // ── 3) 걷히며 메인 타이틀로 ──
        _hint.text = "";
        ReadyForTitle = true;
        float t = 0f, dur = 1.6f;
        while (t < dur)
        {
            t += Time.unscaledDeltaTime;
            _root.alpha = 1f - Mathf.SmoothStep(0f, 1f, t / dur);
            yield return null;
        }
        Destroy(gameObject);
    }

    private IEnumerator ShowCard(Card card, bool last)
    {
        var g = Group("Card");
        var parts = new List<CanvasGroup>();
        float y = 300f;
        if (!string.IsNullOrEmpty(card.header))
        {
            parts.Add(Line(g, $"<b>{card.header}</b>", 60, Ink, y, 78f)); y -= 72f;
            parts.Add(Line(g, $"——   {card.date}   ——", 24, RuntimeUIKit.Dim, y, 38f)); y -= 90f;
        }
        else y -= 60f;
        foreach (var p in card.paras)
        {
            int lines = p.Split('\n').Length;
            float h = lines * 52f;
            parts.Add(Line(g, p, 32, Ink, y, h));
            y -= h + 40f;
        }
        // 전체를 화면 세로 가운데로
        float used = 300f - y;
        g.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, (used - 600f) * 0.5f);
        foreach (var c in parts) c.alpha = 0f;
        g.alpha = 1f;

        _hint.text = "ESC 건너뛰기";
        // 문단을 하나씩 (키를 누르면 한 번에)
        bool all = false;
        for (int i = 0; i < parts.Count && !all; i++)
        {
            float t = 0f, dur = i == 0 || (i == 1 && !string.IsNullOrEmpty(card.header)) ? 0.9f : 1.1f;
            while (t < dur)
            {
                t += Time.unscaledDeltaTime;
                parts[i].alpha = Mathf.SmoothStep(0f, 1f, t / dur);
                if (CheckSkip()) { all = true; break; }
                yield return null;
            }
            if (all) break;
            parts[i].alpha = 1f;
            // 다음 문단까지: 방금 나온 문단을 읽을 시간 (짧은 줄 약 1.5초 ~ 긴 문단 약 4초)
            float wait = i < parts.Count - 1 ? Mathf.Clamp(1.2f + PartLen(parts[i]) * 0.035f, 1.5f, 4f) : 0f;
            float pause = 0f;
            while (pause < wait) { pause += Time.unscaledDeltaTime; if (CheckSkip()) { all = true; break; } yield return null; }
        }
        foreach (var c in parts) c.alpha = 1f;
        yield return null;
        if (!_skipAll)
        {
            // 다 나타난 뒤 읽을 시간만큼 기다렸다가 저절로 다음 장 (글자 수에 맞춰 5~10초). 키를 누르면 바로 넘어감
            int chars = 0;
            foreach (var p in card.paras) chars += p.Length;
            float hold = Mathf.Clamp(chars * 0.065f, 6f, 13f) + (last ? 1.5f : 0f);
            float shown = 0f;
            while (shown < hold)
            {
                shown += Time.unscaledDeltaTime;
                if (shown > 0.35f && AnyKey()) { if (Input.GetKeyDown(KeyCode.Escape)) _skipAll = true; break; }
                yield return null;
            }
        }
        yield return Fade(g, 1f, 0f, 0.6f);
        Destroy(g.gameObject);
        yield return Wait(0.25f);
    }

    private static int PartLen(CanvasGroup part)
    {
        var t = part.GetComponentInChildren<Text>();
        return t != null ? t.text.Length : 0;
    }

    /// <summary>문단이 나타나는 중: 아무 키 = 한 번에 다 보이기, ESC = 남은 카드 전부 건너뛰기</summary>
    private bool CheckSkip()
    {
        if (!AnyKey()) return false;
        if (Input.GetKeyDown(KeyCode.Escape)) _skipAll = true;
        return true;
    }

    private CanvasGroup Group(string name)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasGroup));
        go.transform.SetParent(_rt, false);
        var r = (RectTransform)go.transform;
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
        r.sizeDelta = new Vector2(1600f, 1000f);
        var cg = go.GetComponent<CanvasGroup>();
        cg.alpha = 0f; cg.interactable = false; cg.blocksRaycasts = false;
        return cg;
    }

    private CanvasGroup Line(CanvasGroup parent, string text, int size, Color color, float topY, float height)
    {
        var holder = new GameObject("Line", typeof(RectTransform), typeof(CanvasGroup));
        holder.transform.SetParent(parent.transform, false);
        var r = (RectTransform)holder.transform;
        r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
        r.pivot = new Vector2(0.5f, 1f);
        r.sizeDelta = new Vector2(1600f, height);
        r.anchoredPosition = new Vector2(0f, topY);
        var t = RuntimeUIKit.AddText(holder.transform, text, size, color, Vector2.zero, new Vector2(1600f, height), TextAnchor.UpperCenter);
        t.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        t.lineSpacing = 1.2f;
        t.font = KFont;
        var cg = holder.GetComponent<CanvasGroup>();
        cg.interactable = false; cg.blocksRaycasts = false;
        return cg;
    }

    private static IEnumerator Fade(CanvasGroup g, float from, float to, float dur)
    {
        float t = 0f;
        while (t < dur && g != null)
        {
            t += Time.unscaledDeltaTime;
            g.alpha = Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / dur));
            yield return null;
        }
        if (g != null) g.alpha = to;
    }

    private static IEnumerator Wait(float s)
    {
        float t = 0f;
        while (t < s) { t += Time.unscaledDeltaTime; yield return null; }
    }
}
