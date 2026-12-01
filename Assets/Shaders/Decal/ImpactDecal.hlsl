#ifndef IMPACT_DECAL_INCLUDED
#define IMPACT_DECAL_INCLUDED

// =========================================================
// ImpactDecal.hlsl
//
// 피격 타입(관통/도탄/무관통)에 따라 다른 비주얼을 출력하는
// Shader Graph Custom Function용 HLSL 파일.
// =========================================================

void ImpactDecal_float(
    float2 UV,
    float ImpactType,              // 0 = Penetration, 1 = Ricochet, 2 = NoPenetration
    UnityTexture2D PenMap,         // 관통
    UnityTexture2D RicochetMap, // 도탄
    UnityTexture2D NonPenMap, // 무관통
    out float3 Albedo,
    out float Alpha,
    out float Smoothness,
    out float Metallic,
    out float AmbientOcclusion
)
{
    
    float4 penSample = SAMPLE_TEXTURE2D(PenMap.tex, PenMap.samplerstate, UV);
    float4 noPenSample = SAMPLE_TEXTURE2D(NonPenMap.tex, NonPenMap.samplerstate, UV);
    float4 ricSample = SAMPLE_TEXTURE2D(RicochetMap.tex, RicochetMap.samplerstate, UV);

    float4 s = ImpactType < 0.5 ? penSample : (ImpactType < 1.5 ? ricSample : noPenSample);

    // 텍스처(Tools/make_impact_decals.py): RGB = 색, A = 덮는 정도(가장자리는 부드럽게 줄어듦)
    // 예전: 알파를 0.85에서 칼같이 잘라 가장자리가 딱딱하게 끊겼음
    Albedo = s.rgb;
    Alpha  = smoothstep(0.03, 0.6, s.a);

    // 밝고 무채색인 곳 = 도료가 벗겨진 맨 쇠 → 금속처럼 반짝임. 어두운 곳(구멍·그을음)은 거칠고 그늘짐
    float lum  = dot(s.rgb, float3(0.299, 0.587, 0.114));
    float sat  = max(s.r, max(s.g, s.b)) - min(s.r, min(s.g, s.b));
    float bare = saturate((lum - 0.3) / 0.25) * saturate(1.0 - sat * 4.0);
    Metallic         = lerp(0.1, 0.85, bare);
    Smoothness       = lerp(0.12, 0.62, bare);
    AmbientOcclusion = lerp(0.5, 1.0, saturate(lum * 2.5));
}

#endif // IMPACT_DECAL_INCLUDED
