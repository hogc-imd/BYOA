using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Renders a soft two-layer winter ground shadow (tight contact AO + soft directional cast)
/// directly beneath an Avatar. Works identically over Editor ReferenceBackground and over
/// transparent Spout builds (alpha-preserving blend), stays grounded during jumps, follows
/// skiers down the slope, and clips cleanly behind the HouseCutoutMask via ZTest LEqual.
/// </summary>
public class AvatarGroundShadow : MonoBehaviour
{
    [Header("Ground Shadow Settings")]
    [Tooltip("World-space width (X) and depth (Z) of the ground shadow quad.")]
    public Vector2 shadowSize = new Vector2(1.42f, 1.08f);
    [Tooltip("Horizontal offset (X, Z) so the contact center sits under the boots and cast trails back-right.")]
    public Vector2 shadowOffsetXZ = new Vector2(0.10f, 0.08f);
    [Tooltip("Small vertical lift above the ground plane to prevent z-fighting.")]
    public float groundLiftY = 0.025f;
    [Tooltip("Overall shadow opacity multiplier.")]
    [Range(0f, 1.5f)]
    public float baseIntensity = 1.0f;

    private static Mesh _sharedQuadMesh;
    private static Material _sharedShadowMaterial;

    private Avatar _avatar;
    private Transform _shadowTransform;
    private MeshRenderer _shadowRenderer;
    private MaterialPropertyBlock _propBlock;
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");

    private void Awake()
    {
        _avatar = GetComponent<Avatar>();
        _propBlock = new MaterialPropertyBlock();
        EnsureShadowQuad();
    }

    private void EnsureShadowQuad()
    {
        if (_shadowTransform != null && _shadowRenderer != null)
            return;

        GameObject shadowObj = new GameObject("GroundShadow");
        shadowObj.transform.SetParent(transform, false);
        _shadowTransform = shadowObj.transform;

        MeshFilter mf = shadowObj.AddComponent<MeshFilter>();
        mf.sharedMesh = GetOrCreateSharedQuad();

        _shadowRenderer = shadowObj.AddComponent<MeshRenderer>();
        _shadowRenderer.sharedMaterial = GetOrCreateSharedMaterial();
        _shadowRenderer.shadowCastingMode = ShadowCastingMode.Off;
        _shadowRenderer.receiveShadows = false;
        _shadowRenderer.lightProbeUsage = LightProbeUsage.Off;
        _shadowRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
    }

    private static Mesh GetOrCreateSharedQuad()
    {
        if (_sharedQuadMesh != null)
            return _sharedQuadMesh;

        // Flat XZ quad centered at origin (normal = +Y)
        Mesh mesh = new Mesh { name = "AvatarGroundShadow_Quad" };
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

    private static Material GetOrCreateSharedMaterial()
    {
        if (_sharedShadowMaterial != null)
            return _sharedShadowMaterial;

        Shader shader = Resources.Load<Shader>("Shaders/AvatarGroundShadow");
        if (shader == null)
        {
            shader = Shader.Find("BYOA/AvatarGroundShadow");
        }
        if (shader == null)
        {
            shader = Shader.Find("Sprites/Default");
        }

        _sharedShadowMaterial = new Material(shader);
        _sharedShadowMaterial.hideFlags = HideFlags.DontSave;
        return _sharedShadowMaterial;
    }

    private void LateUpdate()
    {
        if (_shadowTransform == null || _shadowRenderer == null)
            return;

        if (_avatar == null)
        {
            _avatar = GetComponent<Avatar>();
        }

        // Hide ground shadow while inside the cable car cabin or parked sleeping inside the house.
        bool hideShadow = _avatar != null && (_avatar.IsWaitingInCableCar || _avatar.IsHiddenInHouse);
        if (hideShadow)
        {
            if (_shadowRenderer.enabled)
            {
                _shadowRenderer.enabled = false;
            }
            return;
        }

        if (!_shadowRenderer.enabled)
        {
            _shadowRenderer.enabled = true;
        }

        float groundY = transform.position.y;
        float jumpHeight = 0f;
        if (_avatar != null)
        {
            groundY = _avatar.GetGroundSurfaceY();
            jumpHeight = _avatar.CurrentJumpHeight;
        }

        // Keep shadow flat on the ground plane regardless of avatar rotation, tilt, or parent scale.
        Vector3 parentScale = transform.lossyScale;
        float invScaleX = Mathf.Abs(parentScale.x) > 0.0001f ? 1f / parentScale.x : 1f;
        float invScaleY = Mathf.Abs(parentScale.y) > 0.0001f ? 1f / parentScale.y : 1f;
        float invScaleZ = Mathf.Abs(parentScale.z) > 0.0001f ? 1f / parentScale.z : 1f;

        float jumpScale = Mathf.Clamp(1f - jumpHeight * 0.16f, 0.55f, 1f);
        float jumpAlpha = Mathf.Clamp01(1f - jumpHeight * 0.35f) * baseIntensity;

        _shadowTransform.position = new Vector3(
            transform.position.x + shadowOffsetXZ.x,
            groundY + groundLiftY,
            transform.position.z + shadowOffsetXZ.y);
        _shadowTransform.rotation = Quaternion.identity;
        _shadowTransform.localScale = new Vector3(
            shadowSize.x * jumpScale * invScaleX,
            invScaleY,
            shadowSize.y * jumpScale * invScaleZ);

        _propBlock.SetFloat(IntensityId, jumpAlpha);
        _shadowRenderer.SetPropertyBlock(_propBlock);
    }

    private void OnDestroy()
    {
        if (_shadowTransform != null)
        {
            Destroy(_shadowTransform.gameObject);
            _shadowTransform = null;
        }
    }
}
