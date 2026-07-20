Shader "Custom/SnowShader"
{
    Properties
    {
        _MainColor("Main Color", Color) = (1.0,1.0,1.0,1.0)
        _MainTex("Base Tex", 2D) = "white"{}
        _Bump("Bump Tex", 2D) = "bump"{}

        // Snow parameters
        _SnowLevel("Level of snow", Range(-1, 1)) = 1
        _SnowColor("Color of snow", Color) = (1.0, 1.0, 1.0, 1.0)
        _SnowDirection("Direction of snow", Vector) = (0, 1, 0)
        _SnowDepth("Depth of snow", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { 
            "RenderType" = "Opaque" 
            "RenderPipeline" = "UniversalPipeline"  
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "ForwardLit"
            Tags {"LightMode" = "UniversalForward"}

            HLSLPROGRAM

            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            // Declare texture
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_Bump);
            SAMPLER(sampler_Bump);

            // Vertex shader input struct
            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
            };

            // Vertex shader ouput struct
            struct Varyings
            {
                float4 positionHCS : SV_POSITION; // clipping space pos
                float2 uv          : TEXCOORD0;
                float3 normalWS    : TEXCOORD1; // world space normal
            };

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            // Constant buffer
            // Put variable in CBUFFER can reduce CPU Draw Calls
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _MainColor;
                float4 _SnowColor;
                float4 _SnowDirection;
                float _SnowLevel;
                float _SnowDepth;
            CBUFFER_END

            // Vertex shader processing
            Varyings vert(Attributes IN)
            {
                Varyings OUT;

                // Convert model normal to world normal
                float3 normalWS = TransformObjectToWorldNormal(IN.normalOS);

                float3 snowDirWS = normalize(_SnowDirection.xyz);

                // Calculate current normal is facing snow direction
                float snowDot = dot(normalWS, snowDirWS);

                // Space masking algorithm: 
                // if greather than thresehold
                // then vertex make displacement follow by normal facing direction
                if(snowDot >= _SnowLevel)
                {
                    IN.positionOS.xyz += IN.normalOS * _SnowDepth;   
                }

                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = TRANSFORM_TEX(IN.uv, _MainTex);
                OUT.normalWS = normalWS;
                return OUT;
            }

            // Fragment shader
            half4 frag(Varyings IN) : SV_Target
            {
                half4 color = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv) * _MainColor;

                float3 normalWS = normalize(IN.normalWS);
                float3 snowDirWS = normalize(_SnowDirection.xyz);

                float snowDot = dot(normalWS, snowDirWS);

                half4 finalColor;

                if(snowDot >= _SnowLevel)
                {
                    finalColor  = _SnowColor;
                }
                else
                {
                    finalColor = color;
                }

                return finalColor;
            }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
