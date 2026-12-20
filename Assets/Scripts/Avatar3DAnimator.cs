using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public enum Avatar3DAnimState
{
    Idle,
    Walk,
    Dance,
    OpenGift,
    ThrowSnowball,
    Ski,
    Sleep,
    CableCar
}

/// <summary>
/// Per-joint calibration profile defining neutral rest offsets, anatomical 3D rotation limits
/// tailored to the chibi 3D avatar's proportions, and angular smoothing.
/// </summary>
[Serializable]
public class Avatar3DJointCalibration
{
    public string boneName;
    public Vector3 restEuler;
    public Vector3 minEuler;
    public Vector3 maxEuler;
    [Range(2f, 30f)] public float smoothSpeed = 12f;

    [NonSerialized] public Transform bone;
    [NonSerialized] public Vector3 restLocalPos;
    [NonSerialized] public Vector3 currentEuler;
    [NonSerialized] public Vector3 targetEuler;

    public Vector3 ClampAngles(Vector3 euler)
    {
        return new Vector3(
            Mathf.Clamp(euler.x, minEuler.x, maxEuler.x),
            Mathf.Clamp(euler.y, minEuler.y, maxEuler.y),
            Mathf.Clamp(euler.z, minEuler.z, maxEuler.z));
    }
}

/// <summary>
/// Drives calibrated 3D procedural animations (Idle, Walk, Dance/Skate, OpenGift, ThrowSnowball, Ski, Sleep, CableCar)
/// and smooth 3D orientation (faces movement direction while walking/skating/skiing; faces Camera.main when standing still
/// or opening presents).
/// </summary>
[RequireComponent(typeof(Avatar3DRig))]
public class Avatar3DAnimator : MonoBehaviour
{
    [Header("Facing & 2.5D Angle Calibration")]
    [Tooltip("Tilts the 3D avatar back toward the overhead 43-deg camera so it appears almost eye-level with a subtle upward tilt (like the 2D avatars). 35 deg leaves ~8 deg of vertical perspective; 0 deg is strictly upright.")]
    [Range(0f, 48f)]
    public float cameraTiltDegrees = 35f;

    [Tooltip("Smooth turn speed (degrees/sec) when rotating toward walk direction or camera.")]
    [SerializeField] private float turnSpeedDegreesPerSec = 420f;

    [Tooltip("Minimum horizontal speed (m/s) required to turn toward the movement direction instead of facing the camera.")]
    [SerializeField] private float moveTurnSpeedThreshold = 0.18f;

    [Tooltip("Extra delay (seconds) after stopping before turning back to face the camera so brief path turns don't jitter.")]
    [SerializeField] private float stopToFaceCameraDelay = 0.14f;

    [Header("Walk Cycle Calibration")]
    [SerializeField] private float walkCycleSpeed = 5.4f;
    [SerializeField] private float walkStrideLegAngle = 32f;
    [SerializeField] private float walkKneeBendAngle = 36f;
    [SerializeField] private float walkArmSwingAngle = 28f;
    [SerializeField] private float walkHipBobHeight = 0.045f;

    [Header("Joint Calibration Table")]
    [SerializeField] private List<Avatar3DJointCalibration> jointCalibrations = new List<Avatar3DJointCalibration>();

    private Avatar3DRig _rig;
    private NavMeshAgent _agent;
    private readonly Dictionary<string, Avatar3DJointCalibration> _jointLookup = new Dictionary<string, Avatar3DJointCalibration>();

    private Avatar3DAnimState _state = Avatar3DAnimState.Idle;
    private bool _forceFaceCamera;
    private float _stateEnterTime;
    private float _walkPhase;
    private float _lastMovingTime = -10f;
    private Vector3 _lastWorldPos;
    private Vector3 _smoothedVelocity;
    private float _currentYaw;
    private float _currentTilt;
    private bool _yawInitialized;
    private float _randomPhaseOffset;
    private Transform _nameTagCanvas;
    private Transform _headTopBone;

    public Avatar3DAnimState CurrentState => _state;

    void Awake()
    {
        _rig = GetComponent<Avatar3DRig>();
        _agent = GetComponent<NavMeshAgent>();
        _randomPhaseOffset = UnityEngine.Random.Range(0f, Mathf.PI * 2f);

        EnsureDefaultCalibration();
    }

