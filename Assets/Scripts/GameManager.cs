using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Serialization;
using Unity.AI.Navigation;

[System.Serializable]
public class PlayerPos
{
    public Transform transform;
    public Team team;
    public PlayerRole role;
}

public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    [Header("Objects Refs")]
    public GameObject goalA;
    public GameObject goalB;
    [FormerlySerializedAs("PlayerPrefab")]
    public GameObject AvatarPrefab;
    public GameObject ConfettiPrefab;
    public Transform confettiSpawnPos;
    public Animator goalAnim;
    public SoccerBall soccerBall;
    public Color TeamAColor;
    public Color TeamBColor;
    public Color NeutralColor;
    public AudioSource cheerSfx;

    [Header("Spawn Positions")]
    [FormerlySerializedAs("playerPos")]
    public List<PlayerPos> avatarSpawnPositions = new List<PlayerPos>();

    [Header("Walkable Area Bounds (3480x768)")]
    public Vector2 targetResolution = new Vector2(3480f, 768f);
    [Range(0f, 0.25f)] public float areaHorizontalMargin = 0.04f;
    [Range(0f, 0.5f)] public float areaBottomViewportY = 0.08f;
    [Range(0.1f, 0.9f)] public float areaTopViewportY = 0.27f;
    public bool rebuildNavMeshOnStart = true;

    [Header("Reference Overlay")]
    public GameObject referenceBackground;
    public bool showReferenceBackground = false;

    [NonSerialized]
    public List<Avatar> avatars = new List<Avatar>();
    [NonSerialized]
    public List<string> activeAvatars = new List<string>();

    [NonSerialized]
    public int goalCount = 0;

    [Header("Folder Settings")]
    public string folderName = "avatar";
    [NonSerialized]
    public string folderPath;
    public float checkInterval = 2f;

    [Header("Random Behavior Settings")]
    [Tooltip("When enabled, each avatar independently acts out random behaviors (dance, snowball, ski, open_gift) on its own timer.")]
    public bool ENABLE_RANDOM_BEHAVIOR = true;
    [Tooltip("Minimum delay in seconds before an avatar triggers its next random behavior.")]
    public float randomBehaviorMinInterval = 4f;
    [Tooltip("Maximum delay in seconds before an avatar triggers its next random behavior.")]
    public float randomBehaviorMaxInterval = 12f;

    [Header("Ski Lift Queue Settings")]
    [Tooltip("Maximum number of avatars sent up on the ski lift in one batch.")]
    public int skiLiftBatchSize = 10;
    [Tooltip("Interval in seconds between ski lift batch departures.")]
    public float skiLiftBatchInterval = 8f;
    [Tooltip("Small delay in seconds between avatars inside the same batch so they space out along the cable.")]
    public float skiLiftBatchStagger = 0.25f;
    [Tooltip("Exact viewport coordinate (x, y) inside the ski rental house where skiers gather before boarding the lift.")]
    public Vector2 skiQueueHeadViewport = new Vector2(0.125f, 0.195f);

    [Header("Idle Crowd Management")]
    [Tooltip("Seconds without a WebSocket command before an active avatar returns to the idle pool.")]
    public float commandIdleTimeout = 60f;
    [Tooltip("Number of rotating idleOutside groups.")]
    public int idleOutsideGroupCount = 3;
    [Tooltip("Maximum avatars in each idleOutside group.")]
    public int idleOutsideGroupSize = 10;
    [Tooltip("Interval in seconds between swapping one idleOutside group with idleCrowd.")]
    public float idleSwapInterval = 60f;
    [Tooltip("Exact viewport coordinate (x, y) inside the ski rental house where idleCrowd avatars hide.")]
    public Vector2 idleCrowdHideViewport = new Vector2(0.125f, 0.195f);

    private readonly Dictionary<string, long> _knownFileWriteTicks = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Avatar> _avatarDictionary = new Dictionary<string, Avatar>(StringComparer.OrdinalIgnoreCase);
    private readonly List<Avatar> _skiQueue = new List<Avatar>();
    private readonly HashSet<Avatar> _readyForSkiLift = new HashSet<Avatar>();
    private readonly List<List<Avatar>> _idleOutsideGroups = new List<List<Avatar>>();
    private readonly List<Avatar> _idleCrowd = new List<Avatar>();
    private readonly HashSet<Avatar> _activeCommandAvatars = new HashSet<Avatar>();
    private int _nextSwapGroupIndex = 0;
    public event Action OnAvatarsChanged;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);

        EnsureIdleGroupContainers();

        folderPath = ResolveAvatarFolderPath();
        Debug.Log("Watching avatar folder: " + folderPath);

        if (referenceBackground != null)
        {
            referenceBackground.SetActive(showReferenceBackground);
        }

        if (rebuildNavMeshOnStart)
        {
            NavMeshSurface surface = FindFirstObjectByType<NavMeshSurface>();
            if (surface != null)
            {
                // Floor renderer may be disabled for transparent Spout output, so bake from colliders.
                surface.collectObjects = CollectObjects.Children;
                surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
                surface.BuildNavMesh();
            }
        }
    }

    void Start()
    {
        TryAddExistingAvatars();
        StartCoroutine(FolderWatcher());
        StartCoroutine(SkiLiftBatchWatcher());
        StartCoroutine(IdleTimeoutWatcher());
        StartCoroutine(IdleGroupSwapWatcher());
    }

    public void Update()
    {
        if (Input.GetKeyDown(KeyCode.T) && activeAvatars.Count > 1)
        {
            activeAvatars.RemoveRange(0, activeAvatars.Count / 2);
            ReshuffleAvatars();
        }

        if (Input.GetKeyDown(KeyCode.R))
        {
            ReshuffleAvatars();
        }
        if (Input.GetKeyDown(KeyCode.C))
        {
            ClearAll();
        }
        if (Input.GetKeyDown(KeyCode.V))
        {
            TryAddExistingAvatars();
        }
    }

    public void GoalScored()
    {
        goalAnim.Play("Goal", 0, 0f);
        goalCount++;
        cheerSfx.Play();
        StartCoroutine(GoalScoreSequence());
    }

    IEnumerator GoalScoreSequence()
    {
        Instantiate(ConfettiPrefab, confettiSpawnPos);

        yield return new WaitForSeconds(1f);
        for (int i = 0; i < avatars.Count; i++)
        {
            avatars[i].agent.enabled = false;
            avatars[i].animator.Play("Idle");
            avatars[i].isCarryingBall = false;
        }
        if (soccerBall != null)
        {
            soccerBall.playerAttached = null;
        }

        yield return new WaitForSeconds(4f);

        for (int i = 0; i < avatars.Count; i++)
        {
            avatars[i].gameObject.transform.position = avatars[i].homePosition;
        }
        if (soccerBall != null)
        {
            soccerBall.gameObject.GetComponent<Rigidbody>().linearVelocity = Vector3.zero;
            soccerBall.gameObject.transform.position = soccerBall.originalPosition;
        }

        yield return new WaitForSeconds(2f);

        for (int i = 0; i < avatars.Count; i++)
        {
            avatars[i].agent.enabled = true;
            avatars[i].StartWandering();
        }
    }

    public void SpawnAvatar(string file = null)
    {
        if (AvatarPrefab == null)
        {
            Debug.LogWarning("AvatarPrefab is not assigned on GameManager!");
            return;
        }

        Vector3 spawnPosition = GetSpawnPosition(avatars.Count, out Team team, out PlayerRole role);
        bool spawnHiddenInCrowd = !HasOpenIdleOutsideSlot();
        if (spawnHiddenInCrowd)
        {
            spawnPosition = GetIdleCrowdHideWorldPoint(spawnPosition.y);
        }

        GameObject newAvatarObj = Instantiate(AvatarPrefab, spawnPosition, Quaternion.identity);
        Avatar newAvatar = newAvatarObj.GetComponent<Avatar>();
        avatars.Add(newAvatar);

        newAvatar.team = team;
        newAvatar.role = role;

        if (file != null)
        {
            newAvatar.rend.material.mainTexture = LoadTexture(file);
            string avatarName = Path.GetFileNameWithoutExtension(file).Split('_')[0];
            newAvatar.nameTag.text = avatarName;
            newAvatar.avatarName = avatarName;
        }

        if (newAvatar.nameTag != null)
        {
            newAvatar.nameTag.color = Color.black;
        }
        newAvatar.ConfigureNameTagStyle();

        newAvatar.originalY = newAvatarObj.transform.position.y;

        if (!string.IsNullOrEmpty(newAvatar.avatarName))
        {
            _avatarDictionary[newAvatar.avatarName] = newAvatar;
        }

        AssignToIdlePool(newAvatar, snapHiddenImmediately: spawnHiddenInCrowd);

        OnAvatarsChanged?.Invoke();
    }

    private Vector3 GetSpawnPosition(int index, out Team team, out PlayerRole role)
    {
        if (avatarSpawnPositions != null && avatarSpawnPositions.Count > 0)
        {
            PlayerPos slot = avatarSpawnPositions[index % avatarSpawnPositions.Count];
            team = slot.team;
            role = slot.role;

            float groundY = slot.transform != null ? slot.transform.position.y : transform.position.y;
            if (TryGetRandomWalkablePoint(groundY, out Vector3 areaPoint))
            {
                return areaPoint;
            }

            return slot.transform != null ? slot.transform.position : transform.position;
        }

        team = (index % 2 == 0) ? Team.TeamA : Team.TeamB;
        role = PlayerRole.Attacker;

        float fallbackY = confettiSpawnPos != null ? confettiSpawnPos.position.y : -2.89f;
        if (TryGetRandomWalkablePoint(fallbackY, out Vector3 randomPoint))
        {
            return randomPoint;
        }

        Vector3 center = confettiSpawnPos != null ? confettiSpawnPos.position : Vector3.zero;
        if (NavMesh.SamplePosition(center, out NavMeshHit navHit, 10f, NavMesh.AllAreas))
        {
            return navHit.position;
        }

        return center;
    }

    public bool TryGetRandomWalkablePoint(float planeY, out Vector3 worldPoint)
    {
        float vx = UnityEngine.Random.Range(areaHorizontalMargin, 1f - areaHorizontalMargin);
        float vy = UnityEngine.Random.Range(areaBottomViewportY, areaTopViewportY);
        return TryGetAreaPoint(vx, vy, planeY, out worldPoint);
    }

    public bool TryGetViewportRay(float viewportX, float viewportY, out Ray ray)
    {
        Camera cam = Camera.main;
        if (cam != null)
        {
            ray = cam.ViewportPointToRay(new Vector3(viewportX, viewportY, 0f));
            return true;
        }

        ray = default;
        return false;
    }

    public bool TryGetAreaPoint(float viewportX, float viewportY, float planeY, out Vector3 worldPoint)
    {
        if (TryGetViewportRay(viewportX, viewportY, out Ray ray))
        {
            Plane groundPlane = new Plane(Vector3.up, new Vector3(0f, planeY, 0f));

            if (groundPlane.Raycast(ray, out float enter))
            {
                Vector3 hitPoint = ray.GetPoint(enter);
                if (NavMesh.SamplePosition(hitPoint, out NavMeshHit navHit, 8f, NavMesh.AllAreas))
                {
                    worldPoint = navHit.position;
                    return true;
                }
            }
        }

        worldPoint = Vector3.zero;
        return false;
    }

    public bool TryGetWorldPointAtViewportDepth(float viewportX, float viewportY, float worldZ, out Vector3 worldPoint)
    {
        if (TryGetViewportRay(viewportX, viewportY, out Ray ray) && Mathf.Abs(ray.direction.z) > 0.0001f)
        {
            float enter = (worldZ - ray.origin.z) / ray.direction.z;
            if (enter > 0.1f)
            {
                worldPoint = ray.GetPoint(enter);
                return true;
            }
        }

        worldPoint = Vector3.zero;
        return false;
    }

    public void ReshuffleAvatars()
    {
        for (int i = 0; i < avatars.Count; i++)
        {
            if (avatars[i] != null)
            {
                Destroy(avatars[i].gameObject);
            }
        }
        avatars.Clear();
        _avatarDictionary.Clear();
        _skiQueue.Clear();
        _readyForSkiLift.Clear();
        ClearCrowdGroups();

        for (int i = activeAvatars.Count - 1; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            (activeAvatars[i], activeAvatars[j]) = (activeAvatars[j], activeAvatars[i]);
        }

        for (int i = 0; i < activeAvatars.Count; i++)
        {
            SpawnAvatar(activeAvatars[i]);
        }

        OnAvatarsChanged?.Invoke();
    }

    public void ClearAll()
    {
        for (int i = 0; i < avatars.Count; i++)
        {
            if (avatars[i] != null)
            {
                Destroy(avatars[i].gameObject);
            }
        }
        avatars.Clear();
        activeAvatars.Clear();
        _avatarDictionary.Clear();
        _knownFileWriteTicks.Clear();
        _skiQueue.Clear();
        _readyForSkiLift.Clear();
        ClearCrowdGroups();

        OnAvatarsChanged?.Invoke();
    }

    IEnumerator FolderWatcher()
    {
        while (true)
        {
            TryAddExistingAvatars();
            yield return new WaitForSeconds(checkInterval);
        }
    }

    void TryAddExistingAvatars()
    {
        string[] files = GetFiles();
        if (files == null || files.Length == 0)
            return;

        // Spawn every newly added or updated image file without any avatar count limit.
        Array.Sort(files, (a, b) => File.GetLastWriteTime(a).CompareTo(File.GetLastWriteTime(b)));

        for (int i = 0; i < files.Length; i++)
        {
            string file = files[i];
            long writeTicks = File.GetLastWriteTime(file).Ticks;

            if (_knownFileWriteTicks.TryGetValue(file, out long previousTicks))
            {
                if (previousTicks == writeTicks)
                    continue;

                _knownFileWriteTicks[file] = writeTicks;
                string updatedName = Path.GetFileNameWithoutExtension(file).Split('_')[0];
                if (_avatarDictionary.TryGetValue(updatedName, out Avatar existingAvatar) && existingAvatar != null)
                {
                    existingAvatar.rend.material.mainTexture = LoadTexture(file);
                }
                continue;
            }

            _knownFileWriteTicks[file] = writeTicks;
            SpawnAvatar(file);
            activeAvatars.Add(file);
        }
    }

    private string ResolveAvatarFolderPath()
    {
        List<string> candidates = new List<string>();

        string specialDesktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
        if (!string.IsNullOrEmpty(specialDesktop))
        {
            candidates.Add(Path.Combine(specialDesktop, folderName));
        }

        string desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (!string.IsNullOrEmpty(desktopDir))
        {
            candidates.Add(Path.Combine(desktopDir, folderName));
        }

        string oneDriveRoot = Environment.GetEnvironmentVariable("OneDrive");
        if (!string.IsNullOrEmpty(oneDriveRoot))
        {
            candidates.Add(Path.Combine(oneDriveRoot, "Desktop", folderName));
        }

        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(userProfile))
        {
            candidates.Add(Path.Combine(userProfile, "OneDrive", "Desktop", folderName));
            // Non-OneDrive local Desktop fallback
            candidates.Add(Path.Combine(userProfile, "Desktop", folderName));
        }

        for (int i = 0; i < candidates.Count; i++)
        {
            if (Directory.Exists(candidates[i]))
            {
                return candidates[i];
            }
        }

        return candidates.Count > 0 ? candidates[0] : folderName;
    }

    string[] GetFiles()
    {
        if (string.IsNullOrEmpty(folderPath) || !Directory.Exists(folderPath))
        {
            folderPath = ResolveAvatarFolderPath();
        }

        if (string.IsNullOrEmpty(folderPath) || !Directory.Exists(folderPath))
            return null;

        return Directory.GetFiles(folderPath)
            .Where(f =>
            {
                string ext = Path.GetExtension(f).ToLower();
                return ext == ".png" || ext == ".jpg" || ext == ".jpeg";
            })
            .ToArray();
    }

    Texture2D LoadTexture(string file)
    {
        byte[] data = File.ReadAllBytes(file);

        Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!tex.LoadImage(data))
        {
            Debug.LogWarning("Failed to load image: " + file);
            return null;
        }

        Debug.Log("Updated texture: " + Path.GetFileName(file));
        return tex;
    }

    [ContextMenu("Spawn Avatar")]
    public void SpawnAvatarFromEditor()
    {
        SpawnAvatar();
    }

    [ContextMenu("Spawn All")]
    public void SpawnAllAvatarFromEditor()
    {
        int count = Mathf.Max(1, avatarSpawnPositions.Count);
        for (int i = 0; i < count; i++)
        {
            SpawnAvatar();
        }
    }

    public List<string> GetActiveAvatarNames()
    {
        return _avatarDictionary.Keys.ToList();
    }

    public Transform GetRandomOtherAvatarTransform(Component requester)
    {
        List<Transform> candidates = new List<Transform>();

        foreach (Avatar avatar in avatars)
        {
            if (avatar != null && avatar != requester && avatar.IsOutsideVisible)
            {
                candidates.Add(avatar.transform);
            }
        }

        if (candidates.Count == 0)
            return null;

        return candidates[UnityEngine.Random.Range(0, candidates.Count)];
    }

    public void HandleEmote(string name, string emote)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(emote))
            return;

        string targetName = name.Trim();
        string command = emote.Trim();

        if (targetName.Equals("all", StringComparison.OrdinalIgnoreCase) || targetName == "*")
        {
            foreach (Avatar avatar in avatars)
            {
                if (avatar != null)
                {
                    ActivateAvatarFromWebSocket(avatar);
                    avatar.PlayEmote(command);
                }
            }
            return;
        }

        if (_avatarDictionary.TryGetValue(targetName, out Avatar targetAvatar))
        {
            if (targetAvatar != null)
            {
                ActivateAvatarFromWebSocket(targetAvatar);
                targetAvatar.PlayEmote(command);
            }
        }
        else
        {
            Debug.LogWarning("Avatar " + targetName + " not found in dictionary!");
        }
    }

    private void EnsureIdleGroupContainers()
    {
        int desiredGroups = Mathf.Max(1, idleOutsideGroupCount);
        while (_idleOutsideGroups.Count < desiredGroups)
        {
            _idleOutsideGroups.Add(new List<Avatar>());
        }
    }

    private void ClearCrowdGroups()
    {
        for (int i = 0; i < _idleOutsideGroups.Count; i++)
        {
            _idleOutsideGroups[i].Clear();
        }
        _idleCrowd.Clear();
        _activeCommandAvatars.Clear();
        _nextSwapGroupIndex = 0;
    }

    private bool HasOpenIdleOutsideSlot()
    {
        EnsureIdleGroupContainers();
        int maxPerGroup = Mathf.Max(1, idleOutsideGroupSize);
        for (int i = 0; i < _idleOutsideGroups.Count; i++)
        {
            if (_idleOutsideGroups[i].Count < maxPerGroup)
                return true;
        }
        return false;
    }

    private int FindSmallestOpenIdleOutsideGroup()
    {
        EnsureIdleGroupContainers();
        int maxPerGroup = Mathf.Max(1, idleOutsideGroupSize);
        int bestIdx = -1;
        int bestCount = int.MaxValue;

        for (int i = 0; i < _idleOutsideGroups.Count; i++)
        {
            int count = _idleOutsideGroups[i].Count;
            if (count < maxPerGroup && count < bestCount)
            {
                bestCount = count;
                bestIdx = i;
            }
        }

        return bestIdx;
    }

    private void RemoveFromIdleGroups(Avatar avatar)
    {
        for (int i = 0; i < _idleOutsideGroups.Count; i++)
        {
            _idleOutsideGroups[i].Remove(avatar);
        }
        _idleCrowd.Remove(avatar);
    }

    private Vector3 GetIdleCrowdHideWorldPoint(float planeY)
    {
        if (TryGetAreaPoint(idleCrowdHideViewport.x, idleCrowdHideViewport.y, planeY, out Vector3 worldPoint))
        {
            return worldPoint;
        }

        return new Vector3(-13.5f, planeY, 2.5f);
    }

    private void AssignToIdlePool(Avatar avatar, bool snapHiddenImmediately)
    {
        if (avatar == null)
            return;

        _activeCommandAvatars.Remove(avatar);
        RemoveFromIdleGroups(avatar);

        int openGroup = FindSmallestOpenIdleOutsideGroup();
        if (openGroup >= 0)
        {
            _idleOutsideGroups[openGroup].Add(avatar);
            avatar.EnterIdleOutside(openGroup);
        }
        else
        {
            if (!_idleCrowd.Contains(avatar))
            {
                _idleCrowd.Add(avatar);
            }
            avatar.EnterIdleCrowd(GetIdleCrowdHideWorldPoint(avatar.originalY), snapHiddenImmediately);
        }
    }

    private void ActivateAvatarFromWebSocket(Avatar avatar)
    {
        if (avatar == null)
            return;

        bool cameFromIdleOutside = avatar.crowdState == AvatarCrowdState.IdleOutside;
        RemoveFromIdleGroups(avatar);
        _activeCommandAvatars.Add(avatar);
        avatar.MarkActiveFromWebSocket();

        if (cameFromIdleOutside)
        {
            TopUpIdleOutsideGroups();
        }
    }

    private void TopUpIdleOutsideGroups()
    {
        if (_idleCrowd.Count == 0)
            return;

        while (_idleCrowd.Count > 0)
        {
            int openGroup = FindSmallestOpenIdleOutsideGroup();
            if (openGroup < 0)
                break;

            Avatar promoted = _idleCrowd[0];
            _idleCrowd.RemoveAt(0);

            if (promoted == null || !promoted.gameObject.activeInHierarchy)
                continue;

            _idleOutsideGroups[openGroup].Add(promoted);
            Vector3? walkOutPoint = TryGetRandomWalkablePoint(promoted.originalY, out Vector3 pt) ? pt : (Vector3?)null;
            promoted.EnterIdleOutside(openGroup, walkOutPoint);
        }
    }

    private IEnumerator IdleTimeoutWatcher()
    {
        while (true)
        {
            yield return new WaitForSeconds(1f);

            float timeout = Mathf.Max(5f, commandIdleTimeout);
            List<Avatar> expired = null;

            foreach (Avatar avatar in _activeCommandAvatars)
            {
                if (avatar == null || !avatar.gameObject.activeInHierarchy)
                {
                    if (expired == null) expired = new List<Avatar>();
                    expired.Add(avatar);
                    continue;
                }

                if (!avatar.IsPerformingBehavior && Time.time - avatar.lastWebSocketCommandTime >= timeout)
                {
                    if (expired == null) expired = new List<Avatar>();
                    expired.Add(avatar);
                }
            }

            if (expired != null)
            {
                for (int i = 0; i < expired.Count; i++)
                {
                    Avatar avatar = expired[i];
                    _activeCommandAvatars.Remove(avatar);
                    if (avatar != null && avatar.gameObject.activeInHierarchy)
                    {
                        AssignToIdlePool(avatar, snapHiddenImmediately: false);
                    }
                }
            }

            TopUpIdleOutsideGroups();
        }
    }

    private IEnumerator IdleGroupSwapWatcher()
    {
        while (true)
        {
            yield return new WaitForSeconds(Mathf.Max(5f, idleSwapInterval));

            EnsureIdleGroupContainers();
            _idleCrowd.RemoveAll(a => a == null || !a.gameObject.activeInHierarchy);

            if (_idleCrowd.Count == 0 || _idleOutsideGroups.Count == 0)
                continue;

            int groupIdx = _nextSwapGroupIndex % _idleOutsideGroups.Count;
            _nextSwapGroupIndex = (_nextSwapGroupIndex + 1) % _idleOutsideGroups.Count;

            List<Avatar> group = _idleOutsideGroups[groupIdx];
            group.RemoveAll(a => a == null || !a.gameObject.activeInHierarchy);

            int swapCount = Mathf.Min(group.Count, _idleCrowd.Count);
            if (swapCount <= 0)
                continue;

            // Snapshot the outgoing avatars; they stay IdleOutside until they physically arrive
            // at the ski rental house and swap one-for-one with a sleeping idleCrowd avatar.
            List<Avatar> outgoing = new List<Avatar>(swapCount);
            for (int i = 0; i < group.Count && outgoing.Count < swapCount; i++)
            {
                Avatar candidate = group[i];
                if (candidate != null && candidate.crowdState == AvatarCrowdState.IdleOutside)
                {
                    outgoing.Add(candidate);
                }
            }

            for (int i = 0; i < outgoing.Count; i++)
            {
                Avatar avatar = outgoing[i];
                avatar.BeginReturnToHouseForSwap(groupIdx, GetIdleCrowdHideWorldPoint(avatar.originalY));
            }

            if (outgoing.Count > 0)
            {
                Debug.Log($"Dispatched {outgoing.Count} avatars from idleOutside group {groupIdx} to walk to the ski rental house and swap with idleCrowd.");
            }
        }
    }

    public void CompleteIdleSwapAtHouse(Avatar outgoingAvatar, int swapGroupIndex, Vector3 exactHidePoint)
    {
        if (outgoingAvatar == null || !outgoingAvatar.gameObject.activeInHierarchy)
            return;

        if (outgoingAvatar.crowdState == AvatarCrowdState.Active)
            return;

        EnsureIdleGroupContainers();
        _idleCrowd.RemoveAll(a => a == null || !a.gameObject.activeInHierarchy);

        Avatar incomingAvatar = null;
        for (int i = 0; i < _idleCrowd.Count; i++)
        {
            Avatar candidate = _idleCrowd[i];
            if (candidate != null && candidate != outgoingAvatar && candidate.gameObject.activeInHierarchy)
            {
                incomingAvatar = candidate;
                break;
            }
        }

        if (incomingAvatar != null)
        {
            RemoveFromIdleGroups(incomingAvatar);
            RemoveFromIdleGroups(outgoingAvatar);

            _idleCrowd.Add(outgoingAvatar);
            outgoingAvatar.EnterIdleCrowd(exactHidePoint, snapImmediately: true);

            int targetGroup = (swapGroupIndex >= 0 && swapGroupIndex < _idleOutsideGroups.Count)
                ? swapGroupIndex
                : Mathf.Max(0, FindSmallestOpenIdleOutsideGroup());

            _idleOutsideGroups[targetGroup].Add(incomingAvatar);
            Vector3? walkOutPoint = TryGetRandomWalkablePoint(incomingAvatar.originalY, out Vector3 pt) ? pt : (Vector3?)null;
            incomingAvatar.EnterIdleOutside(targetGroup, walkOutPoint);
        }
        else
        {
            // No idleCrowd avatar left to trade with; keep outside if this slot still belongs outside.
            if (swapGroupIndex >= 0 && swapGroupIndex < _idleOutsideGroups.Count && _idleOutsideGroups[swapGroupIndex].Contains(outgoingAvatar))
            {
                Vector3? walkOutPoint = TryGetRandomWalkablePoint(outgoingAvatar.originalY, out Vector3 pt) ? pt : (Vector3?)null;
                outgoingAvatar.EnterIdleOutside(swapGroupIndex, walkOutPoint);
            }
            else
            {
                AssignToIdlePool(outgoingAvatar, snapHiddenImmediately: true);
            }
        }
    }

    public int RegisterForSkiQueue(Avatar avatar)
    {
        if (avatar == null)
            return 0;

        if (!_skiQueue.Contains(avatar))
        {
            _skiQueue.Add(avatar);
        }

        return _skiQueue.IndexOf(avatar);
    }

    public void MarkReadyForSkiLift(Avatar avatar)
    {
        if (avatar == null)
            return;

        if (!_skiQueue.Contains(avatar))
        {
            _skiQueue.Add(avatar);
        }

        _readyForSkiLift.Add(avatar);
    }

    public void LeaveSkiQueue(Avatar avatar)
    {
        if (avatar == null)
            return;

        _skiQueue.Remove(avatar);
        _readyForSkiLift.Remove(avatar);
    }

    public int GetSkiQueueIndex(Avatar avatar)
    {
        return avatar != null ? _skiQueue.IndexOf(avatar) : -1;
    }

    public Vector3 GetSkiHouseGatherWorldPoint(float planeY)
    {
        if (TryGetAreaPoint(skiQueueHeadViewport.x, skiQueueHeadViewport.y, planeY, out Vector3 worldPoint))
        {
            return worldPoint;
        }

        return new Vector3(-13.5f, planeY, 2.5f);
    }

    public Vector2 GetSkiQueueSlotViewport(int queueIndex)
    {
        // All skiers gather at the exact house coordinate so they can be cleanly hidden/cropped
        // and only board the lift after physically reaching the house.
        return skiQueueHeadViewport;
    }

    private IEnumerator SkiLiftBatchWatcher()
    {
        while (true)
        {
            yield return new WaitForSeconds(Mathf.Max(1f, skiLiftBatchInterval));

            _skiQueue.RemoveAll(a => a == null || !a.gameObject.activeInHierarchy);
            _readyForSkiLift.RemoveWhere(a => a == null || !a.gameObject.activeInHierarchy);

            if (_skiQueue.Count == 0 || _readyForSkiLift.Count == 0)
                continue;

            int maxBatch = Mathf.Max(1, skiLiftBatchSize);
            List<Avatar> batch = new List<Avatar>(maxBatch);

            for (int i = 0; i < _skiQueue.Count && batch.Count < maxBatch; i++)
            {
                Avatar candidate = _skiQueue[i];
                if (candidate == null || !candidate.gameObject.activeInHierarchy)
                    continue;

                Vector3 housePoint = GetSkiHouseGatherWorldPoint(candidate.originalY);
                if (_readyForSkiLift.Contains(candidate) && candidate.HasReachedSkiHouse(housePoint))
                {
                    batch.Add(candidate);
                }
            }

            if (batch.Count == 0)
                continue;

            for (int i = 0; i < batch.Count; i++)
            {
                Avatar rider = batch[i];
                _skiQueue.Remove(rider);
                _readyForSkiLift.Remove(rider);
                rider.ApproveSkiLiftBoarding(i * Mathf.Max(0f, skiLiftBatchStagger));
            }

            Debug.Log($"Ski Lift departed with {batch.Count} avatar(s). Remaining in queue: {_skiQueue.Count}");
        }
    }
}
