using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>
/// Builds a camera-aligned polygon depth-mask mesh tracing the ski rental house silhouette.
/// Placed right behind the house doorway depth so:
/// - Avatars walking on the snow in front of the house remain 100% visible.
/// - Avatars stepping inside the house (to hide or gather for skiing) clip pixel-by-pixel
///   as they cross the house outline.
/// - In standalone builds, ColorMask 0 writes depth only (alpha = 0, Spout-transparent).
/// - In the Unity Editor (when ReferenceBackground is enabled), samples the matching pixels
///   from ReferenceBackground so the house remains seamlessly visible in Game View.
/// </summary>
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class HouseCutoutMask : MonoBehaviour
{
    private MeshFilter _meshFilter;
    private MeshRenderer _meshRenderer;
    private Mesh _mesh;
    private Material _runtimeMaterial;

    private Vector2[] _outlineViewport;
    private float _depthBehindDoorway = 0.30f;
    private float _explicitCameraDepth = -1f;
    private float _fallbackCameraDepth = 25.35f;
    private bool _maskEnabled = true;

    private float _lastAspect = -1f;
    private float _lastFov = -1f;
    private Vector3 _lastCamPos;
    private Quaternion _lastCamRot;
    private bool _lastPreviewMode;
    private Texture _lastPreviewTex;

    public void Configure(Vector2[] outlineViewport, float depthBehindDoorway, bool maskEnabled, float explicitCameraDepth = -1f)
    {
        _outlineViewport = outlineViewport;
        _depthBehindDoorway = depthBehindDoorway;
        _explicitCameraDepth = explicitCameraDepth;
        _maskEnabled = maskEnabled;

        EnsureComponents();
        UpdateMaterial();
        RebuildMesh();
    }

    private void EnsureComponents()
    {
        if (_meshFilter == null)
        {
            _meshFilter = GetComponent<MeshFilter>();
        }
        if (_meshRenderer == null)
        {
            _meshRenderer = GetComponent<MeshRenderer>();
        }

        _meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        _meshRenderer.receiveShadows = false;
        _meshRenderer.lightProbeUsage = LightProbeUsage.Off;
        _meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        _meshRenderer.enabled = _maskEnabled;
    }

    private void LateUpdate()
    {
        if (!_maskEnabled)
        {
            if (_meshRenderer != null && _meshRenderer.enabled)
            {
                _meshRenderer.enabled = false;
            }
            return;
        }

        Camera cam = Camera.main;
        if (cam == null)
            return;

        bool wantsPreview = ShouldUseEditorPreview(out Texture previewTex);
        if (wantsPreview != _lastPreviewMode || previewTex != _lastPreviewTex)
        {
            UpdateMaterial();
        }

        if (!Mathf.Approximately(cam.aspect, _lastAspect) ||
            !Mathf.Approximately(cam.fieldOfView, _lastFov) ||
            (cam.transform.position - _lastCamPos).sqrMagnitude > 0.0001f ||
            Quaternion.Angle(cam.transform.rotation, _lastCamRot) > 0.01f)
        {
            RebuildMesh();
        }
    }

    private bool ShouldUseEditorPreview(out Texture previewTex)
    {
        previewTex = null;
#if UNITY_EDITOR
        GameManager gm = GameManager.Instance;
        if (gm != null && gm.showReferenceBackground && gm.referenceBackground != null && gm.referenceBackground.activeInHierarchy)
        {
            RawImage rawImage = gm.referenceBackground.GetComponentInChildren<RawImage>(true);
            if (rawImage != null && rawImage.texture != null)
            {
                previewTex = rawImage.texture;
                return true;
            }
        }
#endif
        return false;
    }

    private void UpdateMaterial()
    {
        EnsureComponents();

        bool usePreview = ShouldUseEditorPreview(out Texture previewTex);
        _lastPreviewMode = usePreview;
        _lastPreviewTex = previewTex;

        Shader shader = null;
        if (usePreview)
        {
            shader = Resources.Load<Shader>("Shaders/HouseCutoutMaskPreview");
            if (shader == null) shader = Shader.Find("BYOA/HouseCutoutMaskPreview");
        }
        else
        {
            shader = Resources.Load<Shader>("Shaders/HouseCutoutMask");
            if (shader == null) shader = Shader.Find("BYOA/HouseCutoutMask");
        }

        if (shader == null)
        {
            Debug.LogWarning("HouseCutoutMask shader not found under Resources/Shaders.");
            return;
        }

        if (_runtimeMaterial == null || _runtimeMaterial.shader != shader)
        {
            if (_runtimeMaterial != null)
            {
                Destroy(_runtimeMaterial);
            }
            _runtimeMaterial = new Material(shader);
            _runtimeMaterial.hideFlags = HideFlags.DontSave;
        }

        if (usePreview && previewTex != null)
        {
            _runtimeMaterial.mainTexture = previewTex;
        }

        _meshRenderer.sharedMaterial = _runtimeMaterial;
        _meshRenderer.enabled = _maskEnabled;
    }

    private float ComputeMaskCameraDepth(Camera cam)
    {
        if (_explicitCameraDepth > cam.nearClipPlane + 0.5f)
        {
            return _explicitCameraDepth;
        }

        GameManager gm = GameManager.Instance;
        if (gm != null)
        {
            // Sample the doorway point on the actual NavMesh floor so the mask plane sits cleanly
            // right behind an avatar standing at the building base (feet_d ~24.0 -> mask ~24.30).
            if (gm.TryGetAreaPoint(gm.skiHouseEntranceViewport.x, gm.skiHouseEntranceViewport.y, -2.18f, out Vector3 doorFloorPos))
            {
                float doorCamDepth = Vector3.Dot(doorFloorPos - cam.transform.position, cam.transform.forward);
                if (doorCamDepth > cam.nearClipPlane + 0.5f)
                {
                    return doorCamDepth + _depthBehindDoorway;
                }
            }
        }

        return _fallbackCameraDepth;
    }

    public void RebuildMesh()
    {
        EnsureComponents();

        if (!_maskEnabled || _outlineViewport == null || _outlineViewport.Length < 3)
        {
            _meshRenderer.enabled = false;
            return;
        }

        Camera cam = Camera.main;
        if (cam == null)
            return;

        float camDepth = ComputeMaskCameraDepth(cam);

        int count = _outlineViewport.Length;
        Vector3[] vertices = new Vector3[count];
        Vector2[] uvs = new Vector2[count];

        for (int i = 0; i < count; i++)
        {
            Vector2 vp = _outlineViewport[i];
            Vector3 worldPt = cam.ViewportToWorldPoint(new Vector3(vp.x, vp.y, camDepth));
            vertices[i] = transform.InverseTransformPoint(worldPt);
            uvs[i] = vp;
        }

        int[] triangles = TriangulateSimplePolygon(_outlineViewport);
        if (triangles == null || triangles.Length < 3)
            return;

        if (_mesh == null)
        {
            _mesh = new Mesh { name = "HouseCutoutMask_Mesh" };
            _mesh.hideFlags = HideFlags.DontSave;
        }
        else
        {
            _mesh.Clear();
        }

        _mesh.vertices = vertices;
        _mesh.uv = uvs;
        _mesh.triangles = triangles;
        _mesh.RecalculateBounds();

        _meshFilter.sharedMesh = _mesh;
        _meshRenderer.enabled = _maskEnabled;

        _lastAspect = cam.aspect;
        _lastFov = cam.fieldOfView;
        _lastCamPos = cam.transform.position;
        _lastCamRot = cam.transform.rotation;
    }

    /// <summary>
    /// Ear-clipping triangulator supporting any simple 2D polygon (convex or concave, CW or CCW).
    /// </summary>
    private static int[] TriangulateSimplePolygon(Vector2[] pts)
    {
        int n = pts.Length;
        if (n < 3) return null;

        List<int> indices = new List<int>(n);
        if (SignedArea(pts) > 0f)
        {
            for (int i = 0; i < n; i++) indices.Add(i);
        }
        else
        {
            for (int i = n - 1; i >= 0; i--) indices.Add(i);
        }

        List<int> tris = new List<int>((n - 2) * 3);
        int guard = n * n;

        while (indices.Count > 3 && guard-- > 0)
        {
            bool earClipped = false;
            int m = indices.Count;

            for (int i = 0; i < m; i++)
            {
                int iPrev = indices[(i + m - 1) % m];
                int iCurr = indices[i];
                int iNext = indices[(i + 1) % m];

                Vector2 a = pts[iPrev];
                Vector2 b = pts[iCurr];
                Vector2 c = pts[iNext];

                // Must be convex (CCW turn)
                if (Cross2D(b - a, c - a) <= 1e-6f)
                    continue;

                bool containsOther = false;
                for (int j = 0; j < m; j++)
                {
                    int idx = indices[j];
                    if (idx == iPrev || idx == iCurr || idx == iNext)
                        continue;

                    if (PointInTriangle(pts[idx], a, b, c))
                    {
                        containsOther = true;
                        break;
                    }
                }

                if (containsOther)
                    continue;

                tris.Add(iPrev);
                tris.Add(iCurr);
                tris.Add(iNext);
                indices.RemoveAt(i);
                earClipped = true;
                break;
            }

            if (!earClipped)
            {
                // Fallback fan for degenerate input
                break;
            }
        }

        if (indices.Count == 3)
        {
            tris.Add(indices[0]);
            tris.Add(indices[1]);
            tris.Add(indices[2]);
        }

        return tris.ToArray();
    }

    private static float SignedArea(Vector2[] pts)
    {
        float area = 0f;
        for (int i = 0; i < pts.Length; i++)
        {
            Vector2 a = pts[i];
            Vector2 b = pts[(i + 1) % pts.Length];
            area += (a.x * b.y - b.x * a.y);
        }
        return area * 0.5f;
    }

    private static float Cross2D(Vector2 u, Vector2 v)
    {
        return u.x * v.y - u.y * v.x;
    }

    private static bool PointInTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float c1 = Cross2D(b - a, p - a);
        float c2 = Cross2D(c - b, p - b);
        float c3 = Cross2D(a - c, p - c);
        return c1 >= -1e-6f && c2 >= -1e-6f && c3 >= -1e-6f;
    }

    private void OnDestroy()
    {
        if (_mesh != null)
        {
            Destroy(_mesh);
            _mesh = null;
        }
        if (_runtimeMaterial != null)
        {
            Destroy(_runtimeMaterial);
            _runtimeMaterial = null;
        }
    }
}
