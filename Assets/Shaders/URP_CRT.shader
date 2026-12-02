Shader "Hidden/Custom/URP_CRT"
{
    Properties
    {
        [Header(Screen Distortion and Color Vignette)]
        _Curvature ("Curvature", Range(0, 0.5)) = 0.15
        _Vignette ("Vignette Multiplier", Range(0, 50)) = 15.0
        _VignettePower ("Vignette Power", Range(0, 1)) = 0.25
        
        [Header(Scanline Vignette)]
        _ScanlineCount ("Scanline Count", Float) = 800.0
        _ScanlineIntensity ("Max Edge Intensity", Range(0, 1)) = 0.3
        _ScanlineCenterAlpha ("Center Opacity (Multiplier)", Range(0, 1)) = 0.0
        _ScanlineVignettePower ("Vignette Falloff", Range(0.1, 10)) = 2.0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline" = "UniversalPipeline" }
        LOD 100
        
        // ZTest Always ensures the camera doesn't cull the effect behind 3D objects
        ZWrite Off Cull Off ZTest Always

        Pass
        {
            Name "CRT Pass"

            HLSLPROGRAM
            #pragma vertex FullScreenVert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D_X(_BlitTexture);
            float4 _BlitScaleBias;

            float _Curvature;
            float _Vignette;
            float _VignettePower;
            
            float _ScanlineCount;
            float _ScanlineIntensity;
            float _ScanlineCenterAlpha;
            float _ScanlineVignettePower;

            float _GlobalACESAmount;
            float _GlobalACESExposure;
            float _GlobalACESContrast;
            float _GlobalACESSaturation;

            static const float3x3 ACESInputMat =
            {
                {0.59719, 0.35458, 0.04823},
                {0.07600, 0.90834, 0.01566},
                {0.02840, 0.13383, 0.83777}
            };

            static const float3x3 ACESOutputMat =
            {
                { 1.60475, -0.53108, -0.07367},
                {-0.10208,  1.10813, -0.00605},
                {-0.00327, -0.07276,  1.07602}
            };

            float3 RRTAndODTFit(float3 v)
            {
                float3 a = v * (v + 0.0245786) - 0.000090537;
                float3 b = v * (0.983729 * v + 0.4329510) + 0.238081;
                return a / b;
            }

            float3 UnityACESFitted(float3 x)
            {
                x = mul(ACESInputMat, x);
                x = RRTAndODTFit(x);
                x = mul(ACESOutputMat, x);
                return saturate(x);
            }

            struct Attributes
            {
                uint vertexID : SV_VertexID;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings FullScreenVert(Attributes input)
            {
                Varyings output;
                // Generates a perfect full-screen triangle without relying on external macros
                output.positionCS = GetFullScreenTriangleVertexPosition(input.vertexID);
                float2 rawUV = GetFullScreenTriangleTexCoord(input.vertexID);
                float2 scale = (abs(_BlitScaleBias.x) + abs(_BlitScaleBias.y) > 0.0001) ? _BlitScaleBias.xy : float2(1.0, 1.0);
                output.uv = rawUV * scale + _BlitScaleBias.zw;
                return output;
            }

            float4 frag (Varyings input) : SV_Target
            {
                float2 uv = input.uv;

                // Barrel Distortion
                float2 centeredUV = uv * 2.0 - 1.0;
                float r2 = dot(centeredUV, centeredUV);
                centeredUV *= 1.0 + _Curvature * r2;
                uv = centeredUV * 0.5 + 0.5;

                // Out of bounds check (Masking edges)
                if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0)
                    return float4(0, 0, 0, 1);

                // Sample screen using the built-in URP sampler
                float4 col = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);

                // Standard Color Vignette
                float2 vignetteUV = uv * (1.0 - uv.yx);
                float vignette = vignetteUV.x * vignetteUV.y * _Vignette;
                vignette = saturate(pow(vignette, _VignettePower));
                col.rgb *= vignette;

                // --- NEW: Scanline Vignette ---
                // 1. Calculate distance from center (0 at center, reaches 1 near edges)
                float distFromCenter = distance(uv, float2(0.5, 0.5)) * 2.0;
                
                // 2. Apply falloff curve
                float scanVignetteMask = saturate(pow(distFromCenter, _ScanlineVignettePower));
                
                // 3. Blend between center opacity and full edge intensity
                float currentScanlineStrength = lerp(_ScanlineCenterAlpha, 1.0, scanVignetteMask) * _ScanlineIntensity;

                // Apply Scanlines using the dynamic strength
                float scanline = sin(uv.y * _ScanlineCount * PI);
                scanline = (scanline * 0.5 + 0.5) * currentScanlineStrength;
                col.rgb -= scanline;

                // Fused single-pass ACES filmic grading (skip on ortho TV cameras or when unused)
                if (_GlobalACESAmount > 0.0001 && unity_OrthoParams.w < 0.5)
                {
                    float3 linearCol = max(col.rgb, 0.0);

                    #if defined(UNITY_COLORSPACE_GAMMA)
                        linearCol = pow(linearCol, 2.2);
                    #endif

                    float3 exposedLinear = linearCol * exp2(_GlobalACESExposure);
                    float3 acesLinear = UnityACESFitted(exposedLinear);

                    float luma = dot(acesLinear, float3(0.2126, 0.7152, 0.0722));
                    acesLinear = lerp(luma.xxx, acesLinear, _GlobalACESSaturation);
                    acesLinear = saturate((acesLinear - 0.5) * _GlobalACESContrast + 0.5);

                    float amount = saturate(_GlobalACESAmount);
                    float3 gradedLinear = saturate(lerp(linearCol, acesLinear, amount));
                    float3 blendedLinear = lerp(saturate(linearCol), gradedLinear, amount);

                    #if defined(UNITY_COLORSPACE_GAMMA)
                        blendedLinear = pow(max(blendedLinear, 0.0), 1.0 / 2.2);
                    #endif

                    col.rgb = blendedLinear;
                }

                return col;
            }
            ENDHLSL
        }
    }
}