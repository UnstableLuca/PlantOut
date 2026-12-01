Shader "2XKO/StylizedToonShader"
{
    Properties
    {
        [Header(Base Texture)]
        _BaseMap("Base Texture", 2D) = "white" {}
        _BaseColor("Base Tint", Color) = (1, 1, 1, 1)

        [Header(Normal Map)]
        [Normal] _BumpMap("Normal Map", 2D) = "bump" {}
        _BumpScale("Normal Strength", Range(0, 5)) = 1.0

        [Header(Toon Shading)]
        _ShadowColor("Shadow Tint", Color) = (0.3, 0.3, 0.45, 1)
        _ShadowThreshold("Shadow Threshold", Range(0, 1)) = 0.5
        _ShadowSmoothness("Shadow Smoothness", Range(0.001, 0.1)) = 0.01
        _MainLightInfluence("Directional Light Influence", Range(0, 1)) = 0.35
        _AmbientInfluence("Ambient Light Influence", Range(0, 1)) = 0.5

        [Header(Rim Lighting)]
        [HDR] _RimColor("Rim Light Color", Color) = (0.8, 0.9, 1, 1)
        _RimThreshold("Rim Threshold", Range(0, 1)) = 0.6
        _RimSmoothness("Rim Smoothness", Range(0.001, 0.1)) = 0.05

        [Header(Outline)]
        _OutlineColor("Outline Color", Color) = (0, 0, 0, 1)
        _OutlineWidth("Outline Width", Range(0, 0.05)) = 0.003
    }

    SubShader
    {
        Tags 
        { 
            "RenderType" = "Opaque" 
            "RenderPipeline" = "UniversalPipeline"
        }

        // ------------------------------------------------------------------
        // PASS 1: OUTLINE PASS (Inverted Hull)
        // ------------------------------------------------------------------
        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front

            HLSLPROGRAM
            #pragma vertex vertOutline
            #pragma fragment fragOutline
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float fogFactor   : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _BaseColor;
                float _BumpScale;
                float4 _ShadowColor;
                float _ShadowThreshold;
                float _ShadowSmoothness;
                float _MainLightInfluence;
                float _AmbientInfluence;
                float4 _RimColor;
                float _RimThreshold;
                float _RimSmoothness;
                float4 _OutlineColor;
                float _OutlineWidth;
            CBUFFER_END

            Varyings vertOutline(Attributes input)
            {
                Varyings output;
                float3 inflatedPos = input.positionOS.xyz + input.normalOS * _OutlineWidth;
                output.positionCS = TransformObjectToHClip(inflatedPos);
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            float4 fragOutline(Varyings input) : SV_Target
            {
                float3 color = MixFog(_OutlineColor.rgb, input.fogFactor);
                return float4(color, _OutlineColor.a);
            }
            ENDHLSL
        }

        // ------------------------------------------------------------------
        // PASS 2: TOON LIGHTING PASS
        // ------------------------------------------------------------------
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile _ _FORWARD_PLUS

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS     : SV_POSITION;
                float2 uv             : TEXCOORD0;
                float3 worldPos       : TEXCOORD1;
                float3 worldNormal    : TEXCOORD2;
                float3 worldTangent   : TEXCOORD3;
                float3 worldBitangent : TEXCOORD4;
                float fogFactor       : TEXCOORD5;
                float4 screenPos      : TEXCOORD6;
            };

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            
            TEXTURE2D(_BumpMap);
            SAMPLER(sampler_BumpMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _BaseColor;
                float _BumpScale;
                float4 _ShadowColor;
                float _ShadowThreshold;
                float _ShadowSmoothness;
                float _MainLightInfluence;
                float _AmbientInfluence;
                float4 _RimColor;
                float _RimThreshold;
                float _RimSmoothness;
                float4 _OutlineColor;
                float _OutlineWidth;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normalInputs = GetVertexNormalInputs(input.normalOS, input.tangentOS);

                output.positionCS     = posInputs.positionCS;
                output.worldPos       = posInputs.positionWS;
                output.worldNormal    = normalInputs.normalWS;
                output.worldTangent   = normalInputs.tangentWS;
                output.worldBitangent = normalInputs.bitangentWS;
                output.uv             = TRANSFORM_TEX(input.uv, _BaseMap);
                output.fogFactor      = ComputeFogFactor(posInputs.positionCS.z);
                output.screenPos      = ComputeScreenPos(posInputs.positionCS);

                return output;
            }

            float4 frag(Varyings input) : SV_Target
            {
                // Textura base
                float4 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _BaseColor;

                // Mapeo de normales (Tangent Space -> World Space)
                float4 rawNormal = SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv);
                float3 normalTS = UnpackNormalScale(rawNormal, _BumpScale);

                float3x3 tbn = float3x3(
                    normalize(input.worldTangent),
                    normalize(input.worldBitangent),
                    normalize(input.worldNormal)
                );

                float3 N = normalize(mul(normalTS, tbn));

                // Coordenadas de sombra en el mundo
                float4 shadowCoord = TransformWorldToShadowCoord(input.worldPos);
                Light mainLight = GetMainLight(shadowCoord);

                float3 L = normalize(mainLight.direction);
                float3 V = normalize(GetWorldSpaceViewDir(input.worldPos));

                // Atenuamos el aporte de la luz direccional según el slider
                float3 dirLightColor = mainLight.color * _MainLightInfluence;
                float3 ambientLight = SampleSH(N) * _AmbientInfluence;

                // 1. Luz Principal (Toon Shading + Sombras proyectadas)
                float NdotL = dot(N, L);
                float rawLightIntensity = smoothstep(_ShadowThreshold - _ShadowSmoothness, 
                                                     _ShadowThreshold + _ShadowSmoothness, 
                                                     NdotL);
                
                float lightIntensity = rawLightIntensity * mainLight.shadowAttenuation;

                float3 darkShadow = _ShadowColor.rgb * (dirLightColor + ambientLight);
                float3 litColor = dirLightColor + ambientLight;
                float3 mainToonColor = lerp(darkShadow, litColor, lightIntensity);

                // 2. Rim Light (también escalado por la influencia de la direccional)
                float NdotV = 1.0 - saturate(dot(N, V));
                float rimIntensity = smoothstep(_RimThreshold - _RimSmoothness, 
                                                _RimThreshold + _RimSmoothness, 
                                                NdotV * NdotL) * mainLight.shadowAttenuation;
                float3 rimColor = rimIntensity * _RimColor.rgb * dirLightColor;

                // 3. Luces Adicionales (Point, Spot, etc.) mantienen el 100% de su fuerza
                float3 additionalLightsColor = float3(0.0, 0.0, 0.0);

                #if defined(_ADDITIONAL_LIGHTS)
                    InputData inputData = (InputData)0;
                    inputData.positionWS = input.worldPos;
                    inputData.normalWS = N;
                    inputData.viewDirectionWS = V;
                    inputData.normalizedScreenSpaceUV = input.screenPos.xy / input.screenPos.w;

                    uint pixelLightCount = GetAdditionalLightsCount();

                    LIGHT_LOOP_BEGIN(pixelLightCount)
                        Light addLight = GetAdditionalLight(lightIndex, input.worldPos);
                        
                        float attenuation = addLight.distanceAttenuation * addLight.shadowAttenuation;
                        float addNdotL = dot(N, normalize(addLight.direction));
                        float addIntensity = smoothstep(_ShadowThreshold - _ShadowSmoothness, 
                                                        _ShadowThreshold + _ShadowSmoothness, 
                                                        addNdotL);
                        
                        additionalLightsColor += addLight.color * (addIntensity * attenuation);
                    LIGHT_LOOP_END
                #endif

                // Combinación final + Fog
                float3 finalRGB = albedo.rgb * (mainToonColor + additionalLightsColor) + rimColor;
                finalRGB = MixFog(finalRGB, input.fogFactor);

                return float4(finalRGB, albedo.a);
            }
            ENDHLSL
        }

        // ------------------------------------------------------------------
        // PASSES ADICIONALES PARA POSTPROCESADO Y SOMBRAS EN URP
        // ------------------------------------------------------------------
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}