Shader "Custom/NavArchWall"
{
    Properties
    {
        _TopColor ("Top Cap Color", Color) = (0.31, 0.36, 0.42, 1)
        _SideColor ("Side Wall Color", Color) = (0.86, 0.89, 0.93, 1)
        _AoStrength ("Contact AO Strength", Range(0, 0.5)) = 0.16
        _EdgeHighlight ("Top Edge Bevel", Range(0, 0.25)) = 0.08
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 100

        CGPROGRAM
        #pragma surface surf Lambert vertex:vert fullforwardshadows

        fixed4 _TopColor;
        fixed4 _SideColor;
        half _AoStrength;
        half _EdgeHighlight;

        struct Input
        {
            float3 worldNormal;
            float localH;
        };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.localH = saturate(v.vertex.y + 0.5);
        }

        void surf(Input IN, inout SurfaceOutput o)
        {
            float isTop = smoothstep(0.62, 0.86, IN.worldNormal.y);
            float contactAO = lerp(1.0 - _AoStrength, 1.0, smoothstep(0.0, 0.38, IN.localH));
            float bevelBand = smoothstep(0.84, 0.94, IN.localH) * (1.0 - smoothstep(0.95, 1.0, IN.localH));
            fixed3 sideCol = _SideColor.rgb * contactAO + bevelBand * _EdgeHighlight;
            sideCol = lerp(sideCol, _TopColor.rgb, smoothstep(0.94, 1.0, IN.localH) * 0.20);

            o.Albedo = saturate(lerp(sideCol, _TopColor.rgb, isTop));
            o.Alpha = 1.0;
        }
        ENDCG
    }

    FallBack "Diffuse"
}