    void Start()
    {
        if (_rig != null && !_rig.IsBuilt)
        {
            _rig.EnsureRigBuilt();
        }

        BindCalibrationBones();
        _lastWorldPos = transform.position;
        _currentTilt = cameraTiltDegrees;
        Canvas canvas = GetComponentInChildren<Canvas>(true);
        if (canvas != null)
        {
            _nameTagCanvas = canvas.transform;
        }
        if (_rig != null)
        {
            _headTopBone = _rig.GetBone("mixamorig:HeadTop_End");
        }
        SnapFaceCamera();
    }

    public void SetState(Avatar3DAnimState newState, bool forceFaceCamera = false)
    {
        if (_state != newState)
        {
            _state = newState;
            _stateEnterTime = Time.time;
        }
        _forceFaceCamera = forceFaceCamera;
    }

    public void SetForceFaceCamera(bool forceFaceCamera)
    {
        _forceFaceCamera = forceFaceCamera;
    }

    public void SnapFaceCamera()
    {
        if (_rig == null || _rig.modelRoot == null)
            return;

        if (TryGetCameraFacingYaw(out float camYaw))
        {
            _currentYaw = camYaw;
            _yawInitialized = true;
            _currentTilt = (_state == Avatar3DAnimState.CableCar) ? 0f : cameraTiltDegrees;
            _rig.modelRoot.localRotation = Quaternion.Euler(_currentTilt, 0f, 0f) * Quaternion.Euler(0f, _currentYaw, 0f);
            UpdateNameTagPosition();
        }
    }

    public Vector3 GetAvatarForward()
    {
        return (_rig != null && _rig.modelRoot != null) ? _rig.modelRoot.forward : transform.forward;
    }

    public Vector3 GetAvatarUp()
    {
        return (_rig != null && _rig.modelRoot != null) ? _rig.modelRoot.up : transform.up;
    }

    public Vector3 GetAvatarRight()
    {
        return (_rig != null && _rig.modelRoot != null) ? _rig.modelRoot.right : transform.right;
    }

