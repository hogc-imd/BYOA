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
    [Tooltip("Optional stylized 3D full-body avatar prefab (press B in Play Mode or use Context Menu to spawn alongside 2D avatars).")]
    public GameObject Avatar3DPrefab;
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
    [Range(0f, 0.5f)] public float areaBottomViewportY = 0.26f;
    [Range(0.1f, 0.9f)] public float areaTopViewportY = 0.38f;
    [Tooltip("Dips the walkable snow area right of center (vx 0.44..0.82) along the foreground ridge and carves NavMesh obstacles over the background valley so avatars never float over the distant hills/trees.")]
    public bool enableValleyDip = true;
    public bool rebuildNavMeshOnStart = true;

    [Header("Reference Overlay")]
    public GameObject referenceBackground;
    [Tooltip("Shows the reference background in the Unity Editor (test mode). Automatically switched off in player builds.")]
    public bool showReferenceBackground = true;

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
    [Tooltip("Maximum number of avatars carried in one cable car cabin batch.")]
    public int skiLiftBatchSize = 10;
    [Tooltip("Interval in seconds between cable car cabin departures.")]
    public float skiLiftBatchInterval = 8f;
    [Tooltip("Small stagger in seconds when dropping riders out of the cable car at the top of the slope.")]
    public float skiLiftBatchStagger = 0.08f;
    [Tooltip("Duration (in seconds) of the cable car ride along the cables from the house to the drop-off point above the ski slope.")]
    public float cableCarRideDuration = 10f;
    [Tooltip("Seconds the cable car pauses above the ski start point while avatars drop off before continuing off-screen along the cable.")]
    public float cableCarDropStopDuration = 1f;
    [Tooltip("Scale multiplier for the procedural cable car cabin.")]
    public float cableCarScale = 1.0f;
    [Tooltip("Forward pitch (degrees) tilting the cable car cabin toward the camera so avatars inside are clearly visible.")]
    [Range(0f, 45f)]
    public float cableCarFrontTilt = 30f;
    [Tooltip("Viewport coordinate (x, y) at the base/front doorway of the left ski rental house that avatars walk to first before entering or exiting the building.")]
    public Vector2 skiHouseEntranceViewport = new Vector2(0.115f, 0.38f);
    [Tooltip("Exact viewport coordinate (x, y) inside the left ski rental house where skiers gather before boarding the cable car.")]
    public Vector2 skiQueueHeadViewport = new Vector2(0.115f, 0.565f);
    [Tooltip("Viewport coordinate (x, y) where the cable car exits from the upper area of the left ski rental house onto the overhead cable.")]
    public Vector2 cableStartViewport = new Vector2(0.135f, 0.680f);
    [Tooltip("Viewport coordinate (x, y) of the midpoint along the straight overhead cable.")]
    public Vector2 cableMidPoleViewport = new Vector2(0.425f, 0.720f);
    [Tooltip("Viewport coordinate (x, y) along the overhead cable right above the ski slope starting point where the cable car stops.")]
    public Vector2 cableTopPoleViewport = new Vector2(0.714f, 0.760f);
    [Tooltip("When enabled, automatically stops the cable car along the cable line directly above cableSlopeDropViewport.x.")]
    public bool stopCableCarAboveSkiStart = true;
    [Tooltip("Viewport coordinate (x, y) at the top of the ski slope where skiers begin their smooth downhill arc.")]
    public Vector2 cableSlopeDropViewport = new Vector2(0.714f, 0.480f);

    [Header("Idle Crowd Management")]
    [Tooltip("Seconds without a WebSocket command before an active avatar returns to the idle pool.")]
    public float commandIdleTimeout = 60f;
    [Tooltip("Number of rotating idleOutside groups.")]
    public int idleOutsideGroupCount = 3;
    [Tooltip("Maximum avatars in each idleOutside group.")]
    public int idleOutsideGroupSize = 10;
    [Tooltip("Interval in seconds between swapping one idleOutside group with idleCrowd.")]
    public float idleSwapInterval = 60f;
    [Tooltip("Exact viewport coordinate (x, y) inside the left ski rental house where idleCrowd avatars hide.")]
    public Vector2 idleCrowdHideViewport = new Vector2(0.115f, 0.565f);

    [Header("House Cutout Mask")]
    [Tooltip("Enables an invisible depth-mask cutout matching the left house outline so avatars disappear smoothly as they step inside.")]
    public bool enableHouseCutoutMask = true;
    [Tooltip("Camera-space depth offset behind the doorway floor before the mask clips avatars (keeps avatars walking in front of the house 100% visible).")]
    public float houseMaskDepthBehindDoorway = 0.30f;
    [Tooltip("Viewport-space polygon tracing the left ski rental house silhouette (clockwise). Editable in Inspector and visible in Scene View.")]
    public Vector2[] houseOutlineViewport = new Vector2[]
    {
        new Vector2(0.083f, 0.370f),
        new Vector2(0.083f, 0.480f),
        new Vector2(0.076f, 0.495f),
        new Vector2(0.118f, 0.705f),
        new Vector2(0.134f, 0.705f),
        new Vector2(0.176f, 0.488f),
        new Vector2(0.171f, 0.468f),
        new Vector2(0.165f, 0.395f),
        new Vector2(0.135f, 0.388f)
    };
    [Tooltip("Draws the house cutout polygon outline in the Unity Scene View for easy alignment.")]
    public bool showHouseMaskGizmo = true;

    private HouseCutoutMask _houseCutoutMask;

    private class DormantAvatarRecord
    {
        public string filePath;
        public string fileName;
        public string avatarId;
        public string avatarName;
        public bool is3D;
        public Team team;
        public PlayerRole role;
        public byte[] cachedBytes;
    }

    private class CachedAssetBytes
    {
        public long writeTicks;
        public byte[] bytes;
    }

    private readonly Dictionary<string, CachedAssetBytes> _cachedAssetBytes = new Dictionary<string, CachedAssetBytes>(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, long> _knownFileWriteTicks = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Avatar> _avatarDictionary = new Dictionary<string, Avatar>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Avatar> _avatarById = new Dictionary<string, Avatar>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Avatar> _avatarByFile = new Dictionary<string, Avatar>(StringComparer.OrdinalIgnoreCase);
    private readonly List<Avatar> _skiQueue = new List<Avatar>();
    private readonly HashSet<Avatar> _readyForSkiLift = new HashSet<Avatar>();
    private readonly List<GameObject> _activeCableCars = new List<GameObject>();
    private readonly List<List<Avatar>> _idleOutsideGroups = new List<List<Avatar>>();
    private readonly List<DormantAvatarRecord> _dormantIdleCrowd = new List<DormantAvatarRecord>();
    private readonly HashSet<Avatar> _retiringToHouse = new HashSet<Avatar>();
    private readonly HashSet<Avatar> _activeCommandAvatars = new HashSet<Avatar>();
    private int _nextSwapGroupIndex = 0;
    private int _spawnSlotCounter = 0;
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

#if !UNITY_EDITOR
        Application.runInBackground = true;
        EnforceBuildResolution();
#endif

        EnsureIdleGroupContainers();

        folderPath = ResolveAvatarFolderPath();
        Debug.Log("Watching avatar folder: " + folderPath);

        if (referenceBackground == null)
        {
            referenceBackground = GameObject.Find("ReferenceBackground");
        }

        if (referenceBackground != null)
        {
#if UNITY_EDITOR
            referenceBackground.SetActive(showReferenceBackground);
#else
            referenceBackground.SetActive(false);
#endif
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

        SetupHouseCutoutMask();
        SetupValleyDipNavObstacles();
    }

    /// <summary>
    /// Computes the valid walkable viewport Y range [minVy, maxVy] for a given horizontal viewport X,
    /// dipping smoothly along the foreground snow contour right of center (vx 0.44..0.82) so avatars
    /// never float over the distant valley and pine trees.
    /// </summary>
    public void GetWalkableViewportYBounds(float vx, out float minVy, out float maxVy)
    {
        minVy = areaBottomViewportY;
        maxVy = areaTopViewportY;

        if (!enableValleyDip || vx <= 0.44f || vx >= 0.82f)
            return;

        // Verified foreground ridge knots (in TryGetAreaPoint viewport coordinates, ~0.036 above visual feet)
        float[] kx = { 0.44f, 0.50f, 0.58f, 0.68f, 0.75f, 0.82f };
        float[] kTop = { areaTopViewportY, 0.335f, 0.310f, 0.270f, 0.315f, areaTopViewportY };
        float[] kBot = { areaBottomViewportY, 0.245f, 0.235f, 0.215f, 0.235f, areaBottomViewportY };

        for (int i = 0; i < kx.Length - 1; i++)
        {
            if (vx >= kx[i] && vx <= kx[i + 1])
            {
                float t = (vx - kx[i]) / Mathf.Max(0.0001f, kx[i + 1] - kx[i]);
                maxVy = Mathf.Lerp(kTop[i], kTop[i + 1], t);
                minVy = Mathf.Lerp(kBot[i], kBot[i + 1], t);
                return;
            }
        }
    }

    private void SetupValleyDipNavObstacles()
    {
        Transform existing = transform.Find("ValleyDipNavObstacles");
        if (existing != null)
        {
            Destroy(existing.gameObject);
        }

        if (!enableValleyDip)
            return;

        GameObject root = new GameObject("ValleyDipNavObstacles");
        root.transform.SetParent(transform, false);

        // Carve 6 invisible NavMeshObstacle boxes directly behind the dipped snow ridge (vx 0.46..0.80)
        // so NavMeshAgents walking between left and right automatically dip down along the foreground snow.
        float[] edges = { 0.46f, 0.51f, 0.57f, 0.63f, 0.69f, 0.74f, 0.80f };
        const float obstacleDepth = 12.0f;

        for (int i = 0; i < edges.Length - 1; i++)
        {
            float vxA = edges[i];
            float vxB = edges[i + 1];
            float vxMid = (vxA + vxB) * 0.5f;

            GetWalkableViewportYBounds(vxMid, out _, out float maxVy);
            if (!TryGetAreaPoint(vxMid, maxVy, -2.18f, out Vector3 ridgeMid))
                continue;
            if (!TryGetAreaPoint(vxA, maxVy, -2.18f, out Vector3 ridgeA))
                continue;
            if (!TryGetAreaPoint(vxB, maxVy, -2.18f, out Vector3 ridgeB))
                continue;

            float spanW = Mathf.Max(1.0f, Mathf.Abs(ridgeB.x - ridgeA.x) + 0.45f);
            float frontZ = ridgeMid.z + 0.25f;

            GameObject obsGo = new GameObject("ValleyDipObs_" + i);
            obsGo.transform.SetParent(root.transform, false);
            obsGo.transform.position = new Vector3((ridgeA.x + ridgeB.x) * 0.5f, ridgeMid.y + 1.0f, frontZ + obstacleDepth * 0.5f);

            NavMeshObstacle obs = obsGo.AddComponent<NavMeshObstacle>();
            obs.shape = NavMeshObstacleShape.Box;
            obs.size = new Vector3(spanW, 4.0f, obstacleDepth);
            obs.carving = true;
            obs.carveOnlyStationary = true;
        }
    }

    private void SetupHouseCutoutMask()
    {
        if (_houseCutoutMask == null)
        {
            _houseCutoutMask = FindFirstObjectByType<HouseCutoutMask>();
        }

        if (_houseCutoutMask == null)
        {
            GameObject maskObj = new GameObject("HouseCutoutMask");
            maskObj.transform.SetParent(transform, false);
            _houseCutoutMask = maskObj.AddComponent<HouseCutoutMask>();
        }

        _houseCutoutMask.Configure(houseOutlineViewport, houseMaskDepthBehindDoorway, enableHouseCutoutMask);
    }

    private void OnValidate()
    {
        if (Application.isPlaying && _houseCutoutMask != null)
        {
            _houseCutoutMask.Configure(houseOutlineViewport, houseMaskDepthBehindDoorway, enableHouseCutoutMask);
        }
    }

    private void OnDrawGizmos()
    {
        if (!showHouseMaskGizmo || houseOutlineViewport == null || houseOutlineViewport.Length < 3)
            return;

        Camera cam = Camera.main;
        if (cam == null)
            return;

        float gizmoDepth = 24.30f;
        Gizmos.color = new Color(0.15f, 0.95f, 1.0f, 0.9f);
        for (int i = 0; i < houseOutlineViewport.Length; i++)
        {
            Vector2 vpA = houseOutlineViewport[i];
            Vector2 vpB = houseOutlineViewport[(i + 1) % houseOutlineViewport.Length];
            Vector3 ptA = cam.ViewportToWorldPoint(new Vector3(vpA.x, vpA.y, gizmoDepth));
            Vector3 ptB = cam.ViewportToWorldPoint(new Vector3(vpB.x, vpB.y, gizmoDepth));
            Gizmos.DrawLine(ptA, ptB);
        }
    }

    void Start()
    {
        TryAddExistingAvatars(isInitialStartupScan: true);
        StartCoroutine(FolderWatcher());
        StartCoroutine(SkiLiftBatchWatcher());
        StartCoroutine(IdleTimeoutWatcher());
        StartCoroutine(IdleGroupSwapWatcher());
    }

    private float _nextResolutionCheckTime;

    private void EnforceBuildResolution()
    {
        int targetW = Mathf.Max(640, Mathf.RoundToInt(targetResolution.x));
        int targetH = Mathf.Max(240, Mathf.RoundToInt(targetResolution.y));
        if (Screen.width != targetW || Screen.height != targetH || Screen.fullScreenMode != FullScreenMode.Windowed)
        {
            Screen.SetResolution(targetW, targetH, FullScreenMode.Windowed);
        }
    }

    public void Update()
    {
#if !UNITY_EDITOR
        if (Time.unscaledTime >= _nextResolutionCheckTime)
        {
            _nextResolutionCheckTime = Time.unscaledTime + 1.0f;
            EnforceBuildResolution();
        }
#endif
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
        if (Input.GetKeyDown(KeyCode.B))
        {
            Spawn3DAvatar();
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
            avatars[i].PlayAnimation("Idle");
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

    private float GetDefaultGroundPlaneY()
    {
        if (avatarSpawnPositions != null && avatarSpawnPositions.Count > 0 && avatarSpawnPositions[0].transform != null)
        {
            return avatarSpawnPositions[0].transform.position.y;
        }
        return confettiSpawnPos != null ? confettiSpawnPos.position.y : -2.89f;
    }

    private DormantAvatarRecord CreateDormantRecordFromFile(string file, Team team, PlayerRole role)
    {
        bool is3DFile = !string.IsNullOrEmpty(file) && file.EndsWith(".av3d", StringComparison.OrdinalIgnoreCase);
        string fileName = !string.IsNullOrEmpty(file) ? Path.GetFileName(file) : "";
        string avatarId = !string.IsNullOrEmpty(file) ? Path.GetFileNameWithoutExtension(file) : ("AVATAR_" + (++_spawnSlotCounter));
        string avatarName = !string.IsNullOrEmpty(avatarId) ? avatarId.Split('_')[0] : "AVATAR";
        byte[] cachedBytes = null;
        if (!string.IsNullOrEmpty(file) && _cachedAssetBytes.TryGetValue(file, out CachedAssetBytes cached))
        {
            cachedBytes = cached.bytes;
        }
        return new DormantAvatarRecord
        {
            filePath = file,
            fileName = fileName,
            avatarId = avatarId,
            avatarName = avatarName,
            is3D = is3DFile,
            team = team,
            role = role,
            cachedBytes = cachedBytes
        };
    }

    private DormantAvatarRecord CreateDormantRecordFromAvatar(Avatar avatar)
    {
        string resolvedPath = ResolveExistingAvatarFilePath(
            avatar.avatarSourceFilePath,
            avatar.avatarFileName,
            avatar.avatarId);

        byte[] cachedBytes = null;
        if (!string.IsNullOrEmpty(resolvedPath) && _cachedAssetBytes.TryGetValue(resolvedPath, out CachedAssetBytes cached))
        {
            cachedBytes = cached.bytes;
        }
        else if (!string.IsNullOrEmpty(avatar.avatarSourceFilePath) &&
                 _cachedAssetBytes.TryGetValue(avatar.avatarSourceFilePath, out CachedAssetBytes cachedOrig))
        {
            cachedBytes = cachedOrig.bytes;
        }

        return new DormantAvatarRecord
        {
            filePath = !string.IsNullOrEmpty(resolvedPath) ? resolvedPath : avatar.avatarSourceFilePath,
            fileName = avatar.avatarFileName,
            avatarId = avatar.avatarId,
            avatarName = avatar.avatarName,
            is3D = avatar.Is3DAvatar,
            team = avatar.team,
            role = avatar.role,
            cachedBytes = cachedBytes
        };
    }

    private string ResolveExistingAvatarFilePath(string filePath, string fileName, string avatarId)
    {
        if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath))
            return filePath;

        if (string.IsNullOrEmpty(folderPath) || !Directory.Exists(folderPath))
        {
            folderPath = ResolveAvatarFolderPath();
        }

        if (!string.IsNullOrEmpty(folderPath) && Directory.Exists(folderPath))
        {
            if (!string.IsNullOrEmpty(fileName))
            {
                string direct = Path.Combine(folderPath, fileName);
                if (File.Exists(direct))
                    return direct;
            }

            if (!string.IsNullOrEmpty(avatarId))
            {
                string av3dPath = Path.Combine(folderPath, avatarId + ".av3d");
                if (File.Exists(av3dPath))
                    return av3dPath;
            }

            string[] files = GetFiles();
            if (files != null && files.Length > 0)
            {
                if (!string.IsNullOrEmpty(avatarId))
                {
                    for (int i = 0; i < files.Length; i++)
                    {
                        if (string.Equals(Path.GetFileNameWithoutExtension(files[i]), avatarId, StringComparison.OrdinalIgnoreCase))
                            return files[i];
                    }
                }

                if (!string.IsNullOrEmpty(fileName))
                {
                    for (int i = 0; i < files.Length; i++)
                    {
                        if (string.Equals(Path.GetFileName(files[i]), fileName, StringComparison.OrdinalIgnoreCase))
                            return files[i];
                    }
                }
            }
        }

        return null;
    }

    private void ForgetDeletedAvatarFile(string filePath)
    {
        if (string.IsNullOrEmpty(filePath))
            return;

        _knownFileWriteTicks.Remove(filePath);
        _cachedAssetBytes.Remove(filePath);
        activeAvatars.RemoveAll(f => string.Equals(f, filePath, StringComparison.OrdinalIgnoreCase));
    }

    private void PermanentlyRemoveAvatar(Avatar avatar, bool notifyAndReconcile = true)
    {
        if (avatar == null)
            return;

        string sourcePath = avatar.avatarSourceFilePath;
        string avatarId = avatar.avatarId;
        string avatarName = avatar.avatarName;

        UnregisterLiveAvatar(avatar);
        ForgetDeletedAvatarFile(sourcePath);

        for (int i = _dormantIdleCrowd.Count - 1; i >= 0; i--)
        {
            DormantAvatarRecord rec = _dormantIdleCrowd[i];
            if (rec == null)
            {
                _dormantIdleCrowd.RemoveAt(i);
                continue;
            }

            bool sameId = !string.IsNullOrEmpty(avatarId) &&
                          string.Equals(rec.avatarId, avatarId, StringComparison.OrdinalIgnoreCase);
            bool samePath = !string.IsNullOrEmpty(sourcePath) &&
                            string.Equals(rec.filePath, sourcePath, StringComparison.OrdinalIgnoreCase);
            if (sameId || samePath)
            {
                _dormantIdleCrowd.RemoveAt(i);
            }
        }

        if (avatar.gameObject != null)
        {
            avatar.gameObject.SetActive(false);
            Destroy(avatar.gameObject);
        }

        Debug.Log($"[AvatarAsset] Despawned deleted avatar '{avatarName}' (file missing: '{sourcePath}').");

        if (notifyAndReconcile)
        {
            ReconcileIdleOutsideCount();
            OnAvatarsChanged?.Invoke();
        }
    }

    private bool TryGetAssetBytes(string filePath, byte[] fallbackBytes, out byte[] resultBytes)
    {
        resultBytes = null;

        if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath))
        {
            long currentTicks = 0;
            try
            {
                currentTicks = File.GetLastWriteTime(filePath).Ticks;
            }
            catch
            {
                currentTicks = 0;
            }

            if (currentTicks != 0 &&
                _cachedAssetBytes.TryGetValue(filePath, out CachedAssetBytes cached) &&
                cached != null &&
                cached.writeTicks == currentTicks &&
                cached.bytes != null &&
                cached.bytes.Length >= 16)
            {
                resultBytes = cached.bytes;
                return true;
            }

            try
            {
                byte[] diskBytes = Avatar3DRig.ReadAllBytesShared(filePath);
                if (diskBytes != null && diskBytes.Length >= 16)
                {
                    _cachedAssetBytes[filePath] = new CachedAssetBytes
                    {
                        writeTicks = currentTicks,
                        bytes = diskBytes
                    };
                    resultBytes = diskBytes;
                    return true;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[AvatarAsset] Transient read error for '{filePath}': {ex.Message}");
            }

            if (_cachedAssetBytes.TryGetValue(filePath, out CachedAssetBytes staleCached) &&
                staleCached != null && staleCached.bytes != null && staleCached.bytes.Length >= 16)
            {
                resultBytes = staleCached.bytes;
                return true;
            }
        }

        if (fallbackBytes != null && fallbackBytes.Length >= 16)
        {
            resultBytes = fallbackBytes;
            return true;
        }

        return false;
    }

    private bool TryApplyAvatarVisual(Avatar avatar, bool is3D, string resolvedFile, byte[] fallbackBytes)
    {
        if (avatar == null)
            return false;

        if (!TryGetAssetBytes(resolvedFile, fallbackBytes, out byte[] assetBytes))
            return false;

        if (is3D)
        {
            Avatar3DRig rig = avatar.rig3D != null ? avatar.rig3D : avatar.GetComponent<Avatar3DRig>();
            if (rig == null)
                return false;

            avatar.rig3D = rig;
            string meshName = !string.IsNullOrEmpty(resolvedFile)
                ? Path.GetFileNameWithoutExtension(resolvedFile)
                : (!string.IsNullOrEmpty(avatar.avatarId) ? avatar.avatarId : "DynamicAvatar3D");

            if (rig.LoadFromBytes(assetBytes, meshName))
            {
                avatar.RefreshRigReferences();
                return true;
            }
            return false;
        }
        else if (!avatar.Is3DAvatar && avatar.rend != null)
        {
            Texture2D tex = LoadTextureFromBytes(assetBytes, resolvedFile);
            if (tex != null)
            {
                avatar.SetOwnedRuntimeTexture(tex);
                return true;
            }
            return false;
        }

        return false;
    }

    private IEnumerator RetryLoadAvatarAssetRoutine(
        Avatar avatar,
        bool is3D,
        string initialFilePath,
        string fileName,
        string avatarId,
        string avatarName,
        byte[] fallbackBytes)
    {
        const int maxAttempts = 8;
        for (int attempt = 1; attempt <= maxAttempts; attempt++)
        {
            yield return new WaitForSeconds(0.5f);

            if (avatar == null || !avatar.gameObject.activeInHierarchy)
                yield break;

            string resolved = ResolveExistingAvatarFilePath(initialFilePath, fileName, avatarId);
            if (string.IsNullOrEmpty(resolved) || !File.Exists(resolved))
            {
                // File has been deleted: despawn ASAP instead of leaving a placeholder behind.
                PermanentlyRemoveAvatar(avatar, notifyAndReconcile: true);
                yield break;
            }

            avatar.avatarSourceFilePath = resolved;
            if (string.IsNullOrEmpty(avatar.avatarFileName))
            {
                avatar.avatarFileName = Path.GetFileName(resolved);
            }

            if (TryApplyAvatarVisual(avatar, is3D, resolved, fallbackBytes))
            {
                Debug.Log($"[AvatarAsset] Recovered visual for '{avatar.avatarName}' from '{resolved}' on retry #{attempt}.");
                yield break;
            }
        }

        if (avatar != null && avatar.gameObject.activeInHierarchy)
        {
            Debug.LogWarning($"[AvatarAsset] Could not load custom asset for '{avatar.avatarName}' (path='{initialFilePath}', fileName='{fileName}', id='{avatarId}') after {maxAttempts} retries; despawning avatar.");
            PermanentlyRemoveAvatar(avatar, notifyAndReconcile: true);
        }
    }

    private Avatar InstantiateAvatarInstance(
        string file,
        bool is3D,
        Vector3 spawnPosition,
        Team team,
        PlayerRole role,
        string fallbackDisplayName = null,
        string fallbackAvatarId = null,
        string fallbackFileName = null,
        byte[] fallbackCachedBytes = null)
    {
        bool expectsFileAsset = !string.IsNullOrEmpty(file) || !string.IsNullOrEmpty(fallbackFileName);
        string resolvedFile = ResolveExistingAvatarFilePath(file, fallbackFileName, fallbackAvatarId);

        if (expectsFileAsset && (string.IsNullOrEmpty(resolvedFile) || !File.Exists(resolvedFile)))
        {
            // File was removed from wall_avatars: assume deleted and do not spawn a placeholder.
            ForgetDeletedAvatarFile(file);
            Debug.Log($"[AvatarAsset] Skipping spawn for '{(!string.IsNullOrEmpty(fallbackDisplayName) ? fallbackDisplayName : file)}' because its file no longer exists.");
            return null;
        }

        if (!is3D && !string.IsNullOrEmpty(resolvedFile) &&
            resolvedFile.EndsWith(".av3d", StringComparison.OrdinalIgnoreCase))
        {
            is3D = true;
        }

        GameObject prefabToSpawn = is3D
            ? (Avatar3DPrefab != null ? Avatar3DPrefab : Resources.Load<GameObject>("Avatar3D/Avatar3D"))
            : AvatarPrefab;

        if (prefabToSpawn == null)
        {
            Debug.LogWarning(is3D
                ? "Avatar3DPrefab is not assigned on GameManager and Resources/Avatar3D/Avatar3D was not found!"
                : "AvatarPrefab is not assigned on GameManager!");
            return null;
        }

        GameObject newAvatarObj = Instantiate(prefabToSpawn, spawnPosition, Quaternion.identity);
        Avatar newAvatar = newAvatarObj.GetComponent<Avatar>();
        if (newAvatar == null)
        {
            Destroy(newAvatarObj);
            return null;
        }

        avatars.Add(newAvatar);
        newAvatar.team = team;
        newAvatar.role = role;
        newAvatar.avatarSourceFilePath = resolvedFile;

        if (!string.IsNullOrEmpty(resolvedFile))
        {
            string fileName = Path.GetFileName(resolvedFile);
            string avatarId = Path.GetFileNameWithoutExtension(resolvedFile);
            string avatarName = avatarId.Split('_')[0];
            if (newAvatar.nameTag != null)
            {
                newAvatar.nameTag.text = avatarName;
            }
            newAvatar.avatarName = avatarName;
            newAvatar.avatarId = avatarId;
            newAvatar.avatarFileName = fileName;
        }
        else if (!string.IsNullOrEmpty(fallbackDisplayName))
        {
            newAvatar.avatarName = fallbackDisplayName;
            newAvatar.avatarId = !string.IsNullOrEmpty(fallbackAvatarId)
                ? fallbackAvatarId
                : (fallbackDisplayName + "_" + (++_spawnSlotCounter));
            newAvatar.avatarFileName = !string.IsNullOrEmpty(fallbackFileName) ? fallbackFileName : "";
            if (newAvatar.nameTag != null)
            {
                newAvatar.nameTag.text = fallbackDisplayName;
            }
        }

        if (expectsFileAsset)
        {
            bool loaded = TryApplyAvatarVisual(newAvatar, is3D, resolvedFile, fallbackCachedBytes);
            if (!loaded)
            {
                Debug.LogWarning($"[AvatarAsset] Initial load failed for '{newAvatar.avatarName}' (resolved='{resolvedFile}', orig='{file}', fileName='{fallbackFileName}'); scheduling automatic retry.");
                StartCoroutine(RetryLoadAvatarAssetRoutine(
                    newAvatar,
                    is3D,
                    resolvedFile,
                    !string.IsNullOrEmpty(newAvatar.avatarFileName) ? newAvatar.avatarFileName : fallbackFileName,
                    newAvatar.avatarId,
                    newAvatar.avatarName,
                    fallbackCachedBytes));
            }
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
        if (!string.IsNullOrEmpty(newAvatar.avatarId))
        {
            _avatarById[newAvatar.avatarId] = newAvatar;
        }
        if (!string.IsNullOrEmpty(newAvatar.avatarFileName))
        {
            _avatarByFile[newAvatar.avatarFileName] = newAvatar;
        }

        return newAvatar;
    }

    public void SpawnAvatar(string file = null, bool spawnAsActiveNewcomer = true)
    {
        bool is3DFile = !string.IsNullOrEmpty(file) &&
                        file.EndsWith(".av3d", StringComparison.OrdinalIgnoreCase);

        Vector3 spawnPosition = GetSpawnPosition(_spawnSlotCounter++, out Team team, out PlayerRole role);

        // During initial startup scan, any existing files beyond the 30 outside slots stay despawned
        // directly in _dormantIdleCrowd (zero GameObjects instantiated until needed).
        if (!spawnAsActiveNewcomer && !HasOpenIdleOutsideSlot())
        {
            if (!string.IsNullOrEmpty(file))
            {
                AddOrReplaceDormantRecord(CreateDormantRecordFromFile(file, team, role));
                OnAvatarsChanged?.Invoke();
            }
            return;
        }

        Avatar newAvatar = InstantiateAvatarInstance(file, is3DFile, spawnPosition, team, role);
        if (newAvatar == null)
            return;

        if (spawnAsActiveNewcomer)
        {
            // New users wander outside for at least commandIdleTimeout (60s) so they have time to act.
            ActivateAvatarFromWebSocket(newAvatar);
        }
        else
        {
            AssignToIdlePool(newAvatar, snapHiddenImmediately: false);
        }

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
        GetWalkableViewportYBounds(vx, out float minVy, out float maxVy);
        float vy = UnityEngine.Random.Range(minVy, maxVy);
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
        _avatarById.Clear();
        _avatarByFile.Clear();
        _skiQueue.Clear();
        _readyForSkiLift.Clear();
        CleanupCableCars();
        ClearCrowdGroups();

        for (int i = activeAvatars.Count - 1; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            (activeAvatars[i], activeAvatars[j]) = (activeAvatars[j], activeAvatars[i]);
        }

        for (int i = 0; i < activeAvatars.Count; i++)
        {
            SpawnAvatar(activeAvatars[i], spawnAsActiveNewcomer: false);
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
        _avatarById.Clear();
        _avatarByFile.Clear();
        _knownFileWriteTicks.Clear();
        _cachedAssetBytes.Clear();
        _skiQueue.Clear();
        _readyForSkiLift.Clear();
        CleanupCableCars();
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

    public void TriggerImmediateFolderScan()
    {
        TryAddExistingAvatars();
    }

    private void PruneDeletedAvatarFiles(string[] currentFiles)
    {
        if (currentFiles == null)
            return;

        HashSet<string> existingFileSet = new HashSet<string>(currentFiles, StringComparer.OrdinalIgnoreCase);
        bool removedAny = false;

        // 1. Immediately despawn any live file-backed avatar whose source file is gone from wall_avatars.
        List<Avatar> liveSnapshot = new List<Avatar>(avatars);
        for (int i = 0; i < liveSnapshot.Count; i++)
        {
            Avatar avatar = liveSnapshot[i];
            if (avatar == null || !avatar.gameObject.activeInHierarchy)
                continue;

            bool isFileBacked = !string.IsNullOrEmpty(avatar.avatarSourceFilePath) || !string.IsNullOrEmpty(avatar.avatarFileName);
            if (!isFileBacked)
                continue;

            bool exists = (!string.IsNullOrEmpty(avatar.avatarSourceFilePath) && existingFileSet.Contains(avatar.avatarSourceFilePath))
                          || ResolveExistingAvatarFilePath(avatar.avatarSourceFilePath, avatar.avatarFileName, avatar.avatarId) != null;
            if (!exists)
            {
                PermanentlyRemoveAvatar(avatar, notifyAndReconcile: false);
                removedAny = true;
            }
        }

        // 2. Purge any sleeping/dormant file-backed records whose files have been deleted.
        for (int i = _dormantIdleCrowd.Count - 1; i >= 0; i--)
        {
            DormantAvatarRecord rec = _dormantIdleCrowd[i];
            if (rec == null)
            {
                _dormantIdleCrowd.RemoveAt(i);
                continue;
            }

            bool isFileBacked = !string.IsNullOrEmpty(rec.filePath) || !string.IsNullOrEmpty(rec.fileName);
            if (!isFileBacked)
                continue;

            bool exists = (!string.IsNullOrEmpty(rec.filePath) && existingFileSet.Contains(rec.filePath))
                          || ResolveExistingAvatarFilePath(rec.filePath, rec.fileName, rec.avatarId) != null;
            if (!exists)
            {
                _dormantIdleCrowd.RemoveAt(i);
                ForgetDeletedAvatarFile(rec.filePath);
                Debug.Log($"[AvatarAsset] Removed dormant record for deleted avatar '{rec.avatarName}' ('{rec.filePath}').");
                removedAny = true;
            }
        }

        // 3. Clean up stale tracked file keys so re-adding the same filename later spawns cleanly.
        List<string> staleKeys = null;
        foreach (string trackedPath in _knownFileWriteTicks.Keys)
        {
            if (!existingFileSet.Contains(trackedPath) && !File.Exists(trackedPath))
            {
                if (staleKeys == null) staleKeys = new List<string>();
                staleKeys.Add(trackedPath);
            }
        }
        if (staleKeys != null)
        {
            for (int i = 0; i < staleKeys.Count; i++)
            {
                ForgetDeletedAvatarFile(staleKeys[i]);
            }
        }

        if (removedAny)
        {
            ReconcileIdleOutsideCount();
            OnAvatarsChanged?.Invoke();
        }
    }

    void TryAddExistingAvatars(bool isInitialStartupScan = false)
    {
        string[] files = GetFiles();
        if (files == null)
            return;

        if (!isInitialStartupScan)
        {
            PruneDeletedAvatarFiles(files);
        }

        if (files.Length == 0)
            return;

        // Sort oldest -> newest; on initial startup put the newest files first so recent visitors appear on screen immediately.
        Array.Sort(files, (a, b) => isInitialStartupScan
            ? File.GetLastWriteTime(b).CompareTo(File.GetLastWriteTime(a))
            : File.GetLastWriteTime(a).CompareTo(File.GetLastWriteTime(b)));

        for (int i = 0; i < files.Length; i++)
        {
            string file = files[i];
            long writeTicks = File.GetLastWriteTime(file).Ticks;

            if (_knownFileWriteTicks.TryGetValue(file, out long previousTicks))
            {
                if (previousTicks == writeTicks)
                    continue;

                _knownFileWriteTicks[file] = writeTicks;
                _cachedAssetBytes.Remove(file);
                string updatedId = Path.GetFileNameWithoutExtension(file);
                string updatedFileName = Path.GetFileName(file);
                string updatedName = updatedId.Split('_')[0];

                bool is3DUpdate = file.EndsWith(".av3d", StringComparison.OrdinalIgnoreCase);

                // Match exact avatarId / fileName first (live, then dormant) before falling back to bare display name
                // so duplicate display names never overwrite the wrong avatar.
                if (TryResolveLiveAvatar(updatedId, out Avatar existingAvatar) ||
                    TryResolveLiveAvatar(updatedFileName, out existingAvatar))
                {
                    existingAvatar.avatarSourceFilePath = file;
                    TryApplyAvatarVisual(existingAvatar, is3DUpdate, file, null);
                    ActivateAvatarFromWebSocket(existingAvatar);
                }
                else if (TryExtractDormantRecord(updatedId, updatedFileName, null, out DormantAvatarRecord dormant))
                {
                    dormant.filePath = file;
                    dormant.fileName = updatedFileName;
                    dormant.is3D = is3DUpdate;
                    dormant.cachedBytes = null;
                    RespawnFromHouse(dormant, asActive: true, targetGroupIndex: -1);
                }
                else if (TryResolveLiveAvatar(updatedName, out existingAvatar))
                {
                    existingAvatar.avatarSourceFilePath = file;
                    TryApplyAvatarVisual(existingAvatar, is3DUpdate, file, null);
                    ActivateAvatarFromWebSocket(existingAvatar);
                }
                else if (TryExtractDormantRecord(null, null, updatedName, out dormant))
                {
                    dormant.filePath = file;
                    dormant.fileName = updatedFileName;
                    dormant.is3D = is3DUpdate;
                    dormant.cachedBytes = null;
                    RespawnFromHouse(dormant, asActive: true, targetGroupIndex: -1);
                }
                continue;
            }

            _knownFileWriteTicks[file] = writeTicks;
            SpawnAvatar(file, spawnAsActiveNewcomer: !isInitialStartupScan);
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
                return ext == ".av3d" || ext == ".png" || ext == ".jpg" || ext == ".jpeg";
            })
            .ToArray();
    }

    Texture2D LoadTexture(string file)
    {
        byte[] data = Avatar3DRig.ReadAllBytesShared(file);
        return LoadTextureFromBytes(data, file);
    }

    Texture2D LoadTextureFromBytes(byte[] data, string sourceLabel)
    {
        if (data == null || data.Length == 0)
            return null;

        Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!tex.LoadImage(data))
        {
            Destroy(tex);
            Debug.LogWarning("Failed to load image: " + sourceLabel);
            return null;
        }

        Debug.Log("Updated texture: " + (!string.IsNullOrEmpty(sourceLabel) ? Path.GetFileName(sourceLabel) : "cached"));
        return tex;
    }

    [ContextMenu("Spawn Avatar")]
    public void SpawnAvatarFromEditor()
    {
        SpawnAvatar();
    }

    [ContextMenu("Spawn 3D Avatar")]
    public void Spawn3DAvatar(string displayName = "AVATAR 3D")
    {
        Vector3 spawnPosition = GetSpawnPosition(_spawnSlotCounter++, out Team team, out PlayerRole role);
        Avatar newAvatar = InstantiateAvatarInstance(null, true, spawnPosition, team, role, displayName);
        if (newAvatar == null)
            return;

        ActivateAvatarFromWebSocket(newAvatar);
        OnAvatarsChanged?.Invoke();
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
        HashSet<string> names = new HashSet<string>(_avatarDictionary.Keys, StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < _dormantIdleCrowd.Count; i++)
        {
            if (!string.IsNullOrEmpty(_dormantIdleCrowd[i].avatarName))
            {
                names.Add(_dormantIdleCrowd[i].avatarName);
            }
        }
        return names.ToList();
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

    private bool TryResolveLiveAvatar(string identifier, out Avatar avatar)
    {
        avatar = null;
        if (string.IsNullOrWhiteSpace(identifier))
            return false;

        string key = identifier.Trim();
        if (_avatarById.TryGetValue(key, out avatar) && avatar != null)
            return true;

        string fileName = Path.GetFileName(key);
        if (!string.IsNullOrEmpty(fileName) && _avatarByFile.TryGetValue(fileName, out avatar) && avatar != null)
            return true;

        string idNoExt = Path.GetFileNameWithoutExtension(key);
        if (!string.IsNullOrEmpty(idNoExt) && _avatarById.TryGetValue(idNoExt, out avatar) && avatar != null)
            return true;

        if (_avatarDictionary.TryGetValue(key, out avatar) && avatar != null)
            return true;

        avatar = null;
        return false;
    }

    private bool DormantMatchesIdentifier(DormantAvatarRecord rec, string identifier)
    {
        if (rec == null || string.IsNullOrWhiteSpace(identifier))
            return false;

        string key = identifier.Trim();
        if (!string.IsNullOrEmpty(rec.avatarId) && rec.avatarId.Equals(key, StringComparison.OrdinalIgnoreCase))
            return true;

        string fileName = Path.GetFileName(key);
        if (!string.IsNullOrEmpty(fileName) && !string.IsNullOrEmpty(rec.fileName) &&
            rec.fileName.Equals(fileName, StringComparison.OrdinalIgnoreCase))
            return true;

        string idNoExt = Path.GetFileNameWithoutExtension(key);
        if (!string.IsNullOrEmpty(idNoExt) && !string.IsNullOrEmpty(rec.avatarId) &&
            rec.avatarId.Equals(idNoExt, StringComparison.OrdinalIgnoreCase))
            return true;

        if (!string.IsNullOrEmpty(rec.avatarName) && rec.avatarName.Equals(key, StringComparison.OrdinalIgnoreCase))
            return true;

        return false;
    }

    private bool TryExtractDormantRecord(string avatarId, string file, string name, out DormantAvatarRecord record)
    {
        for (int i = 0; i < _dormantIdleCrowd.Count; i++)
        {
            DormantAvatarRecord candidate = _dormantIdleCrowd[i];
            if (DormantMatchesIdentifier(candidate, avatarId) ||
                DormantMatchesIdentifier(candidate, file) ||
                DormantMatchesIdentifier(candidate, name))
            {
                _dormantIdleCrowd.RemoveAt(i);
                record = candidate;
                return true;
            }
        }

        record = null;
        return false;
    }

    private bool TryResolveOrRespawnAvatar(string avatarId, string file, string name, out Avatar avatar)
    {
        if (TryResolveLiveAvatar(avatarId, out avatar) ||
            TryResolveLiveAvatar(file, out avatar) ||
            TryResolveLiveAvatar(name, out avatar))
        {
            bool isFileBacked = !string.IsNullOrEmpty(avatar.avatarSourceFilePath) || !string.IsNullOrEmpty(avatar.avatarFileName);
            if (isFileBacked && ResolveExistingAvatarFilePath(avatar.avatarSourceFilePath, avatar.avatarFileName, avatar.avatarId) == null)
            {
                PermanentlyRemoveAvatar(avatar, notifyAndReconcile: true);
                avatar = null;
            }
            else
            {
                return true;
            }
        }

        while (TryExtractDormantRecord(avatarId, file, name, out DormantAvatarRecord dormant))
        {
            avatar = RespawnFromHouse(dormant, asActive: true, targetGroupIndex: -1);
            if (avatar != null)
                return true;
        }

        avatar = null;
        return false;
    }

    public void HandleAvatarAction(string avatarId, string file, string name, string action)
    {
        if (string.IsNullOrWhiteSpace(action))
            return;

        string command = action.Trim();
        if ((!string.IsNullOrWhiteSpace(name) && (name.Trim().Equals("all", StringComparison.OrdinalIgnoreCase) || name.Trim() == "*")) ||
            (!string.IsNullOrWhiteSpace(avatarId) && (avatarId.Trim().Equals("all", StringComparison.OrdinalIgnoreCase) || avatarId.Trim() == "*")))
        {
            // Snapshot live avatars so activating them cannot mutate the collection mid-iteration.
            List<Avatar> liveSnapshot = new List<Avatar>(avatars);
            for (int i = 0; i < liveSnapshot.Count; i++)
            {
                Avatar avatar = liveSnapshot[i];
                if (avatar != null && !avatar.IsPerformingManualAction)
                {
                    ActivateAvatarFromWebSocket(avatar);
                    avatar.PlayEmote(command, fromWebSocket: true);
                }
            }
            return;
        }

        if (!TryResolveOrRespawnAvatar(avatarId, file, name, out Avatar targetAvatar))
        {
            // Flush folder watcher once in case the file arrived before the 2s poll interval.
            TryAddExistingAvatars(isInitialStartupScan: false);
            TryResolveOrRespawnAvatar(avatarId, file, name, out targetAvatar);
        }

        if (targetAvatar != null)
        {
            // Manual WebSocket actions are uncancellable until finished; autonomous random actions
            // are cancelled gracefully inside PlayEmote (returning to neutral/ground first).
            if (targetAvatar.IsPerformingManualAction)
                return;

            ActivateAvatarFromWebSocket(targetAvatar);
            targetAvatar.PlayEmote(command, fromWebSocket: true);
            Debug.Log($"[WebSocket] Triggered '{command}' on avatar '{targetAvatar.avatarName}' ({targetAvatar.avatarFileName})");
        }
        else
        {
            Debug.LogWarning($"Avatar not found for id='{avatarId}', file='{file}', name='{name}'");
        }
    }

    public void HandleEmote(string name, string emote)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(emote))
            return;

        HandleAvatarAction(name, name, name, emote);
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
        _dormantIdleCrowd.Clear();
        _retiringToHouse.Clear();
        _activeCommandAvatars.Clear();
        _nextSwapGroupIndex = 0;
    }

    private int GetMaxOutsideAvatarTarget()
    {
        return Mathf.Max(1, idleOutsideGroupCount) * Mathf.Max(1, idleOutsideGroupSize);
    }

    private int GetLiveActiveAvatarCount()
    {
        int count = 0;
        foreach (Avatar a in _activeCommandAvatars)
        {
            if (a != null && a.gameObject.activeInHierarchy)
            {
                count++;
            }
        }
        return count;
    }

    private int GetLiveIdleOutsideCount()
    {
        EnsureIdleGroupContainers();
        int count = 0;
        for (int i = 0; i < _idleOutsideGroups.Count; i++)
        {
            _idleOutsideGroups[i].RemoveAll(a => a == null || !a.gameObject.activeInHierarchy);
            count += _idleOutsideGroups[i].Count;
        }
        return count;
    }

    /// <summary>
    /// Idle outside avatars only top up the outside population to the target cap (default 30):
    /// 0 active -> up to 30 idle; 25 active -> up to 5 idle; 30+ active -> 0 idle.
    /// </summary>
    private int GetDesiredIdleOutsideCount()
    {
        return Mathf.Max(0, GetMaxOutsideAvatarTarget() - GetLiveActiveAvatarCount());
    }

    private bool HasOpenIdleOutsideSlot()
    {
        if (GetLiveIdleOutsideCount() >= GetDesiredIdleOutsideCount())
            return false;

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
        if (GetLiveIdleOutsideCount() >= GetDesiredIdleOutsideCount())
            return -1;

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
        _retiringToHouse.Remove(avatar);
    }

    private void UnregisterLiveAvatar(Avatar avatar)
    {
        if (avatar == null)
            return;

        avatars.Remove(avatar);
        _activeCommandAvatars.Remove(avatar);
        RemoveFromIdleGroups(avatar);
        LeaveSkiQueue(avatar);

        if (!string.IsNullOrEmpty(avatar.avatarName) &&
            _avatarDictionary.TryGetValue(avatar.avatarName, out Avatar byName) && byName == avatar)
        {
            _avatarDictionary.Remove(avatar.avatarName);
        }
        if (!string.IsNullOrEmpty(avatar.avatarId) &&
            _avatarById.TryGetValue(avatar.avatarId, out Avatar byId) && byId == avatar)
        {
            _avatarById.Remove(avatar.avatarId);
        }
        if (!string.IsNullOrEmpty(avatar.avatarFileName) &&
            _avatarByFile.TryGetValue(avatar.avatarFileName, out Avatar byFile) && byFile == avatar)
        {
            _avatarByFile.Remove(avatar.avatarFileName);
        }
    }

    private void AddOrReplaceDormantRecord(DormantAvatarRecord rec)
    {
        if (rec == null)
            return;

        for (int i = _dormantIdleCrowd.Count - 1; i >= 0; i--)
        {
            DormantAvatarRecord existing = _dormantIdleCrowd[i];
            if (existing == null)
            {
                _dormantIdleCrowd.RemoveAt(i);
                continue;
            }

            bool sameId = !string.IsNullOrEmpty(rec.avatarId) &&
                          string.Equals(existing.avatarId, rec.avatarId, StringComparison.OrdinalIgnoreCase);
            bool samePath = !string.IsNullOrEmpty(rec.filePath) &&
                            string.Equals(existing.filePath, rec.filePath, StringComparison.OrdinalIgnoreCase);
            if (sameId || samePath)
            {
                if (rec.cachedBytes == null && existing.cachedBytes != null)
                {
                    rec.cachedBytes = existing.cachedBytes;
                }
                if (string.IsNullOrEmpty(rec.filePath) && !string.IsNullOrEmpty(existing.filePath))
                {
                    rec.filePath = existing.filePath;
                }
                if (string.IsNullOrEmpty(rec.fileName) && !string.IsNullOrEmpty(existing.fileName))
                {
                    rec.fileName = existing.fileName;
                }
                _dormantIdleCrowd.RemoveAt(i);
            }
        }

        _dormantIdleCrowd.Add(rec);
    }

    private void DespawnIntoDormantCrowd(Avatar avatar)
    {
        // Never despawn avatars that are already inactive/destroying, actively skiing, or under active WebSocket control.
        if (avatar == null || !avatar.gameObject.activeInHierarchy ||
            avatar.IsSkiingActive || avatar.crowdState == AvatarCrowdState.Active)
            return;

        bool isFileBacked = !string.IsNullOrEmpty(avatar.avatarSourceFilePath) || !string.IsNullOrEmpty(avatar.avatarFileName);
        if (isFileBacked && ResolveExistingAvatarFilePath(avatar.avatarSourceFilePath, avatar.avatarFileName, avatar.avatarId) == null)
        {
            PermanentlyRemoveAvatar(avatar, notifyAndReconcile: true);
            return;
        }

        DormantAvatarRecord rec = CreateDormantRecordFromAvatar(avatar);
        UnregisterLiveAvatar(avatar);
        AddOrReplaceDormantRecord(rec);
        avatar.gameObject.SetActive(false);
        Destroy(avatar.gameObject);
        OnAvatarsChanged?.Invoke();
    }

    private Avatar RespawnFromHouse(DormantAvatarRecord record, bool asActive, int targetGroupIndex)
    {
        if (record == null)
            return null;

        bool isFileBacked = !string.IsNullOrEmpty(record.filePath) || !string.IsNullOrEmpty(record.fileName);
        if (isFileBacked)
        {
            string resolved = ResolveExistingAvatarFilePath(record.filePath, record.fileName, record.avatarId);
            if (string.IsNullOrEmpty(resolved) || !File.Exists(resolved))
            {
                ForgetDeletedAvatarFile(record.filePath);
                Debug.Log($"[AvatarAsset] Dormant avatar '{record.avatarName}' file was deleted ('{record.filePath}'); permanently removing.");
                OnAvatarsChanged?.Invoke();
                return null;
            }
            record.filePath = resolved;
        }

        float planeY = GetDefaultGroundPlaneY();
        Vector3 hideSpawnPos = GetIdleCrowdHideWorldPoint(planeY);

        Avatar respawned = InstantiateAvatarInstance(
            record.filePath,
            record.is3D,
            hideSpawnPos,
            record.team,
            record.role,
            record.avatarName,
            record.avatarId,
            record.fileName,
            record.cachedBytes);

        if (respawned == null)
            return null;

        if (asActive)
        {
            _activeCommandAvatars.Add(respawned);
            respawned.MarkActiveFromWebSocket();
            ReconcileIdleOutsideCount();
        }
        else
        {
            EnsureIdleGroupContainers();
            int groupIdx = (targetGroupIndex >= 0 && targetGroupIndex < _idleOutsideGroups.Count &&
                            _idleOutsideGroups[targetGroupIndex].Count < Mathf.Max(1, idleOutsideGroupSize))
                ? targetGroupIndex
                : FindSmallestOpenIdleOutsideGroup();

            if (groupIdx >= 0)
            {
                _idleOutsideGroups[groupIdx].Add(respawned);
                Vector3? walkOutPoint = TryGetRandomWalkablePoint(respawned.originalY, out Vector3 pt) ? pt : (Vector3?)null;
                // Because respawned starts inside the house hide spot, EnterIdleOutside automatically walks it
                // straight out through the house doorway onto the snow ground.
                respawned.EnterIdleOutside(groupIdx, walkOutPoint);
            }
            else
            {
                DespawnIntoDormantCrowd(respawned);
                return null;
            }
        }

        OnAvatarsChanged?.Invoke();
        return respawned;
    }

    /// <summary>
    /// Called by Avatar when an idle avatar finishes walking into the house to hide.
    /// Despawns the GameObject and stores a lightweight dormant record until needed again.
    /// </summary>
    public void CompleteIdleDespawnAtHouse(Avatar avatar)
    {
        if (avatar == null || !avatar.gameObject.activeInHierarchy)
            return;

        if (avatar.IsSkiingActive || avatar.crowdState != AvatarCrowdState.IdleCrowd)
            return;

        DespawnIntoDormantCrowd(avatar);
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
        else if (snapHiddenImmediately)
        {
            DespawnIntoDormantCrowd(avatar);
        }
        else
        {
            _retiringToHouse.Add(avatar);
            avatar.EnterIdleCrowd(GetIdleCrowdHideWorldPoint(avatar.originalY), snapImmediately: false);
        }
    }

    private void ActivateAvatarFromWebSocket(Avatar avatar)
    {
        if (avatar == null)
            return;

        RemoveFromIdleGroups(avatar);
        _activeCommandAvatars.Add(avatar);
        avatar.MarkActiveFromWebSocket();

        // Keep total outside avatars topped up to the cap: if activating a hidden avatar pushed
        // active + idleOutside above 30, retire excess idleOutside avatars back into the house.
        ReconcileIdleOutsideCount();
    }

    private void ReconcileIdleOutsideCount()
    {
        TrimExcessIdleOutsideToHouse();
        TopUpIdleOutsideGroups();
    }

    private void TrimExcessIdleOutsideToHouse()
    {
        int excess = GetLiveIdleOutsideCount() - GetDesiredIdleOutsideCount();
        while (excess > 0)
        {
            Avatar victim = PickIdleOutsideAvatarToRetire();
            if (victim == null)
                break;

            RemoveFromIdleGroups(victim);
            _retiringToHouse.Add(victim);
            victim.EnterIdleCrowd(GetIdleCrowdHideWorldPoint(victim.originalY), snapImmediately: false);
            excess--;
        }
    }

    private Avatar PickIdleOutsideAvatarToRetire()
    {
        // Prefer retiring an avatar from the largest idleOutside group that is not mid-action.
        Avatar fallback = null;
        int bestGroupSize = -1;
        Avatar bestIdle = null;

        for (int i = 0; i < _idleOutsideGroups.Count; i++)
        {
            List<Avatar> group = _idleOutsideGroups[i];
            int groupCount = group.Count;
            if (groupCount == 0)
                continue;

            for (int j = groupCount - 1; j >= 0; j--)
            {
                Avatar candidate = group[j];
                if (candidate == null || !candidate.gameObject.activeInHierarchy)
                    continue;

                if (!candidate.IsPerformingBehavior && groupCount > bestGroupSize)
                {
                    bestGroupSize = groupCount;
                    bestIdle = candidate;
                }
                else if (fallback == null)
                {
                    fallback = candidate;
                }
            }
        }

        return bestIdle != null ? bestIdle : fallback;
    }

    private void TopUpIdleOutsideGroups()
    {
        if (_dormantIdleCrowd.Count == 0)
            return;

        while (_dormantIdleCrowd.Count > 0 && GetLiveIdleOutsideCount() < GetDesiredIdleOutsideCount())
        {
            int openGroup = FindSmallestOpenIdleOutsideGroup();
            if (openGroup < 0)
                break;

            DormantAvatarRecord nextDormant = _dormantIdleCrowd[0];
            _dormantIdleCrowd.RemoveAt(0);
            RespawnFromHouse(nextDormant, asActive: false, targetGroupIndex: openGroup);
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

            ReconcileIdleOutsideCount();
        }
    }

    private IEnumerator IdleGroupSwapWatcher()
    {
        while (true)
        {
            yield return new WaitForSeconds(Mathf.Max(5f, idleSwapInterval));

            EnsureIdleGroupContainers();
            _retiringToHouse.RemoveWhere(a => a == null || !a.gameObject.activeInHierarchy);
            ReconcileIdleOutsideCount();

            if (_dormantIdleCrowd.Count == 0 || _idleOutsideGroups.Count == 0 || GetDesiredIdleOutsideCount() <= 0)
                continue;

            int groupIdx = _nextSwapGroupIndex % _idleOutsideGroups.Count;
            _nextSwapGroupIndex = (_nextSwapGroupIndex + 1) % _idleOutsideGroups.Count;

            List<Avatar> group = _idleOutsideGroups[groupIdx];
            group.RemoveAll(a => a == null || !a.gameObject.activeInHierarchy);

            int swapCount = Mathf.Min(group.Count, _dormantIdleCrowd.Count);
            if (swapCount <= 0)
                continue;

            // Snapshot the outgoing avatars; they stay IdleOutside until they physically arrive
            // at the ski rental house and swap one-for-one with a sleeping idleCrowd avatar.
            List<Avatar> outgoing = new List<Avatar>(swapCount);
            for (int i = 0; i < group.Count && outgoing.Count < swapCount; i++)
            {
                Avatar candidate = group[i];
                if (candidate != null &&
                    candidate.crowdState == AvatarCrowdState.IdleOutside &&
                    !candidate.IsReturningForSwap)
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

        if (outgoingAvatar.crowdState == AvatarCrowdState.Active || outgoingAvatar.IsSkiingActive)
            return;

        EnsureIdleGroupContainers();

        if (_dormantIdleCrowd.Count > 0)
        {
            // Pop the waiting dormant avatar first so we don't immediately re-spawn the outgoing one.
            DormantAvatarRecord incomingRecord = _dormantIdleCrowd[0];
            _dormantIdleCrowd.RemoveAt(0);

            DespawnIntoDormantCrowd(outgoingAvatar);

            // Only respawn the replacement if idleOutside is still below the dynamic top-up target (30 - active).
            if (GetLiveIdleOutsideCount() < GetDesiredIdleOutsideCount())
            {
                Avatar spawned = RespawnFromHouse(incomingRecord, asActive: false, targetGroupIndex: swapGroupIndex);
                if (spawned == null)
                {
                    // Incoming record's file was deleted; pull the next valid dormant avatar if available.
                    TopUpIdleOutsideGroups();
                }
            }
            else
            {
                _dormantIdleCrowd.Insert(0, incomingRecord);
            }
        }
        else
        {
            // No dormant avatar left to trade with; stay outside only if within the dynamic top-up cap.
            if (GetLiveIdleOutsideCount() <= GetDesiredIdleOutsideCount() &&
                swapGroupIndex >= 0 && swapGroupIndex < _idleOutsideGroups.Count &&
                _idleOutsideGroups[swapGroupIndex].Contains(outgoingAvatar))
            {
                Vector3? walkOutPoint = TryGetRandomWalkablePoint(outgoingAvatar.originalY, out Vector3 pt) ? pt : (Vector3?)null;
                outgoingAvatar.EnterIdleOutside(swapGroupIndex, walkOutPoint);
            }
            else
            {
                DespawnIntoDormantCrowd(outgoingAvatar);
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

    public Vector3 GetSkiHouseEntranceWorldPoint(float planeY)
    {
        if (TryGetAreaPoint(skiHouseEntranceViewport.x, skiHouseEntranceViewport.y, planeY, out Vector3 worldPoint))
        {
            return worldPoint;
        }

        return new Vector3(-22.7f, planeY, 4.6f);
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
            }

            StartCoroutine(RunCableCarBatchRoutine(batch));
            Debug.Log($"Cable car departed with {batch.Count} avatar(s). Remaining in queue: {_skiQueue.Count}");
        }
    }

    private void CleanupCableCars()
    {
        for (int i = 0; i < _activeCableCars.Count; i++)
        {
            if (_activeCableCars[i] != null)
            {
                Destroy(_activeCableCars[i]);
            }
        }
        _activeCableCars.Clear();
    }

    private Vector3 GetCableDepthPoint(float viewportX, float viewportY, float worldZ, Vector3 fallback)
    {
        if (TryGetWorldPointAtViewportDepth(viewportX, viewportY, worldZ, out Vector3 worldPoint))
        {
            return worldPoint;
        }
        return fallback;
    }

    private IEnumerator RunCableCarBatchRoutine(List<Avatar> batch)
    {
        if (batch == null || batch.Count == 0)
            yield break;

        for (int i = 0; i < batch.Count; i++)
        {
            if (batch[i] != null && batch[i].gameObject.activeInHierarchy)
            {
                batch[i].EnterCableCarCabin();
            }
        }

        // Interpolate linearly in viewport space so the cabin tip rides dead-on the straight cable line
        // despite camera perspective and pitch.
        Vector2 startVp = cableStartViewport;
        Vector2 midVp = cableMidPoleViewport;
        Vector2 endVp = cableTopPoleViewport;

        if (stopCableCarAboveSkiStart && cableTopPoleViewport.x > cableStartViewport.x + 0.05f)
        {
            float targetX = Mathf.Clamp(cableSlopeDropViewport.x, cableStartViewport.x + 0.05f, cableTopPoleViewport.x);
            float tStop = Mathf.InverseLerp(cableStartViewport.x, cableTopPoleViewport.x, targetX);
            endVp = new Vector2(targetX, Mathf.Lerp(cableStartViewport.y, cableTopPoleViewport.y, tStop));
            midVp = Vector2.Lerp(startVp, endVp, 0.5f);
        }

        Vector2[] vpNodes = new Vector2[]
        {
            startVp,
            midVp,
            endVp
        };
        float[] zNodes = new float[] { 8.5f, 10.5f, 12.5f };

        float[] cumVpLengths = new float[vpNodes.Length];
        float totalVpLength = 0f;
        for (int i = 1; i < vpNodes.Length; i++)
        {
            totalVpLength += Vector2.Distance(vpNodes[i - 1], vpNodes[i]);
            cumVpLengths[i] = totalVpLength;
        }
        totalVpLength = Mathf.Max(0.0001f, totalVpLength);

        Vector3 startWorldPos = GetCableDepthPoint(vpNodes[0].x, vpNodes[0].y, zNodes[0], new Vector3(-12.5f, 1.4f, 8.5f));
        Vector3 topWorldPos = GetCableDepthPoint(vpNodes[2].x, vpNodes[2].y, zNodes[2], new Vector3(24.0f, 6.2f, 12.5f));
        Vector3 dropSpot = GetCableDepthPoint(cableSlopeDropViewport.x, cableSlopeDropViewport.y, 12.0f, new Vector3(11.5f, 1.8f, 12.0f));

        GameObject cabin = AvatarPropsHelper.CreateCableCarCabin(startWorldPos, cableCarScale, out float cabinFloorOffsetY);
        _activeCableCars.Add(cabin);

        // Arrange riders neatly on the floor inside the translucent cabin container.
        Vector3[] riderOffsets = new Vector3[batch.Count];
        int firstRowCount = Mathf.Min(5, batch.Count);
        int secondRowCount = Mathf.Max(0, batch.Count - 5);
        for (int i = 0; i < batch.Count; i++)
        {
            int row = i / 5;
            int col = i % 5;
            int rowCount = row == 0 ? firstRowCount : secondRowCount;
            float xFrac = rowCount > 1 ? ((col / (float)(rowCount - 1)) - 0.5f) : 0f;
            float zOff = (batch.Count > 5 ? (row == 0 ? -0.20f : 0.20f) : 0f) * cableCarScale;
            riderOffsets[i] = new Vector3(xFrac * 1.65f * cableCarScale, cabinFloorOffsetY, zOff);
        }

        float rideDuration = Mathf.Max(1f, cableCarRideDuration);
        float elapsed = 0f;

        while (elapsed < rideDuration && cabin != null)
        {
            float t = elapsed / rideDuration;
            float distAlong = t * totalVpLength;

            int segIndex = 0;
            while (segIndex < vpNodes.Length - 2 && cumVpLengths[segIndex + 1] < distAlong)
            {
                segIndex++;
            }

            float segStart = cumVpLengths[segIndex];
            float segEnd = cumVpLengths[segIndex + 1];
            float segLen = Mathf.Max(0.0001f, segEnd - segStart);
            float segT = Mathf.Clamp01((distAlong - segStart) / segLen);

            Vector2 vp = Vector2.Lerp(vpNodes[segIndex], vpNodes[segIndex + 1], segT);
            float worldZ = Mathf.Lerp(zNodes[segIndex], zNodes[segIndex + 1], segT);
            Vector3 cabinPos = GetCableDepthPoint(vp.x, vp.y, worldZ, Vector3.Lerp(startWorldPos, topWorldPos, t));
            Quaternion swayRot = Quaternion.Euler(cableCarFrontTilt, 0f, Mathf.Sin(elapsed * 2.1f) * 2.5f);

            cabin.transform.position = cabinPos;
            cabin.transform.rotation = swayRot;

            for (int i = 0; i < batch.Count; i++)
            {
                Avatar rider = batch[i];
                if (rider != null && rider.gameObject.activeInHierarchy && rider.IsWaitingInCableCar)
                {
                    rider.SetCableCarPose(cabinPos + swayRot * riderOffsets[i], swayRot);
                }
            }

            elapsed += Time.deltaTime;
            yield return null;
        }

        if (cabin != null)
        {
            Quaternion arrivalRot = Quaternion.Euler(cableCarFrontTilt, 0f, 0f);
            cabin.transform.position = topWorldPos;
            cabin.transform.rotation = arrivalRot;

            for (int i = 0; i < batch.Count; i++)
            {
                Avatar rider = batch[i];
                if (rider != null && rider.gameObject.activeInHierarchy && rider.IsWaitingInCableCar)
                {
                    rider.SetCableCarPose(topWorldPos + arrivalRot * riderOffsets[i], arrivalRot);
                }
            }
        }

        // Hold at the drop-off point for cableCarDropStopDuration (default 2s):
        // settle briefly, drop all riders onto the ski slope, then wait out the rest of the stop.
        float totalStopDuration = Mathf.Max(0.35f, cableCarDropStopDuration);
        float preDropPause = Mathf.Min(0.25f, totalStopDuration * 0.25f);
        float postDropPause = Mathf.Max(0f, totalStopDuration - preDropPause);

        float stopElapsed = 0f;
        while (stopElapsed < preDropPause && cabin != null)
        {
            float damp = 1f - (stopElapsed / Mathf.Max(0.01f, preDropPause));
            Quaternion settleRot = Quaternion.Euler(cableCarFrontTilt, 0f, Mathf.Sin((elapsed + stopElapsed) * 2.1f) * 1.2f * damp);
            cabin.transform.position = topWorldPos;
            cabin.transform.rotation = settleRot;

            for (int i = 0; i < batch.Count; i++)
            {
                Avatar rider = batch[i];
                if (rider != null && rider.gameObject.activeInHierarchy && rider.IsWaitingInCableCar)
                {
                    rider.SetCableCarPose(topWorldPos + settleRot * riderOffsets[i], settleRot);
                }
            }

            stopElapsed += Time.deltaTime;
            yield return null;
        }

        float dropStagger = Mathf.Max(0f, skiLiftBatchStagger);
        for (int i = 0; i < batch.Count; i++)
        {
            Avatar rider = batch[i];
            if (rider == null || !rider.gameObject.activeInHierarchy || !rider.IsWaitingInCableCar)
                continue;

            Vector3 spreadOffset = new Vector3(
                UnityEngine.Random.Range(-0.45f, 0.45f),
                0f,
                UnityEngine.Random.Range(-0.15f, 0.15f));
            rider.DropOffAtSkiSlope(dropSpot + spreadOffset, i * dropStagger);
        }

        float waitAfterDrop = 0f;
        while (waitAfterDrop < postDropPause && cabin != null)
        {
            cabin.transform.position = topWorldPos;
            cabin.transform.rotation = Quaternion.Euler(cableCarFrontTilt, 0f, Mathf.Sin(waitAfterDrop * 1.6f) * 0.6f);
            waitAfterDrop += Time.deltaTime;
            yield return null;
        }

        // Continue empty along the exact same straight cable path until completely off the right side of the screen.
        if (cabin != null)
        {
            float cableDx = Mathf.Max(0.05f, endVp.x - startVp.x);
            float cableSlope = (endVp.y - startVp.y) / cableDx;
            float exitVpX = Mathf.Max(1.08f, endVp.x + 0.12f);
            Vector2 exitVp = new Vector2(exitVpX, endVp.y + cableSlope * (exitVpX - endVp.x));
            float exitWorldZ = zNodes[2] + (zNodes[2] - zNodes[0]) * ((exitVp.x - endVp.x) / cableDx);
            Vector3 exitWorldPos = GetCableDepthPoint(exitVp.x, exitVp.y, exitWorldZ, topWorldPos + Vector3.right * 14f);

            float exitVpDist = Vector2.Distance(endVp, exitVp);
            float vpSpeed = totalVpLength / rideDuration;
            float exitDuration = Mathf.Max(1.0f, exitVpDist / Mathf.Max(0.0001f, vpSpeed));

            float exitElapsed = 0f;
            float accelFrac = Mathf.Clamp(0.20f / exitDuration, 0.02f, 0.12f);
            float halfAccel = accelFrac * 0.5f;
            float normDenom = Mathf.Max(0.1f, 1f - halfAccel);
            while (exitElapsed < exitDuration && cabin != null)
            {
                float u = Mathf.Clamp01(exitElapsed / exitDuration);
                // Crisp 0.2s smooth start out of the 1s stop, then steady cable speed off-screen
                float easedU = u < accelFrac
                    ? (u * u) / (2f * accelFrac * normDenom)
                    : ((u - halfAccel) / normDenom);
                easedU = Mathf.Clamp01(easedU);

                Vector2 vp = Vector2.Lerp(endVp, exitVp, easedU);
                float worldZ = Mathf.Lerp(zNodes[2], exitWorldZ, easedU);
                Vector3 cabinPos = GetCableDepthPoint(vp.x, vp.y, worldZ, Vector3.Lerp(topWorldPos, exitWorldPos, easedU));
                Quaternion swayRot = Quaternion.Euler(cableCarFrontTilt, 0f, Mathf.Sin((elapsed + exitElapsed) * 2.1f) * 2.2f);

                cabin.transform.position = cabinPos;
                cabin.transform.rotation = swayRot;

                exitElapsed += Time.deltaTime;
                yield return null;
            }
        }

        if (cabin != null)
        {
            _activeCableCars.Remove(cabin);
            Destroy(cabin);
        }
    }
}
