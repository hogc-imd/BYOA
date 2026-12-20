using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Stamps tiny alternating left/right boot footprints in the snow as an Avatar walks.
/// Uses a lightweight shared ring-buffer pool so many avatars leave fading trails with zero GC churn.
/// </summary>
public class AvatarFootprints : MonoBehaviour
{
    [Header("Footprint Settings")]
    [Tooltip("Horizontal world distance traveled between consecutive left/right footsteps.")]
    public float stepDistance = 0.52f;
    [Tooltip("World-space width (X) and length (Z) of each tiny boot footprint.")]
    public Vector2 footprintSize = new Vector2(0.20f, 0.31f);
    [Tooltip("Left/right lateral stride offset from the avatar centerline.")]
    public float footLateralOffset = 0.13f;
    [Tooltip("Slight natural outward toe angle (degrees) per foot.")]
    public float toeOutDegrees = 6f;
    [Tooltip("Small vertical lift above the snow plane (below ground shadow lift).")]
    public float groundLiftY = 0.018f;
    [Tooltip("Peak opacity of a freshly stamped snow footprint.")]
    [Range(0f, 1f)]
    public float startAlpha = 0.44f;
    [Tooltip("Seconds a footprint stays visible before fully fading away.")]
    public float lifetime = 5.0f;
    [Tooltip("Minimum horizontal speed (m/s) required to stamp footprints.")]
    public float minWalkSpeed = 0.35f;

    private Avatar _avatar;
    private Vector3 _lastPos;
    private bool _hasLastPos;
    private float _distAccum;
    private bool _nextLeftFoot = true;

    private void Awake()
    {
        _avatar = GetComponent<Avatar>();
    }

    private void OnEnable()
    {
        _hasLastPos = false;
        _distAccum = 0f;
    }

    private void LateUpdate()
    {
        if (_avatar == null)
        {
            _avatar = GetComponent<Avatar>();
        }

        Vector3 currentPos = transform.position;
        if (!_hasLastPos)
        {
            _lastPos = currentPos;
            _hasLastPos = true;
            return;
        }

        Vector3 delta = currentPos - _lastPos;
        _lastPos = currentPos;

        float dt = Time.deltaTime;
        if (dt <= 0.0001f)
            return;

        // Skip footprints when hidden in house, inside cable car, skiing on skis, or jumping.
        if (_avatar != null &&
            (_avatar.IsHiddenInHouse || _avatar.IsWaitingInCableCar || _avatar.IsSkiingOnSlope || _avatar.CurrentJumpHeight > 0.08f))
        {
            _distAccum = 0f;
            return;
        }

        Vector3 flatDelta = new Vector3(delta.x, 0f, delta.z);
        float stepDist = flatDelta.magnitude;

        // Ignore teleports / NavMesh warps or idle jitter
        if (stepDist > 1.5f)
        {
            _distAccum = 0f;
            return;
        }

        float speed = stepDist / dt;
        if (speed < minWalkSpeed)
            return;

        _distAccum += stepDist;
        float stride = Mathf.Max(0.2f, stepDistance);
        if (_distAccum < stride)
            return;

        _distAccum -= stride;

        Vector3 moveDir = flatDelta / Mathf.Max(0.0001f, stepDist);
        Vector3 rightDir = new Vector3(moveDir.z, 0f, -moveDir.x); // Cross(up, forward)

        float sideSign = _nextLeftFoot ? -1f : 1f;
        _nextLeftFoot = !_nextLeftFoot;

        float groundY = _avatar != null ? _avatar.GetGroundSurfaceY() : currentPos.y;
        Vector3 printPos = new Vector3(
            currentPos.x + rightDir.x * (footLateralOffset * sideSign) - moveDir.x * 0.08f,
            groundY + groundLiftY,
            currentPos.z + rightDir.z * (footLateralOffset * sideSign) - moveDir.z * 0.08f);

        Quaternion rot = Quaternion.LookRotation(moveDir, Vector3.up) * Quaternion.Euler(0f, toeOutDegrees * sideSign, 0f);
        AvatarFootprintPool.Spawn(printPos, rot, footprintSize, startAlpha, lifetime);
    }
}

/// <summary>
/// Shared pooled manager for all avatar snow footprints (fixed ring buffer, zero per-step allocations).
/// </summary>
public class AvatarFootprintPool : MonoBehaviour
{
    private const int MaxFootprints = 200;

    private struct FootprintSlot
    {
        public Transform transform;
        public MeshRenderer renderer;
        public float age;
        public float lifetime;
        public float startAlpha;
        public bool active;
    }

    private static AvatarFootprintPool _instance;
    private static Mesh _sharedQuadMesh;
    private static Material _sharedMaterial;
    private static readonly int AlphaId = Shader.PropertyToID("_Alpha");

