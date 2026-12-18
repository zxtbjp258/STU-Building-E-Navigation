Shader "Custom/NavRouteRibbon"
{
    Properties
    {
        _BodyColor ("Body Core Color", Color) = (0.180, 0.486, 0.965, 1)
        _CrownColor ("Body Center Crown", Color) = (0.310, 0.592, 0.992, 1)
        _CasingColor ("Casing Outline Color", Color) = (0.114, 0.306, 0.847, 1)
        _ShadowColor ("Floor Shadow Color", Color) = (0.114, 0.306, 0.847, 0.24)
        _ChevronColor ("Chevron Color", Color) = (1, 1, 1, 1.0)
        _TotalHalfW ("Total Ribbon Half Width (m)", Float) = 0.62
        _ChevronPeriod ("Chevron Period (m)", Float) = 4.6
        _ScrollSpeed ("Scroll Speed (m/s)", Float) = 1.65
    }

    SubShader
    {
        Tags { "Queue"="Transparent+5" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off
        Lighting Off
        ZWrite Off
        Offset -1, -1
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            fixed4 _BodyColor;
            fixed4 _CrownColor;
            fixed4 _CasingColor;
            fixed4 _ShadowColor;
            fixed4 _ChevronColor;
            float _TotalHalfW;
            float _ChevronPeriod;
            float _ScrollSpeed;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv0 : TEXCOORD0; // Strip: (distMeters, signedLateral [-1..1])
                float2 uv1 : TEXCOORD1; // Cap / CornerDot: local radial vector (cos, sin)
                fixed4 color : COLOR;   // r = chevronWeight, g = isEndCap, b = isCornerDot
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv0 : TEXCOORD0;
                float2 uv1 : TEXCOORD1;
                fixed4 color : COLOR;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv0 = v.uv0;
                o.uv1 = v.uv1;
                o.color = v.color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // Mode 2: 弯道圆润白点（高精 SDF 圆形 + 细钴蓝描边）
                if (i.color.b > 0.5)
                {
                    float r = length(i.uv1);
                    float aa = max(fwidth(r), 0.015);
                    float outerMask = 1.0 - smoothstep(0.92 - aa, 0.92 + aa, r);
                    float whiteMask = 1.0 - smoothstep(0.68 - aa, 0.68 + aa, r);
                    fixed3 col = lerp(_CasingColor.rgb, fixed3(1.0, 1.0, 1.0), whiteMask);
                    return fixed4(col, outerMask * 0.96);
                }

                // 距离场 d ∈ [0, 1]：0 为路线中心线，0.56 为宝石蓝主干边，0.70 为深蓝轮廓外边，1.0 为柔和底影外缘
                bool isCap = i.color.g > 0.5;
                float d = isCap ? length(i.uv1) : abs(i.uv0.y);
                float fwD = max(fwidth(d), 0.008);

                const float bodyEdge = 0.56;
                const float casingEdge = 0.70;

                // 柔影层（仅存在于轮廓外侧，向 1.0 平方衰减）
                float shT = saturate((1.0 - d) / (1.0 - casingEdge));
                float shAlpha = shT * shT * _ShadowColor.a;

                // 深蓝外轮廓 + 宝石蓝主体（中心带细腻立体提亮）
                float casingMask = 1.0 - smoothstep(casingEdge - fwD, casingEdge + fwD, d);
                float bodyMask = 1.0 - smoothstep(bodyEdge - fwD, bodyEdge + fwD, d);

                float crown = 1.0 - saturate(d / bodyEdge);
                fixed3 bodyRgb = lerp(_BodyColor.rgb, _CrownColor.rgb, crown * crown * 0.48);
                fixed3 ribbonRgb = lerp(_CasingColor.rgb, bodyRgb, bodyMask);

                // 组合底影与立体蓝带
                fixed3 outRgb = lerp(_ShadowColor.rgb, ribbonRgb, casingMask);
                float outAlpha = max(shAlpha, casingMask);

                // 无限精度 SDF 圆头流动白箭头（仅绘制于主体带内，拐角白点与端帽处平滑淡出）
                if (!isCap && i.color.r > 0.01 && bodyMask > 0.01)
                {
                    float py = i.uv0.y * _TotalHalfW;
                    // 使用连续坐标求像素尺寸，彻底避免 frac() 接缝处导数跳变
                    float worldPerPx = max(
                        length(float2(ddx(i.uv0.x), ddy(i.uv0.x))),
                        length(float2(ddx(py), ddy(py))));
                    float aa = max(worldPerPx * 0.95, 0.004);

                    float period = max(0.5, _ChevronPeriod);
                    float s = frac((i.uv0.x - _Time.y * _ScrollSpeed) / period) * period;
                    float px = s - period * 0.5;

                    // 对称圆头 V 形箭头：加宽翼展与线粗，中远视距下清晰醒目
                    float2 p = float2(px, abs(py));
                    float2 a = float2(-0.22, 0.22);
                    float2 b = float2(0.14, 0.00);
                    float2 ba = b - a;
                    float h = saturate(dot(p - a, ba) / dot(ba, ba));
                    float segDist = length((p - a) - ba * h) - 0.066;

                    float chevMask = (1.0 - smoothstep(-aa, aa, segDist)) * bodyMask * i.color.r * _ChevronColor.a;
                    outRgb = lerp(outRgb, _ChevronColor.rgb, chevMask);
                }

                return fixed4(outRgb, outAlpha);
            }
            ENDCG
        }
    }
}
