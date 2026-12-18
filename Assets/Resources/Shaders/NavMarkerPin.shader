Shader "Custom/NavMarkerPin"
{
    Properties
    {
        _CoreColor ("Core Color", Color) = (0.055, 0.647, 0.914, 1)
        _CoreEdgeColor ("Core Edge Color", Color) = (0.145, 0.388, 0.922, 1)
        _RingColor ("Outer Ring Color", Color) = (1, 1, 1, 1)
        _ShadowColor ("Shadow Color", Color) = (0.055, 0.350, 0.800, 0.32)
        _Mode ("0=SolidPin, 1=PulseRing, 2=WaveCenterRing", Float) = 0
        _Opacity ("Opacity", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags { "Queue"="Transparent+10" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off
        Lighting Off
        ZWrite Off
        Offset -2, -2
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            fixed4 _CoreColor;
            fixed4 _CoreEdgeColor;
            fixed4 _RingColor;
            fixed4 _ShadowColor;
            float _Mode;
            float _Opacity;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 p = i.uv * 2.0 - 1.0;
                float r = length(p);
                float aa = max(fwidth(r), 0.012);

                if (_Mode > 1.5)
                {
                    // Mode 2: 起点轻盈镂空波心环（非实心圆点：清晰青蓝细环 + 柔和白描边 + 半透波心微光）
                    float outerRing = (1.0 - smoothstep(0.84 - aa, 0.84 + aa, r)) * smoothstep(0.54 - aa, 0.54 + aa, r);
                    float whiteRim = (1.0 - smoothstep(0.94 - aa, 0.94 + aa, r)) * smoothstep(0.82 - aa, 0.82 + aa, r);
                    float innerGlow = (1.0 - smoothstep(0.56 - aa, 0.56 + aa, r)) * 0.24;
                    fixed3 col = lerp(_CoreColor.rgb, _RingColor.rgb, saturate(whiteRim));
                    float a = saturate(outerRing * 0.94 + whiteRim * 0.85 + innerGlow) * _Opacity;
                    return fixed4(col, a);
                }

                if (_Mode > 0.5)
                {
                    // Mode 1: 平滑抗锯齿扩散雷达波纹环
                    float outerM = 1.0 - smoothstep(0.92 - aa, 0.92 + aa, r);
                    float innerM = smoothstep(0.68 - aa, 0.68 + aa, r);
                    float ringA = outerM * innerM;
                    float fillA = (1.0 - innerM) * 0.20 * saturate(1.0 - r * 0.6);
                    float a = saturate(ringA * 0.85 + fillA) * _Opacity;
                    return fixed4(_CoreColor.rgb, a);
                }

                // Mode 0: 多层高精立体定位圆标（底影 + 纯白厚圈 + 渐变亮芯 + 中心高光）
                float shT = saturate((1.0 - r) / 0.32);
                float shAlpha = shT * shT * _ShadowColor.a;

                float ringMask = 1.0 - smoothstep(0.70 - aa, 0.70 + aa, r);
                float coreMask = 1.0 - smoothstep(0.47 - aa, 0.47 + aa, r);
                float glintMask = 1.0 - smoothstep(0.16 - aa, 0.16 + aa, length(p - float2(-0.11, 0.12)));

                float coreT = saturate(r / 0.47);
                fixed3 coreRgb = lerp(_CoreColor.rgb, _CoreEdgeColor.rgb, coreT * coreT);
                coreRgb = lerp(coreRgb, fixed3(1.0, 1.0, 1.0), glintMask * 0.36);

                fixed3 badgeRgb = lerp(_RingColor.rgb, coreRgb, coreMask);
                fixed3 outRgb = lerp(_ShadowColor.rgb, badgeRgb, ringMask);
                float outAlpha = max(shAlpha, ringMask) * _Opacity;
                return fixed4(outRgb, outAlpha);
            }
            ENDCG
        }
    }
}
