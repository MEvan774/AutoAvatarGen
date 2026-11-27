Shader "Custom/GradientToonOutline"
{
    // Custom/OutlineLit's sticker look (stencil prepass + white silhouette +
    // black outline) with a cel-shaded, vertically graded surface for
    // characters textured in black & white (NewHost): the dark texels take a
    // top→bottom colour gradient, the light ones (shirt, trims) stay light.
    //
    // Every size is a FRACTION OF THE CHARACTER'S HEIGHT (_MeshHeight, in
    // object units along _UpAxis), so it follows the transform's scale and
    // any squash the stage puts on him. The light is fixed in VIEW space:
    // the URP 2D renderer gives a 3D mesh no main light.
    Properties
    {
        [Header(Surface)]
        _BaseMap        ("Albedo Texture (RGB)", 2D)    = "white" {}
        _BaseColor      ("Color Tint", Color)           = (1,1,1,1)

        [Header(Body Axis)]
        _UpAxis         ("Up Axis (object space)", Vector) = (0,0,1,0)
        _MeshFeet       ("Feet (object units)", Float)  = 0
        _MeshHeight     ("Height (object units)", Float) = 0.01638

        [Header(Gradient (dark areas of the texture))]
        _GradTop        ("Top Color", Color)            = (0.035,0.043,0.067,1)
        _GradMid        ("Middle Color", Color)         = (0.075,0.118,0.235,1)
        _GradBottom     ("Bottom Color", Color)         = (0.17,0.42,0.84,1)
        _GradTopAt      ("Top Color From (height 0-1)", Range(0,1))   = 0.78
        _GradMidAt      ("Middle Color At (height 0-1)", Range(0,1))  = 0.5
        _GradBottomAt   ("Bottom Color Until (height 0-1)", Range(0,1)) = 0.05
        _GradStrength   ("Gradient Strength", Range(0,1)) = 1
        _LightTint      ("Light Areas Tint", Color)     = (1,1,1,1)

        [Header(Toon Shading)]
        _ToonLightDir   ("Light Direction (view space, +Z = toward camera)", Vector) = (-0.55,0.6,0.6,0)
        _ToonThreshold  ("Shadow Threshold", Range(-1,1)) = 0.1
        _ToonSoftness   ("Shadow Edge Softness", Range(0.001,0.5)) = 0.03
        _ShadowColor    ("Shadow Multiply", Color)      = (0.62,0.66,0.85,1)
        _ToonStrength   ("Shadow Strength", Range(0,1)) = 0.55

        [Header(Rim Light)]
        _RimColor       ("Rim Color", Color)            = (0.45,0.7,1,1)
        _RimStrength    ("Rim Strength", Range(0,1))    = 0.35
        _RimWidth       ("Rim Width", Range(0,1))       = 0.3

        [Header(Black Outline (fraction of height))]
        _OutlineColor   ("Outline Color", Color)        = (0,0,0,1)
        _OutlineWidth   ("Outline Width", Range(0,0.05)) = 0.005

        [Header(Sticker Silhouette (fraction of height))]
        _SilhouetteColor ("Silhouette Color", Color)    = (1,1,1,1)
        _SilhouetteWidth ("Silhouette Width", Range(0,0.1)) = 0.016
    }

    SubShader
    {
        Tags
        {
            "RenderType"  = "Opaque"
            "Queue"       = "Geometry"
        }
        LOD 300

        CGINCLUDE
        #include "UnityCG.cginc"

        float4 _UpAxis;
        float  _MeshFeet;
        float  _MeshHeight;

        // Object-space shell pushed out along the normal by a fraction of
        // the character's height.
        float4 ShellPos(float4 vertex, float3 normal, float widthFraction)
        {
            float3 p = vertex.xyz + normalize(normal) * (widthFraction * _MeshHeight);
            return UnityObjectToClipPos(float4(p, 1.0));
        }
        ENDCG

        // ════════════════════════════════════════════════════════════════
        // PASS 1 — STENCIL PREPASS (as Custom/OutlineLit)
        // ════════════════════════════════════════════════════════════════
        Pass
        {
            Name "StencilPrepass"

            Cull  Back
            ZTest LEqual
            ZWrite On
            ColorMask 0

            Stencil
            {
                Ref  1
                Comp Always
                Pass Replace
            }

            CGPROGRAM
            #pragma vertex   vert
            #pragma fragment frag

            struct appdata { float4 vertex : POSITION; };
            struct v2f     { float4 pos : SV_POSITION; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                return o;
            }

            half4 frag(v2f i) : SV_Target { return 0; }
            ENDCG
        }

        // ════════════════════════════════════════════════════════════════
        // PASS 2 — WHITE SILHOUETTE (sticker border, only into empty space)
        // ════════════════════════════════════════════════════════════════
        Pass
        {
            Name "SilhouetteOutline"

            Cull   Front
            ZTest  LEqual
            ZWrite On

            Stencil
            {
                Ref  1
                Comp NotEqual
                Pass Keep
            }

            CGPROGRAM
            #pragma vertex   vert
            #pragma fragment frag

            float4 _SilhouetteColor;
            float  _SilhouetteWidth;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; };
            struct v2f     { float4 pos : SV_POSITION; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = ShellPos(v.vertex, v.normal, _SilhouetteWidth);
                return o;
            }

            half4 frag(v2f i) : SV_Target { return _SilhouetteColor; }
            ENDCG
        }

        // ════════════════════════════════════════════════════════════════
        // PASS 3 — BLACK OUTLINE (every edge, overlapping parts included)
        // ════════════════════════════════════════════════════════════════
        Pass
        {
            Name "BlackOutline"

            Cull  Front
            ZTest LEqual
            ZWrite On

            CGPROGRAM
            #pragma vertex   vert
            #pragma fragment frag

            float4 _OutlineColor;
            float  _OutlineWidth;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; };
            struct v2f     { float4 pos : SV_POSITION; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = ShellPos(v.vertex, v.normal, _OutlineWidth);
                return o;
            }

            half4 frag(v2f i) : SV_Target { return _OutlineColor; }
            ENDCG
        }

        // ════════════════════════════════════════════════════════════════
        // PASS 4 — GRADIENT TOON SURFACE
        // ════════════════════════════════════════════════════════════════
        Pass
        {
            Name "GradientToonSurface"
            Tags { "LightMode" = "ForwardBase" }

            Cull  Back
            ZTest LEqual
            ZWrite On

            CGPROGRAM
            #pragma vertex   vert
            #pragma fragment frag
            #pragma multi_compile_fog

            sampler2D _BaseMap;
            float4    _BaseMap_ST;
            float4    _BaseColor;

            float4 _GradTop, _GradMid, _GradBottom;
            float  _GradTopAt, _GradMidAt, _GradBottomAt, _GradStrength;
            float4 _LightTint;

            float4 _ToonLightDir;
            float  _ToonThreshold, _ToonSoftness, _ToonStrength;
            float4 _ShadowColor;

            float4 _RimColor;
            float  _RimStrength, _RimWidth;

            struct appdata
            {
                float4 vertex   : POSITION;
                float3 normal   : NORMAL;
                float2 texcoord : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos     : SV_POSITION;
                float2 uv      : TEXCOORD0;
                float  height  : TEXCOORD1;   // 0 = feet, 1 = top of head
                float3 vNormal : TEXCOORD2;   // view space
                float3 vPos    : TEXCOORD3;   // view space
                UNITY_FOG_COORDS(4)
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos     = UnityObjectToClipPos(v.vertex);
                o.uv      = TRANSFORM_TEX(v.texcoord, _BaseMap);
                o.height  = (dot(v.vertex.xyz, normalize(_UpAxis.xyz)) - _MeshFeet) / max(_MeshHeight, 1e-6);
                o.vNormal = normalize(mul((float3x3)UNITY_MATRIX_IT_MV, v.normal));
                o.vPos    = UnityObjectToViewPos(v.vertex);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            float3 Gradient(float h)
            {
                float3 lower = lerp(_GradBottom.rgb, _GradMid.rgb,
                                    smoothstep(_GradBottomAt, _GradMidAt, h));
                return lerp(lower, _GradTop.rgb, smoothstep(_GradMidAt, _GradTopAt, h));
            }

            half4 frag(v2f i) : SV_Target
            {
                half4 tex = tex2D(_BaseMap, i.uv) * _BaseColor;

                // Dark texels take the gradient; light ones stay light.
                float  lum   = dot(tex.rgb, float3(0.299, 0.587, 0.114));
                float3 dark  = lerp(tex.rgb, Gradient(saturate(i.height)), _GradStrength);
                float3 col   = lerp(dark, tex.rgb * _LightTint.rgb, smoothstep(0.15, 0.85, lum));

                // Two-band cel shade from a light fixed to the camera.
                float3 n   = normalize(i.vNormal);
                float3 l   = normalize(_ToonLightDir.xyz);
                float  lit = smoothstep(_ToonThreshold - _ToonSoftness,
                                        _ToonThreshold + _ToonSoftness, dot(n, l));
                col *= lerp(lerp(1.0.xxx, _ShadowColor.rgb, _ToonStrength), 1.0.xxx, lit);

                // Hard rim on the lit side of the silhouette.
                float3 toCam = normalize(-i.vPos);
                float  rim   = 1.0 - saturate(dot(n, toCam));
                rim = step(1.0 - _RimWidth, rim) * lit;
                col = lerp(col, _RimColor.rgb, rim * _RimStrength);

                half4 o = half4(col, tex.a);
                UNITY_APPLY_FOG(i.fogCoord, o);
                return o;
            }
            ENDCG
        }

        // ════════════════════════════════════════════════════════════════
        // PASS 5 — Shadow caster
        // ════════════════════════════════════════════════════════════════
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest  LEqual
            ColorMask 0
            Cull Back

            CGPROGRAM
            #pragma vertex   vert
            #pragma fragment frag
            #pragma multi_compile_shadowcaster

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; };
            struct v2f     { V2F_SHADOW_CASTER; };

            v2f vert(appdata v)
            {
                v2f o;
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o);
                return o;
            }

            half4 frag(v2f i) : SV_Target { SHADOW_CASTER_FRAGMENT(i); }
            ENDCG
        }
    }

    FallBack "Unlit/Texture"
}
