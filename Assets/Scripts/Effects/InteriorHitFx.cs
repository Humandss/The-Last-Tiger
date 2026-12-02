using System.Collections;
using UnityEngine;

/// <summary>
/// 해치 안(전차 내부 화면)에 있을 때 내 전차가 관통당하면 실내에서 보이는 것:
///  - 뚫린 자리 안쪽에서 번쩍 + 불꽃 파편이 포탄 방향으로 확 튀어 벽에 흩어짐
///  - 실내에 회색 연기·먼지가 차오름 (몇 초 떠 있음)
///  - 실내등이 잠깐 깜빡임, 화면이 크게 흔들림
/// 전차 내부는 따로 그리는 레이어(TigerInteriorView.Layer, 오버레이 카메라)라 효과도 같은 레이어에 그림.
/// </summary>
public static class InteriorHitFx
{
    private static ParticleSystem _sparks, _smoke;

    public static void Play(Vector3 point, Vector3 dir, float caliber)
    {
        if (!TigerInteriorView.Active || !Ensure()) return;
        Vector3 f = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.forward;
        float k = Mathf.Clamp(caliber / 85f, 0.7f, 1.5f);
        Vector3 p = point + f * 0.12f;   // 장갑 안쪽 면

        // 번쩍
        _sparks.Emit(new ParticleSystem.EmitParams { position = p, velocity = Vector3.zero, startSize = 0.6f * k, startLifetime = 0.08f, startColor = new Color(1f, 0.8f, 0.5f) }, 1);
        // 불꽃 파편 (포탄 방향으로 원뿔)
        int n = Mathf.RoundToInt(70 * k);
        for (int i = 0; i < n; i++)
        {
            Vector3 v = (f + Random.insideUnitSphere * 0.6f).normalized * Random.Range(5f, 20f);
            _sparks.Emit(new ParticleSystem.EmitParams
            {
                position = p + Random.insideUnitSphere * 0.03f, velocity = v,
                startSize = Random.Range(0.012f, 0.035f), startLifetime = Random.Range(0.2f, 0.7f),
                startColor = new Color(1f, Random.Range(0.55f, 0.85f), Random.Range(0.2f, 0.4f))
            }, 1);
        }
        // 연기·먼지 (실내에 퍼지며 떠 있음)
        int m = Mathf.RoundToInt(14 * k);
        for (int i = 0; i < m; i++)
        {
            float g = Random.Range(0.28f, 0.45f);
            _smoke.Emit(new ParticleSystem.EmitParams
            {
                position = p + f * Random.Range(0.05f, 0.6f) + Random.insideUnitSphere * 0.15f,
                velocity = (f * 0.6f + Random.insideUnitSphere) * Random.Range(0.4f, 1.6f),
                startSize = Random.Range(0.25f, 0.6f) * k, startLifetime = Random.Range(3f, 6f),
                startColor = new Color(g, g * 0.97f, g * 0.92f, Random.Range(0.35f, 0.6f)),
                rotation = Random.Range(0f, 360f)
            }, 1);
        }

        var cc = CameraController.cameraInstance;
        if (cc != null) cc.TriggerShake(2.2f * k);
        if (PoolManager.Instance != null)
        {
            PoolManager.Instance.StartCoroutine(Flash(p, k));
            PoolManager.Instance.StartCoroutine(Flicker());
        }
    }

    /// <summary>탄약고 유폭 (해치 안): 바구니 아래·링 틈에서 불길이 실내 가득 솟구치고, 실내등은 꺼지고 불빛만 남음</summary>
    public static void Blast(TigerInteriorView view)
    {
        if (view == null || view.Turret == null || !Ensure()) return;
        var tr = view.Turret;
        view.InteriorVolume(out var min, out var max);
        Vector3 up = tr.up;
        for (int i = 0; i < 160; i++)
        {
            var lp = new Vector3(Random.Range(min.x, max.x), min.y + Random.Range(-0.2f, 0.3f), Random.Range(min.z, max.z));
            _sparks.Emit(new ParticleSystem.EmitParams
            {
                position = tr.TransformPoint(lp),
                velocity = (up + Random.insideUnitSphere * 0.5f).normalized * Random.Range(6f, 18f),
                startSize = Random.Range(0.25f, 0.7f), startLifetime = Random.Range(0.25f, 0.6f),
                startColor = new Color(1f, Random.Range(0.6f, 0.95f), Random.Range(0.3f, 0.6f))
            }, 1);
        }
        for (int i = 0; i < 120; i++)
        {
            var lp = new Vector3(Random.Range(min.x, max.x), Random.Range(min.y, max.y), Random.Range(min.z, max.z));
            _sparks.Emit(new ParticleSystem.EmitParams
            {
                position = tr.TransformPoint(lp), velocity = Random.insideUnitSphere * Random.Range(4f, 14f),
                startSize = Random.Range(0.015f, 0.04f), startLifetime = Random.Range(0.3f, 0.8f),
                startColor = new Color(1f, Random.Range(0.5f, 0.8f), 0.25f)
            }, 1);
        }
        if (PoolManager.Instance != null) PoolManager.Instance.StartCoroutine(BlastLight(view, tr.TransformPoint(new Vector3(0f, min.y, 0f))));
    }

