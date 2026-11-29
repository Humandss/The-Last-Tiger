using UnityEngine;

/// <summary>
/// 멀리서 나는 포성·폭발음 설정 (적 전차 SoundController, 포탄·폭발 풀 소리에 공통).
///
/// 2D로 틀면 방향이 없어 귀 옆에서 울리는 느낌이고, 기본 3D(로그 감쇠)는 수백 m만 가도 거의 안 들림.
/// 그래서 3D 방향감은 살리되 "멀다"는 느낌은 볼륨이 아니라 소리 색으로 냄:
///  ① 거리 감쇠: 실제처럼 거리에 반비례(거리 2배 → 소리 절반). 포성·폭발은 200m까지 그대로(원래 설정값),
///     장갑 피격은 80m, 도탄·스치는 소리는 20m까지 그대로 → 멀리서는 포성·폭발만 또렷하고 피격음은 작고 둔하게
///  ② 거리 따라 고음을 깎음(로우패스): 가까우면 "쾅!" 하고 날카롭게, 멀면 "쿵…" 하고 먹먹하게 → 멀리서 들리는 느낌의 핵심
///  ③ 퍼짐(spread): 가까운 소리가 한쪽 귀에만 딱 붙지 않고 넓게 퍼짐
///  ④ 도플러 끔 (포탄 소리가 이상하게 휘지 않게)
/// 음속 딜레이(PoolManager.GetSoundDelay)와 함께 쓰면 "번쩍 → 잠시 뒤 먹먹한 쿵"이 됨.
/// </summary>
public static class DistantAudio
{
    public const float DefaultMaxDistance = 3000f;

    /// <summary>소리 종류별 들리는 거리</summary>
    public enum Range { Far, Impact, Short, Ground }

    // 포성·폭발: 200m까지 그대로, 그 뒤 거리에 반비례 (= 원래 적 전차 설정 로그 감쇠 min 200m와 같은 크기). 최대 3km 기준
    private static readonly AnimationCurve Volume = new AnimationCurve(
        new Keyframe(0.000f, 1.000f),
        new Keyframe(0.067f, 1.000f),   //  200m
        new Keyframe(0.100f, 0.667f),   //  300m
        new Keyframe(0.167f, 0.400f),   //  500m
        new Keyframe(0.333f, 0.200f),   // 1000m
        new Keyframe(0.667f, 0.100f),   // 2000m
        new Keyframe(1.000f, 0.067f));  // 3000m

    // 장갑 피격("깡"): 80m까지 그대로, 500m 1/6, 1km 1/12, 2km에서 0. 최대 2km 기준
    private static readonly AnimationCurve ImpactVolume = new AnimationCurve(
        new Keyframe(0.00f, 1.00f),
        new Keyframe(0.04f, 1.00f),     //   80m
        new Keyframe(0.10f, 0.40f),     //  200m
        new Keyframe(0.25f, 0.16f),     //  500m
        new Keyframe(0.50f, 0.08f),     // 1000m
        new Keyframe(1.00f, 0.00f));    // 2000m
    private static readonly AnimationCurve ImpactCutoff = new AnimationCurve(
        new Keyframe(0.00f, 1.00f),
        new Keyframe(0.04f, 0.60f),     //   80m ≈ 13kHz
        new Keyframe(0.10f, 0.25f),     //  200m ≈ 5.5kHz
        new Keyframe(0.25f, 0.10f),     //  500m ≈ 2.2kHz (둔탁한 "탁")
        new Keyframe(1.00f, 0.04f));

    // 땅 착탄("퍽"+흙 떨어지는 소리): 50m까지 그대로, 200m 1/4, 500m 1/14, 1km에서 0. 쇳소리보다 덜 퍼짐
    private static readonly AnimationCurve GroundVolume = new AnimationCurve(
        new Keyframe(0.00f, 1.00f),
        new Keyframe(0.05f, 1.00f),     //   50m
        new Keyframe(0.20f, 0.25f),     //  200m
        new Keyframe(0.50f, 0.07f),     //  500m
        new Keyframe(1.00f, 0.00f));    // 1000m
    private static readonly AnimationCurve GroundCutoff = new AnimationCurve(
        new Keyframe(0.00f, 1.00f),
        new Keyframe(0.05f, 0.55f),
        new Keyframe(0.20f, 0.18f),
        new Keyframe(1.00f, 0.04f));

    // 도탄·스치는 소리: 20m까지 그대로, 100m 1/7, 200m에서 0
    private static readonly AnimationCurve ShortVolume = new AnimationCurve(
        new Keyframe(0.00f, 1.00f),
        new Keyframe(0.10f, 1.00f),     //  20m
        new Keyframe(0.25f, 0.40f),     //  50m
        new Keyframe(0.50f, 0.15f),     // 100m
        new Keyframe(1.00f, 0.00f));    // 200m