    /// <summary>
    /// Populates anatomically calibrated 3D joint limits specifically tuned to this chibi avatar's proportions
    /// so arms never clip the purple blazer/head and legs/knees stride naturally.
    /// </summary>
    [ContextMenu("Reset Default 3D Joint Calibration")]
    public void EnsureDefaultCalibration(bool forceReset = false)
    {
        if (!forceReset && jointCalibrations != null && jointCalibrations.Count > 0)
            return;

        jointCalibrations = new List<Avatar3DJointCalibration>
        {
            // Core spine chain (X = pitch forward/back, Y = yaw twist, Z = lateral tilt)
            MakeCal("mixamorig:Hips",          Vector3.zero, new Vector3(-20f, -25f, -15f), new Vector3(24f, 25f, 15f), 14f),
            MakeCal("mixamorig:Spine",         Vector3.zero, new Vector3(-16f, -22f, -14f), new Vector3(22f, 22f, 14f), 12f),
            MakeCal("mixamorig:Spine2",        Vector3.zero, new Vector3(-14f, -20f, -14f), new Vector3(18f, 20f, 14f), 12f),
            MakeCal("mixamorig:Neck",          Vector3.zero, new Vector3(-14f, -20f, -12f), new Vector3(14f, 20f, 12f), 12f),
            MakeCal("mixamorig:Head",          Vector3.zero, new Vector3(-22f, -35f, -18f), new Vector3(22f, 35f, 18f), 10f),

            // Left Arm (-X side): Z > 0 raises outward? Wait: in Unity LH, +Z rotation rotates +X toward +Y and -X toward -Y!
            // Let's verify: Rz(+a) * (-1, 0, 0) = (-cos a, -sin a, 0) -> DOWNWARD!
            // So for LeftArm (-X side): -Z raises arm UP/OUTWARD, +Z lowers inward!
            // And Rx(-a) rotates (0, -1, 0) to (0, -cos a, +sin a) -> FORWARD (+Z)!
            // So negative X pitch swings a downward-hanging limb FORWARD, positive X pitch swings it BACKWARD!
            MakeCal("mixamorig:LeftShoulder",  Vector3.zero, new Vector3(-12f, -15f, -18f), new Vector3(12f, 15f, 10f), 12f),
            MakeCal("mixamorig:LeftArm",       Vector3.zero, new Vector3(-105f, -35f, -75f), new Vector3(55f, 35f, 12f), 14f),
            MakeCal("mixamorig:LeftForeArm",   Vector3.zero, new Vector3(-95f, -25f, -25f),  new Vector3(5f, 25f, 25f),  16f),
            MakeCal("mixamorig:LeftHand",      Vector3.zero, new Vector3(-25f, -20f, -25f),  new Vector3(25f, 20f, 25f), 14f),

            // Right Arm (+X side): +Z raises arm UP/OUTWARD, -Z lowers inward!
            // Negative X pitch swings limb FORWARD (+Z), positive X pitch swings BACKWARD (-Z)!
            MakeCal("mixamorig:RightShoulder", Vector3.zero, new Vector3(-12f, -15f, -10f), new Vector3(12f, 15f, 18f), 12f),
            MakeCal("mixamorig:RightArm",      Vector3.zero, new Vector3(-105f, -35f, -12f), new Vector3(55f, 35f, 75f), 14f),
            MakeCal("mixamorig:RightForeArm",  Vector3.zero, new Vector3(-95f, -25f, -25f),  new Vector3(5f, 25f, 25f),  16f),
            MakeCal("mixamorig:RightHand",     Vector3.zero, new Vector3(-25f, -20f, -25f),  new Vector3(25f, 20f, 25f), 14f),

            // Legs: downward-hanging limbs!
            // Negative X pitch swings thigh FORWARD (+Z); Positive X pitch swings thigh BACKWARD (-Z)!
            // Knees bend BACKWARD only -> Positive X pitch [0, +95]!
            MakeCal("mixamorig:LeftUpLeg",     Vector3.zero, new Vector3(-55f, -18f, -22f), new Vector3(45f, 18f, 10f), 16f),
            MakeCal("mixamorig:LeftLeg",       Vector3.zero, new Vector3(0f, -8f, -6f),     new Vector3(92f, 8f, 6f),   18f),
            MakeCal("mixamorig:LeftFoot",      Vector3.zero, new Vector3(-30f, -12f, -10f), new Vector3(32f, 12f, 10f), 16f),

            MakeCal("mixamorig:RightUpLeg",    Vector3.zero, new Vector3(-55f, -18f, -10f), new Vector3(45f, 18f, 22f), 16f),
            MakeCal("mixamorig:RightLeg",      Vector3.zero, new Vector3(0f, -8f, -6f),     new Vector3(92f, 8f, 6f),   18f),
            MakeCal("mixamorig:RightFoot",     Vector3.zero, new Vector3(-30f, -12f, -10f), new Vector3(32f, 12f, 10f), 16f),
        };
    }

    private static Avatar3DJointCalibration MakeCal(string name, Vector3 rest, Vector3 min, Vector3 max, float speed)
    {
        return new Avatar3DJointCalibration
        {
            boneName = name,
            restEuler = rest,
            minEuler = min,
            maxEuler = max,
            smoothSpeed = speed
        };
    }

    public void BindCalibrationBones()
    {
        _jointLookup.Clear();
        if (_rig == null)
            return;

        EnsureDefaultCalibration();
        for (int i = 0; i < jointCalibrations.Count; i++)
        {
            Avatar3DJointCalibration cal = jointCalibrations[i];
            if (string.IsNullOrEmpty(cal.boneName))
                continue;

            cal.bone = _rig.GetBone(cal.boneName);
            if (cal.bone != null)
            {
                cal.restLocalPos = cal.bone.localPosition;
                cal.currentEuler = cal.restEuler;
                cal.targetEuler = cal.restEuler;
                _jointLookup[cal.boneName] = cal;
            }
        }
    }

