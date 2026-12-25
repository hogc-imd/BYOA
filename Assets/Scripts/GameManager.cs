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
    [Range(0f, 0.5f)] public float areaBottomViewportY = 0.375f;
    [Range(0.1f, 0.9f)] public float areaTopViewportY = 0.575f;
    [Tooltip("Dips the walkable snow area right of center (vx 0.44..0.82) along the foreground ridge and carves NavMesh obstacles over the background valley so avatars never float over the distant hills/trees.")]
    public bool enableValleyDip = false;
    [Tooltip("Dips the walkable snow area around the Christmas tree (vx 0.535..0.655) so avatars walk cleanly past the gifts at the base instead of across the tree.")]
    public bool enableChristmasTreeWalkDip = true;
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
    [Tooltip("Duration (in seconds) of the cable car ride along the cables from the house to the top of the slope.")]
    public float cableCarRideDuration = 10f;
    [Tooltip("Scale multiplier for the procedural cable car cabin.")]
    public float cableCarScale = 1.0f;
    [Tooltip("Forward pitch (degrees) tilting the cable car cabin toward the camera so avatars inside are clearly visible.")]
    [Range(0f, 45f)]
    public float cableCarFrontTilt = 30f;
    [Tooltip("Viewport coordinate (x, y) at the base/front doorway of the left ski rental house that avatars walk to first before entering or exiting the building.")]
    public Vector2 skiHouseEntranceViewport = new Vector2(0.288f, 0.457f);
    [Tooltip("Exact viewport coordinate (x, y) inside the left ski rental house where skiers gather before boarding the cable car.")]
    public Vector2 skiQueueHeadViewport = new Vector2(0.268f, 0.615f);
    [Tooltip("Viewport coordinate (x, y) where the cable car exits from the upper area of the left ski rental house onto the overhead cable.")]
    public Vector2 cableStartViewport = new Vector2(0.300f, 0.600f);
    [Tooltip("Viewport coordinate (x, y) of the middle lift pole pulley under the title along the black cable.")]
    public Vector2 cableMidPoleViewport = new Vector2(0.440f, 0.670f);
    [Tooltip("Viewport coordinate (x, y) of the top lift pole on the snowy hill along the black cable.")]
    public Vector2 cableTopPoleViewport = new Vector2(0.660f, 0.870f);
    [Tooltip("When enabled, automatically stops the cable car along the cable line directly above cableSlopeDropViewport.x.")]
    public bool stopCableCarAboveSkiStart = false;
    [Tooltip("Viewport coordinate (x, y) at the top of the ski slope where skiers begin their smooth downhill arc.")]
    public Vector2 cableSlopeDropViewport = new Vector2(0.655f, 0.785f);

    [Header("Idle Crowd Management")]
    [Tooltip("Seconds without a WebSocket command (or after newly joining) before an active avatar heads to the house and despawns.")]
    public float commandIdleTimeout = 60f;
    [Tooltip("Number of rotating idleOutside groups (target visible total = idleOutsideGroupCount * idleOutsideGroupSize).")]
    public int idleOutsideGroupCount = 3;
    [Tooltip("Maximum avatars per idleOutside group (idle avatars top up active avatars to reach total capacity = 30).")]
    public int idleOutsideGroupSize = 10;
    [Tooltip("Interval in seconds between swapping one idleOutside group with despawned avatars waiting in the house.")]
    public float idleSwapInterval = 60f;
    [Tooltip("Exact viewport coordinate (x, y) inside the left ski rental house where idle avatars enter to despawn and exit when respawning.")]
    public Vector2 idleCrowdHideViewport = new Vector2(0.268f, 0.615f);

    [Header("House & Foreground Cutout Masks")]
    [Tooltip("Enables an invisible depth-mask cutout matching the left ski rental house outline so avatars disappear smoothly as they step inside.")]
    public bool enableHouseCutoutMask = true;
    [Tooltip("Camera-space depth offset behind the doorway floor before the mask clips avatars (keeps avatars walking in front of the house 100% visible).")]
    public float houseMaskDepthBehindDoorway = 0.30f;
    [Tooltip("Viewport-space polygon tracing the left ski rental house silhouette (clockwise). Editable in Inspector and visible in Scene View.")]
    public Vector2[] houseOutlineViewport = new Vector2[]
    {
        new Vector2(0.218f, 0.435f),
        new Vector2(0.218f, 0.515f),
        new Vector2(0.202f, 0.520f),
        new Vector2(0.202f, 0.720f),
        new Vector2(0.218f, 0.760f),
        new Vector2(0.295f, 0.745f),
        new Vector2(0.322f, 0.600f),
        new Vector2(0.322f, 0.420f),
        new Vector2(0.288f, 0.415f),
        new Vector2(0.245f, 0.415f)
    };
    [Tooltip("Hides avatars/skiers/cable car crossing the top half of the Christmas tree while letting walkers and gift-openers pass in front of the bottom half.")]
    public bool enableChristmasTreeMask = true;
    [Tooltip("Camera-space depth of the upper Christmas tree mask plane (behind walkers <=26.9, in front of skiers ~29.1 and cable car ~28.9).")]
    public float christmasTreeMaskDepth = 27.50f;
    [Tooltip("Minimum viewport Y of the Christmas tree mask (automatically trims any lower vertices so walkers & gift-openers over the bottom half are never hidden).")]
    public float christmasTreeMaskMinViewportY = 0.585f;
    [Tooltip("Minimum camera depth enforced for the Christmas tree mask so ground walkers always stay in front while skiers/cable car pass behind.")]
    public float christmasTreeMaskMinDepth = 27.50f;
    public Vector2[] christmasTreeOutlineViewport = new Vector2[]
    {
        new Vector2(0.570f, 0.585f),
        new Vector2(0.576f, 0.625f),
        new Vector2(0.580f, 0.700f),
        new Vector2(0.595f, 0.820f),
        new Vector2(0.612f, 0.700f),
        new Vector2(0.618f, 0.625f),
        new Vector2(0.622f, 0.585f)
    };
    [Tooltip("Hides avatars crossing behind the foreground houses on the right (including the right-side placeholder area).")]
    public bool enableRightHousesMask = true;
    [Tooltip("Camera-space depth of the right foreground houses mask plane (in front of the walkable snow area).")]
    public float rightHousesMaskDepth = 21.80f;
    public Vector2[] rightHousesOutlineViewport = new Vector2[]
    {
        new Vector2(0.695f, 0.250f),
        new Vector2(0.695f, 0.440f),
        new Vector2(0.718f, 0.545f),
        new Vector2(0.765f, 0.525f),
        new Vector2(0.790f, 0.455f),
        new Vector2(0.818f, 0.480f),
        new Vector2(0.840f, 0.460f),
        new Vector2(0.858f, 0.520f),
        new Vector2(0.896f, 0.490f),
        new Vector2(0.910f, 0.450f),
        new Vector2(0.910f, 1.000f),
        new Vector2(1.000f, 1.000f),
        new Vector2(1.000f, 0.000f),
        new Vector2(0.910f, 0.000f),
        new Vector2(0.910f, 0.250f),
        new Vector2(0.845f, 0.290f),
        new Vector2(0.785f, 0.285f),
        new Vector2(0.750f, 0.265f)
    };
    [Tooltip("Draws the cutout mask polygon outlines in the Unity Scene View for easy alignment.")]
    public bool showHouseMaskGizmo = true;

    private HouseCutoutMask _houseCutoutMask;
    private HouseCutoutMask _christmasTreeCutoutMask;
    private HouseCutoutMask _rightHousesCutoutMask;

#if !UNITY_EDITOR
    private const int ForcedBuildWidth = 3480;
    private const int ForcedBuildHeight = 768;
    private int _lastObservedScreenWidth = -1;
    private int _lastObservedScreenHeight = -1;
    private FullScreenMode _lastObservedFullScreenMode = FullScreenMode.Windowed;
    private float _nextResolutionCheckTime = 0f;
    private int _resolutionEnforceCount = 0;