    // 거리 → 로우패스 차단 주파수 (0~1 = 0~22kHz)
    private static readonly AnimationCurve Cutoff = new AnimationCurve(
        new Keyframe(0.000f, 1.00f),    // 22kHz (그대로)
        new Keyframe(0.017f, 0.90f),
        new Keyframe(0.067f, 0.45f),    // 200m  ≈ 10kHz
        new Keyframe(0.167f, 0.22f),    // 500m  ≈ 5kHz
        new Keyframe(0.333f, 0.11f),    // 1km   ≈ 2.4kHz
        new Keyframe(1.000f, 0.045f));  // 3km   ≈ 1kHz

    // 거리 → 퍼짐 각도 (0~1 = 0~360°). 가까울수록 넓게
    private static readonly AnimationCurve Spread = new AnimationCurve(
        new Keyframe(0.000f, 0.35f),
        new Keyframe(0.067f, 0.20f),
        new Keyframe(1.000f, 0.10f));

    // 불타는 소리: 10m까지 그대로, 30m 1/3, 80m 1/12, 150m에서 0 (실제로 타닥거리는 소리는 가까이서만 들림)
    private static readonly AnimationCurve NearVolume = new AnimationCurve(
        new Keyframe(0.000f, 1.00f),
        new Keyframe(0.067f, 1.00f),    //  10m
        new Keyframe(0.200f, 0.33f),    //  30m
        new Keyframe(0.533f, 0.08f),    //  80m
        new Keyframe(1.000f, 0.00f));   // 150m

    /// <summary>불타는 소리처럼 가까이서만 들려야 하는 반복음: 150m 밖에서는 완전히 안 들림, 멀수록 먹먹하게</summary>
    public static void ApplyNear(AudioSource src, float maxDistance = 150f)
    {
        if (src == null) return;
        src.spatialBlend = 1f;
        src.dopplerLevel = 0f;
        src.rolloffMode = AudioRolloffMode.Custom;
        src.minDistance = 1f;
        src.maxDistance = maxDistance;
        src.SetCustomCurve(AudioSourceCurveType.CustomRolloff, NearVolume);
        src.SetCustomCurve(AudioSourceCurveType.Spread, Spread);
        var lpf = src.GetComponent<AudioLowPassFilter>();
        if (lpf == null) lpf = src.gameObject.AddComponent<AudioLowPassFilter>();
        lpf.lowpassResonanceQ = 1f;
        lpf.customCutoffCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.15f, 0.8f), new Keyframe(1f, 0.15f));
    }

    /// <summary>종류에 맞게 설정 (풀 소리처럼 재생할 때마다 종류가 바뀌는 소스용)</summary>
    public static void Configure(AudioSource src, Range range)
    {
        switch (range)
        {
            case Range.Impact: Setup(src, 2000f, ImpactVolume, ImpactCutoff); break;
            case Range.Short:  Setup(src, 200f, ShortVolume, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.3f))); break;
            case Range.Ground: Setup(src, 1000f, GroundVolume, GroundCutoff); break;
            default:           Apply(src); break;
        }
    }

    private static void Setup(AudioSource src, float maxDistance, AnimationCurve volume, AnimationCurve cutoff)
    {
        if (src == null) return;
        src.spatialBlend = 1f;
        src.dopplerLevel = 0f;
        src.rolloffMode = AudioRolloffMode.Custom;
        src.minDistance = 1f;
        src.maxDistance = maxDistance;
        src.SetCustomCurve(AudioSourceCurveType.CustomRolloff, volume);
        src.SetCustomCurve(AudioSourceCurveType.Spread, Spread);
        var lpf = src.GetComponent<AudioLowPassFilter>();
        if (lpf == null) lpf = src.gameObject.AddComponent<AudioLowPassFilter>();
        lpf.lowpassResonanceQ = 1f;
        lpf.customCutoffCurve = cutoff;
    }

    /// <summary>src를 원거리 포성·폭발용 3D 소리로 설정. 같은 오브젝트에 로우패스 필터를 붙임</summary>
    public static void Apply(AudioSource src, float maxDistance = DefaultMaxDistance)
    {
        if (src == null) return;
        src.spatialBlend = 1f;
        src.dopplerLevel = 0f;
        src.rolloffMode = AudioRolloffMode.Custom;
        src.minDistance = 1f;
        src.maxDistance = Mathf.Max(100f, maxDistance);
        src.SetCustomCurve(AudioSourceCurveType.CustomRolloff, Volume);
        src.SetCustomCurve(AudioSourceCurveType.Spread, Spread);

        var lpf = src.GetComponent<AudioLowPassFilter>();
        if (lpf == null) lpf = src.gameObject.AddComponent<AudioLowPassFilter>();
        lpf.lowpassResonanceQ = 1f;
        lpf.customCutoffCurve = Cutoff;   // 소스와 듣는 사람 거리로 자동 적용
    }
}
