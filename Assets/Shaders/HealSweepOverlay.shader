Shader "Darkzone/HealSweepOverlay"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _SpriteUVRect ("Sprite UV Rect", Vector) = (0, 0, 1, 1)
        _SpritePixelSize ("Sprite Pixel Size", Vector) = (24, 24, 0, 0)
        _SweepT ("Sweep Time", Float) = 0
        _FadeK ("Fade K", Float) = 0
        _ColWhite ("Col White", Color) = (1, 1, 1, 1)
        _Col1 ("Col 1", Color) = (0.902, 1, 0.863, 1)
        _Col2 ("Col 2", Color) = (0.675, 1, 0.573, 1)
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex   : SV_POSITION;
                fixed4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
            };

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float4 _SpriteUVRect;
            float4 _SpritePixelSize;
            float _SweepT;
            float _FadeK;
            fixed4 _ColWhite;
            fixed4 _Col1;
            fixed4 _Col2;

            v2f vert(appdata_t IN)
            {
                v2f OUT;
                OUT.vertex = UnityObjectToClipPos(IN.vertex);
                OUT.texcoord = IN.texcoord;
                OUT.color = IN.color;
                return OUT;
            }

            float IsInside(float2 uv)
            {
                if (uv.x < _SpriteUVRect.x || uv.x > (_SpriteUVRect.x + _SpriteUVRect.z) ||
                    uv.y < _SpriteUVRect.y || uv.y > (_SpriteUVRect.y + _SpriteUVRect.w))
                {
                    return 0.0;
                }
                return tex2D(_MainTex, uv).a > 0.1 ? 1.0 : 0.0;
            }

            float SampleBayer(float2 px)
            {
                int ix = (int)floor(px.x) & 3;
                int iy = (int)floor(px.y) & 3;
                int idx = (iy << 2) | ix;

                float val = 0.0;
                if      (idx == 0)  val = 0.0;
                else if (idx == 1)  val = 8.0;
                else if (idx == 2)  val = 2.0;
                else if (idx == 3)  val = 10.0;
                else if (idx == 4)  val = 12.0;
                else if (idx == 5)  val = 4.0;
                else if (idx == 6)  val = 14.0;
                else if (idx == 7)  val = 6.0;
                else if (idx == 8)  val = 3.0;
                else if (idx == 9)  val = 11.0;
                else if (idx == 10) val = 1.0;
                else if (idx == 11) val = 9.0;
                else if (idx == 12) val = 15.0;
                else if (idx == 13) val = 7.0;
                else if (idx == 14) val = 13.0;
                else                val = 5.0;

                return (val + 0.5) / 16.0;
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                if (_FadeK <= 0.0)
                    return fixed4(0, 0, 0, 0);

                float2 uv = IN.texcoord;
                float2 norm = (uv - _SpriteUVRect.xy) / max(_SpriteUVRect.zw, float2(1e-5, 1e-5));
                float2 px = norm * _SpritePixelSize.xy;

                float inside = IsInside(uv);
                float nearInside = max(
                    max(IsInside(uv + float2(_MainTex_TexelSize.x, 0.0)),
                        IsInside(uv - float2(_MainTex_TexelSize.x, 0.0))),
                    max(IsInside(uv + float2(0.0, _MainTex_TexelSize.y)),
                        IsInside(uv - float2(0.0, _MainTex_TexelSize.y)))
                );

                float bayerVal = SampleBayer(px);
                fixed4 outCol = fixed4(0, 0, 0, 0);

                float starts[3];
                starts[0] = 0.1;
                starts[1] = 0.65;
                starts[2] = 1.2;

                for (int s = 0; s < 3; s++)
                {
                    float q = (_SweepT - starts[s]) / 0.4;
                    if (q < 0.0 || q > 1.3)
                        continue;

                    float yb = -2.0 + q * (_SpritePixelSize.y + 6.0);
                    float d = yb - px.y;
                    if (d < -1.0 || d >= 10.0)
                        continue;

                    if (inside > 0.5)
                    {
                        float a = _FadeK * (d < 1.0 ? 1.5 : (1.0 - d / 10.0) * 1.4);
                        if (a >= 1.0 || a > bayerVal)
                        {
                            fixed4 c = d < 1.0 ? _ColWhite : (d < 4.0 ? _Col1 : _Col2);
                            outCol = fixed4(c.rgb, 1.0);
                        }
                    }
                    else if (d < 1.5 && nearInside > 0.5)
                    {
                        if (_FadeK >= 1.0 || _FadeK > bayerVal)
                        {
                            outCol = fixed4(_Col1.rgb, 1.0);
                        }
                    }
                }

                return outCol;
            }
            ENDCG
        }
    }
}
