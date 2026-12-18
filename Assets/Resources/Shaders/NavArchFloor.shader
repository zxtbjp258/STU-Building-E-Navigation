Shader "Custom/NavArchFloor"
{
    Properties
    {
        _Color ("Base Color", Color) = (0.97, 0.98, 0.99, 1)
        _MainTex ("Detail Texture", 2D) = "white" {}
        _TileScale ("World Tile Scale", Float) = 0.25
        _TexStrength ("Texture Blend", Range(0, 1)) = 0.0
        _PatternMode ("Pattern Mode (0=None, 1=Grid, 2=Stairs)", Float) = 0.0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 100

        CGPROGRAM
        #pragma surface surf Lambert fullforwardshadows
        #pragma target 3.0

        sampler2D _MainTex;
        fixed4 _Color;
        float _TileScale;
        half _TexStrength;
        half _PatternMode;

        struct Input
        {
            float3 worldPos;
        };

        void surf(Input IN, inout SurfaceOutput o)
        {
            float3 col = _Color.rgb;

            if (_PatternMode > 0.5 && _PatternMode < 1.5 && _TexStrength > 0.001)
            {
                // Analytic screen-space anti-aliased architectural floor grid (zero moire)
                float2 coord = IN.worldPos.xz * _TileScale;
                float2 fw = max(fwidth(coord), float2(1e-4, 1e-4));
                float2 grid = abs(frac(coord - 0.5) - 0.5) / fw;
                float lineMask = 1.0 - saturate(min(grid.x, grid.y));
                float distFade = smoothstep(0.60, 0.10, max(fw.x, fw.y));
                float3 lineCol = _Color.rgb * float3(0.84, 0.87, 0.92);
                col = lerp(col, lineCol, lineMask * distFade * _TexStrength);
            }
            else if (_PatternMode >= 1.5 && _TexStrength > 0.001)
            {
                // Analytic screen-space anti-aliased stair tread stripes (zero shimmer at zoom)
                float sCoord = IN.worldPos.z * (_TileScale * 2.2);
                float fw = max(fwidth(sCoord), 1e-4);
                float f = frac(sCoord);
                float riser = 1.0 - smoothstep(0.14 - fw, 0.14 + fw, f);
                float treadGrad = lerp(0.97, 0.88, f);
                float distFade = smoothstep(0.55, 0.08, fw);
                float shade = lerp(1.0, lerp(treadGrad, 0.72, riser), distFade * _TexStrength);
                col *= shade;
            }
            else if (_TexStrength > 0.001)
            {
                fixed4 tex = tex2D(_MainTex, IN.worldPos.xz * _TileScale);
                col *= lerp(fixed3(1.0, 1.0, 1.0), tex.rgb, _TexStrength);
            }

            o.Albedo = saturate(col);
            o.Alpha = 1.0;
        }
        ENDCG
    }

    FallBack "Diffuse"
}
