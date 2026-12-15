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

    [Header("Jump Settings")]
    [Tooltip("Peak height (in meters) of each jump.")]
    [SerializeField] private float jumpHeight = 1.2f;

    [Tooltip("Duration (in seconds) of a single up-and-down jump.")]
    [SerializeField] private float jumpDuration = 0.65f;

    [Tooltip("Number of consecutive hops performed when triggered.")]
    [SerializeField] private int jumpCount = 3;

    [Header("Snowball Settings")]
    [Tooltip("Diameter of the spawned white snowball.")]
    [SerializeField] private float snowballSize = 0.35f;

    [Tooltip("Flight duration (in seconds) of the thrown snowball.")]
    [SerializeField] private float snowballFlightDuration = 0.55f;

    [Tooltip("Number of playful hops while laughing after the snowball hits.")]
    [SerializeField] private int laughHopCount = 4;

    [Header("Ski Slope Settings")]
    [Tooltip("Simulated vertical climb height at the peak of the slope.")]
    [SerializeField] private float skiPeakHeight = 1.5f;

    [Tooltip("Movement speed multiplier during the slow uphill climb.")]
    [SerializeField] private float skiClimbSpeedMultiplier = 0.45f;

    [Tooltip("Duration (in seconds) of the fast ski descent to bottom center.")]
    [SerializeField] private float skiDescentDuration = 1.8f;

    [Tooltip("Lateral carve amplitude during the ski descent.")]
    [SerializeField] private float skiCarveAmplitude = 1.4f;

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

    [Header("Object Refs")]
    public Animator animator;
    public Renderer rend;
    public TextMeshProUGUI nameTag;
    public string avatarName;

    [NonSerialized] public NavMeshAgent agent;
    [NonSerialized] public float originalY;
    [NonSerialized] public Vector3 homePosition;
    [NonSerialized] public bool isCarryingBall = false;

    private float baseAgentOffset;
    private float defaultAgentSpeed = 2f;
    private Quaternion baseRotation;
    private Coroutine wanderCoroutine;
    private Coroutine jumpCoroutine;
    private Coroutine activeBehaviorCoroutine;
    private GameObject activeSnowball;
    private bool isPerformingBehavior;

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        originalY = transform.position.y;
        homePosition = transform.position;
        baseRotation = transform.localRotation;

        if (agent != null)
        {
            baseAgentOffset = agent.baseOffset;
            defaultAgentSpeed = agent.speed;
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
        }

        StartWandering();
    }

    void OnDisable()
    {
        CleanupBehaviorState();
    }

    public void StartWandering()
    {
        if (wanderCoroutine != null)
        {
            StopCoroutine(wanderCoroutine);
        }

        wanderCoroutine = StartCoroutine(WanderRoutine());
    }

    public void PlayEmote(string emote)
    {
        if (string.IsNullOrWhiteSpace(emote))
            return;

        string normalized = emote.Trim().ToLowerInvariant();
        switch (normalized)
        {
            case "jump":
            case "bounce":
                TriggerJump();
                break;

            case "snowball":
            case "throw_snowball":
            case "throwsnowball":
                StartExclusiveBehavior(ThrowSnowballRoutine());
                break;

            case "ski":
            case "ski_slope":
            case "skislope":
                StartExclusiveBehavior(SkiSlopeRoutine());
                break;
        }
    }

    public void TriggerJump()
    {
        if (jumpCoroutine != null)
        {
            StopCoroutine(jumpCoroutine);
            ResetJumpHeight();
        }

        jumpCoroutine = StartCoroutine(JumpRoutine(jumpHeight, jumpDuration, jumpCount));
    }

    private void StartExclusiveBehavior(IEnumerator routine)
    {
        if (activeBehaviorCoroutine != null)
        {
            StopCoroutine(activeBehaviorCoroutine);
            activeBehaviorCoroutine = null;
        }

        if (jumpCoroutine != null)
        {
            StopCoroutine(jumpCoroutine);
            jumpCoroutine = null;
        }

        CleanupBehaviorState();
        isPerformingBehavior = true;
        activeBehaviorCoroutine = StartCoroutine(RunExclusiveBehavior(routine));
    }

    private IEnumerator RunExclusiveBehavior(IEnumerator routine)
    {
        yield return StartCoroutine(routine);
        CleanupBehaviorState();
        isPerformingBehavior = false;
        activeBehaviorCoroutine = null;
    }

    private void CleanupBehaviorState()
    {
        if (activeSnowball != null)
        {
            Destroy(activeSnowball);
            activeSnowball = null;
        }

        transform.localRotation = baseRotation;
        if (agent != null)
        {
            if (!agent.enabled)
            {
                agent.enabled = true;
            }
            agent.speed = defaultAgentSpeed;
            if (agent.isOnNavMesh)
            {
                agent.isStopped = false;
            }
        }
        ResetJumpHeight();
    }

    private IEnumerator JumpRoutine(float height, float singleDuration, int hops)
    {
        int safeHops = Mathf.Max(1, hops);
        float safeDuration = Mathf.Max(0.1f, singleDuration);

        for (int i = 0; i < safeHops; i++)
        {
            float elapsed = 0f;
            while (elapsed < safeDuration)
            {
                float progress = elapsed / safeDuration;
                float offset = Mathf.Sin(Mathf.PI * progress) * height;
                ApplyVerticalOffset(offset);
                elapsed += Time.deltaTime;
                yield return null;
            }

            ApplyVerticalOffset(0f);
        }

        ResetJumpHeight();
        jumpCoroutine = null;
    }

    private IEnumerator ThrowSnowballRoutine()
    {
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.ResetPath();
        }
        PlayAnimation("Idle");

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

    private IEnumerator SkiSlopeRoutine()
    {
        Vector3 bottomRight = GetAreaWaypoint(0.84f, 0.14f, new Vector3(7.5f, originalY, 5.5f));
        Vector3 midHeightPeak = GetAreaWaypoint(0.80f, 0.44f, new Vector3(8.5f, originalY, 13.0f));
        Vector3 bottomCenter = GetAreaWaypoint(0.50f, 0.14f, new Vector3(0.1f, originalY, 5.5f));

        // 1. Move to the bottom right of the area.
        IEnumerator moveToStart = MoveToPointRoutine(bottomRight, defaultAgentSpeed, 0f, 0f, 0f, 10f);
        while (moveToStart.MoveNext())
        {
            yield return moveToStart.Current;
        }

        // 2. Slowly 'climb' up to 1/2 height of the area (simulated slope ascent).
        float climbSpeed = Mathf.Max(0.4f, defaultAgentSpeed * skiClimbSpeedMultiplier);
        IEnumerator climb = MoveToPointRoutine(midHeightPeak, climbSpeed, 0f, skiPeakHeight, -8f, 14f);
        while (climb.MoveNext())
        {
            yield return climb.Current;
        }

        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.isStopped = true;
        }
        PlayAnimation("Idle");
        yield return new WaitForSeconds(0.35f);

        // 3. 'Ski' smoothly down from the peak to the bottom center of the screen.
        Vector3 startPos = transform.position;
        if (agent != null)
        {
            agent.enabled = false;
        }

        PlayAnimation("Idle");
        Vector3 slopeDir = (bottomCenter - startPos);
        slopeDir.y = 0f;
        Vector3 sideAxis = slopeDir.sqrMagnitude > 0.001f
            ? Vector3.Cross(Vector3.up, slopeDir.normalized)
            : Vector3.right;

        float safeDuration = Mathf.Max(0.5f, skiDescentDuration);
        float elapsed = 0f;

        while (elapsed < safeDuration)
        {
            float t = elapsed / safeDuration;
            // Ease-in acceleration as the avatar skis down the slope.
            float speedProgress = t * t * (2f - t);
            float carve = Mathf.Sin(t * Mathf.PI * 2f) * skiCarveAmplitude * Mathf.Sin(Mathf.PI * t);

            Vector3 flatPos = Vector3.Lerp(startPos, bottomCenter, speedProgress) + sideAxis * carve;
            float heightOffset = Mathf.Lerp(skiPeakHeight, 0f, speedProgress);
            flatPos.y = originalY + heightOffset;

            transform.position = flatPos;
            transform.localRotation = baseRotation * Quaternion.Euler(12f, 0f, Mathf.Cos(t * Mathf.PI * 2f) * 14f);

            elapsed += Time.deltaTime;
            yield return null;
        }

        transform.position = new Vector3(bottomCenter.x, originalY, bottomCenter.z);
        transform.localRotation = baseRotation;

        if (agent != null)
        {
            agent.enabled = true;
            if (agent.isOnNavMesh)
            {
                agent.Warp(bottomCenter);
            }
        }

        yield return new WaitForSeconds(0.4f);
    }

    private IEnumerator MoveToPointRoutine(
        Vector3 destination,
        float speed,
        float startVerticalOffset,
        float endVerticalOffset,
        float leanAngleZ,
        float timeout)
    {
        if (agent == null || !agent.enabled || !agent.isOnNavMesh)
            yield break;

        Vector3 startPos = transform.position;
        float totalDist = Mathf.Max(0.1f, Vector3.Distance(
            new Vector3(startPos.x, 0f, startPos.z),
            new Vector3(destination.x, 0f, destination.z)));

        agent.speed = speed;
        agent.isStopped = false;
        agent.SetDestination(destination);
        PlayAnimation("Walk");

        float elapsed = 0f;
        float arrivalThreshold = Mathf.Max(agent.stoppingDistance, 0.5f);

        while (agent != null && agent.enabled && agent.isOnNavMesh && elapsed < timeout)
        {
            float remaining = Vector3.Distance(
                new Vector3(transform.position.x, 0f, transform.position.z),
                new Vector3(destination.x, 0f, destination.z));

            float progress = Mathf.Clamp01(1f - (remaining / totalDist));
            ApplyVerticalOffset(Mathf.Lerp(startVerticalOffset, endVerticalOffset, progress));

            if (Mathf.Abs(leanAngleZ) > 0.01f)
            {
                transform.localRotation = baseRotation * Quaternion.Euler(0f, 0f, leanAngleZ);
            }

            if (!agent.pathPending && agent.remainingDistance <= arrivalThreshold)
            {
                break;
            }

            elapsed += Time.deltaTime;
            yield return null;
        }

        ApplyVerticalOffset(endVerticalOffset);
    }

    private Vector3 GetAreaWaypoint(float viewportX, float viewportY, Vector3 fallbackWorldPoint)
    {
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
            if (isPerformingBehavior)
            {
                yield return null;
                continue;
            }

            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                if (TryGetRandomNavMeshPosition(homePosition, wanderRadius, out Vector3 targetPos))
                {
                    agent.speed = defaultAgentSpeed;
                    agent.isStopped = false;
                    agent.SetDestination(targetPos);
                    PlayAnimation("Walk");

                    float moveElapsed = 0f;
                    float arrivalThreshold = Mathf.Max(agent.stoppingDistance, 0.5f);

                    while (!isPerformingBehavior && agent != null && agent.enabled && agent.isOnNavMesh && moveElapsed < maxMoveTime)
                    {
                        if (!agent.pathPending && agent.remainingDistance <= arrivalThreshold)
                        {
                            break;
                        }

                        moveElapsed += 0.1f;
                        yield return new WaitForSeconds(0.1f);
                    }
                }

                if (isPerformingBehavior)
                    continue;

                if (agent != null && agent.enabled && agent.isOnNavMesh)
                {
                    agent.isStopped = true;
                }

                PlayAnimation("Idle");
            }

            float waitTime = Random.Range(minWaitTime, maxWaitTime);
            float waited = 0f;
            while (!isPerformingBehavior && waited < waitTime)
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

    private void PlayAnimation(string stateName)
    {
        if (animator != null && animator.isActiveAndEnabled)
        {
            animator.Play(stateName);
        }
    }
}