#if UNITY_STANDALONE_WIN
    private const int GWL_STYLE = -16;
    private const int WS_MAXIMIZEBOX = 0x00010000;
    private const int WS_THICKFRAME = 0x00040000;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_FRAMECHANGED = 0x0020;
    private const uint SC_SIZE = 0xF000;
    private const uint SC_MAXIMIZE = 0xF030;
    private const uint MF_BYCOMMAND = 0x00000000;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetActiveWindow();

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetSystemMenu(IntPtr hWnd, bool bRevert);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool DeleteMenu(IntPtr hMenu, uint uPosition, uint uFlags);
#endif

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void ForceBuildResolutionOnBoot()
    {
        ApplyFixedBuildResolutionStatic(ForcedBuildWidth, ForcedBuildHeight);
    }

    private static void ApplyFixedBuildResolutionStatic(int width, int height)
    {
        if (Screen.width != width || Screen.height != height || Screen.fullScreenMode != FullScreenMode.Windowed)
        {
            Screen.SetResolution(width, height, FullScreenMode.Windowed);
        }
        LockWindowsWindowNonResizable();
    }

    private static void LockWindowsWindowNonResizable()
    {
#if UNITY_STANDALONE_WIN
        IntPtr hWnd = GetActiveWindow();
        if (hWnd == IntPtr.Zero)
        {
            hWnd = FindWindow("UnityWndClass", Application.productName);
        }
        if (hWnd == IntPtr.Zero)
        {
            hWnd = FindWindow("UnityWndClass", null);
        }
        if (hWnd == IntPtr.Zero)
            return;

        int style = GetWindowLong(hWnd, GWL_STYLE);
        int lockedStyle = style & ~(WS_THICKFRAME | WS_MAXIMIZEBOX);
        if (lockedStyle != style)
        {
            SetWindowLong(hWnd, GWL_STYLE, lockedStyle);
            SetWindowPos(hWnd, IntPtr.Zero, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_FRAMECHANGED);
        }

        IntPtr sysMenu = GetSystemMenu(hWnd, false);
        if (sysMenu != IntPtr.Zero)
        {
            DeleteMenu(sysMenu, SC_SIZE, MF_BYCOMMAND);
            DeleteMenu(sysMenu, SC_MAXIMIZE, MF_BYCOMMAND);
        }
#endif
    }

    private void GetForcedBuildDimensions(out int width, out int height)
    {
        width = targetResolution.x >= 100f ? Mathf.RoundToInt(targetResolution.x) : ForcedBuildWidth;
        height = targetResolution.y >= 100f ? Mathf.RoundToInt(targetResolution.y) : ForcedBuildHeight;
    }

    private void EnforceBuildResolution(bool forceApply)
    {
        GetForcedBuildDimensions(out int targetW, out int targetH);
        bool matchesTarget = Screen.width == targetW && Screen.height == targetH && Screen.fullScreenMode == FullScreenMode.Windowed;

        if (forceApply || !matchesTarget)
        {
            ApplyFixedBuildResolutionStatic(targetW, targetH);
            _nextResolutionCheckTime = Time.unscaledTime + 0.25f;
        }
        else
        {
            LockWindowsWindowNonResizable();
        }

        _lastObservedScreenWidth = Screen.width;
        _lastObservedScreenHeight = Screen.height;
        _lastObservedFullScreenMode = Screen.fullScreenMode;
    }

    private IEnumerator EnforceBuildResolutionAfterBootRoutine()
    {
        yield return null;
        EnforceBuildResolution(true);
        yield return new WaitForSecondsRealtime(0.25f);
        EnforceBuildResolution(false);
    }
#endif

    private class DormantAvatarRecord
    {
        public string filePath;
        public string avatarName;
        public string avatarId;
        public string avatarFileName;
        public bool is3D;
        public bool isDebugPlaceholder;
        public Team team;
        public PlayerRole role;
        public float originalY;
    }

    private readonly Dictionary<string, long> _knownFileWriteTicks = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Avatar> _avatarDictionary = new Dictionary<string, Avatar>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Avatar> _avatarById = new Dictionary<string, Avatar>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Avatar> _avatarByFile = new Dictionary<string, Avatar>(StringComparer.OrdinalIgnoreCase);
    private readonly List<Avatar> _skiQueue = new List<Avatar>();
    private readonly HashSet<Avatar> _readyForSkiLift = new HashSet<Avatar>();
    private readonly List<GameObject> _activeCableCars = new List<GameObject>();
    private readonly List<List<Avatar>> _idleOutsideGroups = new List<List<Avatar>>();
    private readonly List<DormantAvatarRecord> _dormantIdleCrowd = new List<DormantAvatarRecord>();
    private readonly HashSet<Avatar> _activeCommandAvatars = new HashSet<Avatar>();
    private FileSystemWatcher _folderFsWatcher;
    private volatile bool _folderDirtyFlag;
    private float _nextFsWatchScanTime;
    private int _nextSwapGroupIndex = 0;
    private int _totalSpawnSlotIndex = 0;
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
        EnforceBuildResolution(true);
