using UnityEngine;

[ExecuteAlways]
[RequireComponent(typeof(RectTransform))]
public class WorldSpaceCanvasFitter : MonoBehaviour
{
    public Camera targetCamera;

    [Tooltip("How far in front of the camera the UI sits")]
    public float planeDistance = 2f;

    [Tooltip("The reference height of your UI (Standard is 1080)")]
    public float referenceHeight = 1080f;

    private RectTransform rectTransform;
    private bool hasSmoothCameraFollow;
    private float baseCameraFov = -1f;
    private float baseOrthoSize = -1f;

    void Awake()
    {
        rectTransform = GetComponent<RectTransform>();
        CaptureCameraBaseline();
    }

    void Start()
    {
        if (rectTransform == null) rectTransform = GetComponent<RectTransform>();
        CaptureCameraBaseline();
    }

    private void CaptureCameraBaseline()
    {
        if (!Application.isPlaying || targetCamera == null) return;

        hasSmoothCameraFollow = targetCamera.GetComponent<SmoothCameraFollow>() != null;
        if (!hasSmoothCameraFollow)
        {
            if (targetCamera.orthographic && baseOrthoSize <= 0f)
            {
                baseOrthoSize = targetCamera.orthographicSize;
            }
            else if (!targetCamera.orthographic && baseCameraFov <= 0f)
            {
                baseCameraFov = targetCamera.fieldOfView;
            }
        }
    }

    void LateUpdate()
    {
        if (rectTransform == null) rectTransform = GetComponent<RectTransform>();
        if (targetCamera == null || rectTransform == null) return;

        float currentAspect = Mathf.Max(0.1f, targetCamera.aspect);

        if (Application.isPlaying)
        {
            if (baseCameraFov <= 0f && baseOrthoSize <= 0f) CaptureCameraBaseline();

            if (!hasSmoothCameraFollow)
            {
                if (targetCamera.orthographic && baseOrthoSize > 0f)
                {
                    float aspectScale = currentAspect < SmoothCameraFollow.ReferenceAspect
                        ? SmoothCameraFollow.ReferenceAspect / currentAspect
                        : 1f;
                    targetCamera.orthographicSize = baseOrthoSize * aspectScale;
                }
                else if (!targetCamera.orthographic && baseCameraFov > 0f)
                {
                    targetCamera.fieldOfView = SmoothCameraFollow.GetAspectAdaptedVerticalFOV(targetCamera, baseCameraFov);
                }
            }
        }

        // 1. Snap position and rotation to the Camera lens
        Transform camT = targetCamera.transform;
        transform.position = camT.position + camT.forward * planeDistance;
        transform.rotation = camT.rotation;

        // 2. Keep a 16:9 minimum virtual width so narrower viewports do not clip horizontal menu widgets
        float effectiveHeight = currentAspect < SmoothCameraFollow.ReferenceAspect
            ? referenceHeight * (SmoothCameraFollow.ReferenceAspect / currentAspect)
            : referenceHeight;
        rectTransform.sizeDelta = new Vector2(effectiveHeight * currentAspect, effectiveHeight);

        // 3. Physically scale the Canvas to fit the Camera's field of view bounds
        if (targetCamera.orthographic)
        {
            float frustumHeight = targetCamera.orthographicSize * 2f;
            float scale = frustumHeight / effectiveHeight;
            rectTransform.localScale = new Vector3(scale, scale, 1f);
        }
        else
        {
            float frustumHeight = 2.0f * planeDistance * Mathf.Tan(targetCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float scale = frustumHeight / effectiveHeight;
            rectTransform.localScale = new Vector3(scale, scale, 1f);
        }
    }
}