    void LateUpdate()
    {
        if (!Application.isPlaying)
            return;

        if (_rig == null || !_rig.IsBuilt)
            return;

        if (_jointLookup.Count == 0)
        {
            BindCalibrationBones();
            if (_jointLookup.Count == 0)
                return;
        }

        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        if (dt <= 0.00001f)
            return;

        // 1. Measure actual horizontal movement velocity (works for both NavMeshAgent & polyline skiing)
        Vector3 frameVel = (transform.position - _lastWorldPos) / dt;
        _lastWorldPos = transform.position;
        if (_agent != null && _agent.enabled && _agent.isOnNavMesh && _agent.velocity.sqrMagnitude > 0.001f)
        {
            frameVel = _agent.velocity;
        }
        frameVel.y = 0f;
        _smoothedVelocity = Vector3.Lerp(_smoothedVelocity, frameVel, 1f - Mathf.Exp(-14f * dt));
        float horizontalSpeed = _smoothedVelocity.magnitude;

        if (horizontalSpeed >= moveTurnSpeedThreshold)
        {
            _lastMovingTime = Time.time;
        }

        // 2. Update 3D facing direction:
        //    - Turn toward movement direction while walking, skating, or skiing
        //    - Smoothly face Camera.main when standing still, opening presents, sleeping, or in cable car
        UpdateFacingOrientation(horizontalSpeed, dt);

        // 3. Reset all joint targets to calibrated rest pose, then evaluate active 3D behavior animation
        for (int i = 0; i < jointCalibrations.Count; i++)
        {
            jointCalibrations[i].targetEuler = jointCalibrations[i].restEuler;
        }

        float hipOffsetY = 0f;
        float t = Time.time + _randomPhaseOffset;

        switch (_state)
        {
            case Avatar3DAnimState.Walk:
                EvaluateWalkOrIdle(horizontalSpeed, dt, t, out hipOffsetY);
                break;

            case Avatar3DAnimState.Dance:
                EvaluateDance(horizontalSpeed, dt, t, out hipOffsetY);
                break;

            case Avatar3DAnimState.OpenGift:
                EvaluateOpenGift(t, out hipOffsetY);
                break;

            case Avatar3DAnimState.ThrowSnowball:
                EvaluateThrowSnowball(t, out hipOffsetY);
                break;

            case Avatar3DAnimState.Ski:
                EvaluateSki(t, out hipOffsetY);
                break;

            case Avatar3DAnimState.Sleep:
                EvaluateSleep(t, out hipOffsetY);
                break;

            case Avatar3DAnimState.CableCar:
                EvaluateCableCar(t, out hipOffsetY);
                break;

            case Avatar3DAnimState.Idle:
            default:
                // Even if Animator state is Idle, smoothly animate legs if agent is still coasting
                if (horizontalSpeed > moveTurnSpeedThreshold * 1.3f)
                    EvaluateWalkOrIdle(horizontalSpeed, dt, t, out hipOffsetY);
                else
                    EvaluateIdle(t, out hipOffsetY);
                break;
        }

        // 4. Apply calibrated clamp + smooth interpolation to every joint
        for (int i = 0; i < jointCalibrations.Count; i++)
        {
            Avatar3DJointCalibration cal = jointCalibrations[i];
            if (cal.bone == null)
                continue;

            Vector3 clampedTarget = cal.ClampAngles(cal.targetEuler);
            float alpha = 1f - Mathf.Exp(-cal.smoothSpeed * dt);
            cal.currentEuler = Vector3.Lerp(cal.currentEuler, clampedTarget, alpha);
            cal.bone.localRotation = Quaternion.Euler(cal.currentEuler);
        }

        // Apply subtle vertical hip bob / crouch offset
        if (_jointLookup.TryGetValue("mixamorig:Hips", out Avatar3DJointCalibration hipsCal) && hipsCal.bone != null)
        {
            Vector3 desiredPos = hipsCal.restLocalPos + new Vector3(0f, hipOffsetY, 0f);
            hipsCal.bone.localPosition = Vector3.Lerp(hipsCal.bone.localPosition, desiredPos, 1f - Mathf.Exp(-14f * dt));
        }

        UpdateNameTagPosition();
    }

    private void UpdateNameTagPosition()
    {
        if (_nameTagCanvas == null || _rig == null || _rig.modelRoot == null)
            return;

        // Keep name tag cleanly positioned above the beanie at any cameraTiltDegrees setting
        float tiltRad = _currentTilt * Mathf.Deg2Rad;
        const float tagHeightAlongSpine = 3.08f;
        Vector3 desiredLocalPos = new Vector3(0f, Mathf.Cos(tiltRad) * tagHeightAlongSpine, Mathf.Sin(tiltRad) * tagHeightAlongSpine);
        _nameTagCanvas.localPosition = desiredLocalPos;
    }

