using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Animates the final glitched DVD player (T10):
/// - The 3 floating front screens (OddScreen_1..3) smoothly bob up and down out of phase with a gentle hover tilt.
/// - The concentric gyroscope rings (GyroRing_Outer, GyroRing_Inner) spin in coupled 3D gimbal motion,
///   with the inner FloatingDisc spinning inside.
/// </summary>
public class GlitchedPlayerAnimator : MonoBehaviour
{
    [Header("Floating Front Pieces (OddScreen_1..3)")]
    [Tooltip("Vertical float amplitude in prefab-local units (~0.014 at 1.65x scale = ~2.3cm).")]
    public float bobAmplitude = 0.014f;
    public float bobSpeed = 1.45f;
    public float frontTiltDegrees = 3.2f;

    [Header("Gyroscope Rings & Core Disc")]
    public Vector3 outerRingDegPerSec = new Vector3(42f, 28f, 0f);
    public Vector3 innerRingDegPerSec = new Vector3(0f, -68f, 52f);
    public float discSpinDegPerSec = 75f;
    public float discHoverAmplitude = 0.003f;

    private struct PartState
    {
        public Transform Tr;
        public Vector3 InitLocalPos;
        public Quaternion InitLocalRot;
        public Vector3 ParentUpAxis;
    }

    private readonly List<PartState> frontScreens = new List<PartState>(3);
    private PartState outerRing;
    private PartState innerRing;
    private PartState floatingDisc;
    private Vector3 discThinAxisLocal = Vector3.up;
    private Vector3 discFrontAxisLocal = Vector3.forward;
    private Vector3 frontTiltAxisLocal = Vector3.right;
    private bool initialized = false;

    private void OnEnable()
    {
        CacheTargetsIfNeeded();
    }

    private void OnDisable()
    {
        RestoreInitialStates();
    }

    private void Update()
    {
        CacheTargetsIfNeeded();
        float t = Time.time;

        // 1. Slowly float the 3 front pieces up and down out of phase
        for (int i = 0; i < frontScreens.Count; i++)
        {
            PartState p = frontScreens[i];
            if (p.Tr == null) continue;

            float phase = i * 2.0943951f; // 120 deg stagger
            float wave = Mathf.Sin(t * bobSpeed + phase);
            p.Tr.localPosition = p.InitLocalPos + p.ParentUpAxis * (wave * bobAmplitude);

            float tilt = Mathf.Cos(t * (bobSpeed * 0.78f) + phase) * frontTiltDegrees;
            p.Tr.localRotation = p.InitLocalRot * Quaternion.AngleAxis(tilt, frontTiltAxisLocal);
        }

        // 2. Spin the concentric gyroscope rings in coupled gimbal motion
        Quaternion qOuter = Quaternion.Euler(
            outerRingDegPerSec.x * t,
            outerRingDegPerSec.y * t,
            outerRingDegPerSec.z * t
        );

        if (outerRing.Tr != null)
        {
            outerRing.Tr.localRotation = outerRing.InitLocalRot * qOuter;
        }

        if (innerRing.Tr != null)
        {
            Quaternion qInnerLocal = Quaternion.Euler(
                innerRingDegPerSec.x * t,
                innerRingDegPerSec.y * t,
                innerRingDegPerSec.z * t
            );
            Quaternion qInner = qOuter * qInnerLocal;
            innerRing.Tr.localRotation = innerRing.InitLocalRot * qInner;
        }

        // 3. Spin and gently hover the inner disc inside the rings
        if (floatingDisc.Tr != null)
        {
            float discWave = Mathf.Sin(t * (bobSpeed * 1.15f) + 0.7f);
            floatingDisc.Tr.localPosition = floatingDisc.InitLocalPos + floatingDisc.ParentUpAxis * (discWave * discHoverAmplitude);

            Quaternion discSpin = Quaternion.AngleAxis(discSpinDegPerSec * t, discThinAxisLocal);
            Quaternion discWobble = Quaternion.AngleAxis(Mathf.Sin(t * 1.1f) * 6f, discFrontAxisLocal);
            floatingDisc.Tr.localRotation = floatingDisc.InitLocalRot * discWobble * discSpin;
        }
    }

