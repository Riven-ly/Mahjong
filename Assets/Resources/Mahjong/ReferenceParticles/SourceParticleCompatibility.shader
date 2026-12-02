Shader "Mahjong/Source Particle Compatibility"
{
    Properties
    {
        _MainTex ("Source texture", 2D) = "white" {}
        _Mask ("Source mask", 2D) = "white" {}
        _Color ("Source color", Color) = (1,1,1,1)
        _TintColor ("Source tint", Color) = (0.5,0.5,0.5,0.5)
        _Intensity ("Source intensity", Float) = 1
        _Opacity ("Source opacity", Float) = 1
        _Premultiply ("Source premultiplied blend", Float) = 0
        _MASK_SWITCH ("Use source mask", Float) = 0
        _MainTexUspeed ("Source U speed", Float) = 0
        _MainTexVspeed ("Source V speed", Float) = 0
        _SrcBlend ("Source blend", Float) = 5
        _DstBlend ("Destination blend", Float) = 1
        _StencilComp ("Stencil comparison", Float) = 8
        _Stencil ("Stencil reference", Float) = 0
        _StencilOp ("Stencil operation", Float) = 0
        _StencilWriteMask ("Stencil write mask", Float) = 255
        _StencilReadMask ("Stencil read mask", Float) = 255
        _ColorMask ("Color mask", Float) = 15
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Stencil { Ref [_Stencil] Comp [_StencilComp] Pass [_StencilOp] ReadMask [_StencilReadMask] WriteMask [_StencilWriteMask] }
        Blend [_SrcBlend] [_DstBlend]
        Cull Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        ColorMask [_ColorMask]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"
            struct Input { float4 position:POSITION; float4 color:COLOR; float2 uv:TEXCOORD0; };
            struct Output { float4 position:SV_POSITION; float4 color:COLOR; float2 uv:TEXCOORD0; float4 world:TEXCOORD1; };
            sampler2D _MainTex, _Mask;
            float4 _MainTex_ST, _Mask_ST, _Color, _ClipRect;
            float _Intensity, _Opacity, _Premultiply, _MASK_SWITCH, _MainTexUspeed, _MainTexVspeed, _DstBlend;
            Output vert(Input input)
            {
                Output output;
                output.world = input.position;
                output.position = UnityObjectToClipPos(input.position);
                output.color = input.color * _Color;
                output.uv = input.uv;
                return output;
            }
            fixed4 frag(Output input):SV_Target
            {
                float2 uv = input.uv * _MainTex_ST.xy + _MainTex_ST.zw;
                uv += _Time.y * float2(_MainTexUspeed, _MainTexVspeed);
                fixed4 color = tex2D(_MainTex, uv) * input.color;
                color.rgb *= _Intensity;
                color.a *= _Opacity;
                if (_MASK_SWITCH > 0.5) color.a *= tex2D(_Mask, input.uv * _Mask_ST.xy + _Mask_ST.zw).a;
                #ifdef UNITY_UI_CLIP_RECT
                color.a *= UnityGet2DClipping(input.world.xy, _ClipRect);
                #endif
                if (_Premultiply > 0.5) color.rgb *= color.a;
                if (abs(_DstBlend - 5) < 0.1) color.a = 1 - color.a;
                return color;
            }
            ENDCG
        }
    }
}