    private void UpdateFacingOrientation(float horizontalSpeed, float dt)
    {
        if (_rig == null || _rig.modelRoot == null)
            return;

        // In the cable car, GameManager already pitches the root transform forward by cableCarFrontTilt,
        // so blend our extra tilt compensation to 0 to avoid double-tilting.
        float targetTilt = (_state == Avatar3DAnimState.CableCar) ? 0f : cameraTiltDegrees;
        _currentTilt = Mathf.MoveTowards(_currentTilt, targetTilt, 180f * dt);

        bool shouldFaceCamera =
            _forceFaceCamera ||
            _state == Avatar3DAnimState.OpenGift ||
            _state == Avatar3DAnimState.Sleep ||
            _state == Avatar3DAnimState.CableCar ||
            (horizontalSpeed < moveTurnSpeedThreshold && (Time.time - _lastMovingTime) >= stopToFaceCameraDelay);

        float targetYaw = _currentYaw;
        bool hasTarget = false;

        if (shouldFaceCamera)
        {
            hasTarget = TryGetCameraFacingYaw(out targetYaw);
        }
        else if (horizontalSpeed >= moveTurnSpeedThreshold)
        {
            Vector3 localMoveDir = transform.InverseTransformDirection(_smoothedVelocity);
            localMoveDir.y = 0f;
            if (localMoveDir.sqrMagnitude > 0.0001f)
            {
                targetYaw = Mathf.Atan2(localMoveDir.x, localMoveDir.z) * Mathf.Rad2Deg;
                hasTarget = true;
            }
        }

        if (hasTarget)
        {
            if (!_yawInitialized)
            {
                _currentYaw = targetYaw;
                _yawInitialized = true;
            }
            else
            {
                _currentYaw = Mathf.MoveTowardsAngle(_currentYaw, targetYaw, turnSpeedDegreesPerSec * dt);
            }
        }

        // First spin the 3D avatar around its own spine (Y yaw), then tilt its plane back toward the 43-deg camera (X pitch)
        _rig.modelRoot.localRotation = Quaternion.Euler(_currentTilt, 0f, 0f) * Quaternion.Euler(0f, _currentYaw, 0f);
    }

    private bool TryGetCameraFacingYaw(out float localYaw)
    {
        Camera cam = Camera.main;
        if (cam == null)
        {
            localYaw = 180f; // Default toward -Z where Main Camera sits
            return true;
        }

        Vector3 toCamWorld = cam.transform.position - transform.position;
        toCamWorld.y = 0f;
        if (toCamWorld.sqrMagnitude < 0.0001f)
        {
            toCamWorld = -cam.transform.forward;
            toCamWorld.y = 0f;
        }

        Vector3 toCamLocal = transform.InverseTransformDirection(toCamWorld);
        toCamLocal.y = 0f;
        if (toCamLocal.sqrMagnitude < 0.0001f)
        {
            localYaw = 180f;
            return true;
        }

        localYaw = Mathf.Atan2(toCamLocal.x, toCamLocal.z) * Mathf.Rad2Deg;
        return true;
    }

    private void SetTarget(string boneName, Vector3 euler)
    {
        if (_jointLookup.TryGetValue(boneName, out Avatar3DJointCalibration cal))
        {
            cal.targetEuler = cal.restEuler + euler;
        }
    }

    // ------------------------------------------------------------------------
    // Calibrated 3D Procedural Behavior Animations
    // ------------------------------------------------------------------------

    private void EvaluateIdle(float t, out float hipOffsetY)
    {
        float breathe = Mathf.Sin(t * 2.1f);
        float sway = Mathf.Sin(t * 1.15f);

        hipOffsetY = breathe * 0.012f;

        SetTarget("mixamorig:Spine", new Vector3(breathe * 1.5f, sway * 2.5f, sway * 1.2f));
        SetTarget("mixamorig:Spine2", new Vector3(breathe * 2.0f, sway * 2.0f, 0f));
        SetTarget("mixamorig:Head", new Vector3(Mathf.Sin(t * 1.4f) * 3.5f, Mathf.Sin(t * 0.85f) * 7.5f, sway * 3.5f));

        // Relaxed friendly arms slightly eased from A-pose
        SetTarget("mixamorig:LeftArm", new Vector3(4f + breathe * 2f, 0f, 5f));
        SetTarget("mixamorig:LeftForeArm", new Vector3(-10f - breathe * 2f, 0f, 0f));
        SetTarget("mixamorig:RightArm", new Vector3(4f + breathe * 2f, 0f, -5f));
        SetTarget("mixamorig:RightForeArm", new Vector3(-10f - breathe * 2f, 0f, 0f));
    }