    private void CacheTargetsIfNeeded()
    {
        if (initialized) return;

        Transform[] all = GetComponentsInChildren<Transform>(true);
        Transform s1 = FindBySuffix(all, "OddScreen_1");
        Transform s2 = FindBySuffix(all, "OddScreen_2");
        Transform s3 = FindBySuffix(all, "OddScreen_3");
        Transform outerTr = FindBySuffix(all, "GyroRing_Outer");
        Transform innerTr = FindBySuffix(all, "GyroRing_Inner");
        Transform discTr = FindBySuffix(all, "FloatingDisc");

        if (s1 == null && outerTr == null && discTr == null)
        {
            return;
        }

        frontScreens.Clear();
        AddFrontScreen(s1);
        AddFrontScreen(s2);
        AddFrontScreen(s3);

        outerRing = MakeState(outerTr);
        innerRing = MakeState(innerTr);
        floatingDisc = MakeState(discTr);

        if (discTr != null)
        {
            discThinAxisLocal = DetectSmallestMeshAxis(discTr, Vector3.up);
            discFrontAxisLocal = (Mathf.Abs(Vector3.Dot(discThinAxisLocal, Vector3.right)) < 0.9f)
                ? Vector3.right
                : Vector3.forward;
        }

        if (frontScreens.Count > 0 && frontScreens[0].Tr != null)
        {
            Transform firstTr = frontScreens[0].Tr;
            Vector3 upInMeshLocal = firstTr.InverseTransformDirection(transform.up);
            frontTiltAxisLocal = (Mathf.Abs(Vector3.Dot(upInMeshLocal.normalized, Vector3.right)) < 0.9f)
                ? Vector3.right
                : Vector3.forward;
        }

        initialized = true;
    }

    private void AddFrontScreen(Transform tr)
    {
        if (tr != null)
        {
            frontScreens.Add(MakeState(tr));
        }
    }

    private PartState MakeState(Transform tr)
    {
        if (tr == null) return default;
        Vector3 parentUp = Vector3.up;
        if (tr.parent != null)
        {
            Vector3 converted = tr.parent.InverseTransformDirection(transform.up);
            if (converted.sqrMagnitude > 1e-6f)
            {
                parentUp = converted.normalized;
            }
        }
        return new PartState
        {
            Tr = tr,
            InitLocalPos = tr.localPosition,
            InitLocalRot = tr.localRotation,
            ParentUpAxis = parentUp
        };
    }

    private void RestoreInitialStates()
    {
        if (!initialized) return;
        for (int i = 0; i < frontScreens.Count; i++)
        {
            if (frontScreens[i].Tr != null)
            {
                frontScreens[i].Tr.localPosition = frontScreens[i].InitLocalPos;
                frontScreens[i].Tr.localRotation = frontScreens[i].InitLocalRot;
            }
        }
        if (outerRing.Tr != null)
        {
            outerRing.Tr.localPosition = outerRing.InitLocalPos;
            outerRing.Tr.localRotation = outerRing.InitLocalRot;
        }
        if (innerRing.Tr != null)
        {
            innerRing.Tr.localPosition = innerRing.InitLocalPos;
            innerRing.Tr.localRotation = innerRing.InitLocalRot;
        }
        if (floatingDisc.Tr != null)
        {
            floatingDisc.Tr.localPosition = floatingDisc.InitLocalPos;
            floatingDisc.Tr.localRotation = floatingDisc.InitLocalRot;
        }
    }

    private static Transform FindBySuffix(Transform[] list, string suffix)
    {
        for (int i = 0; i < list.Length; i++)
        {
            Transform tr = list[i];
            if (tr == null) continue;
            if (tr.name.EndsWith("__" + suffix, StringComparison.Ordinal) ||
                string.Equals(tr.name, suffix, StringComparison.Ordinal))
            {
                return tr;
            }
        }
        return null;
    }

    private static Vector3 DetectSmallestMeshAxis(Transform tr, Vector3 fallback)
    {
        MeshFilter mf = tr.GetComponent<MeshFilter>();
        if (mf == null || mf.sharedMesh == null) return fallback;
        Vector3 s = mf.sharedMesh.bounds.size;
        if (s.x <= s.y && s.x <= s.z) return Vector3.right;
        if (s.y <= s.x && s.y <= s.z) return Vector3.up;
        return Vector3.forward;
    }
}