    private FootprintSlot[] _slots;
    private int _nextSlotIndex;
    private MaterialPropertyBlock _propBlock;

    private static AvatarFootprintPool GetOrCreate()
    {
        if (_instance != null)
            return _instance;

        GameObject go = new GameObject("AvatarFootprintPool");
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<AvatarFootprintPool>();
        return _instance;
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }
        _instance = this;
        _propBlock = new MaterialPropertyBlock();
        _slots = new FootprintSlot[MaxFootprints];

        Mesh quad = GetOrCreateQuad();
        Material mat = GetOrCreateMaterial();

        for (int i = 0; i < MaxFootprints; i++)
        {
            GameObject fpObj = new GameObject("FP_" + i);
            fpObj.transform.SetParent(transform, false);

            MeshFilter mf = fpObj.AddComponent<MeshFilter>();
            mf.sharedMesh = quad;

            MeshRenderer mr = fpObj.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            mr.enabled = false;

            _slots[i] = new FootprintSlot
            {
                transform = fpObj.transform,
                renderer = mr,
                active = false
            };
        }
    }

    public static void Spawn(Vector3 position, Quaternion rotation, Vector2 size, float startAlpha, float lifetime)
    {
        AvatarFootprintPool pool = GetOrCreate();
        if (pool == null || pool._slots == null)
            return;

        int idx = pool._nextSlotIndex;
        pool._nextSlotIndex = (pool._nextSlotIndex + 1) % MaxFootprints;

        FootprintSlot slot = pool._slots[idx];
        slot.transform.position = position;
        slot.transform.rotation = rotation;
        slot.transform.localScale = new Vector3(size.x, 1f, size.y);
        slot.age = 0f;
        slot.lifetime = Mathf.Max(0.5f, lifetime);
        slot.startAlpha = Mathf.Clamp01(startAlpha);
        slot.active = true;
        slot.renderer.enabled = true;

        pool._propBlock.SetFloat(AlphaId, slot.startAlpha);
        slot.renderer.SetPropertyBlock(pool._propBlock);
        pool._slots[idx] = slot;
    }

    private void Update()
    {
        if (_slots == null)
            return;

        float dt = Time.deltaTime;
        for (int i = 0; i < _slots.Length; i++)
        {
            if (!_slots[i].active)
                continue;

            FootprintSlot slot = _slots[i];
            slot.age += dt;
            if (slot.age >= slot.lifetime)
            {
                slot.active = false;
                slot.renderer.enabled = false;
                _slots[i] = slot;
                continue;
            }

            // Stay crisp for the first 40% of lifetime, then fade smoothly back into the snow
            float t = slot.age / slot.lifetime;
            float fade = t < 0.40f ? 1f : (1f - Mathf.SmoothStep(0f, 1f, (t - 0.40f) / 0.60f));
            _propBlock.SetFloat(AlphaId, slot.startAlpha * fade);
            slot.renderer.SetPropertyBlock(_propBlock);
            _slots[i] = slot;
        }
    }

    private static Mesh GetOrCreateQuad()
    {
        if (_sharedQuadMesh != null)
            return _sharedQuadMesh;

        Mesh mesh = new Mesh { name = "AvatarFootprint_Quad" };
        mesh.hideFlags = HideFlags.DontSave;
        mesh.vertices = new Vector3[]
        {
            new Vector3(-0.5f, 0f, -0.5f),
            new Vector3( 0.5f, 0f, -0.5f),
            new Vector3( 0.5f, 0f,  0.5f),
            new Vector3(-0.5f, 0f,  0.5f)
        };
        mesh.uv = new Vector2[]
        {
            new Vector2(0f, 0f),
            new Vector2(1f, 0f),
            new Vector2(1f, 1f),
            new Vector2(0f, 1f)
        };
        mesh.triangles = new int[] { 0, 2, 1, 0, 3, 2 };
        mesh.normals = new Vector3[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
        mesh.RecalculateBounds();

        _sharedQuadMesh = mesh;
        return _sharedQuadMesh;
    }

    private static Material GetOrCreateMaterial()
    {
        if (_sharedMaterial != null)
            return _sharedMaterial;

        Shader shader = Resources.Load<Shader>("Shaders/AvatarFootprint");
        if (shader == null)
        {
            shader = Shader.Find("BYOA/AvatarFootprint");
        }
        if (shader == null)
        {
            shader = Shader.Find("Sprites/Default");
        }

        _sharedMaterial = new Material(shader);
        _sharedMaterial.hideFlags = HideFlags.DontSave;
        return _sharedMaterial;
    }

    private void OnDestroy()
    {
        if (_instance == this)
        {
            _instance = null;
        }
    }
}
