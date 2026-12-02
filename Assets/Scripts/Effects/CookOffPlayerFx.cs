using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 내 전차(티거) 탄약고 유폭 — 전차장 시점 연출. AmmoRackEffects가 유폭 순간에 부름 (포탑이 날아가는 TurretBlowOff와 같이).
/// 카메라·실내 모형은 포탑에 붙어 있어 포탑과 함께 날아감 — 여기선 그 위에 보이는 것만 더함.
///  해치 안 (짧고 강하게, 약 1초):
///   ① 0초: 바구니 아래·링 틈에서 주황·흰 불길이 솟구쳐 실내가 하얗게 타오름, 실내등 꺼짐, 크게 흔들림
///   ② 0.2초~: 포탑과 함께 들려 돌며 뚫린 링 아래로 불덩이가 보임 (TurretBlowOff)
///   ③ 0.55~0.9초: 화면이 하얗게 날아갔다 바로 검게 꺼짐 → 사망 페이드·귀 울림(PlayerDeathHandler·ShellShockFx)
///  해치 밖 (몸이 밖에 나와 있어 폭풍에 같이 날아감):
///   ① 0초: 아래에서 치솟는 불빛으로 화면이 주황·하얗게 번쩍
///   ② 0.1~1.4초: 시간이 느려지며(0.35배) 날아가는 포탑 위에서 불타는 차체·불기둥을 내려다봄
///   ③ 그 뒤 원래 속도로 돌아와 사망 페이드
/// </summary>
public static class CookOffPlayerFx
{
    public static void Play(Transform blastPoint)
    {
        if (PoolManager.Instance == null) return;
        bool inside = CommanderHatch.Inside01 > 0.5f && TigerInteriorView.Active;
        PoolManager.Instance.StartCoroutine(inside ? Inside(blastPoint) : Outside());
    }

    // ── 해치 안 ─────────────────────────────
    private static IEnumerator Inside(Transform blastPoint)
    {
        var view = TigerInteriorView.Instance;
        var cc = CameraController.cameraInstance;
        if (cc != null) cc.TriggerShake(4f);
        if (view != null && view.Turret != null) InteriorHitFx.Blast(view);

        var ov = Overlay(out var img);
        float t = 0f;
        while (t < 1.1f)
        {
            t += Time.unscaledDeltaTime;
            // 처음 0.1초 주황 번쩍 → 잦아들었다가 0.55초부터 하얗게 덮임 → 0.8초부터 검게
            float flash = Mathf.Clamp01(1f - t / 0.18f) * 0.55f;
            float white = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.5f, 0.72f, t));
            float black = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.78f, 1.0f, t));
            Color c = Color.Lerp(new Color(1f, 0.75f, 0.45f), new Color(1f, 0.97f, 0.9f), white);
            c = Color.Lerp(c, Color.black, black);
            c.a = Mathf.Max(flash, white, black);
            img.color = c;
            yield return null;
        }
        img.color = Color.black;
        // 검은 화면은 다음 씬(사망 페이드가 덮음)까지 유지: 씬이 바뀌면 같이 사라짐
    }

    // ── 해치 밖 ─────────────────────────────
    private static IEnumerator Outside()
    {
        var cc = CameraController.cameraInstance;
        if (cc != null) cc.TriggerShake(3f);
        var ov = Overlay(out var img);
        float t = 0f;
        bool slowed = false;
        try
        {
            while (t < 1.8f)
            {
                t += Time.unscaledDeltaTime;
                float flash = Mathf.Clamp01(1f - t / 0.35f);
                img.color = new Color(1f, Mathf.Lerp(0.7f, 0.95f, flash), Mathf.Lerp(0.4f, 0.85f, flash), flash * 0.85f);
                // 날아가는 동안 잠깐 느리게
                if (t > 0.1f && t < 1.4f)
                {
                    float k = Mathf.InverseLerp(0.1f, 0.3f, t) * (1f - Mathf.InverseLerp(1.1f, 1.4f, t));
                    Time.timeScale = Mathf.Lerp(1f, 0.35f, k);
                    slowed = true;
                }
                else if (slowed) { Time.timeScale = 1f; slowed = false; }
                yield return null;
            }
        }
        finally
        {
            if (slowed || Time.timeScale < 1f) Time.timeScale = 1f;
            if (ov != null) Object.Destroy(ov);
        }
    }

    private static GameObject Overlay(out Image img)
    {
        var go = new GameObject("CookOffOverlay", typeof(Canvas));
        var c = go.GetComponent<Canvas>();
        c.renderMode = RenderMode.ScreenSpaceOverlay;
        c.sortingOrder = 32100;   // 사망 페이드(32767) 바로 아래
        var ig = new GameObject("Fill", typeof(RectTransform), typeof(Image));
        ig.transform.SetParent(go.transform, false);
        var rt = ig.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        img = ig.GetComponent<Image>();
        img.raycastTarget = false;
        img.color = new Color(0f, 0f, 0f, 0f);
        return go;
    }
}
