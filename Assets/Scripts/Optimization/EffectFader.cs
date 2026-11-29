using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 불·연기 같은 지속 이펙트를 "점점 커지며 시작 → 점점 작아지며 끝" 나게 한다.
///
/// 바꾸는 것: 각 ParticleSystem의 방출량 배율(rateOverTime/Distance)과 새 입자 크기 배율(startSize)만.
///  - emission.enabled는 건드리지 않음 (WreckEffectManager가 거리 컬링에 사용)
///  - 원래 값은 처음 한 번 기억해 두고, 풀에서 다시 꺼내거나(OnEnable) 꺼질 때(OnDisable) 항상 원래대로 되돌림
///  - 끝낼 때는 방출을 줄인 뒤 멈추고, 남은 입자가 다 사라진 다음에 풀로 반납 (그 사이 다시 꺼내 쓰면 반납 안 함)
///
/// 사용: EffectFader.FadeIn(vfx), EffectFader.FadeOutAndReturn(vfx)
/// </summary>
public class EffectFader : MonoBehaviour
{
    private const float StartSizeK = 0.25f;   // 시작·끝 때 새 입자 크기 (원래의 25%)

    private struct PsInfo { public ParticleSystem ps; public float rate, rateDist, size; }
    private readonly List<PsInfo> _ps = new List<PsInfo>();
    private bool _captured;
    private float _k = 1f;
    private Coroutine _co;

    // ── 외부 API ────────────────────────────────────────
    /// <summary>방금 꺼낸 이펙트를 작게 시작해 seconds에 걸쳐 원래 크기로</summary>
    public static void FadeIn(GameObject vfx, float seconds = 1.5f)
    {
        if (vfx == null) return;
        var f = Get(vfx);
        f.Begin(f.RampTo(1f, seconds, null));
    }

    /// <summary>seconds에 걸쳐 작아지며 방출을 멈추고, 남은 입자가 사라지면 풀로 반납</summary>
    public static void FadeOutAndReturn(GameObject vfx, float seconds = 2.0f)
    {
        if (vfx == null) return;
        if (!vfx.activeInHierarchy) { PoolManager.Instance?.Return(vfx); return; }
        var f = Get(vfx);
        int gen = PoolManager.Instance != null ? PoolManager.Instance.GetGeneration(vfx) : 0;
        f.Begin(f.RampTo(0f, seconds, () => f.StartCoroutine(f.StopAndReturn(gen))));
    }

    private static EffectFader Get(GameObject vfx)
    {
        var f = vfx.GetComponent<EffectFader>();
        if (f == null) f = vfx.AddComponent<EffectFader>();
        f.Capture();
        return f;
    }

    // ── 내부 ────────────────────────────────────────────
    private void Capture()
    {
        if (_captured) return;
        _captured = true;
        foreach (var ps in GetComponentsInChildren<ParticleSystem>(true))
        {
            var em = ps.emission; var main = ps.main;
            _ps.Add(new PsInfo { ps = ps, rate = em.rateOverTimeMultiplier, rateDist = em.rateOverDistanceMultiplier, size = main.startSizeMultiplier });
        }
    }

    private void Apply(float k)
    {
        _k = k;
        float rateK = k;
        float sizeK = Mathf.Lerp(StartSizeK, 1f, k);
        foreach (var p in _ps)
        {
            if (p.ps == null) continue;
            var em = p.ps.emission; var main = p.ps.main;
            em.rateOverTimeMultiplier = p.rate * rateK;
            em.rateOverDistanceMultiplier = p.rateDist * rateK;
            main.startSizeMultiplier = p.size * sizeK;
        }
    }

    private void Begin(IEnumerator routine)
    {
        if (_co != null) StopCoroutine(_co);
        _co = StartCoroutine(routine);
    }

    private IEnumerator RampTo(float target, float seconds, System.Action done)
    {
        if (target > _k && _k >= 0.999f) Apply(0f);   // 새로 시작: 작게부터
        float from = _k;
        seconds = Mathf.Max(0.01f, seconds);
        for (float t = 0f; t < seconds; t += Time.deltaTime)
        {
            Apply(Mathf.Lerp(from, target, Mathf.SmoothStep(0f, 1f, t / seconds)));
            yield return null;
        }
        Apply(target);
        _co = null;
        done?.Invoke();
    }

    private IEnumerator StopAndReturn(int generation)
    {
        float maxLife = 0f;
        foreach (var p in _ps)
        {
            if (p.ps == null) continue;
            maxLife = Mathf.Max(maxLife, p.ps.main.startLifetime.constantMax);
            p.ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);   // 남은 입자는 자연 소멸
        }
        float trail = 0f;
        foreach (var tr in GetComponentsInChildren<TrailRenderer>(true)) trail = Mathf.Max(trail, tr.time);
        yield return new WaitForSeconds(Mathf.Max(maxLife, trail) + 0.3f);

        if (PoolManager.Instance == null) { gameObject.SetActive(false); yield break; }
        if (PoolManager.Instance.GetGeneration(gameObject) != generation) yield break;   // 그 사이 다시 꺼내 쓰는 중
        transform.SetParent(null);
        PoolManager.Instance.Return(gameObject);
    }

    private void OnEnable()
    {
        if (_captured) Apply(1f);   // 풀에서 다시 꺼냄 → 원래 값으로 (FadeIn을 부르면 거기서 다시 작게 시작)
    }

    private void OnDisable()
    {
        if (_co != null) { StopCoroutine(_co); _co = null; }
        if (_captured) Apply(1f);   // 반납될 때 원래 값 복구
    }
}
