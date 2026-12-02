using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public class SceneFadeIn : MonoBehaviour
{
    [SerializeField] private float fadeDuration = 1.0f;
    [SerializeField] private float maxLoadingWait = 20f;   // 미리 만들기가 아무리 오래 걸려도 이 시간이 지나면 화면을 염

    /// <summary>검은 로딩 화면(작전 카드 + "로딩 중")이 떠 있는 동안 true → 작전 명령서는 이게 끝난 뒤 시작</summary>
    public static bool Loading { get; private set; }

    private void Awake()
    {
        StartCoroutine(FadeIn());
    }

    private IEnumerator FadeIn()
    {
        // 브리핑 씬에서 넘어온 오버레이가 있으면 재사용, 없으면 새로 생성
        var existing = GameObject.Find(BriefingSceneLoader.OverlayName);
        CanvasGroup cg;

        if (existing != null)
        {
            cg = existing.GetComponent<CanvasGroup>();
            if (cg == null) cg = existing.AddComponent<CanvasGroup>();
            cg.alpha = 1f;
        }
        else
        {
            existing = BuildBlackCanvas();
            cg = existing.GetComponent<CanvasGroup>();
        }

        // 로딩: 이펙트·소리·셰이더를 미리 만드는 동안(GamePrewarm) 검은 화면 + 작전 카드 + "로딩 중 ..." 유지
        Loading = true;
        var loadingText = FindLoadingText(existing);
        string label = loadingText != null ? loadingText.text.TrimEnd('.', ' ') : null;
        float w = 0f;
        yield return null; yield return null;   // GameFlowBootstrap이 GamePrewarm을 붙일 시간
        bool hasPrewarm = FindObjectOfType<GamePrewarm>() != null;
        while (hasPrewarm && !GamePrewarm.Done && w < maxLoadingWait)
        {
            w += Time.unscaledDeltaTime;
            if (loadingText != null) loadingText.text = label + new string('.', 1 + (int)(w / 0.4f) % 3).Insert(0, " ");
            yield return null;
        }
        Loading = false;

        // 페이드아웃
        float t = 0f;
        while (t < fadeDuration)
        {
            t += Time.unscaledDeltaTime;
            cg.alpha = 1f - Mathf.Clamp01(t / fadeDuration);
            yield return null;
        }

        Destroy(existing);
    }

    private static Text FindLoadingText(GameObject overlay)
    {
        var t = overlay.transform.Find("LoadingIndicator");
        return t != null ? t.GetComponentInChildren<Text>(true) : null;
    }

    private void OnDestroy() => Loading = false;

    private static GameObject BuildBlackCanvas()
    {
        var go = new GameObject(BriefingSceneLoader.OverlayName,
            typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));

        var canvas          = go.GetComponent<Canvas>();
        canvas.renderMode   = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000;

        var scaler                 = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode         = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);

        var cg            = go.AddComponent<CanvasGroup>();
        cg.alpha          = 1f;
        cg.blocksRaycasts = false;

        var img = new GameObject("Black", typeof(RectTransform), typeof(Image));
        img.transform.SetParent(go.transform, false);
        var r = img.GetComponent<RectTransform>();
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = Vector2.zero;
        r.offsetMax = Vector2.zero;
        img.GetComponent<Image>().color = Color.black;

        return go;
    }
}
