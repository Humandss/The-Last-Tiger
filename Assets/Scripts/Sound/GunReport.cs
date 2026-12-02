using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 주포 포성의 메아리 층 (모든 전차 공통). 포성 "본체"(프리팹에 넣은 소리) 위에
/// 중간 거리 울림(Mid)과 먼 거리 울림(Far)을 조금씩 늦게 겹쳐 "쾅—우르릉…" 하고 평원에 퍼지게 함.
///  - 구경별 소리 (Resources/Sound/GunReport):
///    88: 티거 88mm, T-34-85(85mm, 비슷한 크기)   75: T-34-76   120: IS-2 122mm (본체도 120mm 소리로 바꿈 — 원래는 작은 포 소리였음)
///  - 멀리 있는 적일수록 울림 층이 커짐 (가까우면 날카로운 본체, 멀면 우르릉 울림이 주가 됨)
/// Squad 44 사운드 팩에서 뽑음 (Resources/Sound는 git에 올리지 않음).
/// </summary>
public static class GunReport
{
    public sealed class Set { public AudioClip[] Body, Mid, Far; }

    private static readonly Dictionary<string, Set> _cache = new();

    public static string GroupFor(float caliber) => caliber >= 100f ? "120" : caliber >= 80f ? "88" : "75";

    public static Set Get(float caliber)
    {
        string g = GroupFor(caliber);
        if (_cache.TryGetValue(g, out var s)) return s;
        s = new Set
        {
            Body = Load($"Sound/GunReport/{g}/Body"),
            Mid = Load($"Sound/GunReport/{g}/Mid"),
            Far = Load($"Sound/GunReport/{g}/Far"),
        };
        _cache[g] = s;
        return s;
    }

    private static AudioClip[] Load(string path)
    {
        var a = Resources.LoadAll<AudioClip>(path);
        return a != null && a.Length > 0 ? a : null;
    }

    public static AudioClip Pick(AudioClip[] a) => a == null || a.Length == 0 ? null : a[Random.Range(0, a.Length)];
}
