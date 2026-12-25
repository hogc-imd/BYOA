using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.AI;
using Random = UnityEngine.Random;

public enum Team
{
    TeamA,
    TeamB
}

public enum PlayerRole
{
    GoalKeeper,
    Defender,
    Attacker
}

public enum AvatarCrowdState
{
    IdleOutside,
    IdleCrowd,
    Active
}

/// <summary>
/// Controls an avatar on the stadium plane with default NavMesh wandering
/// and WebSocket-triggered behaviors (jump, throw snowball, ski slope).
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
public class Avatar : MonoBehaviour
{
    [Header("Team & Role Settings")]
    public Team team = Team.TeamA;
    public PlayerRole role = PlayerRole.Attacker;

    [Tooltip("Maximum angle deviation (in degrees) when kicking the ball towards the attack direction.")]
    [SerializeField] private float kickSpreadAngle = 30f;

    [Header("Wander Settings")]
    [Tooltip("Maximum distance from the avatar's home position to pick a random wander target.")]
    [SerializeField] private float wanderRadius = 10f;

    [Tooltip("Minimum wait time in seconds at each destination before moving again.")]
    [SerializeField] private float minWaitTime = 1f;

    [Tooltip("Maximum wait time in seconds at each destination before moving again.")]
    [SerializeField] private float maxWaitTime = 4f;

    [Tooltip("Maximum time in seconds spent moving toward a single wander target before picking a new one.")]
    [SerializeField] private float maxMoveTime = 10f;

    [Header("Campfire Dance Settings")]
    [Tooltip("Total duration (in seconds) of the campfire dance behavior.")]
    [SerializeField] private float danceDuration = 10f;

    [Tooltip("Movement speed multiplier while dancing around the campfire.")]
    [SerializeField] private float danceMoveSpeedMultiplier = 0.85f;

    [Tooltip("Viewport min (x, y) defining the campfire dance area on the center-left.")]
    [SerializeField] private Vector2 danceCenterViewportMin = new Vector2(0.265f, 0.29f);

    [Tooltip("Viewport max (x, y) defining the campfire dance area on the center-left.")]
    [SerializeField] private Vector2 danceCenterViewportMax = new Vector2(0.385f, 0.405f);

    [Tooltip("Minimum time in seconds before a joint picks a new random dance angle.")]
    [SerializeField] private float jointRetargetMinInterval = 0.45f;

    [Tooltip("Maximum time in seconds before a joint picks a new random dance angle.")]
    [SerializeField] private float jointRetargetMaxInterval = 1.0f;

    [Tooltip("Smoothing time (in seconds) for each joint easing toward its target angle. Higher = smoother/slower.")]
    [SerializeField] private float jointSmoothTime = 0.28f;

    [Tooltip("Maximum angular speed (degrees per second) for each dancing joint.")]
    [SerializeField] private float jointMaxDegreesPerSecond = 60f;

    [Tooltip("Peak height (in meters) of playful hops used when laughing after a snowball hit.")]
    [SerializeField] private float jumpHeight = 1.2f;

    [Header("Snowball Settings")]
    [Tooltip("Diameter of the spawned white snowball.")]
    [SerializeField] private float snowballSize = 0.28f;

    [Tooltip("Flight duration (in seconds) of the thrown snowball.")]
    [SerializeField] private float snowballFlightDuration = 0.55f;

    [Tooltip("Number of playful hops while laughing after the snowball hits.")]
    [SerializeField] private int laughHopCount = 4;

    [Header("Open Gift Settings")]
    [Tooltip("Viewport position (x, y) of the gift pile beside the chalet on the right side of the screen.")]
    [SerializeField] private Vector2 giftPileViewport = new Vector2(0.84f, 0.30f);

    [Tooltip("Size of the green-and-red gift box.")]
    [SerializeField] private float giftBoxSize = 0.42f;

    [Tooltip("Duration (in seconds) holding the present before it begins shaking.")]
    [SerializeField] private float giftHoldDuration = 2.0f;

    [Tooltip("Duration (in seconds) the present shakes before popping open.")]
    [SerializeField] private float giftShakeDuration = 1.0f;

    [Tooltip("Duration (in seconds) of the excited jump celebration after opening the present.")]
    [SerializeField] private float giftJumpDuration = 3.0f;

    [Header("Ski Slope Settings")]
    [Tooltip("Duration (in seconds) of the ski lift ride along the cables from the ski rental house to the top of the slope.")]
    [SerializeField] private float skiLiftDuration = 10f;

    [Tooltip("Vertical viewport offset below the ski lift cables so avatars appear suspended beneath the cable.")]
    [SerializeField] private float skiLiftCableHangOffsetY = -0.09f;

    [Tooltip("Minimum duration (in seconds) when skiing down the slope.")]
    [SerializeField] private float skiDescentMinDuration = 3f;

    [Tooltip("Maximum duration (in seconds) when skiing down the slope.")]
    [SerializeField] private float skiDescentMaxDuration = 7f;

    [Tooltip("Lateral carve amplitude during the ski descent.")]
    [SerializeField] private float skiCarveAmplitude = 0.8f;

    [Tooltip("Viewport position (x, y) in front of the left ski rental house where the ski slope ends.")]
    [SerializeField] private Vector2 skiSlopeEndViewport = new Vector2(0.375f, 0.275f);

    [Header("Soccer Ball Settings")]
    [SerializeField] private string ballTag = "SoccerBall";
    [SerializeField] private float ballDetectRadius = 8f;
    [SerializeField] private float ballAttachDistance = 1.5f;
    [SerializeField] private float dribbleOffset = 0.8f;
    [SerializeField] private float ballFollowSpeed = 15f;

    [Header("Kick Settings")]
    [SerializeField] private float teammateDetectRadius = 10f;
    [SerializeField] private float minCarryTime = 2f;
    [SerializeField] private float maxCarryTime = 5f;
    [SerializeField] private float minKickForce = 5f;
    [SerializeField] private float maxKickForce = 12f;
    [SerializeField] private float ballChaseCooldown = 3f;

    [Header("Name Tag Style")]
    [SerializeField] private Color nameTextColor = Color.black;
    [SerializeField] private Color nameOutlineColor = Color.white;
    [SerializeField] [Range(0f, 1f)] private float nameOutlineWidth = 0.25f;
    [SerializeField] [Range(-1f, 1f)] private float nameFaceDilate = 0.15f;

    [Header("Object Refs")]
    public Animator animator;
    public Renderer rend;
    public TextMeshProUGUI nameTag;
    public string avatarName;
    public string avatarId;
    public string avatarFileName;
    [NonSerialized] public string avatarSourceFilePath;

    [NonSerialized] public NavMeshAgent agent;
    [NonSerialized] public Avatar3DRig rig3D;
    [NonSerialized] public Avatar3DAnimator avatar3D;
    [NonSerialized] public float originalY;
    [NonSerialized] public Vector3 homePosition;
    [NonSerialized] public bool isCarryingBall = false;
    [NonSerialized] public AvatarCrowdState crowdState = AvatarCrowdState.IdleOutside;
    [NonSerialized] public int idleOutsideGroupIndex = -1;
    [NonSerialized] public float lastWebSocketCommandTime = -999f;
    [NonSerialized] public bool isHiddenInCrowd;

    public bool Is3DAvatar => avatar3D != null || rig3D != null;
    public bool IsPerformingBehavior => isPerformingBehavior || activeBehaviorCoroutine != null || isTransitioningToWebSocketAction;
    public bool IsPerformingManualAction => isCurrentBehaviorFromWebSocket || isTransitioningToWebSocketAction;
    public bool IsOutsideVisible => gameObject.activeInHierarchy && !isHiddenInCrowd && crowdState != AvatarCrowdState.IdleCrowd;

    private static Material _sharedNameTagMaterial;
    private Texture2D _ownedRuntimeTexture;

    private class DanceJoint
    {
        public Transform bone;
        public float maxAngle;
        public float currentAngle;
        public float targetAngle;
        public float velocity;
        public float nextRetargetTime;
    }

    private float baseAgentOffset;
    private float defaultAgentSpeed = 2.4f;
    private Quaternion baseRotation;
    private Coroutine wanderCoroutine;
    private Coroutine activeBehaviorCoroutine;
    private Coroutine randomBehaviorCoroutine;
    private Coroutine hideInCrowdCoroutine;
    private Coroutine sleepZzzCoroutine;
    private GameObject activeSnowball;
    private GameObject activeGiftBox;
    private Transform headBone;
    private Transform headTopBone;
    private Transform leftHandBone;
    private Transform rightHandBone;
    private Transform hipsBone;
    private readonly System.Collections.Generic.List<GameObject> activeSkiGear = new System.Collections.Generic.List<GameObject>();
    private readonly System.Collections.Generic.List<GameObject> activeMusicNotes = new System.Collections.Generic.List<GameObject>();
    private readonly System.Collections.Generic.List<GameObject> activeSleepZzz = new System.Collections.Generic.List<GameObject>();
    private bool isPerformingBehavior;
    private bool isCurrentBehaviorFromWebSocket;
    private bool isTransitioningToWebSocketAction;
    private string queuedWebSocketEmote = "";
    private string activeBehaviorName = "";
    private bool isDancing;
    private bool isSkiingActive;
    private bool isReturningForSwap;
    private bool skiLiftBoarded;
    private bool inCableCarCabin;
    private float skiLiftLaunchDelay;

    public bool IsWaitingInCableCar => isSkiingActive && inCableCarCabin;
    public bool IsSkiingActive => isSkiingActive;
    public bool IsSkiingOnSlope => isSkiingActive && skiLiftBoarded && !inCableCarCabin;
    public bool IsReturningForSwap => isReturningForSwap;
    public bool IsHiddenInHouse => isHiddenInCrowd || (isSkiingActive && !skiLiftBoarded && !inCableCarCabin && (agent == null || !agent.enabled));
    public float CurrentJumpHeight => (agent != null && agent.enabled) ? Mathf.Max(0f, agent.baseOffset - baseAgentOffset) : 0f;

