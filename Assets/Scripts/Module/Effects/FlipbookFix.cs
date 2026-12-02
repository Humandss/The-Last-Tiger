using UnityEngine;

/// <summary>
/// 플립북(여러 장면을 한 장에 격자로 그린) 불 텍스처를 쓰는 파티클이 텍스처 시트 애니메이션 없이 쓰이면
/// 불꽃 한 장마다 격자 전체(작은 폭발 64개)가 통째로 찍힘 → 실행 중에 텍스처 시트 애니메이션을 켜서 한 칸씩 보이게 함.
///  - EmberExpl4 (Hovl, 8×8 = 64장): 앞쪽은 타오르는 불, 중간은 사그라드는 불씨, 뒤쪽은 검은 연기.
///    지속되는 불길에는 타오르는 부분(2~22번째 장)만 수명 동안 한 번 재생
/// 주의: Hovl 불 셰이더(HS_Explosion)는 자기 안에서도 8×8로 나눠 한 칸을 고름(_TilingXY). 텍스처 시트 애니메이션까지 켜면
/// 두 번 나눠져서 한 장면의 한가운데 아주 작은 부분이 입자 전체로 늘어나 → 반투명한 네모 판으로 보였음.
/// 그래서 그 셰이더면 재질 사본의 _TilingXY를 1×1로 바꿔 셰이더 쪽 나눔을 끄고, 칸 고르기는 텍스처 시트 애니메이션만 함.
/// 유폭 화재(AmmoRackEffects)·엔진/연료 화재(TankFireEffects)가 불을 만들 때 부름. 프리팹 파일은 건드리지 않음.
/// </summary>
public static class FlipbookFix
{
    private static readonly System.Collections.Generic.Dictionary<Material, Material> _untiled = new();

    private static Material Untiled(Material src)
    {
        if (src == null || !src.HasProperty("_TilingXY")) return src;
        Vector4 v = src.GetVector("_TilingXY");
        if (Mathf.Approximately(v.x, 1f) && Mathf.Approximately(v.y, 1f)) return src;
        if (_untiled.TryGetValue(src, out var m) && m != null) return m;
        m = new Material(src) { name = src.name + "_Untiled" };
        m.SetVector("_TilingXY", new Vector4(1f, 1f, v.z, v.w));
        _untiled[src] = m;
        return m;
    }

    public static void Apply(GameObject fx)
    {
        if (fx == null) return;
        foreach (var r in fx.GetComponentsInChildren<ParticleSystemRenderer>(true))
        {
            var m = r.sharedMaterial;
            var tex = m != null ? m.mainTexture : null;
            if (tex == null || !tex.name.StartsWith("EmberExpl")) continue;
            var ps = r.GetComponent<ParticleSystem>();
            if (ps == null) continue;
            r.sharedMaterial = Untiled(m);   // 셰이더 쪽 8×8 나눔 끔 (두 번 나뉘어 네모 판이 되던 것)
            var tsa = ps.textureSheetAnimation;
            if (tsa.enabled && tsa.numTilesX == 8) continue;   // 이미 맞춰 둠
            tsa.enabled = true;
            tsa.mode = ParticleSystemAnimationMode.Grid;
            tsa.numTilesX = 8;
            tsa.numTilesY = 8;
            tsa.animation = ParticleSystemAnimationType.WholeSheet;
            tsa.cycleCount = 1;
            // 64장 중 2~22번째(타오르는 불) 사이만: 0~1 사이 비율로 지정
            tsa.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 2f / 64f, 1f, 22f / 64f));
            tsa.startFrame = new ParticleSystem.MinMaxCurve(0f, 3f / 64f);   // 불꽃마다 시작 장을 조금씩 달리 (같은 모양 반복 안 되게)
        }
    }
}
