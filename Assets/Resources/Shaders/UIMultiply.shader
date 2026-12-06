// ============================================================================
// UIMultiply.shader — a highlighter over a picture.
//
// Used by PictureMarkLayer for a {Mark} on a real screenshot (a light page).
// The UI's ordinary blend lays a colour OVER what is there, so a band over a
// screenshot washes the words under it out. This one multiplies: white paper
// takes the colour, black letters stay black — what a highlighter pen does.
// (The text cards never needed it: they draw their marker BEHIND their own
// text.)
//
// The Graphic's colour is the highlighter; its alpha (times the sprite's own,
// for the rounded ends) is the strength: 0 leaves the picture as it is.
//
// The mix is made in gamma space — the look was picked from a sheet composed
// that way (2026-12-04) — and turned into the project's linear space for the
// multiply. The picture's alpha is left as it is.
//
// Lives under Resources because nothing references it from an asset — only
// Resources placement gets it into a build (same story as UIVignette).
// ============================================================================
Shader "MugsTech/UIMultiply"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite (its alpha shapes the band)", 2D) = "white" {}
    }

    SubShader
    {
        Tags
        {
            "Queue"             = "Transparent"
            "RenderType"        = "Transparent"
            "IgnoreProjector"   = "True"
            "PreviewType"       = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

        // colour: what is already there × ours; alpha: untouched
        Blend DstColor Zero, Zero One
        ZWrite   Off
        ZTest    [unity_GUIZTestMode]
        Cull     Off
        Lighting Off

        Pass
        {
            CGPROGRAM
            #pragma vertex   vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv     : TEXCOORD0;
                fixed4 color  : COLOR;
            };

            struct v2f
            {
                float4 pos   : SV_POSITION;
                float2 uv    : TEXCOORD0;
                fixed4 color : COLOR;      // rgb in GAMMA space, whatever the project's
            };

            sampler2D _MainTex;
            int _UIVertexColorAlwaysGammaSpace;

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv  = v.uv;
                fixed4 c = v.color;
                // A linear project hands the vertex colour over in linear space
                // unless the canvas keeps it in gamma: bring it back to gamma.
                if (!_UIVertexColorAlwaysGammaSpace && !IsGammaSpace())
                    c.rgb = LinearToGammaSpace(c.rgb);
                o.color = c;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed  k = saturate(i.color.a * tex2D(_MainTex, i.uv).a);
                fixed3 f = lerp(fixed3(1, 1, 1), i.color.rgb, k);     // the highlighter at this strength, in gamma
                if (!IsGammaSpace()) f = GammaToLinearSpace(f);
                return fixed4(f, 1);
            }
            ENDCG
        }
    }

    Fallback "UI/Default"
}