    private void EvaluateWalkOrIdle(float horizontalSpeed, float dt, float t, out float hipOffsetY)
    {
        float speedNorm = Mathf.Clamp01(horizontalSpeed / 1.8f);
        if (speedNorm < 0.08f)
        {
            EvaluateIdle(t, out hipOffsetY);
            return;
        }

        _walkPhase += dt * walkCycleSpeed * Mathf.Lerp(0.65f, 1.35f, speedNorm);
        float s = Mathf.Sin(_walkPhase);
        float c = Mathf.Cos(_walkPhase);

        // Double-frequency cheerful chibi bounce
        hipOffsetY = Mathf.Abs(s) * walkHipBobHeight * speedNorm;

        // Slight energetic forward lean + counter-twist of spine
        SetTarget("mixamorig:Hips", new Vector3(4f * speedNorm, -s * 7f * speedNorm, c * 3.5f * speedNorm));
        SetTarget("mixamorig:Spine", new Vector3(4f * speedNorm, s * 9f * speedNorm, -c * 2.5f * speedNorm));
        SetTarget("mixamorig:Spine2", new Vector3(2f * speedNorm, s * 6f * speedNorm, 0f));
        SetTarget("mixamorig:Head", new Vector3(-4f * speedNorm + Mathf.Abs(s) * 2.5f, -s * 5f * speedNorm, c * 3f * speedNorm));

        // Legs: -X = swing forward, +X = swing backward; knee +X = bend backward on lift
        float legAmp = walkStrideLegAngle * speedNorm;
        float leftLegSwing = -s * legAmp;
        float rightLegSwing = s * legAmp;

        float leftKnee = Mathf.Clamp01(Mathf.Sin(_walkPhase + 0.55f)) * walkKneeBendAngle * speedNorm;
        float rightKnee = Mathf.Clamp01(Mathf.Sin(_walkPhase + Mathf.PI + 0.55f)) * walkKneeBendAngle * speedNorm;

        SetTarget("mixamorig:LeftUpLeg", new Vector3(leftLegSwing, 0f, 0f));
        SetTarget("mixamorig:LeftLeg", new Vector3(leftKnee, 0f, 0f));
        SetTarget("mixamorig:LeftFoot", new Vector3(-leftKnee * 0.35f, 0f, 0f));

        SetTarget("mixamorig:RightUpLeg", new Vector3(rightLegSwing, 0f, 0f));
        SetTarget("mixamorig:RightLeg", new Vector3(rightKnee, 0f, 0f));
        SetTarget("mixamorig:RightFoot", new Vector3(-rightKnee * 0.35f, 0f, 0f));

        // Opposite arm swing with bent elbows & slight outward clearance so sleeves never clip the purple blazer!
        float armAmp = walkArmSwingAngle * speedNorm;
        float leftArmSwing = s * armAmp;
        float rightArmSwing = -s * armAmp;

        SetTarget("mixamorig:LeftArm", new Vector3(leftArmSwing, 0f, -6f * speedNorm));
        SetTarget("mixamorig:LeftForeArm", new Vector3(-16f - Mathf.Max(0f, -leftArmSwing) * 0.55f, 0f, 0f));

        SetTarget("mixamorig:RightArm", new Vector3(rightArmSwing, 0f, 6f * speedNorm));
        SetTarget("mixamorig:RightForeArm", new Vector3(-16f - Mathf.Max(0f, -rightArmSwing) * 0.55f, 0f, 0f));
    }