    public float GetGroundSurfaceY()
    {
        if (agent != null && agent.enabled)
        {
            return transform.position.y - agent.baseOffset;
        }
        return transform.position.y;
    }
    private float danceBlendWeight;
    private readonly System.Collections.Generic.List<DanceJoint> danceJoints = new System.Collections.Generic.List<DanceJoint>();

    private static readonly string[] RandomBehaviors = { "dance", "snowball", "ski", "open_gift" };

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        rig3D = GetComponent<Avatar3DRig>();
        avatar3D = GetComponent<Avatar3DAnimator>();
        if (rig3D != null)
        {
            rig3D.EnsureRigBuilt();
            if (rend == null)
            {
                rend = rig3D.skinnedRenderer;
            }
        }

        originalY = transform.position.y;
        homePosition = transform.position;
        baseRotation = transform.localRotation;

        if (agent != null)
        {
            agent.updateRotation = false;
            baseAgentOffset = agent.baseOffset;
            defaultAgentSpeed = agent.speed;
        }

        CacheDanceJoints();

        if (GetComponent<AvatarGroundShadow>() == null)
        {
            gameObject.AddComponent<AvatarGroundShadow>();
        }
        if (GetComponent<AvatarFootprints>() == null)
        {
            gameObject.AddComponent<AvatarFootprints>();
        }
    }

    public void RefreshRigReferences()
    {
        if (rig3D == null) rig3D = GetComponent<Avatar3DRig>();
        if (avatar3D == null) avatar3D = GetComponent<Avatar3DAnimator>();
        if (rig3D != null && rig3D.skinnedRenderer != null)
        {
            rend = rig3D.skinnedRenderer;
        }
        CacheDanceJoints();
        if (avatar3D != null)
        {
            avatar3D.BindCalibrationBones();
            avatar3D.SnapFaceCamera();
        }
        if (isHiddenInCrowd)
        {
            SetHiddenInHousePerformanceMode(true);
        }
    }

    void Start()
    {
        originalY = transform.position.y;
        homePosition = transform.position;

        if (agent != null)
        {
            // Keep the 3D plane avatar facing the camera while moving on the NavMesh.
            agent.updateRotation = false;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;
            agent.avoidancePriority = Random.Range(0, 100);

            if (!isHiddenInCrowd && agent.enabled && !agent.isOnNavMesh &&
                NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 10f, NavMesh.AllAreas))
            {
                agent.Warp(hit.position);
                originalY = transform.position.y;
                homePosition = transform.position;
            }
        }

        ConfigureNameTagStyle();
        StartWandering();
        StartRandomBehaviorLoop();
    }

    public void ConfigureNameTagStyle()
    {
        if (nameTag == null)
            return;

        nameTag.color = nameTextColor;

        if (_sharedNameTagMaterial == null && nameTag.fontSharedMaterial != null)
        {
            _sharedNameTagMaterial = new Material(nameTag.fontSharedMaterial);
            _sharedNameTagMaterial.name = "AvatarNameTag_BlackWithWhiteOutline";
        }

        if (_sharedNameTagMaterial != null)
        {
            _sharedNameTagMaterial.EnableKeyword("OUTLINE_ON");
            _sharedNameTagMaterial.DisableKeyword("UNDERLAY_ON");
            _sharedNameTagMaterial.SetColor("_FaceColor", Color.white);
            _sharedNameTagMaterial.SetColor("_OutlineColor", nameOutlineColor);
            _sharedNameTagMaterial.SetFloat("_OutlineWidth", nameOutlineWidth);
            _sharedNameTagMaterial.SetFloat("_FaceDilate", nameFaceDilate);
            nameTag.fontSharedMaterial = _sharedNameTagMaterial;
        }
    }

    public void SetOwnedRuntimeTexture(Texture2D tex)
    {
        if (_ownedRuntimeTexture != null && _ownedRuntimeTexture != tex)
        {
            Destroy(_ownedRuntimeTexture);
        }
        _ownedRuntimeTexture = tex;
        if (rend != null)
        {
            rend.material.mainTexture = tex;
        }
    }

    void OnDestroy()
    {
        if (_ownedRuntimeTexture != null)
        {
            Destroy(_ownedRuntimeTexture);
            _ownedRuntimeTexture = null;
        }
    }

    void OnDisable()
    {
        randomBehaviorCoroutine = null;
        isPerformingBehavior = false;
        isCurrentBehaviorFromWebSocket = false;
        isTransitioningToWebSocketAction = false;
        queuedWebSocketEmote = "";
        activeBehaviorName = "";
        activeBehaviorCoroutine = null;
        StopHideCoroutine();
        StopSleepZzz();
        CleanupBehaviorState();
    }

    public void MarkActiveFromWebSocket()
    {
        lastWebSocketCommandTime = Time.time;
        crowdState = AvatarCrowdState.Active;
        idleOutsideGroupIndex = -1;
        isReturningForSwap = false;

        StopHideCoroutine();
        EnsureOutOfHideSpot();
    }

    public void EnterIdleOutside(int groupIndex, Vector3? walkOutTarget = null)
    {
        bool wasInHouse = isHiddenInCrowd || IsInsideSkiHouseZone(GetSkiHouseEntrancePoint());
        crowdState = AvatarCrowdState.IdleOutside;
        idleOutsideGroupIndex = groupIndex;
        isReturningForSwap = false;

        StopHideCoroutine();
        EnsureOutOfHideSpot();

        if (!isPerformingBehavior && wasInHouse)
        {
            hideInCrowdCoroutine = StartCoroutine(WalkOutOfHouseToTargetRoutine(walkOutTarget));
            return;
        }

        if (walkOutTarget.HasValue && !isPerformingBehavior &&
            agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.speed = defaultAgentSpeed;
            agent.isStopped = false;
            agent.SetDestination(walkOutTarget.Value);
            PlayAnimation("Walk");
        }
    }

    public void BeginReturnToHouseForSwap(int swapGroupIndex, Vector3 exactHidePoint)
    {
        if (isReturningForSwap && idleOutsideGroupIndex == swapGroupIndex && hideInCrowdCoroutine != null)
            return;

        // Do not interrupt an in-progress action (e.g., skiing down the slope or opening a gift);
        // mark returning so no new random action starts, and wait until the current action finishes.
        isReturningForSwap = true;

        // Still considered idleOutside while finishing any current action and walking to the house;
        // transitions to IdleCrowd only once it arrives and switches out.
        crowdState = AvatarCrowdState.IdleOutside;
        idleOutsideGroupIndex = swapGroupIndex;

        StopHideCoroutine();
        hideInCrowdCoroutine = StartCoroutine(ReturnToHouseAndSwapRoutine(swapGroupIndex, exactHidePoint));
    }

    public void EnterIdleCrowd(Vector3 exactHidePoint, bool snapImmediately = false)
    {
        isReturningForSwap = false;
        crowdState = AvatarCrowdState.IdleCrowd;
        idleOutsideGroupIndex = -1;
        StopHideCoroutine();

        if (snapImmediately)
        {
            if (activeBehaviorCoroutine != null)
            {
                StopCoroutine(activeBehaviorCoroutine);
                activeBehaviorCoroutine = null;
            }

            CleanupBehaviorState();
            isPerformingBehavior = false;
            ParkAtExactHidePoint(exactHidePoint);
        }
        else
        {
            // Do not interrupt any currently playing action; MoveToIdleCrowdSpotRoutine waits
            // until the action finishes before walking back to the ski rental house.
            hideInCrowdCoroutine = StartCoroutine(MoveToIdleCrowdSpotRoutine(exactHidePoint));
        }
    }

    private void StopHideCoroutine()
    {
        if (hideInCrowdCoroutine != null)
        {
            StopCoroutine(hideInCrowdCoroutine);
            hideInCrowdCoroutine = null;
        }
    }

    private void SetNameTagVisible(bool visible)
    {
        if (nameTag != null)
        {
            nameTag.gameObject.SetActive(visible);
        }
    }

    private void SetHiddenInHousePerformanceMode(bool hidden)
    {
        if (rend != null)
        {
            rend.enabled = !hidden;
        }
        if (avatar3D != null)
        {
            avatar3D.enabled = !hidden;
        }
    }

    private void EnsureOutOfHideSpot()
    {
        StopSleepZzz();
        SetNameTagVisible(true);
        SetHiddenInHousePerformanceMode(false);

        if (!isHiddenInCrowd)
            return;

        isHiddenInCrowd = false;
        if (agent != null)
        {
            agent.enabled = true;
            if (!agent.isOnNavMesh && NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 8f, NavMesh.AllAreas))
            {
                agent.Warp(hit.position);
            }
            agent.speed = defaultAgentSpeed;
            if (agent.isOnNavMesh)
            {
                agent.isStopped = false;
            }
        }
    }

    private void ParkAtExactHidePoint(Vector3 exactHidePoint)
    {
        isHiddenInCrowd = true;
        if (agent != null)
        {
            if (agent.enabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.ResetPath();
            }
            agent.enabled = false;
        }

        transform.position = new Vector3(exactHidePoint.x, originalY, exactHidePoint.z);
        transform.localRotation = baseRotation;
        SetNameTagVisible(false);
        StopSleepZzz();
        if (avatar3D != null)
        {
            avatar3D.SetState(Avatar3DAnimState.Sleep, forceFaceCamera: true);
        }
        else
        {
            PlayAnimation("Idle");
        }
        // Disable skinning/rendering and bone animation while completely hidden behind the house mask.
        SetHiddenInHousePerformanceMode(true);
    }

    private void StartSleepZzz()
    {
        StopSleepZzz();
        if (enabled && gameObject.activeInHierarchy)
        {
            sleepZzzCoroutine = StartCoroutine(SleepZzzRoutine());
        }
    }

    private void StopSleepZzz()
    {
        if (sleepZzzCoroutine != null)
        {
            StopCoroutine(sleepZzzCoroutine);
            sleepZzzCoroutine = null;
        }

        for (int i = 0; i < activeSleepZzz.Count; i++)
        {
            if (activeSleepZzz[i] != null)
            {
                Destroy(activeSleepZzz[i]);
            }
        }
        activeSleepZzz.Clear();
    }

    private IEnumerator SleepZzzRoutine()
    {
        yield return new WaitForSeconds(Random.Range(0.15f, 0.7f));

        while (enabled && gameObject.activeInHierarchy && isHiddenInCrowd && crowdState == AvatarCrowdState.IdleCrowd)
        {
            GetBillboardPropBasis(out Vector3 planeNormal, out Vector3 avatarUp, out Vector3 avatarRight);

            Vector3 spawnPos = (headTopBone != null ? headTopBone.position : transform.position + Vector3.up * 1.1f)
                + avatarUp * 0.08f
                + avatarRight * Random.Range(-0.08f, 0.14f)
                + planeNormal * 0.09f;

            StartCoroutine(AvatarPropsHelper.FloatSleepZRoutine(
                spawnPos,
                planeNormal,
                avatarUp,
                avatarRight,
                0.95f,
                go =>
                {
                    if (go != null) activeSleepZzz.Add(go);
                },
                go =>
                {
                    if (go != null) activeSleepZzz.Remove(go);
                }));

            yield return new WaitForSeconds(Random.Range(0.65f, 0.95f));
        }

        sleepZzzCoroutine = null;
    }

    private Vector3 GetSkiHouseEntrancePoint()
    {
        GameManager gm = GameManager.Instance;
        return gm != null
            ? gm.GetSkiHouseEntranceWorldPoint(originalY)
            : GetAreaWaypoint(0.115f, 0.38f, new Vector3(-22.7f, originalY, 4.6f));
    }

    private bool IsInsideSkiHouseZone(Vector3 houseEntrance)
    {
        return transform.position.z > houseEntrance.z + 0.5f &&
               Mathf.Abs(transform.position.x - houseEntrance.x) <= 4.5f;
    }

    private IEnumerator WalkIntoHouseViaEntranceRoutine(
        Vector3 exactHousePoint,
        float arrivalDistance,
        float maxTimeout,
        Func<bool> shouldContinue = null)
    {
        Vector3 houseEntrance = GetSkiHouseEntrancePoint();

        // Walk along the snow ground to the base/doorway of the building first so avatars
        // never cut diagonally across the sky/mountains toward the upper house spot.
        if (!IsInsideSkiHouseZone(houseEntrance) && !HasReachedFlatPoint(houseEntrance, 0.9f))
        {
            IEnumerator walkToBase = WalkToExactPointRoutine(houseEntrance, 0.75f, maxTimeout, defaultAgentSpeed, shouldContinue);
            while (walkToBase.MoveNext())
            {
                yield return walkToBase.Current;
            }

            if (shouldContinue != null && !shouldContinue())
                yield break;
        }

        IEnumerator walkInside = WalkToExactPointRoutine(exactHousePoint, arrivalDistance, Mathf.Min(25f, maxTimeout), defaultAgentSpeed, shouldContinue);
        while (walkInside.MoveNext())
        {
            yield return walkInside.Current;
        }
    }

    private IEnumerator WalkOutOfHouseToTargetRoutine(Vector3? walkOutTarget)
    {
        Vector3 houseEntrance = GetSkiHouseEntrancePoint();
        Func<bool> shouldContinue = () => crowdState == AvatarCrowdState.IdleOutside && !isPerformingBehavior && !isReturningForSwap;

        if (IsInsideSkiHouseZone(houseEntrance))
        {
            yield return StartCoroutine(WalkToExactPointRoutine(houseEntrance, 0.75f, 15f, defaultAgentSpeed, shouldContinue));
        }

        if (shouldContinue() && walkOutTarget.HasValue &&
            agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.speed = defaultAgentSpeed;
            agent.isStopped = false;
            agent.SetDestination(walkOutTarget.Value);
            PlayAnimation("Walk");
        }

        hideInCrowdCoroutine = null;
    }

    private IEnumerator ExitHouseThenRunRoutine(IEnumerator nextRoutine)
    {
        Vector3 houseEntrance = GetSkiHouseEntrancePoint();
        IEnumerator walkOut = WalkToExactPointRoutine(houseEntrance, 0.75f, 15f, defaultAgentSpeed);
        while (walkOut.MoveNext())
        {
            yield return walkOut.Current;
        }

        if (nextRoutine != null)
        {
            yield return StartCoroutine(nextRoutine);
        }
    }

    private IEnumerator WaitAndWalkToHouseRoutine(Vector3 exactHidePoint, Func<bool> shouldContinue)
    {
        while (shouldContinue() && enabled && gameObject.activeInHierarchy && IsPerformingBehavior)
        {
            yield return new WaitForSeconds(0.15f);
        }

        if (!shouldContinue())
            yield break;

        EnsureOutOfHideSpot();
        yield return StartCoroutine(WalkIntoHouseViaEntranceRoutine(exactHidePoint, 0.70f, 45f, shouldContinue));
    }

    private IEnumerator ReturnToHouseAndSwapRoutine(int swapGroupIndex, Vector3 exactHidePoint)
    {
        yield return StartCoroutine(WaitAndWalkToHouseRoutine(exactHidePoint, () => isReturningForSwap));

        hideInCrowdCoroutine = null;

        if (!isReturningForSwap)
            yield break;

        isReturningForSwap = false;

        if (GameManager.Instance != null)
        {
            GameManager.Instance.CompleteIdleSwapAtHouse(this, swapGroupIndex, exactHidePoint);
        }
        else
        {
            EnterIdleCrowd(exactHidePoint, snapImmediately: true);
        }
    }

    private IEnumerator MoveToIdleCrowdSpotRoutine(Vector3 exactHidePoint)
    {
        yield return StartCoroutine(WaitAndWalkToHouseRoutine(exactHidePoint, () => crowdState == AvatarCrowdState.IdleCrowd));

        hideInCrowdCoroutine = null;

        if (crowdState == AvatarCrowdState.IdleCrowd && !isSkiingActive)
        {
            if (GameManager.Instance != null)
            {
                GameManager.Instance.CompleteIdleDespawnAtHouse(this);
            }
            else
            {
                ParkAtExactHidePoint(exactHidePoint);
            }
        }
    }

    private void StartRandomBehaviorLoop()
    {
        if (randomBehaviorCoroutine != null)
        {
            StopCoroutine(randomBehaviorCoroutine);
        }

        randomBehaviorCoroutine = StartCoroutine(RandomBehaviorRoutine());
    }

    private IEnumerator RandomBehaviorRoutine()
    {
        // Wait one frame for GameManager and NavMeshAgent initialization.
        yield return null;

        bool isFirstTrigger = true;

        while (enabled && gameObject.activeInHierarchy)
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || !gm.ENABLE_RANDOM_BEHAVIOR || crowdState != AvatarCrowdState.IdleOutside || isReturningForSwap)
            {
                isFirstTrigger = true;
                yield return new WaitForSeconds(0.5f);
                continue;
            }

            // Wait until any active behavior finishes before starting the next cooldown.
            while (enabled && gameObject.activeInHierarchy &&
                   (isPerformingBehavior || isReturningForSwap || crowdState != AvatarCrowdState.IdleOutside))
            {
                yield return null;
            }

            float minInterval = Mathf.Max(0.5f, gm.randomBehaviorMinInterval);
            float maxInterval = Mathf.Max(minInterval, gm.randomBehaviorMaxInterval);
            float delay = isFirstTrigger
                ? Random.Range(Mathf.Min(1f, minInterval), maxInterval)
                : Random.Range(minInterval, maxInterval);
            isFirstTrigger = false;

            float elapsed = 0f;
            while (enabled && gameObject.activeInHierarchy && elapsed < delay)
            {
                gm = GameManager.Instance;
                if (gm == null || !gm.ENABLE_RANDOM_BEHAVIOR || isReturningForSwap || crowdState != AvatarCrowdState.IdleOutside)
                    break;

                if (isPerformingBehavior)
                {
                    elapsed = -1f;
                    break;
                }

                elapsed += Time.deltaTime;
                yield return null;
            }

            gm = GameManager.Instance;
            if (elapsed < 0f || gm == null || !gm.ENABLE_RANDOM_BEHAVIOR || isReturningForSwap || crowdState != AvatarCrowdState.IdleOutside)
                continue;

            if (isPerformingBehavior)
                continue;

            if (agent != null && (!agent.enabled || !agent.isOnNavMesh))
                continue;

            string randomEmote = RandomBehaviors[Random.Range(0, RandomBehaviors.Length)];
            PlayEmote(randomEmote, fromWebSocket: false);
        }
    }

    public void StartWandering()
    {
        if (wanderCoroutine != null)
        {
            StopCoroutine(wanderCoroutine);
        }

        wanderCoroutine = StartCoroutine(WanderRoutine());
    }

    public void PlayEmote(string emote, bool fromWebSocket = false)
    {
        if (string.IsNullOrWhiteSpace(emote))
            return;

        string normalized = NormalizeEmoteKey(emote);
        if (string.IsNullOrEmpty(normalized))
            return;

        if (!fromWebSocket)
        {
            // Autonomous actions never interrupt anything already running or queued.
            if (IsPerformingBehavior)
                return;

            StartNormalizedBehavior(normalized, fromWebSocket: false);
            return;
        }

        // Manual WebSocket actions remain strictly uncancellable until finished.
        if (IsPerformingManualAction)
            return;

        // If idle/wandering, start the manual WebSocket action right away.
        if (!IsPerformingBehavior)
        {
            StartNormalizedBehavior(normalized, fromWebSocket: true);
            return;
        }

        // Currently running an autonomous (random) behavior -> gracefully cancel, return to ground/neutral,
        // and then path into the requested manual WebSocket action.
        if (isSkiingActive)
        {
            if (inCableCarCabin)
            {
                // Wait for cable car drop-off at the top, then walk down the mountain without skis before starting the action.
                isTransitioningToWebSocketAction = true;
                queuedWebSocketEmote = normalized;
                return;
            }

            if (skiLiftBoarded)
            {
                // Already on the mountain slope: remove skis immediately, walk down to the ground, return to neutral, then start action.
                StopActiveBehaviorCoroutineOnly();
                UnequipSkiGear();
                isSkiingActive = false;
                skiLiftBoarded = false;
                inCableCarCabin = false;
                transform.localRotation = baseRotation;

                isTransitioningToWebSocketAction = true;
                queuedWebSocketEmote = normalized;
                isPerformingBehavior = true;
                activeBehaviorCoroutine = StartCoroutine(RunExclusiveBehavior(WalkDownMountainThenStartWebSocketRoutine(normalized)));
                return;
            }

            // Walking to or waiting inside the ski rental house: leave ski queue, exit the house onto the ground, return to neutral, then start action.
            StopActiveBehaviorCoroutineOnly();
            CleanupBehaviorState();
            isTransitioningToWebSocketAction = true;
            queuedWebSocketEmote = normalized;
            isPerformingBehavior = true;
            activeBehaviorCoroutine = StartCoroutine(RunExclusiveBehavior(ExitSkiHouseThenStartWebSocketRoutine(normalized)));
            return;
        }

        // Autonomous gift / skating / snowball: cancel cleanly, return to neutral first, then move to the manual WebSocket action.
        StopActiveBehaviorCoroutineOnly();
        CleanupBehaviorState();
        isTransitioningToWebSocketAction = true;
        queuedWebSocketEmote = normalized;
        isPerformingBehavior = true;
        activeBehaviorCoroutine = StartCoroutine(RunExclusiveBehavior(ReturnToNeutralThenStartWebSocketRoutine(normalized)));
    }

    private void StopActiveBehaviorCoroutineOnly()
    {
        if (activeBehaviorCoroutine != null)
        {
            StopCoroutine(activeBehaviorCoroutine);
            activeBehaviorCoroutine = null;
        }
        isPerformingBehavior = false;
    }

    private void StartNormalizedBehavior(string normalized, bool fromWebSocket)
    {
        isCurrentBehaviorFromWebSocket = fromWebSocket;
        activeBehaviorName = normalized;

        if (normalized == "ski")
        {
            if (!isSkiingActive)
            {
                StartExclusiveBehavior(SkiSlopeRoutine());
            }
            return;
        }

        IEnumerator nextRoutine = CreateRoutineForNormalizedEmote(normalized);
        if (nextRoutine == null)
            return;

        if (IsInsideSkiHouseZone(GetSkiHouseEntrancePoint()))
        {
            StartExclusiveBehavior(ExitHouseThenRunRoutine(nextRoutine));
        }
        else
        {
            StartExclusiveBehavior(nextRoutine);
        }
    }

    private IEnumerator CreateRoutineForNormalizedEmote(string normalized)
    {
        switch (normalized)
        {
            case "dance": return DanceRoutine();
            case "snowball": return ThrowSnowballRoutine();
            case "ski": return SkiSlopeRoutine();
            case "open_gift": return OpenGiftRoutine();
            default: return null;
        }
    }

    private IEnumerator ReturnToNeutralThenStartWebSocketRoutine(string nextNormalizedEmote)
    {
        yield return StartCoroutine(SettleInNeutralOnGroundRoutine());
        yield return StartCoroutine(ExecuteQueuedManualEmoteRoutine(nextNormalizedEmote));
    }

    private IEnumerator ExitSkiHouseThenStartWebSocketRoutine(string nextNormalizedEmote)
    {
        GameManager gm = GameManager.Instance;
        Vector3 houseGatherSpot = gm != null
            ? gm.GetSkiHouseGatherWorldPoint(originalY)
            : GetAreaWaypoint(0.115f, 0.565f, new Vector3(-14.8f, originalY, 8.3f));
        Vector3 houseEntranceSpot = GetSkiHouseEntrancePoint();

        // If inside or walking up into the ski rental house, walk cleanly straight down to the building base first.
        if (IsInsideSkiHouseZone(houseEntranceSpot) || HasReachedFlatPoint(houseGatherSpot, 1.8f))
        {
            IEnumerator walkOut = WalkToExactPointRoutine(houseEntranceSpot, 0.75f, 15f, defaultAgentSpeed);
            while (walkOut.MoveNext())
            {
                yield return walkOut.Current;
            }
        }

        yield return StartCoroutine(SettleInNeutralOnGroundRoutine());
        yield return StartCoroutine(ExecuteQueuedManualEmoteRoutine(nextNormalizedEmote));
    }

    private IEnumerator WalkDownMountainThenStartWebSocketRoutine(string nextNormalizedEmote)
    {
        Vector3 slopeEndSpot = GetAreaWaypoint(skiSlopeEndViewport.x, skiSlopeEndViewport.y, new Vector3(-12.5f, originalY, 4.4f));
        yield return StartCoroutine(WalkDownMountainToGroundRoutine(slopeEndSpot));
        yield return StartCoroutine(SettleInNeutralOnGroundRoutine());
        yield return StartCoroutine(ExecuteQueuedManualEmoteRoutine(nextNormalizedEmote));
    }

    /// <summary>
    /// Samples a smooth cubic Bezier arc along the painted mountain ski slope from the top drop point
    /// (0.714, 0.480) down to the snow ground at slopeEndSpot (0.375, 0.275 -> feet at vy ~0.242).
    /// </summary>
    private Vector3[] BuildSkiSlopeArcPoints(Vector3 startPos, Vector3 slopeEndSpot, bool onlyBelowStartY)
    {
        Vector2 p0 = new Vector2(0.714f, 0.480f);
        Vector2 p1 = new Vector2(0.605f, 0.415f);
        Vector2 p2 = new Vector2(0.485f, 0.262f);
        Vector2 p3 = new Vector2(0.375f, 0.242f);

        const int steps = 12;
        float startZ = Mathf.Max(startPos.z, slopeEndSpot.z + 1.5f);
        var pts = new System.Collections.Generic.List<Vector3>(steps + 2) { startPos };

        for (int i = 1; i < steps; i++)
        {
            float t = i / (float)steps;
            float u = 1f - t;
            Vector2 vp = (u * u * u) * p0
                       + (3f * u * u * t) * p1
                       + (3f * u * t * t) * p2
                       + (t * t * t) * p3;

            float worldZ = Mathf.Lerp(startZ, slopeEndSpot.z, t);
            Vector3 fallback = Vector3.Lerp(startPos, slopeEndSpot, t);
            Vector3 wp = GetDepthWaypoint(vp.x, vp.y, worldZ, fallback);

            // Ensure smooth monotonic descent onto the snow floor height
            if (wp.y < slopeEndSpot.y)
            {
                wp.y = slopeEndSpot.y;
            }

            if (!onlyBelowStartY || wp.y < startPos.y - 0.15f)
            {
                pts.Add(wp);
            }
        }

        pts.Add(new Vector3(slopeEndSpot.x, slopeEndSpot.y, slopeEndSpot.z));
        return pts.ToArray();
    }

    /// <summary>
    /// Walks down the mountain from the current elevated position to the snow ground without ski gear or carving.
    /// </summary>
    private IEnumerator WalkDownMountainToGroundRoutine(Vector3 slopeEndSpot)
    {
        UnequipSkiGear();
        if (agent != null && agent.enabled)
        {
            agent.enabled = false;
        }

        transform.localRotation = baseRotation;
        PlayAnimation("Walk");

        // Follow the remaining smooth downhill Bezier arc below the avatar's current height down to slopeEndSpot.
        Vector3[] walkPoints = BuildSkiSlopeArcPoints(transform.position, slopeEndSpot, onlyBelowStartY: true);

        float pathLength = 0f;
        for (int i = 1; i < walkPoints.Length; i++)
        {
            pathLength += Vector3.Distance(walkPoints[i - 1], walkPoints[i]);
        }

        float walkSpeed = Mathf.Max(2.2f, defaultAgentSpeed * 1.4f);
        float walkDuration = Mathf.Clamp(pathLength / walkSpeed, 0.8f, 5.5f);

        // Zero carve amplitude and zero ski lean so the avatar walks upright down to the ground.
        IEnumerator walkDown = FollowPolylineRoutine(walkPoints, walkDuration, 0f, 0f);
        while (walkDown.MoveNext())
        {
            yield return walkDown.Current;
        }

        Vector3 groundedPos = new Vector3(slopeEndSpot.x, originalY, slopeEndSpot.z);
        transform.position = groundedPos;
        transform.localRotation = baseRotation;

        if (agent != null)
        {
            agent.enabled = true;
            if (NavMesh.SamplePosition(groundedPos, out NavMeshHit hit, 10f, NavMesh.AllAreas))
            {
                agent.Warp(hit.position);
            }
            else if (agent.isOnNavMesh)
            {
                agent.Warp(groundedPos);
            }
            agent.speed = defaultAgentSpeed;
        }
    }

    private IEnumerator SettleInNeutralOnGroundRoutine()
    {
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.ResetPath();
        }
        transform.localRotation = baseRotation;
        ResetJumpHeight();
        PlayAnimation("Idle");
        yield return new WaitForSeconds(0.25f);
    }

    private IEnumerator ExecuteQueuedManualEmoteRoutine(string nextNormalizedEmote)
    {
        isTransitioningToWebSocketAction = false;
        queuedWebSocketEmote = "";
        isCurrentBehaviorFromWebSocket = true;
        activeBehaviorName = nextNormalizedEmote;

        IEnumerator nextRoutine = CreateRoutineForNormalizedEmote(nextNormalizedEmote);
        if (nextRoutine != null)
        {
            yield return StartCoroutine(nextRoutine);
        }
    }

    private static string NormalizeEmoteKey(string emote)
    {
        string normalized = emote.Trim().ToLowerInvariant().Replace(' ', '_').Replace('-', '_');
        switch (normalized)
        {
            case "dance":
            case "campfire_dance":
            case "campfiredance":
            case "campfire":
            case "jump":
            case "bounce":
            case "figure_skating":
            case "figureskating":
            case "skating":
                return "dance";

            case "snowball":
            case "throw_snowball":
            case "throwsnowball":
                return "snowball";

            case "ski":
            case "ski_slope":
            case "skislope":
            case "go_skiing":
            case "goskiing":
            case "skiing":
                return "ski";

            case "open_gift":
            case "opengift":
            case "gift":
            case "open_a_present":
            case "openapresent":
            case "open_present":
            case "present":
                return "open_gift";

            default:
                return "";
        }
    }

    public void InterruptActiveBehavior()
    {
        if (activeBehaviorCoroutine != null)
        {
            StopCoroutine(activeBehaviorCoroutine);
            activeBehaviorCoroutine = null;
        }
        CleanupBehaviorState();
        isPerformingBehavior = false;
        isCurrentBehaviorFromWebSocket = false;
        activeBehaviorName = "";
    }

    public void TriggerDance()
    {
        if (IsPerformingBehavior)
            return;

        isCurrentBehaviorFromWebSocket = false;
        activeBehaviorName = "dance";
        StartExclusiveBehavior(DanceRoutine());
    }

    private void StartExclusiveBehavior(IEnumerator routine)
    {
        // Prevent actions from stacking; ignore any trigger until the active behavior completes.
        if (IsPerformingBehavior)
            return;

        isPerformingBehavior = true;
        activeBehaviorCoroutine = StartCoroutine(RunExclusiveBehavior(routine));
    }

    private IEnumerator RunExclusiveBehavior(IEnumerator routine)
    {
        yield return StartCoroutine(routine);
        CleanupBehaviorState();
        isPerformingBehavior = false;
        isCurrentBehaviorFromWebSocket = false;
        isTransitioningToWebSocketAction = false;
        queuedWebSocketEmote = "";
        activeBehaviorName = "";
        activeBehaviorCoroutine = null;
    }

    private void CleanupBehaviorState()
    {
        isDancing = false;
        isSkiingActive = false;
        skiLiftBoarded = false;
        inCableCarCabin = false;
        skiLiftLaunchDelay = 0f;
        danceBlendWeight = 0f;
        ResetDanceJoints();

        if (GameManager.Instance != null)
        {
            GameManager.Instance.LeaveSkiQueue(this);
        }

        if (activeSnowball != null)
        {
            Destroy(activeSnowball);
            activeSnowball = null;
        }

        if (activeGiftBox != null)
        {
            Destroy(activeGiftBox);
            activeGiftBox = null;
        }

        UnequipSkiGear();
        CleanupMusicNotes();
        SetNameTagVisible(true);

        if (avatar3D != null)
        {
            avatar3D.SetState(Avatar3DAnimState.Idle, forceFaceCamera: false);
        }

        transform.localRotation = baseRotation;
        if (agent != null)
        {
            if (!agent.enabled)
            {
                agent.enabled = true;
            }
            if (!agent.isOnNavMesh)
            {
                if (NavMesh.SamplePosition(new Vector3(transform.position.x, originalY, transform.position.z), out NavMeshHit navHit, 25f, NavMesh.AllAreas))
                {
                    agent.Warp(navHit.position);
                }
                else if (GameManager.Instance != null && GameManager.Instance.TryGetRandomWalkablePoint(originalY, out Vector3 fallbackWalkPos))
                {
                    agent.Warp(fallbackWalkPos);
                }
            }
            agent.speed = defaultAgentSpeed;
            if (agent.isOnNavMesh)
            {
                agent.isStopped = false;
            }
        }
        ResetJumpHeight();
    }

    void LateUpdate()
    {
        // 3D avatars use Avatar3DAnimator for calibrated 3D joint motion instead of flat 2D plane rotation.
        if (avatar3D != null)
            return;

        if (!isDancing && danceBlendWeight <= 0.001f)
            return;

        float targetWeight = isDancing ? 1f : 0f;
        danceBlendWeight = Mathf.MoveTowards(danceBlendWeight, targetWeight, Time.deltaTime * 4f);

        if (danceBlendWeight <= 0.001f)
            return;

        // Rotate strictly around the 2D avatar plane normal so limbs stay flat on the 2D plane.
        Vector3 planeNormal = animator != null ? animator.transform.right : transform.forward;

        float safeSmoothTime = Mathf.Max(0.05f, jointSmoothTime);
        float safeMaxSpeed = Mathf.Max(5f, jointMaxDegreesPerSecond);

        for (int i = 0; i < danceJoints.Count; i++)
        {
            DanceJoint joint = danceJoints[i];
            if (joint.bone == null)
                continue;

            if (isDancing && Time.time >= joint.nextRetargetTime)
            {
                joint.targetAngle = Random.Range(-joint.maxAngle, joint.maxAngle);
                joint.nextRetargetTime = Time.time + Random.Range(jointRetargetMinInterval, jointRetargetMaxInterval);
            }
            else if (!isDancing)
            {
                joint.targetAngle = 0f;
            }

            joint.currentAngle = Mathf.SmoothDamp(
                joint.currentAngle,
                joint.targetAngle,
                ref joint.velocity,
                safeSmoothTime,
                safeMaxSpeed);
            float weightedAngle = joint.currentAngle * danceBlendWeight;

            joint.bone.rotation = Quaternion.AngleAxis(weightedAngle, planeNormal) * joint.bone.rotation;
        }
    }

    private void CacheDanceJoints()
    {
        danceJoints.Clear();
        Transform rigRoot = (rig3D != null && rig3D.modelRoot != null)
            ? rig3D.modelRoot
            : (animator != null ? animator.transform : transform);
        Transform[] bones = rigRoot.GetComponentsInChildren<Transform>(false);

        for (int i = 0; i < bones.Length; i++)
        {
            Transform bone = bones[i];
            switch (bone.name)
            {
                case "mixamorig:Head":
                    headBone = bone;
                    break;
                case "mixamorig:HeadTop_End":
                    headTopBone = bone;
                    break;
                case "mixamorig:LeftHand":
                    leftHandBone = bone;
                    break;
                case "mixamorig:RightHand":
                    rightHandBone = bone;
                    break;
                case "mixamorig:Hips":
                    hipsBone = bone;
                    break;
            }

            if (TryGetDanceJointLimit(bone.name, out float maxAngle))
            {
                danceJoints.Add(new DanceJoint
                {
                    bone = bone,
                    maxAngle = maxAngle,
                    currentAngle = 0f,
                    targetAngle = 0f,
                    nextRetargetTime = 0f
                });
            }
        }
    }

    private static bool TryGetDanceJointLimit(string boneName, out float maxAngle)
    {
        switch (boneName)
        {
            case "mixamorig:LeftShoulder":
            case "mixamorig:RightShoulder":
                maxAngle = 14f;
                return true;
            case "mixamorig:LeftArm":
            case "mixamorig:RightArm":
                maxAngle = 38f;
                return true;
            case "mixamorig:LeftForeArm":
            case "mixamorig:RightForeArm":
                maxAngle = 40f;
                return true;
            case "mixamorig:LeftUpLeg":
            case "mixamorig:RightUpLeg":
                maxAngle = 22f;
                return true;
            case "mixamorig:LeftLeg":
            case "mixamorig:RightLeg":
                maxAngle = 26f;
                return true;
            default:
                maxAngle = 0f;
                return false;
        }
    }

    private void ResetDanceJoints()
    {
        for (int i = 0; i < danceJoints.Count; i++)
        {
            danceJoints[i].currentAngle = 0f;
            danceJoints[i].targetAngle = 0f;
            danceJoints[i].velocity = 0f;
            danceJoints[i].nextRetargetTime = 0f;
        }
    }

    private IEnumerator DanceRoutine()
    {
        if (danceJoints.Count == 0)
        {
            CacheDanceJoints();
        }

        ResetDanceJoints();

        float orbitAngle = Random.Range(0f, Mathf.PI * 2f);
        float orbitDirection = Random.value > 0.5f ? 1f : -1f;
        Vector3 entryPoint = GetRinkOrbitPoint(orbitAngle);

        // Ensure the avatar walks into the skating rink BEFORE starting any dance joints or music notes.
        if (!IsWithinSkatingRink())
        {
            IEnumerator walkToRink = WalkToExactPointRoutine(entryPoint, 1.0f, 45f, defaultAgentSpeed);
            while (walkToRink.MoveNext())
            {
                yield return walkToRink.Current;
            }

            if (!IsWithinSkatingRink() && !HasReachedFlatPoint(entryPoint, 1.25f))
            {
                yield break;
            }
        }

        isDancing = true;

        float totalDuration = Mathf.Max(1.5f, danceDuration);
        float skateSpeed = Mathf.Max(0.8f, defaultAgentSpeed * danceMoveSpeedMultiplier);
        float angularRate = (Mathf.PI * 2f) / 4.5f; // Full rink loop roughly every 4.5s
        float elapsed = 0f;

        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.speed = skateSpeed;
            agent.isStopped = false;
            if (avatar3D != null)
                avatar3D.SetState(Avatar3DAnimState.Dance, forceFaceCamera: false);
            else
                PlayAnimation("Walk");
        }

        float nextNoteTime = 0.25f;
        int noteColorIndex = Random.Range(0, 4);

        while (elapsed < totalDuration)
        {
            orbitAngle += orbitDirection * angularRate * Time.deltaTime;

            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                // Aim slightly ahead along the oval perimeter so the avatar glides smoothly around the rink.
                Vector3 nextTrackPoint = GetRinkOrbitPoint(orbitAngle + orbitDirection * 0.45f);
                agent.isStopped = false;
                agent.SetDestination(nextTrackPoint);
                if (avatar3D != null)
                    avatar3D.SetState(Avatar3DAnimState.Dance, forceFaceCamera: false);
                else
                    PlayAnimation("Walk");
            }

            if (isDancing && elapsed >= nextNoteTime)
            {
                EmitDanceMusicNote(noteColorIndex++);
                nextNoteTime = elapsed + Random.Range(0.45f, 0.75f);
            }

            // Fade joints smoothly back to neutral in the final 0.35s.
            if (totalDuration - elapsed <= 0.35f)
            {
                isDancing = false;
            }

            elapsed += Time.deltaTime;
            yield return null;
        }

        isDancing = false;
        danceBlendWeight = 0f;
        ResetDanceJoints();
        PlayAnimation("Idle");
    }

    private void EmitDanceMusicNote(int colorIndex)
    {
        GetBillboardPropBasis(out Vector3 planeNormal, out Vector3 avatarUp, out Vector3 avatarRight);

        Vector3 spawnPos = (headTopBone != null ? headTopBone.position : transform.position + Vector3.up * 1.15f)
            + avatarUp * 0.12f
            + avatarRight * Random.Range(-0.22f, 0.22f)
            + planeNormal * 0.08f;

        bool doubleNote = Random.value > 0.45f;
        StartCoroutine(AvatarPropsHelper.FloatMusicNoteRoutine(
            spawnPos,
            planeNormal,
            avatarUp,
            avatarRight,
            doubleNote,
            colorIndex,
            1.1f,
            go =>
            {
                if (go != null) activeMusicNotes.Add(go);
            },
            go =>
            {
                if (go != null) activeMusicNotes.Remove(go);
            }));
    }

    private void CleanupMusicNotes()
    {
        for (int i = 0; i < activeMusicNotes.Count; i++)
        {
            if (activeMusicNotes[i] != null)
            {
                Destroy(activeMusicNotes[i]);
            }
        }
        activeMusicNotes.Clear();
    }

    private Vector3 GetRinkOrbitPoint(float angleRadians)
    {
        float minX = Mathf.Min(danceCenterViewportMin.x, danceCenterViewportMax.x);
        float maxX = Mathf.Max(danceCenterViewportMin.x, danceCenterViewportMax.x);
        float minY = Mathf.Min(danceCenterViewportMin.y, danceCenterViewportMax.y);
        float maxY = Mathf.Max(danceCenterViewportMin.y, danceCenterViewportMax.y);

        float centerX = (minX + maxX) * 0.5f;
        float centerY = (minY + maxY) * 0.5f;
        float halfW = (maxX - minX) * 0.5f * 0.72f;
        float halfH = (maxY - minY) * 0.5f * 0.72f;

        float vx = centerX + Mathf.Cos(angleRadians) * halfW;
        float vy = centerY + Mathf.Sin(angleRadians) * halfH;

        if (GameManager.Instance != null &&
            GameManager.Instance.TryGetAreaPoint(vx, vy, originalY, out Vector3 rinkPoint))
        {
            return rinkPoint;
        }

        Vector3 fallbackCenter = Vector3.zero;
        if (GameManager.Instance != null && GameManager.Instance.confettiSpawnPos != null)
        {
            fallbackCenter = GameManager.Instance.confettiSpawnPos.position;
        }

        if (TryGetRandomNavMeshPosition(fallbackCenter, 3.5f, out Vector3 navPoint))
        {
            return navPoint;
        }

        return transform.position;
    }

    private bool IsWithinSkatingRink()
    {
        Camera cam = Camera.main;
        if (cam == null)
            return false;

        Vector3 vp = cam.WorldToViewportPoint(transform.position);
        if (vp.z <= 0f)
            return false;

        float minX = Mathf.Min(danceCenterViewportMin.x, danceCenterViewportMax.x);
        float maxX = Mathf.Max(danceCenterViewportMin.x, danceCenterViewportMax.x);
        float minY = Mathf.Min(danceCenterViewportMin.y, danceCenterViewportMax.y);
        float maxY = Mathf.Max(danceCenterViewportMin.y, danceCenterViewportMax.y);

        return vp.x >= minX && vp.x <= maxX && vp.y >= minY && vp.y <= maxY;
    }

    private IEnumerator OpenGiftRoutine()
    {
        float targetVx = Mathf.Clamp(giftPileViewport.x + Random.Range(-0.025f, 0.025f), 0.05f, 0.95f);
        float targetVy = Mathf.Clamp(giftPileViewport.y + Random.Range(-0.015f, 0.015f), 0.05f, 0.42f);
        Vector3 giftSpot = GetAreaWaypoint(targetVx, targetVy, new Vector3(16.0f, originalY, 4.0f));

        // 1. Walk all the way to the pile of presents before opening anything.
        IEnumerator walkToGift = WalkToExactPointRoutine(giftSpot, 0.85f, 45f, defaultAgentSpeed);
        while (walkToGift.MoveNext())
        {
            yield return walkToGift.Current;
        }

        if (!HasReachedFlatPoint(giftSpot, 1.15f))
        {
            yield break;
        }

        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.ResetPath();
        }
        if (avatar3D != null)
        {
            avatar3D.SetState(Avatar3DAnimState.OpenGift, forceFaceCamera: true);
        }
        else
        {
            PlayAnimation("Idle");
        }

        // 2. Hold present (2s), shake (1s), then open lid and emit sparkles right in front of the avatar.
        if (hipsBone == null)
        {
            CacheDanceJoints();
        }

        GetAvatarBodyBasis(out Vector3 planeNormal, out Vector3 avatarUp, out _);
        Vector3 bodyCenter = hipsBone != null ? hipsBone.position : (transform.position + avatarUp * 0.55f);
        Vector3 holdDir = Camera.main != null
            ? (Camera.main.transform.position - bodyCenter).normalized
            : planeNormal;
        Vector3 boxPos = bodyCenter + avatarUp * 0.06f + holdDir * (giftBoxSize * 0.65f + 0.12f);

        IEnumerator openAnim = GiftHelper.OpenPresentRoutine(
            boxPos,
            giftBoxSize,
            giftHoldDuration,
            giftShakeDuration,
            go => activeGiftBox = go);
        while (openAnim.MoveNext())
        {
            yield return openAnim.Current;
        }
        activeGiftBox = null;

        // 3. Only after opening and sparkles finish, avatar jumps in celebration.
        float totalJumpTime = Mathf.Max(0.5f, giftJumpDuration);
        int hops = Mathf.Max(1, Mathf.RoundToInt(totalJumpTime / 0.5f));
        float hopTime = totalJumpTime / hops;
        float hopHeight = jumpHeight * 0.9f;

        for (int i = 0; i < hops; i++)
        {
            float elapsed = 0f;
            while (elapsed < hopTime)
            {
                float progress = elapsed / hopTime;
                ApplyVerticalOffset(Mathf.Sin(Mathf.PI * progress) * hopHeight);
                elapsed += Time.deltaTime;
                yield return null;
            }
            ApplyVerticalOffset(0f);
        }

        ResetJumpHeight();
        yield return new WaitForSeconds(0.15f);
    }

    private IEnumerator ThrowSnowballRoutine()
    {
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.ResetPath();
        }
        if (avatar3D != null)
        {
            avatar3D.SetState(Avatar3DAnimState.ThrowSnowball, forceFaceCamera: true);
        }
        else
        {
            PlayAnimation("Idle");
        }

        Transform targetTransform = GameManager.Instance != null
            ? GameManager.Instance.GetRandomOtherAvatarTransform(this)
            : null;

        Vector3 fallbackPos = transform.position + transform.forward * 4f;
        if (targetTransform == null && TryGetRandomNavMeshPosition(transform.position, 5f, out Vector3 randomSpot))
        {
            fallbackPos = randomSpot;
        }

        // Brief wind-up pause before throwing.
        yield return new WaitForSeconds(0.2f);

        Vector3 launchPos = transform.position + Vector3.up * 1.1f;
        IEnumerator flight = SnowballHelper.ThrowRoutine(
            launchPos,
            targetTransform,
            fallbackPos,
            snowballSize,
            snowballFlightDuration,
            go => activeSnowball = go);
        while (flight.MoveNext())
        {
            yield return flight.Current;
        }
        activeSnowball = null;

        // Laugh and jump around playfully after the snowball hits.
        IEnumerator laugh = LaughJumpAroundRoutine();
        while (laugh.MoveNext())
        {
            yield return laugh.Current;
        }
    }

    private IEnumerator LaughJumpAroundRoutine()
    {
        int hops = Mathf.Max(2, laughHopCount);
        float hopDuration = 0.45f;
        float hopHeight = jumpHeight * 0.85f;
        float laughTilt = 8f;

        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.speed = defaultAgentSpeed * 1.25f;
        }

        for (int i = 0; i < hops; i++)
        {
            if (agent != null && agent.enabled && agent.isOnNavMesh &&
                TryGetRandomNavMeshPosition(transform.position, 2.2f, out Vector3 hopTarget))
            {
                agent.isStopped = false;
                agent.SetDestination(hopTarget);
                PlayAnimation("Walk");
            }

            float tiltDir = (i % 2 == 0) ? 1f : -1f;
            float elapsed = 0f;
            while (elapsed < hopDuration)
            {
                float progress = elapsed / hopDuration;
                ApplyVerticalOffset(Mathf.Sin(Mathf.PI * progress) * hopHeight);
                transform.localRotation = baseRotation * Quaternion.Euler(0f, 0f, Mathf.Sin(Mathf.PI * progress) * laughTilt * tiltDir);
                elapsed += Time.deltaTime;
                yield return null;
            }

            ApplyVerticalOffset(0f);
            transform.localRotation = baseRotation;
        }

        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.ResetPath();
        }
        PlayAnimation("Idle");
    }

    private bool HasReachedFlatPoint(Vector3 targetPoint, float maxDistance)
    {
        float flatDist = Vector2.Distance(
            new Vector2(transform.position.x, transform.position.z),
            new Vector2(targetPoint.x, targetPoint.z));
        return flatDist <= maxDistance;
    }

    public bool HasReachedSkiHouse(Vector3 houseGatherPoint, float maxDistance = 1.0f)
    {
        return HasReachedFlatPoint(houseGatherPoint, maxDistance);
    }

    public void ApproveSkiLiftBoarding(float launchDelay)
    {
        skiLiftLaunchDelay = launchDelay;
        skiLiftBoarded = true;
    }

    public void EnterCableCarCabin()
    {
        inCableCarCabin = true;
        if (agent != null && agent.enabled)
        {
            agent.enabled = false;
        }
        if (avatar3D != null)
        {
            avatar3D.SetState(Avatar3DAnimState.CableCar, forceFaceCamera: true);
        }
        else
        {
            PlayAnimation("Idle");
        }
        SetNameTagVisible(true);
    }

    public void SetCableCarPose(Vector3 worldPos, Quaternion cabinTilt)
    {
        transform.position = worldPos;
        transform.localRotation = cabinTilt * baseRotation;
    }

    public void DropOffAtSkiSlope(Vector3 slopeDropPos, float launchDelay)
    {
        inCableCarCabin = false;
        transform.position = slopeDropPos;
        transform.localRotation = baseRotation;
        skiLiftLaunchDelay = launchDelay;
        skiLiftBoarded = true;
    }

    private IEnumerator SkiSlopeRoutine()
    {
        isSkiingActive = true;
        skiLiftBoarded = false;
        inCableCarCabin = false;
        skiLiftLaunchDelay = 0f;

        GameManager gm = GameManager.Instance;
        if (gm != null)
        {
            gm.RegisterForSkiQueue(this);
        }

        Vector3 houseGatherSpot = gm != null
            ? gm.GetSkiHouseGatherWorldPoint(originalY)
            : GetAreaWaypoint(0.115f, 0.565f, new Vector3(-14.8f, originalY, 8.3f));
        Vector3 slopeEndSpot = GetAreaWaypoint(skiSlopeEndViewport.x, skiSlopeEndViewport.y, new Vector3(-12.5f, originalY, 4.4f));

        // 1. Walk along the snow ground to the base of the building first, then up into the ski house gather spot.
        IEnumerator walkToHouse = WalkIntoHouseViaEntranceRoutine(houseGatherSpot, 0.75f, 45f);
        while (walkToHouse.MoveNext())
        {
            yield return walkToHouse.Current;
        }

        // Never board the cable car if the avatar did not actually reach the ski rental house.
        if (!HasReachedSkiHouse(houseGatherSpot, 1.0f))
        {
            if (gm != null)
            {
                gm.LeaveSkiQueue(this);
            }
            isSkiingActive = false;
            yield break;
        }

        // Park at the exact house gather coordinate (overlapping safely inside the cropped house area).
        if (agent != null)
        {
            if (agent.enabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.ResetPath();
            }
            agent.enabled = false;
        }

        Vector3 houseStartPos = new Vector3(houseGatherSpot.x, originalY, houseGatherSpot.z);
        transform.position = houseStartPos;
        transform.localRotation = baseRotation;
        SetNameTagVisible(false);
        PlayAnimation("Idle");

        // 2. Wait in the house until GameManager dispatches the shared cable car cabin and drops everyone off at the slope top.
        if (gm != null)
        {
            gm.MarkReadyForSkiLift(this);

            while (!skiLiftBoarded && enabled && gameObject.activeInHierarchy)
            {
                yield return new WaitForSeconds(0.1f);
            }

            if (skiLiftLaunchDelay > 0.001f)
            {
                yield return new WaitForSeconds(skiLiftLaunchDelay);
            }
        }
        else
        {
            // Fallback single-avatar path when running without GameManager.
            Vector3[] liftPath = new Vector3[]
            {
                houseStartPos,
                GetDepthWaypoint(0.135f, 0.680f + skiLiftCableHangOffsetY, 8.5f, new Vector3(-12.5f, originalY + 2.2f, 8.5f)),
                GetDepthWaypoint(0.425f, 0.720f + skiLiftCableHangOffsetY, 10.5f, new Vector3(-2.0f, originalY + 4.0f, 10.5f)),
                GetDepthWaypoint(0.714f, 0.760f + skiLiftCableHangOffsetY, 12.0f, new Vector3(11.5f, originalY + 5.5f, 12.0f)),
                GetDepthWaypoint(0.714f, 0.480f, 12.0f, new Vector3(11.5f, originalY + 2.5f, 12.0f))
            };

            IEnumerator rideLift = FollowPolylineRoutine(liftPath, Mathf.Max(1f, skiLiftDuration), 0f, 0f);
            while (rideLift.MoveNext())
            {
                yield return rideLift.Current;
            }
        }

        yield return new WaitForSeconds(0.2f);

        // If a manual WebSocket action arrived while this autonomous skier was riding the cable car,
        // skip skis/goggles, walk down the mountain to the ground, return to neutral, and run the manual action.
        if (isTransitioningToWebSocketAction && !string.IsNullOrEmpty(queuedWebSocketEmote))
        {
            string pendingEmote = queuedWebSocketEmote;
            isSkiingActive = false;
            skiLiftBoarded = false;
            inCableCarCabin = false;
            yield return StartCoroutine(WalkDownMountainToGroundRoutine(slopeEndSpot));
            yield return StartCoroutine(SettleInNeutralOnGroundRoutine());
            yield return StartCoroutine(ExecuteQueuedManualEmoteRoutine(pendingEmote));
            yield break;
        }

        // Equip skiing sunglasses and ski poles before skiing down the slope.
        if (avatar3D != null)
        {
            avatar3D.SetState(Avatar3DAnimState.Ski, forceFaceCamera: false);
        }
        EquipSkiGear();

        // 4. Ski down the smooth curved slope arc from the mountain hillside down to the snow ground (3s to 7s).
        float minDown = Mathf.Min(skiDescentMinDuration, skiDescentMaxDuration);
        float maxDown = Mathf.Max(skiDescentMinDuration, skiDescentMaxDuration);
        float descentDuration = Random.Range(Mathf.Max(1f, minDown), Mathf.Max(1f, maxDown));

        Vector3[] skiPath = BuildSkiSlopeArcPoints(transform.position, slopeEndSpot, onlyBelowStartY: false);

        IEnumerator skiDown = FollowPolylineRoutine(skiPath, descentDuration, skiCarveAmplitude, 12f);
        while (skiDown.MoveNext())
        {
            yield return skiDown.Current;
        }

        UnequipSkiGear();
        isSkiingActive = false;

        transform.position = new Vector3(slopeEndSpot.x, originalY, slopeEndSpot.z);
        transform.localRotation = baseRotation;

        if (agent != null)
        {
            agent.enabled = true;
            if (agent.isOnNavMesh)
            {
                agent.Warp(slopeEndSpot);
            }
        }

        yield return new WaitForSeconds(0.35f);
    }

    private void EquipSkiGear()
    {
        UnequipSkiGear();

        if (headBone == null && leftHandBone == null && rightHandBone == null)
        {
            CacheDanceJoints();
        }

        GetAvatarBodyBasis(out Vector3 planeNormal, out Vector3 avatarUp, out Vector3 avatarRight);
        float goggleForwardOffset = Is3DAvatar ? 0.27f : 0.08f;

        GameObject sunglasses = AvatarPropsHelper.CreateSkiSunglasses(headBone, headTopBone, planeNormal, avatarUp, goggleForwardOffset);
        if (sunglasses != null)
        {
            activeSkiGear.Add(sunglasses);
        }

        float poleLength = (headTopBone != null && hipsBone != null)
            ? Mathf.Clamp(Vector3.Distance(headTopBone.position, hipsBone.position) * 1.15f, 0.55f, 1.25f)
            : 0.85f;

        if (leftHandBone != null)
        {
            bool isLeftSide = Vector3.Dot(leftHandBone.position - transform.position, avatarRight) < 0f;
            GameObject poleL = AvatarPropsHelper.CreateSkiPole(leftHandBone, isLeftSide, poleLength, planeNormal, avatarUp, avatarRight);
            if (poleL != null) activeSkiGear.Add(poleL);
        }

        if (rightHandBone != null)
        {
            bool isLeftSide = Vector3.Dot(rightHandBone.position - transform.position, avatarRight) < 0f;
            GameObject poleR = AvatarPropsHelper.CreateSkiPole(rightHandBone, isLeftSide, poleLength, planeNormal, avatarUp, avatarRight);
            if (poleR != null) activeSkiGear.Add(poleR);
        }
    }

    private void UnequipSkiGear()
    {
        for (int i = 0; i < activeSkiGear.Count; i++)
        {
            if (activeSkiGear[i] != null)
            {
                Destroy(activeSkiGear[i]);
            }
        }
        activeSkiGear.Clear();
    }

    private Vector3 GetDepthWaypoint(float viewportX, float viewportY, float worldZ, Vector3 fallback)
    {
        if (GameManager.Instance != null &&
            GameManager.Instance.TryGetWorldPointAtViewportDepth(viewportX, viewportY, worldZ, out Vector3 worldPoint))
        {
            return worldPoint;
        }

        return fallback;
    }

    private IEnumerator FollowPolylineRoutine(
        Vector3[] points,
        float duration,
        float carveAmplitude,
        float leanDegrees)
    {
        if (points == null || points.Length < 2)
            yield break;

        float[] cumulativeLengths = new float[points.Length];
        float totalLength = 0f;
        for (int i = 1; i < points.Length; i++)
        {
            totalLength += Vector3.Distance(points[i - 1], points[i]);
            cumulativeLengths[i] = totalLength;
        }

        if (totalLength <= 0.001f)
            yield break;

        float safeDuration = Mathf.Max(0.2f, duration);
        float elapsed = 0f;

        while (elapsed < safeDuration)
        {
            float t = elapsed / safeDuration;
            float distanceAlong = t * totalLength;

            int segIndex = 0;
            while (segIndex < points.Length - 2 && cumulativeLengths[segIndex + 1] < distanceAlong)
            {
                segIndex++;
            }

            float segStart = cumulativeLengths[segIndex];
            float segLen = Mathf.Max(0.0001f, cumulativeLengths[segIndex + 1] - segStart);
            float segT = Mathf.Clamp01((distanceAlong - segStart) / segLen);

            Vector3 pos = Vector3.Lerp(points[segIndex], points[segIndex + 1], segT);

            if (carveAmplitude > 0.001f)
            {
                float carve = Mathf.Sin(t * Mathf.PI * 3f) * carveAmplitude * Mathf.Sin(Mathf.PI * t);
                pos += Vector3.right * carve;
            }

            transform.position = pos;

            if (leanDegrees > 0.01f)
            {
                transform.localRotation = baseRotation * Quaternion.Euler(0f, 0f, Mathf.Cos(t * Mathf.PI * 3f) * leanDegrees);
            }

            elapsed += Time.deltaTime;
            yield return null;
        }

        transform.position = points[points.Length - 1];
        transform.localRotation = baseRotation;
    }

    /// <summary>
    /// Walks via NavMesh until the avatar reaches <paramref name="destination"/> in XZ within
    /// <paramref name="arrivalDistance"/> (or <paramref name="maxTimeout"/> elapses). Callers must
    /// verify arrival via <see cref="HasReachedFlatPoint"/> before starting location-specific actions.
    /// </summary>
    private IEnumerator WalkToExactPointRoutine(
        Vector3 destination,
        float arrivalDistance,
        float maxTimeout,
        float speed,
        Func<bool> shouldContinue = null)
    {
        if (agent != null)
        {
            if (!agent.enabled)
            {
                agent.enabled = true;
            }
            if (!agent.isOnNavMesh && NavMesh.SamplePosition(transform.position, out NavMeshHit navHit, 10f, NavMesh.AllAreas))
            {
                agent.Warp(navHit.position);
            }
            if (agent.isOnNavMesh)
            {
                agent.speed = speed;
                agent.isStopped = false;
                agent.SetDestination(destination);
                PlayAnimation("Walk");
            }
        }

        float walkElapsed = 0f;
        while (enabled && gameObject.activeInHierarchy &&
               (shouldContinue == null || shouldContinue()) &&
               !HasReachedFlatPoint(destination, arrivalDistance) &&
               walkElapsed < maxTimeout)
        {
            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                agent.speed = speed;
                agent.isStopped = false;
                if (!agent.pathPending && (!agent.hasPath || agent.remainingDistance <= 0.1f))
                {
                    agent.SetDestination(destination);
                }
            }

            walkElapsed += 0.1f;
            yield return new WaitForSeconds(0.1f);
        }
    }

    private Vector3 GetAreaWaypoint(float viewportX, float viewportY, Vector3 fallbackWorldPoint)
    {
        if (GameManager.Instance != null &&
            GameManager.Instance.TryGetAreaPoint(viewportX, viewportY, originalY, out Vector3 areaPoint))
        {
            return areaPoint;
        }

        Camera cam = Camera.main;
        if (cam != null)
        {
            Ray ray = cam.ViewportPointToRay(new Vector3(viewportX, viewportY, 0f));
            Plane groundPlane = new Plane(Vector3.up, new Vector3(0f, originalY, 0f));

            if (groundPlane.Raycast(ray, out float enter))
            {
                Vector3 hitPoint = ray.GetPoint(enter);
                if (NavMesh.SamplePosition(hitPoint, out NavMeshHit navHit, 12f, NavMesh.AllAreas))
                {
                    return navHit.position;
                }
            }
        }

        if (NavMesh.SamplePosition(fallbackWorldPoint, out NavMeshHit fallbackHit, 12f, NavMesh.AllAreas))
        {
            return fallbackHit.position;
        }

        return transform.position;
    }

    private void ApplyVerticalOffset(float offset)
    {
        if (agent != null && agent.enabled)
        {
            agent.baseOffset = baseAgentOffset + offset;
        }
        else
        {
            Vector3 pos = transform.position;
            pos.y = originalY + offset;
            transform.position = pos;
        }
    }

    private void ResetJumpHeight()
    {
        if (agent != null)
        {
            agent.baseOffset = baseAgentOffset;
        }

        if (agent == null || !agent.enabled)
        {
            Vector3 pos = transform.position;
            pos.y = originalY;
            transform.position = pos;
        }
    }

    public IEnumerator WanderRoutine()
    {
        if (agent == null)
        {
            agent = GetComponent<NavMeshAgent>();
        }

        // Wait one frame so NavMeshAgent finishes placement after instantiation.
        yield return null;

        while (enabled && gameObject.activeInHierarchy)
        {
            if (isPerformingBehavior || crowdState == AvatarCrowdState.IdleCrowd || isHiddenInCrowd || hideInCrowdCoroutine != null)
            {
                yield return null;
                continue;
            }

            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                Vector3 targetPos = Vector3.zero;
                Vector3 houseEntrance = GetSkiHouseEntrancePoint();
                bool hasTarget;
                if (IsInsideSkiHouseZone(houseEntrance))
                {
                    targetPos = houseEntrance;
                    hasTarget = true;
                }
                else
                {
                    hasTarget = GameManager.Instance != null &&
                                GameManager.Instance.TryGetRandomWalkablePoint(originalY, out targetPos);
                    if (!hasTarget)
                    {
                        hasTarget = TryGetRandomNavMeshPosition(homePosition, wanderRadius, out targetPos);
                    }
                }

                if (hasTarget)
                {
                    agent.speed = defaultAgentSpeed;
                    agent.isStopped = false;
                    agent.SetDestination(targetPos);
                    PlayAnimation("Walk");

                    float moveElapsed = 0f;
                    float arrivalThreshold = Mathf.Max(agent.stoppingDistance, 0.5f);

                    while (!isPerformingBehavior && crowdState != AvatarCrowdState.IdleCrowd && hideInCrowdCoroutine == null &&
                           agent != null && agent.enabled && agent.isOnNavMesh && moveElapsed < maxMoveTime)
                    {
                        if (!agent.pathPending && agent.remainingDistance <= arrivalThreshold)
                        {
                            break;
                        }

                        moveElapsed += 0.1f;
                        yield return new WaitForSeconds(0.1f);
                    }
                }

                if (isPerformingBehavior || crowdState == AvatarCrowdState.IdleCrowd || hideInCrowdCoroutine != null)
                    continue;

                if (agent != null && agent.enabled && agent.isOnNavMesh)
                {
                    agent.isStopped = true;
                }

                PlayAnimation("Idle");
            }

            float waitTime = Random.Range(minWaitTime, maxWaitTime);
            float waited = 0f;
            while (!isPerformingBehavior && crowdState != AvatarCrowdState.IdleCrowd && hideInCrowdCoroutine == null && waited < waitTime)
            {
                waited += Time.deltaTime;
                yield return null;
            }
        }
    }

    private bool TryGetRandomNavMeshPosition(Vector3 origin, float distance, out Vector3 result)
    {
        for (int attempt = 0; attempt < 5; attempt++)
        {
            Vector3 randomOffset = Random.insideUnitSphere * distance;
            randomOffset.y = 0f;
            Vector3 sampleTarget = origin + randomOffset;

            if (NavMesh.SamplePosition(sampleTarget, out NavMeshHit hit, distance, NavMesh.AllAreas))
            {
                result = hit.position;
                return true;
            }
        }

        result = origin;
        return false;
    }

    private void GetAvatarBodyBasis(out Vector3 forward, out Vector3 up, out Vector3 right)
    {
        if (avatar3D != null)
        {
            forward = avatar3D.GetAvatarForward();
            up = avatar3D.GetAvatarUp();
            right = avatar3D.GetAvatarRight();
            return;
        }

        Transform rig = animator != null ? animator.transform : transform;
        forward = animator != null ? rig.right : Vector3.back;
        up = animator != null ? rig.up : Vector3.up;
        right = animator != null ? rig.forward : Vector3.right;
    }

    private void GetBillboardPropBasis(out Vector3 faceCameraDir, out Vector3 up, out Vector3 right)
    {
        if (Is3DAvatar && Camera.main != null)
        {
            Vector3 toCam = Camera.main.transform.position - transform.position;
            toCam.y = 0f;
            faceCameraDir = toCam.sqrMagnitude > 0.0001f ? toCam.normalized : Vector3.back;
            up = Vector3.up;
            right = Vector3.Cross(up, faceCameraDir).normalized;
            return;
        }

        GetAvatarBodyBasis(out faceCameraDir, out up, out right);
    }

    public void PlayAnimation(string stateName)
    {
        if (avatar3D != null)
        {
            if (string.Equals(stateName, "Walk", StringComparison.OrdinalIgnoreCase))
            {
                avatar3D.SetState(Avatar3DAnimState.Walk, forceFaceCamera: false);
            }
            else
            {
                avatar3D.SetState(Avatar3DAnimState.Idle, forceFaceCamera: true);
            }
            return;
        }

        if (animator != null && animator.isActiveAndEnabled)
        {
            animator.Play(stateName);
        }
    }
}
