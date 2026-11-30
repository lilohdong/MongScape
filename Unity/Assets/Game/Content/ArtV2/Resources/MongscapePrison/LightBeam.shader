Shader "Mongscape/LightBeam"
{
    // Light seen in the air: a flashlight cone, a laser's glow, a glow dot. Additive, no depth write, fades with the fog.
    //   _Radial 0: a beam mesh (uv.y 0 at the source, 1 at the far end). Bright where it faces the eye, soft at its rim,
    //              fading toward the far end by _EndFade.
    //   _Radial 1: a camera-facing quad, a round glow from its centre (also the haze particles, _VertexColor 1).
    // Colours above 1 reach the bloom (threshold 0.9), so the core of a laser blooms and the haze does not.
    Properties
    {
        [HDR] _BaseColor ("Colour", Color) = (1,0.9,0.64,0.3)
        _EdgePower ("Rim softness", Float) = 1.5
        _EndFade ("Far end", Range(0,1)) = 0.15
        _Radial ("Radial glow", Float) = 0
        _VertexColor ("Use vertex colour (particles)", Float) = 0
        _NearFade ("Fade within (m of the eye)", Float) = 0
        _SoftFade ("Fade where it meets a surface (m)", Float) = 0
        _Axis ("Beam axis (world, 0 = none)", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off ZWrite Off ZTest LEqual
            Blend One One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            float _EdgePower, _EndFade, _Radial, _VertexColor, _NearFade, _SoftFade;
            float4 _Axis;
            CBUFFER_END
            struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; float2 uv:TEXCOORD0; half4 color:COLOR; };
            struct Varyings { float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; float3 normalWS:TEXCOORD1; float3 viewWS:TEXCOORD2; float fog:TEXCOORD3; half4 color:COLOR; float4 screen:TEXCOORD4; };
            Varyings Vert(Attributes input)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(world);
                o.screen = ComputeScreenPos(o.positionCS);
                o.uv = input.uv;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.viewWS = GetWorldSpaceViewDir(world);
                o.fog = ComputeFogFactor(o.positionCS.z);
                o.color = _VertexColor > .5 ? input.color : half4(1, 1, 1, 1);
                return o;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                float a;
                if (_Radial > .5)
                {
                    float r = saturate(1 - length(input.uv * 2 - 1));
                    a = r * r * r;
                }
                else
                {
                    float facing = abs(dot(normalize(input.normalWS), normalize(input.viewWS)));
                    float along = saturate(input.uv.y);
                    a = pow(facing, _EdgePower) * lerp(1, _EndFade, along * along * (3 - 2 * along));
                }
                // Soft where it meets the floor or a wall (no hard cut line), from the scene depth.
                if (_SoftFade > 0)
                {
                    float2 uv = input.screen.xy / input.screen.w;
                    float scene = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
                    a *= saturate((scene - input.screen.w) / _SoftFade);
                }
                // Looking down the beam (into its mouth) shows the cone as a flat disc: fade it out there.
                if (dot(_Axis.xyz, _Axis.xyz) > 0) a *= smoothstep(.06, .5, 1 - abs(dot(normalize(input.viewWS), _Axis.xyz)));
                // Gone near the eye: a cone the camera stands in would wash the whole screen.
                if (_NearFade > 0) a *= smoothstep(_NearFade * .35, _NearFade, length(input.viewWS));
                half3 c = _BaseColor.rgb * input.color.rgb * (_BaseColor.a * input.color.a * a);
                c = MixFogColor(c, half3(0, 0, 0), input.fog);
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