    private void EvaluateDance(float horizontalSpeed, float dt, float t, out float hipOffsetY)
    {
        // Playful 3D figure-skating / dancing groove (gliding legs + expressive 3D arm waves + happy head bob!)
        float beat = t * 5.2f;
        float s = Mathf.Sin(beat);
        float halfS = Mathf.Sin(beat * 0.5f);
        float c = Mathf.Cos(beat);

        hipOffsetY = Mathf.Abs(s) * 0.055f;

        SetTarget("mixamorig:Hips", new Vector3(5f, halfS * 18f, halfS * 10f));
        SetTarget("mixamorig:Spine", new Vector3(4f, -halfS * 14f, -halfS * 9f));
        SetTarget("mixamorig:Spine2", new Vector3(3f, s * 10f, halfS * 8f));
        SetTarget("mixamorig:Head", new Vector3(Mathf.Sin(beat * 1.0f) * 8f, halfS * 16f, -halfS * 12f));

        // Expressive 3D figure-skating arm arcs (raised gracefully outward & waving in 3D!)
        SetTarget("mixamorig:LeftShoulder", new Vector3(0f, 0f, -10f));
        SetTarget("mixamorig:LeftArm", new Vector3(-35f + s * 28f, 12f, -42f + halfS * 18f));
        SetTarget("mixamorig:LeftForeArm", new Vector3(-34f + c * 22f, 0f, 0f));

        SetTarget("mixamorig:RightShoulder", new Vector3(0f, 0f, 10f));
        SetTarget("mixamorig:RightArm", new Vector3(-35f - s * 28f, -12f, 42f + halfS * 18f));
        SetTarget("mixamorig:RightForeArm", new Vector3(-34f - c * 22f, 0f, 0f));

        // Smooth skating stride / playful kick
        float glide = Mathf.Sin(beat * 0.5f);
        SetTarget("mixamorig:LeftUpLeg", new Vector3(-glide * 26f, 0f, -6f));
        SetTarget("mixamorig:LeftLeg", new Vector3(Mathf.Clamp01(glide) * 34f + 8f, 0f, 0f));
        SetTarget("mixamorig:RightUpLeg", new Vector3(glide * 26f, 0f, 6f));
        SetTarget("mixamorig:RightLeg", new Vector3(Mathf.Clamp01(-glide) * 34f + 8f, 0f, 0f));
    }

    private void EvaluateOpenGift(float t, out float hipOffsetY)
    {
        float elapsed = Time.time - _stateEnterTime;
        float excitement = Mathf.Sin(t * 7.5f);

        // First ~3 seconds: hold present out in front with cute anticipation wiggle; then celebrate with raised arms!
        if (elapsed < 3.05f)
        {
            hipOffsetY = Mathf.Abs(Mathf.Sin(t * 3.8f)) * 0.02f;
            SetTarget("mixamorig:Spine", new Vector3(5f, excitement * 3f, 0f));
            SetTarget("mixamorig:Head", new Vector3(8f + excitement * 3f, excitement * 5f, excitement * 4f));

            // Arms curved forward cradling the gift box in front of the chest
            SetTarget("mixamorig:LeftArm", new Vector3(-52f, 18f, -8f));
            SetTarget("mixamorig:LeftForeArm", new Vector3(-32f, 14f, 0f));
            SetTarget("mixamorig:RightArm", new Vector3(-52f, -18f, 8f));
            SetTarget("mixamorig:RightForeArm", new Vector3(-32f, -14f, 0f));
        }
        else
        {
            // Excited celebration pose during celebratory hops!
            hipOffsetY = Mathf.Abs(excitement) * 0.04f;
            SetTarget("mixamorig:Spine", new Vector3(-6f, 0f, excitement * 6f));
            SetTarget("mixamorig:Head", new Vector3(-10f, 0f, -excitement * 8f));

            SetTarget("mixamorig:LeftArm", new Vector3(-78f, 0f, -55f + excitement * 12f));
            SetTarget("mixamorig:LeftForeArm", new Vector3(-24f, 0f, 0f));
            SetTarget("mixamorig:RightArm", new Vector3(-78f, 0f, 55f + excitement * 12f));
            SetTarget("mixamorig:RightForeArm", new Vector3(-24f, 0f, 0f));

            SetTarget("mixamorig:LeftUpLeg", new Vector3(-12f, 0f, -8f));
            SetTarget("mixamorig:LeftLeg", new Vector3(24f, 0f, 0f));
            SetTarget("mixamorig:RightUpLeg", new Vector3(-12f, 0f, 8f));
            SetTarget("mixamorig:RightLeg", new Vector3(24f, 0f, 0f));
        }
    }