    private static IEnumerator BlastLight(TigerInteriorView view, Vector3 p)
    {
        // 실내등 꺼짐
        foreach (var l in view.GetComponentsInChildren<Light>(true)) if (l != null && l.name == "InteriorLight") l.enabled = false;
        var go = new GameObject("InteriorBlastLight") { layer = TigerInteriorView.Layer };
        go.transform.position = p;
        var li = go.AddComponent<Light>();
        li.type = LightType.Point; li.color = new Color(1f, 0.7f, 0.4f); li.range = 6f; li.shadows = LightShadows.None;
        li.cullingMask = 1 << TigerInteriorView.Layer;
        float t = 0f;
        while (t < 1.5f && li != null)
        {
            li.intensity = Mathf.Lerp(25f, 6f, t / 1.5f) * Random.Range(0.75f, 1.15f);
            t += Time.unscaledDeltaTime;
            yield return null;
        }
        if (go != null) Object.Destroy(go);
    }

    private static IEnumerator Flash(Vector3 p, float k)
    {
        var go = new GameObject("InteriorHitFlash") { layer = TigerInteriorView.Layer };
        go.transform.position = p;
        var l = go.AddComponent<Light>();
        l.type = LightType.Point; l.color = new Color(1f, 0.65f, 0.35f); l.range = 3.5f; l.shadows = LightShadows.None;
        l.cullingMask = 1 << TigerInteriorView.Layer;
        float t = 0f, dur = 0.18f;
        while (t < dur && l != null) { l.intensity = Mathf.Lerp(8f, 0f, t / dur) * k; t += Time.deltaTime; yield return null; }
        if (go != null) Object.Destroy(go);
    }

    /// <summary>실내등이 충격으로 잠깐 깜빡임</summary>
    private static IEnumerator Flicker()
    {
        var view = TigerInteriorView.Instance;
        if (view == null) yield break;
        var lights = view.GetComponentsInChildren<Light>(true);
        var orig = new float[lights.Length];
        for (int i = 0; i < lights.Length; i++) orig[i] = lights[i] != null ? lights[i].intensity : 0f;
        float t = 0f;
        while (t < 0.9f)
        {
            float on = Random.value < 0.45f ? Random.Range(0f, 0.25f) : Random.Range(0.6f, 1.1f);
            for (int i = 0; i < lights.Length; i++) if (lights[i] != null && lights[i].name == "InteriorLight") lights[i].intensity = orig[i] * on;
            float w = Random.Range(0.03f, 0.09f);
            t += w;
            yield return new WaitForSeconds(w);
        }
        for (int i = 0; i < lights.Length; i++) if (lights[i] != null && lights[i].name == "InteriorLight") lights[i].intensity = orig[i];
    }

    /// <summary>게임 시작 로딩 때 미리 만들어 둠 (GamePrewarm)</summary>
    public static bool Prewarm() => Ensure();

    private static bool Ensure()
    {
        if (_sparks != null) return true;
        var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (sh == null) return false;
        var add = CookOffFx.Mat(sh, CookOffFx.Dot(32, 1.4f), true, "InteriorHitSpark");
        var alpha = CookOffFx.Mat(sh, CookOffFx.Puff(128), false, "InteriorHitSmoke");

        _sparks = CookOffFx.Make("InteriorHitSparks", add, 1.2f, 1.5f, 400);
        _sparks.gameObject.layer = TigerInteriorView.Layer;
        CookOffFx.Fade(_sparks, new[] { (0f, 1f), (0.7f, 0.8f), (1f, 0f) }, new Color(1f, 0.4f, 0.1f));
        var r = _sparks.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = 0.025f; r.lengthScale = 1f;   // 날아가는 불똥 줄
        // 벽·바닥에 부딪혀 튐
        var col = _sparks.collision; col.enabled = true; col.type = ParticleSystemCollisionType.World;
        col.mode = ParticleSystemCollisionMode.Collision3D; col.dampen = 0.5f; col.bounce = 0.3f; col.lifetimeLoss = 0.2f;
        col.quality = ParticleSystemCollisionQuality.Low;

        _smoke = CookOffFx.Make("InteriorHitSmoke", alpha, -0.01f, 1.8f, 300);
        _smoke.gameObject.layer = TigerInteriorView.Layer;
        CookOffFx.Fade(_smoke, new[] { (0f, 0f), (0.08f, 1f), (0.6f, 0.6f), (1f, 0f) }, Color.white);
        CookOffFx.Grow(_smoke, 0.8f, 3f);
        return true;
    }
}
