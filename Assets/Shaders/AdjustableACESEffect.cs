using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Drives adjustable ACES filmic tonemapping and color grading uniforms globally for the URP CRT post-process pass.
/// Eliminates the legacy offscreen camera re-render so the scene only renders once per frame while preserving exact visuals.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class AdjustableACESEffect : MonoBehaviour
{
    [Header("Camera & Grading")]
    public Camera targetCamera;

    [Range(0f, 1f)]
    public float acesAmount = 1.0f;

    [Range(-3f, 3f)]
    public float postExposure = 0.0f;

    [Range(0.5f, 1.5f)]
    public float contrast = 1.0f;

    [Range(0f, 2f)]
    public float saturation = 1.0f;

    [Header("URP Volume Integration")]
    public bool disableBuiltInVolumeTonemapping = true;
    public Shader acesShader;

    private static readonly int GlobalACESAmountId = Shader.PropertyToID("_GlobalACESAmount");
    private static readonly int GlobalACESExposureId = Shader.PropertyToID("_GlobalACESExposure");
    private static readonly int GlobalACESContrastId = Shader.PropertyToID("_GlobalACESContrast");
    private static readonly int GlobalACESSaturationId = Shader.PropertyToID("_GlobalACESSaturation");

    private static readonly List<AdjustableACESEffect> ActiveInstances = new List<AdjustableACESEffect>();

    private float lastPushedAmount = float.NaN;
    private float lastPushedExposure = float.NaN;
    private float lastPushedContrast = float.NaN;
    private float lastPushedSaturation = float.NaN;
    private bool checkedVolumeTonemapping;

    public void SetACESAmount(float value)
    {
        acesAmount = Mathf.Clamp01(value);
        PushGlobalsIfChanged(force: true);
    }

    private void OnEnable()
    {
        if (!ActiveInstances.Contains(this))
        {
            ActiveInstances.Add(this);
        }

        checkedVolumeTonemapping = false;
        DisableBuiltInTonemappingIfNeeded();
        PushGlobalsIfChanged(force: true);
    }

    private void Update()
    {
        if (!checkedVolumeTonemapping && disableBuiltInVolumeTonemapping)
        {
            DisableBuiltInTonemappingIfNeeded();
        }
        PushGlobalsIfChanged(force: false);
    }

    private void OnValidate()
    {
        if (isActiveAndEnabled)
        {
            PushGlobalsIfChanged(force: true);
        }
    }

    private void OnDisable()
    {
        ActiveInstances.Remove(this);
        InvalidateCachedGlobals();
        RestoreNextOrClearGlobals();
    }

    private void OnDestroy()
    {
        ActiveInstances.Remove(this);
        InvalidateCachedGlobals();
        RestoreNextOrClearGlobals();
    }

    public static void ResetGlobalACESUniformsIfUnused()
    {
        for (int i = ActiveInstances.Count - 1; i >= 0; i--)
        {
            AdjustableACESEffect inst = ActiveInstances[i];
            if (inst == null || !inst.isActiveAndEnabled)
            {
                ActiveInstances.RemoveAt(i);
            }
        }

        if (ActiveInstances.Count > 0)
        {
            ActiveInstances[ActiveInstances.Count - 1].PushGlobalsIfChanged(force: true);
        }
        else
        {
            ClearGlobalACESUniforms();
        }
    }

    private static void RestoreNextOrClearGlobals()
    {
        ResetGlobalACESUniformsIfUnused();
    }

    private static void ClearGlobalACESUniforms()
    {
        Shader.SetGlobalFloat(GlobalACESAmountId, 0f);
        Shader.SetGlobalFloat(GlobalACESExposureId, 0f);
        Shader.SetGlobalFloat(GlobalACESContrastId, 1f);
        Shader.SetGlobalFloat(GlobalACESSaturationId, 1f);
    }

    private void InvalidateCachedGlobals()
    {
        lastPushedAmount = float.NaN;
        lastPushedExposure = float.NaN;
        lastPushedContrast = float.NaN;
        lastPushedSaturation = float.NaN;
    }

    private void PushGlobalsIfChanged(bool force)
    {
        float clampedAmount = Mathf.Clamp01(acesAmount);
        if (!force &&
            Mathf.Approximately(clampedAmount, lastPushedAmount) &&
            Mathf.Approximately(postExposure, lastPushedExposure) &&
            Mathf.Approximately(contrast, lastPushedContrast) &&
            Mathf.Approximately(saturation, lastPushedSaturation))
        {
            return;
        }

        lastPushedAmount = clampedAmount;
        lastPushedExposure = postExposure;
        lastPushedContrast = contrast;
        lastPushedSaturation = saturation;

        Shader.SetGlobalFloat(GlobalACESAmountId, clampedAmount);
        Shader.SetGlobalFloat(GlobalACESExposureId, postExposure);
        Shader.SetGlobalFloat(GlobalACESContrastId, contrast);
        Shader.SetGlobalFloat(GlobalACESSaturationId, saturation);
    }

    private void DisableBuiltInTonemappingIfNeeded()
    {
        checkedVolumeTonemapping = true;
        if (!disableBuiltInVolumeTonemapping || !Application.isPlaying) return;

        Volume[] volumes = Object.FindObjectsOfType<Volume>(true);
        for (int i = 0; i < volumes.Length; i++)
        {
            Volume vol = volumes[i];
            if (vol == null) continue;
            VolumeProfile shared = vol.sharedProfile;
            if (shared != null && shared.TryGet(out Tonemapping sharedTm) && sharedTm.active)
            {
                if (vol.profile != null && vol.profile.TryGet(out Tonemapping runtimeTm))
                {
                    runtimeTm.active = false;
                }
            }
        }
    }
}
