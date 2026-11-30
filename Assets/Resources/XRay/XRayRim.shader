// 엑스레이 내부 모듈용: 얼음빛 반투명 + 가장자리가 하얗게 빛나는 테두리(림 라이트).
// 외형에 가려지지 않게 항상 위에 그림(_ZTest = Always). 빛과 상관없이 고정된 방향광으로 은은하게 음영.
// TankXRayViewer / XRayHitCam이 Resources.Load로 불러 씀 (Resources 폴더라 빌드에 포함됨).
Shader "TLT/XRayRim"
{
    Properties
    {
        _Color ("Color", Color) = (0.62, 0.82, 1.0, 0.30)
        _RimColor ("Rim Color", Color) = (0.92, 0.97, 1.0, 1.0)
        _RimPower ("Rim Power", Range(0.5, 8)) = 2.6
        _RimStrength ("Rim Strength", Range(0, 2)) = 0.9
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("ZTest", Float) = 8
    }
    SubShader
    {
        Tags { "Queue" = "Transparent+20" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            ZWrite Off
            ZTest [_ZTest]
            Cull Back
            Blend SrcAlpha OneMinusSrcAlpha

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _Color, _RimColor;
            float _RimPower, _RimStrength;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; };
            struct v2f { float4 pos : SV_POSITION; float3 n : TEXCOORD0; float3 v : TEXCOORD1; };

            v2f vert (appdata i)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(i.vertex);
                o.n = UnityObjectToWorldNormal(i.normal);
                o.v = WorldSpaceViewDir(i.vertex);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float3 n = normalize(i.n), v = normalize(i.v);
                float ndv = saturate(dot(n, v));
                float rim = pow(1.0 - ndv, _RimPower) * _RimStrength;
                float shade = 0.55 + 0.45 * saturate(dot(n, normalize(float3(0.35, 0.85, 0.4))));
                fixed4 c;
                c.rgb = _Color.rgb * shade + _RimColor.rgb * rim;
                c.a = saturate(_Color.a + rim * 0.55);
                return c;
            }
            ENDCG
        }
    }
}