#endif

        EnsureIdleGroupContainers();

        folderPath = ResolveAvatarFolderPath();
        Debug.Log("Watching avatar folder: " + folderPath);
        SetupFileSystemWatcher();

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
        SetupChristmasTreeWalkDipNavObstacles();
    }

    /// <summary>
    /// Computes the valid walkable viewport Y range [minVy, maxVy] for a given horizontal viewport X,
    /// applying either the valley dip (if enabled) or the Christmas tree walk dip (curving down by the gifts).
    /// </summary>
    public void GetWalkableViewportYBounds(float vx, out float minVy, out float maxVy)
    {
        minVy = areaBottomViewportY;
        maxVy = areaTopViewportY;

        if (enableValleyDip && vx > 0.44f && vx < 0.82f)
        {
            float[] kx = { 0.44f, 0.50f, 0.58f, 0.68f, 0.75f, 0.82f };
            float[] kTop = { areaTopViewportY, 0.335f, 0.310f, 0.270f, 0.315f, areaTopViewportY };
            float[] kBot = { areaBottomViewportY, 0.245f, 0.235f, 0.215f, 0.235f, areaBottomViewportY };

            for (int i = 0; i < kx.Length - 1; i++)
            {
                if (vx >= kx[i] && vx <= kx[i + 1])
                {
                    float t = (vx - kx[i]) / Mathf.Max(0.0001f, kx[i + 1] - kx[i]);
                    maxVy = Mathf.Min(maxVy, Mathf.Lerp(kTop[i], kTop[i + 1], t));
                    minVy = Mathf.Min(minVy, Mathf.Lerp(kBot[i], kBot[i + 1], t));
                    break;
                }
            }
        }

        if (enableChristmasTreeWalkDip && vx > 0.535f && vx < 0.655f)
        {
            // Smooth dip around the Christmas tree so avatars pass neatly by the gifts at the base (vy_vis ~0.31..0.35)
            float[] tx = { 0.535f, 0.560f, 0.596f, 0.632f, 0.655f };
            float[] tTop = { areaTopViewportY, 0.415f, 0.385f, 0.415f, areaTopViewportY };
            float[] tBot = { areaBottomViewportY, 0.355f, 0.345f, 0.355f, areaBottomViewportY };

            for (int i = 0; i < tx.Length - 1; i++)
            {
                if (vx >= tx[i] && vx <= tx[i + 1])
                {
                    float t = (vx - tx[i]) / Mathf.Max(0.0001f, tx[i + 1] - tx[i]);
                    maxVy = Mathf.Min(maxVy, Mathf.Lerp(tTop[i], tTop[i + 1], t));
                    minVy = Mathf.Min(minVy, Mathf.Lerp(tBot[i], tBot[i + 1], t));
                    break;
                }
            }
        }
    }

    private void SetupChristmasTreeWalkDipNavObstacles()
    {
        Transform existing = transform.Find("ChristmasTreeWalkDipObstacles");
        if (existing != null)
        {
            Destroy(existing.gameObject);
        }

        if (!enableChristmasTreeWalkDip)
            return;

        GameObject root = new GameObject("ChristmasTreeWalkDipObstacles");
        root.transform.SetParent(transform, false);

        // Carve 3 invisible NavMeshObstacle boxes over the lower tree footprint behind the gift pile
        // so avatars walking across the village naturally route around the base of the tree by the gifts.
        float[] edges = { 0.552f, 0.578f, 0.614f, 0.640f };
        const float obstacleDepth = 12.0f;

        for (int i = 0; i < edges.Length - 1; i++)
        {
            float vxA = edges[i];
            float vxB = edges[i + 1];
            float vxMid = (vxA + vxB) * 0.5f;

            GetWalkableViewportYBounds(vxMid, out _, out float maxVy);
            if (!TryGetAreaPoint(vxMid, maxVy, -2.18f, out Vector3 frontMid))
                continue;
            if (!TryGetAreaPoint(vxA, maxVy, -2.18f, out Vector3 frontA))
                continue;
            if (!TryGetAreaPoint(vxB, maxVy, -2.18f, out Vector3 frontB))
                continue;

            float spanW = Mathf.Max(0.8f, Mathf.Abs(frontB.x - frontA.x) + 0.30f);
            float frontZ = frontMid.z + 0.20f;

            GameObject obsGo = new GameObject("TreeDipObs_" + i);
            obsGo.transform.SetParent(root.transform, false);
            obsGo.transform.position = new Vector3((frontA.x + frontB.x) * 0.5f, frontMid.y + 1.0f, frontZ + obstacleDepth * 0.5f);

            NavMeshObstacle obs = obsGo.AddComponent<NavMeshObstacle>();
            obs.shape = NavMeshObstacleShape.Box;
            obs.size = new Vector3(spanW, 4.0f, obstacleDepth);
            obs.carving = true;
            obs.carveOnlyStationary = true;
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

    private HouseCutoutMask GetOrCreateCutoutMask(string childName, ref HouseCutoutMask slot)
    {
        if (slot == null)
        {
            Transform existing = transform.Find(childName);
            if (existing != null)
            {
                slot = existing.GetComponent<HouseCutoutMask>();
            }
        }
        if (slot == null)
        {
            GameObject maskObj = new GameObject(childName);
            maskObj.transform.SetParent(transform, false);
            slot = maskObj.AddComponent<HouseCutoutMask>();
        }
        return slot;
    }

    /// <summary>
    /// Clips a 2D viewport polygon against the half-plane y >= minY (Sutherland-Hodgman),
    /// ensuring the Christmas tree mask never extends below the upper half even if an open scene
    /// still holds an older serialized polygon.
    /// </summary>
    private static Vector2[] ClipPolygonAboveY(Vector2[] poly, float minY)
    {
        if (poly == null || poly.Length < 3)
            return poly;

        bool needsClip = false;
        for (int i = 0; i < poly.Length; i++)
        {
            if (poly[i].y < minY - 0.0001f)
            {
                needsClip = true;
                break;
            }
        }
        if (!needsClip)
            return poly;

        var output = new List<Vector2>(poly.Length + 2);
        for (int i = 0; i < poly.Length; i++)
        {
            Vector2 a = poly[i];
            Vector2 b = poly[(i + 1) % poly.Length];
            bool aIn = a.y >= minY;
            bool bIn = b.y >= minY;

            if (aIn && bIn)
            {
                output.Add(b);
            }
            else if (aIn && !bIn)
            {
                float t = (minY - a.y) / Mathf.Min(-1e-6f, b.y - a.y);
                output.Add(Vector2.Lerp(a, b, Mathf.Clamp01(t)));
            }
            else if (!aIn && bIn)
            {
                float t = (minY - a.y) / Mathf.Max(1e-6f, b.y - a.y);
                output.Add(Vector2.Lerp(a, b, Mathf.Clamp01(t)));
                output.Add(b);
            }
        }

        return output.Count >= 3 ? output.ToArray() : poly;
    }

    private float GetEffectiveChristmasTreeMaskDepth()
    {
        return Mathf.Max(christmasTreeMaskDepth, christmasTreeMaskMinDepth);
    }

    private void SetupHouseCutoutMask()
    {
        GetOrCreateCutoutMask("HouseCutoutMask", ref _houseCutoutMask)
            .Configure(houseOutlineViewport, houseMaskDepthBehindDoorway, enableHouseCutoutMask, explicitCameraDepth: -1f);

        Vector2[] upperTreePoly = ClipPolygonAboveY(christmasTreeOutlineViewport, christmasTreeMaskMinViewportY);
        GetOrCreateCutoutMask("ChristmasTreeCutoutMask", ref _christmasTreeCutoutMask)
            .Configure(upperTreePoly, 0f, enableChristmasTreeMask, explicitCameraDepth: GetEffectiveChristmasTreeMaskDepth());

        GetOrCreateCutoutMask("RightHousesCutoutMask", ref _rightHousesCutoutMask)
            .Configure(rightHousesOutlineViewport, 0f, enableRightHousesMask, explicitCameraDepth: rightHousesMaskDepth);
    }

    private void OnValidate()
    {
        if (Application.isPlaying)
        {
            if (_houseCutoutMask != null)
                _houseCutoutMask.Configure(houseOutlineViewport, houseMaskDepthBehindDoorway, enableHouseCutoutMask, explicitCameraDepth: -1f);
            if (_christmasTreeCutoutMask != null)
            {
                Vector2[] upperTreePoly = ClipPolygonAboveY(christmasTreeOutlineViewport, christmasTreeMaskMinViewportY);
                _christmasTreeCutoutMask.Configure(upperTreePoly, 0f, enableChristmasTreeMask, explicitCameraDepth: GetEffectiveChristmasTreeMaskDepth());
            }
            if (_rightHousesCutoutMask != null)
                _rightHousesCutoutMask.Configure(rightHousesOutlineViewport, 0f, enableRightHousesMask, explicitCameraDepth: rightHousesMaskDepth);
        }
    }

    private static void DrawMaskGizmoPolygon(Camera cam, Vector2[] poly, float depth)
    {
        if (poly == null || poly.Length < 3)
            return;

        for (int i = 0; i < poly.Length; i++)
        {
            Vector2 vpA = poly[i];
            Vector2 vpB = poly[(i + 1) % poly.Length];
            Vector3 ptA = cam.ViewportToWorldPoint(new Vector3(vpA.x, vpA.y, depth));
            Vector3 ptB = cam.ViewportToWorldPoint(new Vector3(vpB.x, vpB.y, depth));
            Gizmos.DrawLine(ptA, ptB);
        }
    }

    private void OnDrawGizmos()
    {
        if (!showHouseMaskGizmo)
            return;

        Camera cam = Camera.main;
        if (cam == null)
            return;

        Gizmos.color = new Color(0.15f, 0.95f, 1.0f, 0.9f);
        if (enableHouseCutoutMask) DrawMaskGizmoPolygon(cam, houseOutlineViewport, 25.35f);
        if (enableChristmasTreeMask) DrawMaskGizmoPolygon(cam, ClipPolygonAboveY(christmasTreeOutlineViewport, christmasTreeMaskMinViewportY), GetEffectiveChristmasTreeMaskDepth());
        if (enableRightHousesMask) DrawMaskGizmoPolygon(cam, rightHousesOutlineViewport, rightHousesMaskDepth);
    }

    private void SetupFileSystemWatcher()
    {
        DisposeFileSystemWatcher();

        if (string.IsNullOrEmpty(folderPath) || !Directory.Exists(folderPath))
            return;

        try
        {
            _folderFsWatcher = new FileSystemWatcher(folderPath)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size
            };
            _folderFsWatcher.Created += OnWatchedFolderChanged;
            _folderFsWatcher.Deleted += OnWatchedFolderChanged;
            _folderFsWatcher.Renamed += OnWatchedFolderRenamed;
            _folderFsWatcher.Changed += OnWatchedFolderChanged;
            _folderFsWatcher.EnableRaisingEvents = true;
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"GameManager: Could not start FileSystemWatcher on '{folderPath}': {ex.Message}");
            DisposeFileSystemWatcher();
        }
    }

    private void OnWatchedFolderChanged(object sender, FileSystemEventArgs e)
    {
        _folderDirtyFlag = true;
    }

    private void OnWatchedFolderRenamed(object sender, RenamedEventArgs e)
    {
        _folderDirtyFlag = true;
    }

    private void DisposeFileSystemWatcher()
    {
        if (_folderFsWatcher != null)
        {
            try
            {
                _folderFsWatcher.EnableRaisingEvents = false;
                _folderFsWatcher.Created -= OnWatchedFolderChanged;
                _folderFsWatcher.Deleted -= OnWatchedFolderChanged;
                _folderFsWatcher.Renamed -= OnWatchedFolderRenamed;
                _folderFsWatcher.Changed -= OnWatchedFolderChanged;
                _folderFsWatcher.Dispose();
            }
            catch { }
            _folderFsWatcher = null;
        }
    }

    void OnDestroy()
    {
        DisposeFileSystemWatcher();
    }

    void Start()
    {
#if !UNITY_EDITOR
        StartCoroutine(EnforceBuildResolutionAfterBootRoutine());
#endif
        TryAddExistingAvatars(isInitialStartupScan: true);
        StartCoroutine(FolderWatcher());
        StartCoroutine(SkiLiftBatchWatcher());
        StartCoroutine(IdleTimeoutWatcher());
        StartCoroutine(IdleGroupSwapWatcher());
    }

    public void Update()
    {
#if !UNITY_EDITOR
        if (Time.unscaledTime >= _nextResolutionCheckTime)
        {
            bool changed = Screen.width != _lastObservedScreenWidth
                || Screen.height != _lastObservedScreenHeight
                || Screen.fullScreenMode != _lastObservedFullScreenMode;
            if (changed)
            {
                _lastObservedScreenWidth = Screen.width;
                _lastObservedScreenHeight = Screen.height;
                _lastObservedFullScreenMode = Screen.fullScreenMode;

                GetForcedBuildDimensions(out int targetW, out int targetH);
                bool matchesTarget = Screen.width == targetW && Screen.height == targetH && Screen.fullScreenMode == FullScreenMode.Windowed;
                if (!matchesTarget && _resolutionEnforceCount < 8)
                {
                    _resolutionEnforceCount++;
                    EnforceBuildResolution(true);
                }
                else if (matchesTarget)
                {
                    _resolutionEnforceCount = 0;
                    LockWindowsWindowNonResizable();
                }
            }
        }
#endif
        if (_folderDirtyFlag && Time.unscaledTime >= _nextFsWatchScanTime)
        {
            _folderDirtyFlag = false;
            _nextFsWatchScanTime = Time.unscaledTime + 0.2f;
            TryAddExistingAvatars(isInitialStartupScan: false);
        }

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

    public void SpawnAvatar(string file = null, bool startAsActive = true, bool allowPlaceholderWithoutFile = false)
    {
        TrySpawnAvatarInternal(file, startAsActive, allowPlaceholderWithoutFile);
    }

    private bool TrySpawnAvatarInternal(string file, bool startAsActive, bool allowPlaceholderWithoutFile)
    {
        if (!allowPlaceholderWithoutFile)
        {
            if (string.IsNullOrEmpty(file) || !File.Exists(file))
            {
                Debug.LogWarning($"[SkinCleanup] Skipping spawn because skin file is missing: '{file}'");
                return false;
            }
        }

        bool is3DFile = !string.IsNullOrEmpty(file) &&
                        file.EndsWith(".av3d", StringComparison.OrdinalIgnoreCase);

        if (!startAsActive && CountEffectiveVisibleAvatars() >= GetTargetVisibleAvatarCount())
        {
            RegisterDormantFileAvatar(file, is3DFile, isDebugPlaceholder: allowPlaceholderWithoutFile && string.IsNullOrEmpty(file));
            OnAvatarsChanged?.Invoke();
            return true;
        }

        Vector3 spawnPosition = GetSpawnPosition(_totalSpawnSlotIndex++, out Team team, out PlayerRole role);
        Avatar newAvatar = InstantiateAvatarObject(
            file,
            is3DFile,
            spawnPosition,
            team,
            role,
            fallbackName: null,
            fallbackId: null,
            allowPlaceholderWithoutFile: allowPlaceholderWithoutFile);

        if (newAvatar == null)
            return false;

        if (startAsActive)
        {
            _activeCommandAvatars.Add(newAvatar);
            newAvatar.MarkActiveFromWebSocket();
            ReconcileIdleOutsidePool();
        }
        else
        {
            AssignToIdlePool(newAvatar, snapHiddenImmediately: false);
        }

        OnAvatarsChanged?.Invoke();
        return true;
    }

    private Avatar InstantiateAvatarObject(
        string file,
        bool is3DFile,
        Vector3 spawnPosition,
        Team team,
        PlayerRole role,
        string fallbackName,
        string fallbackId,
        bool allowPlaceholderWithoutFile = false)
    {
        if (!allowPlaceholderWithoutFile)
        {
            if (string.IsNullOrEmpty(file) || !File.Exists(file))
            {
                Debug.LogWarning($"[SkinCleanup] Refusing to spawn placeholder; skin file not found: '{file}'");
                return null;
            }
            is3DFile = file.EndsWith(".av3d", StringComparison.OrdinalIgnoreCase);
        }

        GameObject prefabToSpawn = is3DFile
            ? (Avatar3DPrefab != null ? Avatar3DPrefab : Resources.Load<GameObject>("Avatar3D/Avatar3D"))
            : AvatarPrefab;

        if (prefabToSpawn == null)
        {
            Debug.LogWarning(is3DFile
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

        newAvatar.team = team;
        newAvatar.role = role;
        newAvatar.avatarFilePath = file;
        newAvatar.isDebugPlaceholder = allowPlaceholderWithoutFile && string.IsNullOrEmpty(file);

        if (!string.IsNullOrEmpty(file))
        {
            bool skinLoaded = false;
            if (is3DFile)
            {
                if (newAvatar.rig3D != null && File.Exists(file) &&
                    newAvatar.rig3D.LoadFromFile(file) && newAvatar.rig3D.HasLoadedDynamicMesh)
                {
                    newAvatar.RefreshRigReferences();
                    skinLoaded = true;
                }
            }
            else if (!newAvatar.Is3DAvatar && newAvatar.rend != null && File.Exists(file))
            {
                Texture2D loadedTex = LoadTexture(file);
                if (loadedTex != null)
                {
                    newAvatar.SetOwnedRuntimeTexture(loadedTex);
                    skinLoaded = true;
                }
            }

            if (!skinLoaded)
            {
                Debug.LogWarning($"[SkinCleanup] Failed to load skin '{file}' — destroying placeholder instance instead of spawning.");
                newAvatarObj.SetActive(false);
                Destroy(newAvatarObj);
                return null;
            }

            string fileName = Path.GetFileName(file);
            string avatarId = Path.GetFileNameWithoutExtension(file);
            string avatarName = avatarId.Split('_')[0];
            if (newAvatar.nameTag != null)
            {
                newAvatar.nameTag.text = avatarName;
            }
            newAvatar.avatarName = avatarName;
            newAvatar.avatarId = avatarId;
            newAvatar.avatarFileName = fileName;
        }
        else
        {
            if (!string.IsNullOrEmpty(fallbackName))
            {
                newAvatar.avatarName = fallbackName;
                if (newAvatar.nameTag != null)
                {
                    newAvatar.nameTag.text = fallbackName;
                }
            }
            if (!string.IsNullOrEmpty(fallbackId))
            {
                newAvatar.avatarId = fallbackId;
            }
        }

        if (newAvatar.nameTag != null)
        {
            newAvatar.nameTag.color = Color.black;
        }
        newAvatar.ConfigureNameTagStyle();
        newAvatar.originalY = newAvatarObj.transform.position.y;

        avatars.Add(newAvatar);
        RegisterLiveAvatarLookups(newAvatar);
        return newAvatar;
    }

    private void RegisterLiveAvatarLookups(Avatar avatar)
    {
        if (avatar == null)
            return;

        if (!string.IsNullOrEmpty(avatar.avatarName))
        {
            _avatarDictionary[avatar.avatarName] = avatar;
        }
        if (!string.IsNullOrEmpty(avatar.avatarId))
        {
            _avatarById[avatar.avatarId] = avatar;
        }
        if (!string.IsNullOrEmpty(avatar.avatarFileName))
        {
            _avatarByFile[avatar.avatarFileName] = avatar;
        }
    }

    private void UnregisterLiveAvatarLookups(Avatar avatar)
    {
        if (avatar == null)
            return;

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

    private void RegisterDormantFileAvatar(string file, bool is3DFile, bool isDebugPlaceholder = false)
    {
        if (!isDebugPlaceholder && (string.IsNullOrEmpty(file) || !File.Exists(file)))
            return;

        Vector3 samplePos = GetSpawnPosition(_totalSpawnSlotIndex++, out Team team, out PlayerRole role);
        string fileName = !string.IsNullOrEmpty(file) ? Path.GetFileName(file) : null;
        string avatarId = !string.IsNullOrEmpty(file) ? Path.GetFileNameWithoutExtension(file) : ("Avatar_" + _totalSpawnSlotIndex);
        string avatarName = !string.IsNullOrEmpty(avatarId) ? avatarId.Split('_')[0] : avatarId;

        AddOrReplaceDormantRecord(new DormantAvatarRecord
        {
            filePath = file,
            avatarName = avatarName,
            avatarId = avatarId,
            avatarFileName = fileName,
            is3D = is3DFile,
            isDebugPlaceholder = isDebugPlaceholder,
            team = team,
            role = role,
            originalY = samplePos.y
        });
    }

    private void AddOrReplaceDormantRecord(DormantAvatarRecord record)
    {
        if (record == null)
            return;

        for (int i = _dormantIdleCrowd.Count - 1; i >= 0; i--)
        {
            DormantAvatarRecord existing = _dormantIdleCrowd[i];
            if (existing == null)
            {
                _dormantIdleCrowd.RemoveAt(i);
                continue;
            }

            bool sameId = !string.IsNullOrEmpty(record.avatarId) &&
                          string.Equals(existing.avatarId, record.avatarId, StringComparison.OrdinalIgnoreCase);
            bool samePath = !string.IsNullOrEmpty(record.filePath) &&
                            string.Equals(existing.filePath, record.filePath, StringComparison.OrdinalIgnoreCase);
            if (sameId || samePath)
            {
                _dormantIdleCrowd.RemoveAt(i);
            }
        }

        _dormantIdleCrowd.Add(record);
    }

    private static bool IsSupportedAvatarFile(string file)
    {
        if (string.IsNullOrEmpty(file))
            return false;
        string ext = Path.GetExtension(file).ToLowerInvariant();
        return ext == ".av3d" || ext == ".png" || ext == ".jpg" || ext == ".jpeg";
    }

    private bool EnsureAvatarFolderReady()
    {
        if (string.IsNullOrEmpty(folderPath) || !Directory.Exists(folderPath))
        {
            string resolved = ResolveAvatarFolderPath();
            if (!string.Equals(resolved, folderPath, StringComparison.OrdinalIgnoreCase))
            {
                folderPath = resolved;
                SetupFileSystemWatcher();
            }
        }
        return !string.IsNullOrEmpty(folderPath) && Directory.Exists(folderPath);
    }

    /// <summary>
    /// Authoritatively looks up an avatar's skin file inside the watched wall_avatars folder
    /// by saved filePath, avatarFileName, or avatarId. Returns false if the skin cannot be found.
    /// </summary>
    private bool TryResolveAvatarSkinFile(
        string preferredPath,
        string avatarFileName,
        string avatarId,
        out string resolvedPath,
        out bool folderAvailable)
    {
        resolvedPath = null;
        folderAvailable = EnsureAvatarFolderReady();
        if (!folderAvailable)
            return false;

        // 1. Check the saved path first if it still exists and is a supported skin file.
        if (!string.IsNullOrEmpty(preferredPath) && IsSupportedAvatarFile(preferredPath) && File.Exists(preferredPath))
        {
            resolvedPath = preferredPath;
            return true;
        }

        // 2. Check directly inside wall_avatars using the filename.
        if (!string.IsNullOrEmpty(avatarFileName))
        {
            string directCandidate = Path.Combine(folderPath, Path.GetFileName(avatarFileName));
            if (IsSupportedAvatarFile(directCandidate) && File.Exists(directCandidate))
            {
                resolvedPath = directCandidate;
                return true;
            }
        }

        // 3. Check directly inside wall_avatars using avatarId with supported extensions.
        if (!string.IsNullOrEmpty(avatarId))
        {
            string[] exts = { ".av3d", ".png", ".jpg", ".jpeg" };
            for (int i = 0; i < exts.Length; i++)
            {
                string idCandidate = Path.Combine(folderPath, avatarId + exts[i]);
                if (File.Exists(idCandidate))
                {
                    resolvedPath = idCandidate;
                    return true;
                }
            }
        }

        // 4. Fallback case-insensitive scan of wall_avatars for exact filename or avatarId match.
        string[] files = GetFiles();
        if (files != null)
        {
            string targetFileName = !string.IsNullOrEmpty(avatarFileName) ? Path.GetFileName(avatarFileName) : null;
            for (int i = 0; i < files.Length; i++)
            {
                string candidate = files[i];
                string candFileName = Path.GetFileName(candidate);
                string candId = Path.GetFileNameWithoutExtension(candidate);

                if ((!string.IsNullOrEmpty(targetFileName) && string.Equals(candFileName, targetFileName, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrEmpty(avatarId) && string.Equals(candId, avatarId, StringComparison.OrdinalIgnoreCase)))
                {
                    resolvedPath = candidate;
                    return true;
                }
            }
        }

        return false;
    }

    private void ForgetDeletedAvatarFile(string filePath, string avatarFileName, string avatarId)
    {
        if (!string.IsNullOrEmpty(filePath))
        {
            _knownFileWriteTicks.Remove(filePath);
            activeAvatars.RemoveAll(p => string.Equals(p, filePath, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrEmpty(avatarFileName) || !string.IsNullOrEmpty(avatarId))
        {
            List<string> staleKeys = null;
            foreach (string key in _knownFileWriteTicks.Keys)
            {
                string keyFile = Path.GetFileName(key);
                string keyId = Path.GetFileNameWithoutExtension(key);
                if ((!string.IsNullOrEmpty(avatarFileName) && string.Equals(keyFile, avatarFileName, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrEmpty(avatarId) && string.Equals(keyId, avatarId, StringComparison.OrdinalIgnoreCase)))
                {
                    if (staleKeys == null) staleKeys = new List<string>();
                    staleKeys.Add(key);
                }
            }
            if (staleKeys != null)
            {
                for (int i = 0; i < staleKeys.Count; i++)
                {
                    _knownFileWriteTicks.Remove(staleKeys[i]);
                }
            }

            activeAvatars.RemoveAll(p =>
                (!string.IsNullOrEmpty(avatarFileName) && string.Equals(Path.GetFileName(p), avatarFileName, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrEmpty(avatarId) && string.Equals(Path.GetFileNameWithoutExtension(p), avatarId, StringComparison.OrdinalIgnoreCase)));
        }

        _dormantIdleCrowd.RemoveAll(r => r == null ||
            (!r.isDebugPlaceholder && (
                (!string.IsNullOrEmpty(filePath) && string.Equals(r.filePath, filePath, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrEmpty(avatarFileName) && string.Equals(r.avatarFileName, avatarFileName, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrEmpty(avatarId) && string.Equals(r.avatarId, avatarId, StringComparison.OrdinalIgnoreCase)))));
    }

    private void PermanentlyDespawnDeletedAvatar(Avatar avatar, string reason)
    {
        if (avatar == null)
            return;

        string removedPath = avatar.avatarFilePath;
        string removedFileName = avatar.avatarFileName;
        string removedId = avatar.avatarId;
        string removedName = avatar.avatarName;

        LeaveSkiQueue(avatar);
        _activeCommandAvatars.Remove(avatar);
        RemoveFromIdleGroups(avatar);
        avatars.Remove(avatar);
        UnregisterLiveAvatarLookups(avatar);
        ForgetDeletedAvatarFile(removedPath, removedFileName, removedId);

        avatar.gameObject.SetActive(false);
        Destroy(avatar.gameObject);

        Debug.Log($"[SkinCleanup] Despawned avatar '{removedName}' ({removedFileName}) immediately: {reason}");
    }

    private bool SyncDeletedAvatarFiles(string[] currentFiles)
    {
        if (!EnsureAvatarFolderReady())
            return false;

        HashSet<string> existingPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string> pathByFileName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string> pathById = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (currentFiles != null)
        {
            for (int i = 0; i < currentFiles.Length; i++)
            {
                string f = currentFiles[i];
                if (string.IsNullOrEmpty(f))
                    continue;
                existingPaths.Add(f);
                string fn = Path.GetFileName(f);
                string id = Path.GetFileNameWithoutExtension(f);
                if (!string.IsNullOrEmpty(fn)) pathByFileName[fn] = f;
                if (!string.IsNullOrEmpty(id)) pathById[id] = f;
            }
        }

        bool anyRemoved = false;

        // 1. Check all live avatars: if skin file no longer exists in wall_avatars, despawn immediately!
        for (int i = avatars.Count - 1; i >= 0; i--)
        {
            Avatar avatar = avatars[i];
            if (avatar == null)
            {
                avatars.RemoveAt(i);
                continue;
            }

            if (avatar.isDebugPlaceholder)
                continue;

            bool found = !string.IsNullOrEmpty(avatar.avatarFilePath) && existingPaths.Contains(avatar.avatarFilePath);
            if (!found && !string.IsNullOrEmpty(avatar.avatarFileName) &&
                pathByFileName.TryGetValue(Path.GetFileName(avatar.avatarFileName), out string matchedByFile))
            {
                avatar.avatarFilePath = matchedByFile;
                found = true;
            }
            if (!found && !string.IsNullOrEmpty(avatar.avatarId) &&
                pathById.TryGetValue(avatar.avatarId, out string matchedById))
            {
                avatar.avatarFilePath = matchedById;
                avatar.avatarFileName = Path.GetFileName(matchedById);
                found = true;
            }

            if (!found)
            {
                PermanentlyDespawnDeletedAvatar(avatar, "skin file deleted from wall_avatars");
                anyRemoved = true;
            }
        }

        // 2. Check all dormant house records: if skin file no longer exists in wall_avatars, purge immediately!
        for (int i = _dormantIdleCrowd.Count - 1; i >= 0; i--)
        {
            DormantAvatarRecord rec = _dormantIdleCrowd[i];
            if (rec == null)
            {
                _dormantIdleCrowd.RemoveAt(i);
                continue;
            }

            if (rec.isDebugPlaceholder)
                continue;

            bool found = !string.IsNullOrEmpty(rec.filePath) && existingPaths.Contains(rec.filePath);
            if (!found && !string.IsNullOrEmpty(rec.avatarFileName) &&
                pathByFileName.TryGetValue(Path.GetFileName(rec.avatarFileName), out string matchedByFile))
            {
                rec.filePath = matchedByFile;
                rec.is3D = matchedByFile.EndsWith(".av3d", StringComparison.OrdinalIgnoreCase);
                found = true;
            }
            if (!found && !string.IsNullOrEmpty(rec.avatarId) &&
                pathById.TryGetValue(rec.avatarId, out string matchedById))
            {
                rec.filePath = matchedById;
                rec.avatarFileName = Path.GetFileName(matchedById);
                rec.is3D = matchedById.EndsWith(".av3d", StringComparison.OrdinalIgnoreCase);
                found = true;
            }

            if (!found)
            {
                _dormantIdleCrowd.RemoveAt(i);
                ForgetDeletedAvatarFile(rec.filePath, rec.avatarFileName, rec.avatarId);
                Debug.Log($"[SkinCleanup] Removed dormant avatar '{rec.avatarName}' ({rec.avatarFileName}): skin file deleted from wall_avatars.");
                anyRemoved = true;
            }
        }

        // 3. Clean stale entries from _knownFileWriteTicks and activeAvatars so re-added files spawn cleanly.
        List<string> deletedKnownKeys = null;
        foreach (string trackedPath in _knownFileWriteTicks.Keys)
        {
            if (!existingPaths.Contains(trackedPath))
            {
                if (deletedKnownKeys == null) deletedKnownKeys = new List<string>();
                deletedKnownKeys.Add(trackedPath);
            }
        }
        if (deletedKnownKeys != null)
        {
            for (int i = 0; i < deletedKnownKeys.Count; i++)
            {
                _knownFileWriteTicks.Remove(deletedKnownKeys[i]);
            }
        }
        activeAvatars.RemoveAll(p => !existingPaths.Contains(p));

        if (anyRemoved)
        {
            ReconcileIdleOutsidePool();
            OnAvatarsChanged?.Invoke();
        }

        return anyRemoved;
    }

    private Avatar SpawnFromDormantRecord(DormantAvatarRecord record, bool spawnAtHouse, out bool shouldRequeueForRetry)
    {
        shouldRequeueForRetry = false;
        if (record == null)
            return null;

        string resolvedFile = record.filePath;
        bool is3D = record.is3D;

        if (!record.isDebugPlaceholder)
        {
            if (!TryResolveAvatarSkinFile(record.filePath, record.avatarFileName, record.avatarId, out resolvedFile, out bool folderAvailable))
            {
                if (!folderAvailable)
                {
                    // Folder temporarily unavailable: keep dormant and retry later without spawning a placeholder.
                    shouldRequeueForRetry = true;
                    return null;
                }

                // Skin cannot be found in wall_avatars: assume deleted and purge permanently!
                Debug.Log($"[SkinCleanup] Dormant avatar '{record.avatarName}' ({record.avatarFileName}) skin not found in wall_avatars on respawn; assuming deleted and removing.");
                ForgetDeletedAvatarFile(record.filePath, record.avatarFileName, record.avatarId);
                OnAvatarsChanged?.Invoke();
                return null;
            }

            is3D = resolvedFile.EndsWith(".av3d", StringComparison.OrdinalIgnoreCase);
            record.filePath = resolvedFile;
            record.avatarFileName = Path.GetFileName(resolvedFile);
            record.avatarId = Path.GetFileNameWithoutExtension(resolvedFile);
            record.is3D = is3D;
        }

        float refY = Mathf.Abs(record.originalY) > 0.0001f ? record.originalY : -2.89f;
        Vector3 spawnPos = spawnAtHouse
            ? GetIdleCrowdHideWorldPoint(refY)
            : (TryGetRandomWalkablePoint(refY, out Vector3 pt) ? pt : GetIdleCrowdHideWorldPoint(refY));

        Avatar spawned = InstantiateAvatarObject(
            resolvedFile,
            is3D,
            spawnPos,
            record.team,
            record.role,
            record.avatarName,
            record.avatarId,
            allowPlaceholderWithoutFile: record.isDebugPlaceholder);

        if (spawned == null && !record.isDebugPlaceholder)
        {
            if (string.IsNullOrEmpty(resolvedFile) || !File.Exists(resolvedFile))
            {
                ForgetDeletedAvatarFile(record.filePath, record.avatarFileName, record.avatarId);
                OnAvatarsChanged?.Invoke();
            }
            else
            {
                // File still exists on disk (e.g. transiently locked/writing): retry later rather than spawning a placeholder.
                shouldRequeueForRetry = true;
            }
        }

        return spawned;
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

        if (EnsureAvatarFolderReady())
        {
            activeAvatars.RemoveAll(p => string.IsNullOrEmpty(p) || !File.Exists(p));
        }

        for (int i = activeAvatars.Count - 1; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            (activeAvatars[i], activeAvatars[j]) = (activeAvatars[j], activeAvatars[i]);
        }

        for (int i = 0; i < activeAvatars.Count; i++)
        {
            SpawnAvatar(activeAvatars[i], startAsActive: false);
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
            yield return new WaitForSeconds(checkInterval);
            TryAddExistingAvatars(isInitialStartupScan: false);
        }
    }

    public void TriggerImmediateFolderScan()
    {
        TryAddExistingAvatars(isInitialStartupScan: false);
    }

    void TryAddExistingAvatars(bool isInitialStartupScan = false)
    {
        if (!EnsureAvatarFolderReady())
            return;

        string[] files = GetFiles();
        if (files == null)
            return;

        // First detect any deleted skin files in wall_avatars and despawn/purge their avatars immediately!
        if (!isInitialStartupScan)
        {
            SyncDeletedAvatarFiles(files);
        }

        if (files.Length == 0)
            return;

        // Sort oldest -> newest so newest avatars are prioritized on startup and new arrivals process in order.
        Array.Sort(files, (a, b) => File.GetLastWriteTime(a).CompareTo(File.GetLastWriteTime(b)));

        int targetVisible = GetTargetVisibleAvatarCount();
        int startupVisibleStart = isInitialStartupScan ? Mathf.Max(0, files.Length - targetVisible) : 0;

        for (int i = 0; i < files.Length; i++)
        {
            string file = files[i];
            if (!File.Exists(file))
                continue;

            long writeTicks = File.GetLastWriteTime(file).Ticks;

            if (_knownFileWriteTicks.TryGetValue(file, out long previousTicks))
            {
                if (previousTicks == writeTicks)
                    continue;

                _knownFileWriteTicks[file] = writeTicks;
                string updatedFileName = Path.GetFileName(file);
                string updatedId = Path.GetFileNameWithoutExtension(file);
                string updatedName = updatedId.Split('_')[0];

                Avatar existingAvatar = null;
                if (!string.IsNullOrEmpty(updatedFileName))
                    _avatarByFile.TryGetValue(updatedFileName, out existingAvatar);
                if (existingAvatar == null && !string.IsNullOrEmpty(updatedId))
                    _avatarById.TryGetValue(updatedId, out existingAvatar);
                if (existingAvatar == null && !string.IsNullOrEmpty(updatedName))
                    _avatarDictionary.TryGetValue(updatedName, out existingAvatar);

                if (existingAvatar != null)
                {
                    existingAvatar.avatarFilePath = file;
                    if (file.EndsWith(".av3d", StringComparison.OrdinalIgnoreCase) && existingAvatar.rig3D != null)
                    {
                        if (existingAvatar.rig3D.LoadFromFile(file))
                        {
                            existingAvatar.RefreshRigReferences();
                        }
                    }
                    else if (!existingAvatar.Is3DAvatar && existingAvatar.rend != null)
                    {
                        Texture2D updatedTex = LoadTexture(file);
                        if (updatedTex != null)
                        {
                            existingAvatar.SetOwnedRuntimeTexture(updatedTex);
                        }
                    }
                }
                continue;
            }

            if (isInitialStartupScan)
            {
                bool is3DFile = file.EndsWith(".av3d", StringComparison.OrdinalIgnoreCase);
                if (i < startupVisibleStart)
                {
                    // Older existing files go straight into the despawned house pool on boot (0 GameObjects spawned).
                    _knownFileWriteTicks[file] = writeTicks;
                    activeAvatars.Add(file);
                    RegisterDormantFileAvatar(file, is3DFile);
                }
                else
                {
                    if (TrySpawnAvatarInternal(file, startAsActive: false, allowPlaceholderWithoutFile: false))
                    {
                        _knownFileWriteTicks[file] = writeTicks;
                        activeAvatars.Add(file);
                    }
                }
            }
            else
            {
                // Newly joined user: spawn outside as Active so they wander around for 1 minute with time to act.
                // Only record as known if skin actually loaded; otherwise retry cleanly on the next scan.
                if (TrySpawnAvatarInternal(file, startAsActive: true, allowPlaceholderWithoutFile: false))
                {
                    _knownFileWriteTicks[file] = writeTicks;
                    activeAvatars.Add(file);
                }
            }
        }

        if (isInitialStartupScan)
        {
            OnAvatarsChanged?.Invoke();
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
        if (string.IsNullOrEmpty(file) || !File.Exists(file))
            return null;

        const int maxAttempts = 3;
        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            try
            {
                byte[] data;
                using (FileStream fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    int length = (int)fs.Length;
                    if (length <= 0)
                    {
                        if (attempt + 1 < maxAttempts)
                        {
                            System.Threading.Thread.Sleep(20);
                            continue;
                        }
                        return null;
                    }
                    data = new byte[length];
                    int offset = 0;
                    while (offset < length)
                    {
                        int read = fs.Read(data, offset, length - offset);
                        if (read <= 0)
                            break;
                        offset += read;
                    }
                    if (offset < length)
                    {
                        if (attempt + 1 < maxAttempts)
                        {
                            System.Threading.Thread.Sleep(20);
                            continue;
                        }
                        return null;
                    }
                }

                Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!tex.LoadImage(data))
                {
                    Destroy(tex);
                    if (attempt + 1 < maxAttempts)
                    {
                        System.Threading.Thread.Sleep(20);
                        continue;
                    }
                    Debug.LogWarning("Failed to load image: " + file);
                    return null;
                }

                Debug.Log("Updated texture: " + Path.GetFileName(file));
                return tex;
            }
            catch (IOException ex)
            {
                if (attempt + 1 < maxAttempts)
                {
                    System.Threading.Thread.Sleep(25);
                    continue;
                }
                Debug.LogWarning($"Transient IO error loading texture '{file}': {ex.Message}");
                return null;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"Failed to read texture '{file}': {ex.Message}");
                return null;
            }
        }

        return null;
    }

    [ContextMenu("Spawn Avatar")]
    public void SpawnAvatarFromEditor()
    {
        SpawnAvatar(file: null, startAsActive: true, allowPlaceholderWithoutFile: true);
    }

    [ContextMenu("Spawn 3D Avatar")]
    public void Spawn3DAvatar(string displayName = "AVATAR 3D")
    {
        Vector3 spawnPosition = GetSpawnPosition(_totalSpawnSlotIndex++, out Team team, out PlayerRole role);
        string uniqueId = displayName + "_" + _totalSpawnSlotIndex;
        Avatar newAvatar = InstantiateAvatarObject(
            file: null,
            is3DFile: true,
            spawnPosition: spawnPosition,
            team: team,
            role: role,
            fallbackName: displayName,
            fallbackId: uniqueId,
            allowPlaceholderWithoutFile: true);
        if (newAvatar == null)
            return;

        _activeCommandAvatars.Add(newAvatar);
        newAvatar.MarkActiveFromWebSocket();
        ReconcileIdleOutsidePool();
        OnAvatarsChanged?.Invoke();
    }

    [ContextMenu("Spawn All")]
    public void SpawnAllAvatarFromEditor()
    {
        int count = Mathf.Max(1, avatarSpawnPositions.Count);
        for (int i = 0; i < count; i++)
        {
            SpawnAvatar(file: null, startAsActive: true, allowPlaceholderWithoutFile: true);
        }
    }

    public List<string> GetActiveAvatarNames()
    {
        HashSet<string> names = new HashSet<string>(_avatarDictionary.Keys, StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < _dormantIdleCrowd.Count; i++)
        {
            DormantAvatarRecord rec = _dormantIdleCrowd[i];
            if (rec != null && !string.IsNullOrEmpty(rec.avatarName))
            {
                names.Add(rec.avatarName);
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

    private bool TryResolveAvatar(string identifier, out Avatar avatar)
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

    private bool TryResolveDormantRecord(string identifier, out DormantAvatarRecord record)
    {
        record = null;
        if (string.IsNullOrWhiteSpace(identifier))
            return false;

        string key = identifier.Trim();
        string fileName = Path.GetFileName(key);
        string idNoExt = Path.GetFileNameWithoutExtension(key);

        for (int i = 0; i < _dormantIdleCrowd.Count; i++)
        {
            DormantAvatarRecord candidate = _dormantIdleCrowd[i];
            if (candidate == null)
                continue;

            if ((!string.IsNullOrEmpty(candidate.avatarId) && string.Equals(candidate.avatarId, key, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrEmpty(fileName) && !string.IsNullOrEmpty(candidate.avatarFileName) && string.Equals(candidate.avatarFileName, fileName, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrEmpty(idNoExt) && !string.IsNullOrEmpty(candidate.avatarId) && string.Equals(candidate.avatarId, idNoExt, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrEmpty(candidate.avatarName) && string.Equals(candidate.avatarName, key, StringComparison.OrdinalIgnoreCase)))
            {
                record = candidate;
                return true;
            }
        }

        return false;
    }

    private bool TryResolveOrWakeAvatar(string avatarId, string file, string name, out Avatar targetAvatar)
    {
        if (TryResolveAvatar(avatarId, out targetAvatar) ||
            TryResolveAvatar(file, out targetAvatar) ||
            TryResolveAvatar(name, out targetAvatar))
        {
            if (targetAvatar != null && !targetAvatar.isDebugPlaceholder)
            {
                if (!TryResolveAvatarSkinFile(targetAvatar.avatarFilePath, targetAvatar.avatarFileName, targetAvatar.avatarId, out string resolvedLivePath, out bool folderAvailable))
                {
                    if (folderAvailable)
                    {
                        PermanentlyDespawnDeletedAvatar(targetAvatar, "skin missing from wall_avatars on WebSocket action");
                        ReconcileIdleOutsidePool();
                        OnAvatarsChanged?.Invoke();
                        targetAvatar = null;
                        return false;
                    }
                }
                else
                {
                    targetAvatar.avatarFilePath = resolvedLivePath;
                }
            }
            return true;
        }

        if (TryResolveDormantRecord(avatarId, out DormantAvatarRecord dormant) ||
            TryResolveDormantRecord(file, out dormant) ||
            TryResolveDormantRecord(name, out dormant))
        {
            _dormantIdleCrowd.Remove(dormant);
            targetAvatar = SpawnFromDormantRecord(dormant, spawnAtHouse: true, out bool shouldRequeueForRetry);
            if (targetAvatar != null)
            {
                Debug.Log($"[WebSocket] Respawned dormant avatar '{targetAvatar.avatarName}' from the ski rental house.");
                return true;
            }
            if (shouldRequeueForRetry)
            {
                AddOrReplaceDormantRecord(dormant);
            }
        }

        targetAvatar = null;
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
            List<Avatar> snapshot = new List<Avatar>(avatars);
            for (int i = 0; i < snapshot.Count; i++)
            {
                Avatar avatar = snapshot[i];
                if (avatar != null && avatar.IsOutsideVisible && !avatar.IsPerformingManualAction)
                {
                    ActivateAvatarFromWebSocket(avatar);
                    avatar.PlayEmote(command, fromWebSocket: true);
                }
            }
            return;
        }

        if (!TryResolveOrWakeAvatar(avatarId, file, name, out Avatar targetAvatar))
        {
            // Flush folder watcher once in case the file arrived before the 2s poll interval.
            TryAddExistingAvatars(isInitialStartupScan: false);
            TryResolveOrWakeAvatar(avatarId, file, name, out targetAvatar);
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
        _activeCommandAvatars.Clear();
        _nextSwapGroupIndex = 0;
        _totalSpawnSlotIndex = 0;
    }

    public int GetTargetVisibleAvatarCount()
    {
        return Mathf.Max(1, idleOutsideGroupCount) * Mathf.Max(1, idleOutsideGroupSize);
    }

    private void PruneDeadAvatarReferences()
    {
        avatars.RemoveAll(a => a == null || !a.gameObject.activeInHierarchy);
        _activeCommandAvatars.RemoveWhere(a => a == null || !a.gameObject.activeInHierarchy);
        EnsureIdleGroupContainers();
        for (int i = 0; i < _idleOutsideGroups.Count; i++)
        {
            _idleOutsideGroups[i].RemoveAll(a => a == null || !a.gameObject.activeInHierarchy);
        }
        _dormantIdleCrowd.RemoveAll(r => r == null);
    }

    private int CountLiveIdleOutside()
    {
        int count = 0;
        for (int i = 0; i < _idleOutsideGroups.Count; i++)
        {
            List<Avatar> grp = _idleOutsideGroups[i];
            for (int j = 0; j < grp.Count; j++)
            {
                Avatar a = grp[j];
                if (a != null && a.gameObject.activeInHierarchy && a.crowdState == AvatarCrowdState.IdleOutside)
                {
                    count++;
                }
            }
        }
        return count;
    }

    private int CountWalkingToDespawn()
    {
        int count = 0;
        for (int i = 0; i < avatars.Count; i++)
        {
            Avatar a = avatars[i];
            if (a != null && a.gameObject.activeInHierarchy && a.crowdState == AvatarCrowdState.IdleCrowd)
            {
                count++;
            }
        }
        return count;
    }

    private int CountEffectiveVisibleAvatars()
    {
        PruneDeadAvatarReferences();
        return _activeCommandAvatars.Count + CountLiveIdleOutside() + CountWalkingToDespawn();
    }

    private int GetDesiredIdleOutsideCount()
    {
        return Mathf.Max(0, GetTargetVisibleAvatarCount() - _activeCommandAvatars.Count);
    }

    private int FindSmallestIdleOutsideGroup()
    {
        EnsureIdleGroupContainers();
        int bestIdx = 0;
        int bestCount = int.MaxValue;

        for (int i = 0; i < _idleOutsideGroups.Count; i++)
        {
            int count = _idleOutsideGroups[i].Count;
            if (count < bestCount)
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

        PruneDeadAvatarReferences();
        _activeCommandAvatars.Remove(avatar);
        RemoveFromIdleGroups(avatar);

        int desiredIdle = GetDesiredIdleOutsideCount();
        int currentIdle = CountLiveIdleOutside();

        if (!snapHiddenImmediately && currentIdle < desiredIdle)
        {
            int groupIdx = FindSmallestIdleOutsideGroup();
            _idleOutsideGroups[groupIdx].Add(avatar);
            avatar.EnterIdleOutside(groupIdx);
        }
        else if (snapHiddenImmediately)
        {
            DespawnAvatarIntoIdleHouse(avatar, reconcileAfter: false);
        }
        else
        {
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

        // Top up or trim idle avatars so active + idleOutside stays capped at 30 when active <= 30.
        ReconcileIdleOutsidePool();
    }

    public void DespawnAvatarIntoIdleHouse(Avatar avatar, bool reconcileAfter = true)
    {
        if (avatar == null)
            return;

        // If a WebSocket command woke this avatar up right as it arrived at the house, keep it alive!
        if (avatar.crowdState == AvatarCrowdState.Active)
            return;

        LeaveSkiQueue(avatar);
        _activeCommandAvatars.Remove(avatar);
        RemoveFromIdleGroups(avatar);
        avatars.Remove(avatar);
        UnregisterLiveAvatarLookups(avatar);

        bool keepDormantRecord = true;
        string resolvedFilePath = avatar.avatarFilePath;
        string resolvedFileName = avatar.avatarFileName;
        string resolvedId = avatar.avatarId;
        bool is3D = avatar.Is3DAvatar;

        if (!avatar.isDebugPlaceholder)
        {
            if (TryResolveAvatarSkinFile(avatar.avatarFilePath, avatar.avatarFileName, avatar.avatarId, out string foundPath, out bool folderAvailable))
            {
                resolvedFilePath = foundPath;
                resolvedFileName = Path.GetFileName(foundPath);
                resolvedId = Path.GetFileNameWithoutExtension(foundPath);
                is3D = foundPath.EndsWith(".av3d", StringComparison.OrdinalIgnoreCase);
            }
            else if (folderAvailable)
            {
                // Skin file was deleted from wall_avatars: do not keep a dead dormant record.
                keepDormantRecord = false;
                ForgetDeletedAvatarFile(avatar.avatarFilePath, avatar.avatarFileName, avatar.avatarId);
                Debug.Log($"[SkinCleanup] Avatar '{avatar.avatarName}' ({avatar.avatarFileName}) entered house with missing skin; permanently removed.");
            }
        }

        if (keepDormantRecord)
        {
            DormantAvatarRecord record = new DormantAvatarRecord
            {
                filePath = resolvedFilePath,
                avatarName = avatar.avatarName,
                avatarId = resolvedId,
                avatarFileName = resolvedFileName,
                is3D = is3D,
                isDebugPlaceholder = avatar.isDebugPlaceholder,
                team = avatar.team,
                role = avatar.role,
                originalY = avatar.originalY
            };
            AddOrReplaceDormantRecord(record);
        }

        avatar.gameObject.SetActive(false);
        Destroy(avatar.gameObject);

        if (!keepDormantRecord)
        {
            OnAvatarsChanged?.Invoke();
        }

        if (reconcileAfter)
        {
            ReconcileIdleOutsidePool();
        }
    }

    private void ReconcileIdleOutsidePool()
    {
        PruneDeadAvatarReferences();

        int targetVisible = GetTargetVisibleAvatarCount();
        int desiredIdle = GetDesiredIdleOutsideCount();
        int currentIdle = CountLiveIdleOutside();

        // 1. If active + idleOutside exceeds 30 (too many idle avatars outside), send excess idle avatars
        //    back into the ski rental house to despawn.
        int excess = currentIdle - desiredIdle;
        if (excess > 0)
        {
            List<Avatar> candidates = new List<Avatar>();
            for (int g = 0; g < _idleOutsideGroups.Count; g++)
            {
                List<Avatar> grp = _idleOutsideGroups[g];
                for (int i = 0; i < grp.Count; i++)
                {
                    Avatar a = grp[i];
                    if (a != null && a.gameObject.activeInHierarchy && a.crowdState == AvatarCrowdState.IdleOutside)
                    {
                        candidates.Add(a);
                    }
                }
            }

            // Prefer dispatching avatars that are not currently mid-behavior so they walk to the house immediately.
            candidates.Sort((a, b) =>
            {
                int scoreA = (a.IsPerformingBehavior ? 2 : 0) + (a.IsReturningForSwap ? 1 : 0);
                int scoreB = (b.IsPerformingBehavior ? 2 : 0) + (b.IsReturningForSwap ? 1 : 0);
                return scoreA.CompareTo(scoreB);
            });

            int toRetire = Mathf.Min(excess, candidates.Count);
            for (int i = 0; i < toRetire; i++)
            {
                Avatar retiring = candidates[i];
                RemoveFromIdleGroups(retiring);
                retiring.EnterIdleCrowd(GetIdleCrowdHideWorldPoint(retiring.originalY), snapImmediately: false);
            }
            return;
        }

        // 2. If total visible avatars (including any still walking into the house to despawn) is below 30,
        //    respawn dormant avatars from inside the ski rental house and walk them out onto the snow.
        int walkingToDespawn = CountWalkingToDespawn();
        int effectiveVisible = _activeCommandAvatars.Count + currentIdle + walkingToDespawn;
        int slotsToFill = Mathf.Min(desiredIdle - currentIdle, targetVisible - effectiveVisible);

        int attemptsRemaining = _dormantIdleCrowd.Count;
        while (slotsToFill > 0 && attemptsRemaining > 0 && _dormantIdleCrowd.Count > 0)
        {
            attemptsRemaining--;
            DormantAvatarRecord record = _dormantIdleCrowd[0];
            _dormantIdleCrowd.RemoveAt(0);
            if (record == null)
                continue;

            Avatar promoted = SpawnFromDormantRecord(record, spawnAtHouse: true, out bool shouldRequeueForRetry);
            if (promoted == null)
            {
                if (shouldRequeueForRetry)
                {
                    _dormantIdleCrowd.Add(record);
                }
                continue;
            }

            int openGroup = FindSmallestIdleOutsideGroup();
            _idleOutsideGroups[openGroup].Add(promoted);
            Vector3? walkOutPoint = TryGetRandomWalkablePoint(promoted.originalY, out Vector3 pt) ? pt : (Vector3?)null;
            promoted.EnterIdleOutside(openGroup, walkOutPoint);
            slotsToFill--;
        }
    }

    private IEnumerator IdleTimeoutWatcher()
    {
        while (true)
        {
            yield return new WaitForSeconds(1f);

            PruneDeadAvatarReferences();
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
                int targetVisible = GetTargetVisibleAvatarCount();
                for (int i = 0; i < expired.Count; i++)
                {
                    Avatar avatar = expired[i];
                    _activeCommandAvatars.Remove(avatar);
                    if (avatar == null || !avatar.gameObject.activeInHierarchy)
                        continue;

                    int currentIdle = CountLiveIdleOutside();
                    int effectiveWithoutThis = _activeCommandAvatars.Count + currentIdle + CountWalkingToDespawn();
                    bool canStayAsIdleTopUp = _dormantIdleCrowd.Count == 0 && effectiveWithoutThis < targetVisible;

                    if (canStayAsIdleTopUp)
                    {
                        // Nobody is waiting in the house and total is under 30: keep wandering as idle top-up.
                        int groupIdx = FindSmallestIdleOutsideGroup();
                        _idleOutsideGroups[groupIdx].Add(avatar);
                        avatar.EnterIdleOutside(groupIdx);
                    }
                    else
                    {
                        // Idle for 1 minute: walk into the ski rental house and despawn to save performance.
                        avatar.EnterIdleCrowd(GetIdleCrowdHideWorldPoint(avatar.originalY), snapImmediately: false);
                    }
                }
            }

            ReconcileIdleOutsidePool();
        }
    }

    private IEnumerator IdleGroupSwapWatcher()
    {
        while (true)
        {
            yield return new WaitForSeconds(Mathf.Max(5f, idleSwapInterval));

            PruneDeadAvatarReferences();
            ReconcileIdleOutsidePool();

            if (_dormantIdleCrowd.Count == 0 || _idleOutsideGroups.Count == 0 || GetDesiredIdleOutsideCount() <= 0)
                continue;

            // Find the next non-empty idleOutside group to rotate with despawned avatars in the house.
            int groupIdx = -1;
            for (int attempt = 0; attempt < _idleOutsideGroups.Count; attempt++)
            {
                int candidateIdx = (_nextSwapGroupIndex + attempt) % _idleOutsideGroups.Count;
                if (_idleOutsideGroups[candidateIdx].Count > 0)
                {
                    groupIdx = candidateIdx;
                    _nextSwapGroupIndex = (candidateIdx + 1) % _idleOutsideGroups.Count;
                    break;
                }
            }

            if (groupIdx < 0)
                continue;

            List<Avatar> group = _idleOutsideGroups[groupIdx];
            int swapCount = Mathf.Min(group.Count, _dormantIdleCrowd.Count);
            if (swapCount <= 0)
                continue;

            // Snapshot the outgoing avatars; they stay IdleOutside until they physically arrive
            // at the ski rental house, despawn, and swap with a dormant avatar exiting the house.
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
                Debug.Log($"Dispatched {outgoing.Count} avatars from idleOutside group {groupIdx} to walk to the ski rental house, despawn, and rotate with dormant avatars.");
            }
        }
    }

    public void CompleteIdleSwapAtHouse(Avatar outgoingAvatar, int swapGroupIndex, Vector3 exactHidePoint)
    {
        if (outgoingAvatar == null || !outgoingAvatar.gameObject.activeInHierarchy)
            return;

        if (outgoingAvatar.crowdState == AvatarCrowdState.Active)
            return;

        string outgoingId = outgoingAvatar.avatarId;
        DespawnAvatarIntoIdleHouse(outgoingAvatar, reconcileAfter: false);

        PruneDeadAvatarReferences();
        int targetVisible = GetTargetVisibleAvatarCount();
        int desiredIdle = GetDesiredIdleOutsideCount();
        int currentIdle = CountLiveIdleOutside();
        int effectiveVisible = _activeCommandAvatars.Count + currentIdle + CountWalkingToDespawn();

        // Only spawn a replacement out of the house if active + idle is still below 30.
        int attemptsRemaining = _dormantIdleCrowd.Count;
        while (effectiveVisible < targetVisible && currentIdle < desiredIdle && attemptsRemaining > 0 && _dormantIdleCrowd.Count > 0)
        {
            attemptsRemaining--;
            int pickIdx = 0;
            if (_dormantIdleCrowd.Count > 1 && !string.IsNullOrEmpty(outgoingId))
            {
                for (int i = 0; i < _dormantIdleCrowd.Count; i++)
                {
                    if (_dormantIdleCrowd[i] != null &&
                        !string.Equals(_dormantIdleCrowd[i].avatarId, outgoingId, StringComparison.OrdinalIgnoreCase))
                    {
                        pickIdx = i;
                        break;
                    }
                }
            }

            DormantAvatarRecord incomingRecord = _dormantIdleCrowd[pickIdx];
            _dormantIdleCrowd.RemoveAt(pickIdx);

            Avatar incomingAvatar = SpawnFromDormantRecord(incomingRecord, spawnAtHouse: true, out bool shouldRequeueForRetry);
            if (incomingAvatar != null)
            {
                int targetGroup = (swapGroupIndex >= 0 && swapGroupIndex < _idleOutsideGroups.Count)
                    ? swapGroupIndex
                    : FindSmallestIdleOutsideGroup();

                _idleOutsideGroups[targetGroup].Add(incomingAvatar);
                Vector3? walkOutPoint = TryGetRandomWalkablePoint(incomingAvatar.originalY, out Vector3 pt) ? pt : (Vector3?)null;
                incomingAvatar.EnterIdleOutside(targetGroup, walkOutPoint);
                break;
            }
            else if (shouldRequeueForRetry)
            {
                _dormantIdleCrowd.Add(incomingRecord);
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
        float[] zNodes = new float[] { 10.5f, 11.8f, 13.5f };

        float[] cumVpLengths = new float[vpNodes.Length];
        float totalVpLength = 0f;
        for (int i = 1; i < vpNodes.Length; i++)
        {
            totalVpLength += Vector2.Distance(vpNodes[i - 1], vpNodes[i]);
            cumVpLengths[i] = totalVpLength;
        }
        totalVpLength = Mathf.Max(0.0001f, totalVpLength);

        Vector3 startWorldPos = GetCableDepthPoint(vpNodes[0].x, vpNodes[0].y, zNodes[0], new Vector3(-13.0f, 1.2f, 10.5f));
        Vector3 topWorldPos = GetCableDepthPoint(vpNodes[2].x, vpNodes[2].y, zNodes[2], new Vector3(9.5f, 7.2f, 13.5f));
        Vector3 dropSpot = GetCableDepthPoint(cableSlopeDropViewport.x, cableSlopeDropViewport.y, 13.5f, new Vector3(9.2f, 5.5f, 13.5f));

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

        // Brief arrival pause at the top platform, then drop off all riders together onto the top of the ski slope.
        yield return new WaitForSeconds(0.25f);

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

        yield return new WaitForSeconds(0.45f);

        float shrinkElapsed = 0f;
        const float shrinkDuration = 0.25f;
        while (shrinkElapsed < shrinkDuration && cabin != null)
        {
            float s = Mathf.Cos((shrinkElapsed / shrinkDuration) * Mathf.PI * 0.5f);
            cabin.transform.localScale = Vector3.one * Mathf.Max(0f, s);
            shrinkElapsed += Time.deltaTime;
            yield return null;
        }

        if (cabin != null)
        {
            _activeCableCars.Remove(cabin);
            Destroy(cabin);
        }
    }
}