    private void EvaluateThrowSnowball(float t, out float hipOffsetY)
    {
        float elapsed = Time.time - _stateEnterTime;
        float hopWave = Mathf.Sin(t * 9.0f);

        if (elapsed < 0.28f)
        {
            // Wind-up right arm back
            hipOffsetY = -0.02f;
            SetTarget("mixamorig:Spine", new Vector3(4f, 18f, 0f));
            SetTarget("mixamorig:RightArm", new Vector3(-85f, -15f, 35f));
            SetTarget("mixamorig:RightForeArm", new Vector3(-55f, 0f, 0f));
            SetTarget("mixamorig:LeftArm", new Vector3(-35f, 0f, -18f));
        }
        else if (elapsed < 0.72f)
        {
            // Follow-through throw forward
            hipOffsetY = 0.01f;
            SetTarget("mixamorig:Spine", new Vector3(12f, -16f, 0f));
            SetTarget("mixamorig:RightArm", new Vector3(-62f, 12f, 10f));
            SetTarget("mixamorig:RightForeArm", new Vector3(-10f, 0f, 0f));
            SetTarget("mixamorig:LeftArm", new Vector3(24f, 0f, -14f));
        }
        else
        {
            // Playful laughing bounce!
            hipOffsetY = Mathf.Abs(hopWave) * 0.04f;
            SetTarget("mixamorig:Spine", new Vector3(-4f, hopWave * 8f, hopWave * 6f));
            SetTarget("mixamorig:Head", new Vector3(-8f + hopWave * 5f, 0f, -hopWave * 8f));
            SetTarget("mixamorig:LeftArm", new Vector3(-45f, 0f, -40f + hopWave * 10f));
            SetTarget("mixamorig:LeftForeArm", new Vector3(-35f, 0f, 0f));
            SetTarget("mixamorig:RightArm", new Vector3(-45f, 0f, 40f - hopWave * 10f));
            SetTarget("mixamorig:RightForeArm", new Vector3(-35f, 0f, 0f));
        }
    }

    private void EvaluateSki(float t, out float hipOffsetY)
    {
        float carve = Mathf.Sin(t * 3.6f);
        // Athletic low-center-of-gravity ski tuck
        hipOffsetY = -0.075f;

        SetTarget("mixamorig:Hips", new Vector3(14f, carve * 12f, carve * 8f));
        SetTarget("mixamorig:Spine", new Vector3(16f, -carve * 8f, -carve * 6f));
        SetTarget("mixamorig:Head", new Vector3(-16f, carve * 6f, 0f));

        // Bent knees absorbing the slope
        SetTarget("mixamorig:LeftUpLeg", new Vector3(-32f, 0f, -4f));
        SetTarget("mixamorig:LeftLeg", new Vector3(48f, 0f, 0f));
        SetTarget("mixamorig:LeftFoot", new Vector3(-16f, 0f, 0f));

        SetTarget("mixamorig:RightUpLeg", new Vector3(-32f, 0f, 4f));
        SetTarget("mixamorig:RightLeg", new Vector3(48f, 0f, 0f));
        SetTarget("mixamorig:RightFoot", new Vector3(-16f, 0f, 0f));

        // Arms forward gripping ski poles
        SetTarget("mixamorig:LeftArm", new Vector3(-48f, 0f, -22f));
        SetTarget("mixamorig:LeftForeArm", new Vector3(-36f, 0f, 0f));
        SetTarget("mixamorig:RightArm", new Vector3(-48f, 0f, 22f));
        SetTarget("mixamorig:RightForeArm", new Vector3(-36f, 0f, 0f));
    }

    private void EvaluateSleep(float t, out float hipOffsetY)
    {
        float breath = Mathf.Sin(t * 1.4f);
        hipOffsetY = -0.02f + breath * 0.01f;

        SetTarget("mixamorig:Spine", new Vector3(8f + breath * 2f, 0f, 0f));
        SetTarget("mixamorig:Head", new Vector3(16f + breath * 3.5f, 0f, 8f));
        SetTarget("mixamorig:LeftArm", new Vector3(8f, 0f, 6f));
        SetTarget("mixamorig:RightArm", new Vector3(8f, 0f, -6f));
    }

    private void EvaluateCableCar(float t, out float hipOffsetY)
    {
        // Slightly tucked cozy stance so beanie sits cleanly inside the translucent cabin
        hipOffsetY = -0.05f;
        float sway = Mathf.Sin(t * 2.1f);
        SetTarget("mixamorig:Head", new Vector3(0f, sway * 12f, sway * 4f));
        SetTarget("mixamorig:LeftArm", new Vector3(-28f, 0f, -12f));
        SetTarget("mixamorig:LeftForeArm", new Vector3(-35f, 0f, 0f));
        SetTarget("mixamorig:RightArm", new Vector3(-28f, 0f, 12f));
        SetTarget("mixamorig:RightForeArm", new Vector3(-35f, 0f, 0f));
    }
}
