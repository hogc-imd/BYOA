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
/// and WebSocket-triggered emote behaviors (e.g. jump).
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
public class SoccerPlayer : MonoBehaviour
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
    private Coroutine wanderCoroutine;
    private Coroutine jumpCoroutine;

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        originalY = transform.position.y;
        homePosition = transform.position;

        if (agent != null)
        {
            baseAgentOffset = agent.baseOffset;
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
        ResetJumpHeight();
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
        if (normalized == "jump" || normalized == "bounce")
        {
            TriggerJump();
        }
    }

    public void TriggerJump()
    {
        if (jumpCoroutine != null)
        {
            StopCoroutine(jumpCoroutine);
            ResetJumpHeight();
        }

        jumpCoroutine = StartCoroutine(JumpRoutine());
    }

    private IEnumerator JumpRoutine()
    {
        int hops = Mathf.Max(1, jumpCount);
        float singleDuration = Mathf.Max(0.1f, jumpDuration);

        for (int i = 0; i < hops; i++)
        {
            float elapsed = 0f;
            while (elapsed < singleDuration)
            {
                float progress = elapsed / singleDuration;
                float offset = Mathf.Sin(Mathf.PI * progress) * jumpHeight;
                ApplyVerticalOffset(offset);
                elapsed += Time.deltaTime;
                yield return null;
            }

            ApplyVerticalOffset(0f);
        }

        ResetJumpHeight();
        jumpCoroutine = null;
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
            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                if (TryGetRandomNavMeshPosition(homePosition, wanderRadius, out Vector3 targetPos))
                {
                    agent.isStopped = false;
                    agent.SetDestination(targetPos);
                    PlayAnimation("Walk");

                    float moveElapsed = 0f;
                    float arrivalThreshold = Mathf.Max(agent.stoppingDistance, 0.5f);

                    while (agent != null && agent.enabled && agent.isOnNavMesh && moveElapsed < maxMoveTime)
                    {
                        if (!agent.pathPending && agent.remainingDistance <= arrivalThreshold)
                        {
                            break;
                        }

                        moveElapsed += 0.1f;
                        yield return new WaitForSeconds(0.1f);
                    }
                }

                if (agent != null && agent.enabled && agent.isOnNavMesh)
                {
                    agent.isStopped = true;
                }

                PlayAnimation("Idle");
            }

            float waitTime = Random.Range(minWaitTime, maxWaitTime);
            yield return new WaitForSeconds(waitTime);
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
