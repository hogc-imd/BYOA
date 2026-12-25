using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>
/// Loads the sculpted 3D avatar mesh + skeleton from Resources/Avatar3D/StylizedAvatar3D.bytes,
/// constructs the calibrated mixamorig:* bone hierarchy in Unity's native left-handed Y-up space,
/// and binds a SkinnedMeshRenderer with StylizedClay3D / StylizedGlass3D materials.
/// Runs in both Edit Mode and Play Mode so Avatar3D.prefab renders immediately.
/// </summary>
[ExecuteAlways]
public class Avatar3DRig : MonoBehaviour
{
    public const string DefaultResourcePath = "Avatar3D/StylizedAvatar3D";
    public const string ModelRootName = "Avatar3D_Model";
    public const string SkeletonRootName = "Armature";
    public const string MeshObjectName = "StylizedAvatar3D_Mesh";

    [Header("Asset Source")]
    [Tooltip("Path under Resources (without extension) to the AV3D binary rig asset.")]
    public string resourcePath = DefaultResourcePath;

    [Header("Runtime / Edit-Mode References")]
    public Transform modelRoot;
    public SkinnedMeshRenderer skinnedRenderer;

    private struct BoneDesc
    {
        public string name;
        public int parentIndex;
        public Vector3 restWorldPos;
    }

    private class CachedRigData
    {
        public BoneDesc[] bones;
        public Mesh sharedMesh;
        public Matrix4x4[] bindPoses;
    }

    private static readonly Dictionary<string, CachedRigData> _cache = new Dictionary<string, CachedRigData>();
    private static Material _sharedClayMat;
    private static Material _sharedGlossMat;
    private static Material _sharedGlassMat;

    private readonly Dictionary<string, Transform> _boneMap = new Dictionary<string, Transform>();
    private Transform[] _boneArray;
    private Mesh _ownedDynamicMesh;

    public bool IsBuilt => modelRoot != null && skinnedRenderer != null && skinnedRenderer.sharedMesh != null && _boneArray != null && _boneArray.Length > 0;
    public bool HasLoadedDynamicMesh => _ownedDynamicMesh != null && skinnedRenderer != null && skinnedRenderer.sharedMesh == _ownedDynamicMesh;
    public Transform[] Bones => _boneArray;

    void OnEnable()
    {
        if (_ownedDynamicMesh == null)
        {
            EnsureRigBuilt();
        }
    }

    void Awake()
    {
        if (_ownedDynamicMesh == null)
        {
            EnsureRigBuilt();
        }
    }

    void OnDestroy()
    {
        if (_ownedDynamicMesh != null)
        {
            if (Application.isPlaying)
                Destroy(_ownedDynamicMesh);
            else
                DestroyImmediate(_ownedDynamicMesh);
            _ownedDynamicMesh = null;
        }
    }

    /// <summary>
    /// Dynamically loads a custom .av3d binary skinned rig file from disk (e.g. watched wall_avatars folder)
    /// and binds it onto this avatar's SkinnedMeshRenderer & mixamorig:* bone hierarchy.
    /// </summary>
    public bool LoadFromFile(string filePath)
    {
        if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
        {
            Debug.LogWarning($"Avatar3DRig: AV3D file not found at '{filePath}'.");
            return false;
        }

        const int maxAttempts = 3;
        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            try
            {
                byte[] rawBytes;
                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    int length = (int)fs.Length;
                    if (length < 16)
                    {
                        if (attempt + 1 < maxAttempts)
                        {
                            System.Threading.Thread.Sleep(20);
                            continue;
                        }
                        Debug.LogWarning($"Avatar3DRig: AV3D file '{filePath}' is too small ({length} bytes).");
                        return false;
                    }

                    rawBytes = new byte[length];
                    int offset = 0;
                    while (offset < length)
                    {
                        int read = fs.Read(rawBytes, offset, length - offset);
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
                        return false;
                    }
                }

                string meshName = Path.GetFileNameWithoutExtension(filePath);
                if (LoadFromBytes(rawBytes, meshName))
                {
                    return true;
                }

                if (attempt + 1 < maxAttempts)
                {
                    System.Threading.Thread.Sleep(20);
                }
            }
            catch (IOException ex)
            {
                if (attempt + 1 < maxAttempts)
                {
                    System.Threading.Thread.Sleep(25);
                    continue;
                }
                Debug.LogWarning($"Avatar3DRig: Transient IO error reading '{filePath}': {ex.Message}");
                return false;
            }
            catch (UnauthorizedAccessException ex)
            {
                if (attempt + 1 < maxAttempts)
                {
                    System.Threading.Thread.Sleep(25);
                    continue;
                }
                Debug.LogWarning($"Avatar3DRig: Access error reading '{filePath}': {ex.Message}");
                return false;
            }
            catch (Exception ex)
            {
                Debug.LogError($"Avatar3DRig: Failed to read '{filePath}': {ex.Message}");
                return false;
            }
        }

        return false;
    }

    public bool LoadFromBytes(byte[] rawBytes, string meshName = "DynamicAvatar3D")
    {
        CachedRigData data;
        try
        {
            data = ParseAV3DBytes(rawBytes, meshName);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"Avatar3DRig: Failed to parse AV3D bytes for '{meshName}': {ex.Message}");
            return false;
        }

        if (data == null || data.sharedMesh == null)
            return false;

        if (!ApplyRigData(data, forceRebuild: false))
        {
            if (Application.isPlaying)
                Destroy(data.sharedMesh);
            else
                DestroyImmediate(data.sharedMesh);
            return false;
        }

        if (_ownedDynamicMesh != null && _ownedDynamicMesh != data.sharedMesh)
        {
            if (Application.isPlaying)
                Destroy(_ownedDynamicMesh);
            else
                DestroyImmediate(_ownedDynamicMesh);
        }
        _ownedDynamicMesh = data.sharedMesh;
        return true;
    }

    public Transform GetBone(string boneName)
    {
        if (string.IsNullOrEmpty(boneName))
            return null;

        if (_boneMap.Count == 0 && modelRoot != null)
        {
            RebuildBoneMapFromHierarchy();
        }

        _boneMap.TryGetValue(boneName, out Transform bone);
        return bone;
    }

    public bool EnsureRigBuilt(bool forceRebuild = false)
    {
        // Never clobber a dynamically loaded .av3d file with the default placeholder unless explicitly forced!
        if (!forceRebuild && _ownedDynamicMesh != null && IsBuilt)
        {
            return true;
        }

        CachedRigData data = LoadRigData(string.IsNullOrWhiteSpace(resourcePath) ? DefaultResourcePath : resourcePath);
        if (data == null)
        {
            Debug.LogWarning($"Avatar3DRig: Could not load AV3D resource at 'Resources/{resourcePath}.bytes'.");
            return false;
        }

        return ApplyRigData(data, forceRebuild);
    }

    private bool ApplyRigData(CachedRigData data, bool forceRebuild)
    {
        if (!forceRebuild && TryRebindExistingHierarchy(data))
        {
            return true;
        }

        // Remove stale modelRoot if rebuilding
        Transform existingRoot = modelRoot != null ? modelRoot : transform.Find(ModelRootName);
        if (existingRoot != null)
        {
            existingRoot.SetParent(null, false);
            existingRoot.gameObject.SetActive(false);
            if (Application.isPlaying)
                Destroy(existingRoot.gameObject);
            else
                DestroyImmediate(existingRoot.gameObject);
        }

        GameObject rootGo = new GameObject(ModelRootName);
        rootGo.transform.SetParent(transform, false);
        rootGo.transform.localPosition = Vector3.zero;
        Avatar3DAnimator anim3D = GetComponent<Avatar3DAnimator>();
        float initialTilt = anim3D != null ? anim3D.cameraTiltDegrees : 35f;
        // Face -Z (toward Main Camera) and tilt slightly back for the 2.5D camera angle in Edit Mode too
        rootGo.transform.localRotation = Quaternion.Euler(initialTilt, 0f, 0f) * Quaternion.Euler(0f, 180f, 0f);
        rootGo.transform.localScale = Vector3.one;
        modelRoot = rootGo.transform;

        GameObject armatureGo = new GameObject(SkeletonRootName);
        armatureGo.transform.SetParent(modelRoot, false);
        armatureGo.transform.localPosition = Vector3.zero;
        armatureGo.transform.localRotation = Quaternion.identity;
        armatureGo.transform.localScale = Vector3.one;

        int boneCount = data.bones.Length;
        _boneArray = new Transform[boneCount];
        _boneMap.Clear();

        for (int i = 0; i < boneCount; i++)
        {
            BoneDesc bd = data.bones[i];
            GameObject boneGo = new GameObject(bd.name);
            Transform parent = (bd.parentIndex >= 0 && bd.parentIndex < i)
                ? _boneArray[bd.parentIndex]
                : armatureGo.transform;

            boneGo.transform.SetParent(parent, false);
            Vector3 localPos = (bd.parentIndex >= 0 && bd.parentIndex < i)
                ? (bd.restWorldPos - data.bones[bd.parentIndex].restWorldPos)
                : bd.restWorldPos;

            boneGo.transform.localPosition = localPos;
            boneGo.transform.localRotation = Quaternion.identity;
            boneGo.transform.localScale = Vector3.one;

            _boneArray[i] = boneGo.transform;
            _boneMap[bd.name] = boneGo.transform;
        }

        GameObject meshGo = new GameObject(MeshObjectName);
        meshGo.transform.SetParent(modelRoot, false);
        meshGo.transform.localPosition = Vector3.zero;
        meshGo.transform.localRotation = Quaternion.identity;
        meshGo.transform.localScale = Vector3.one;

        skinnedRenderer = meshGo.AddComponent<SkinnedMeshRenderer>();
        skinnedRenderer.sharedMesh = data.sharedMesh;
        skinnedRenderer.bones = _boneArray;
        skinnedRenderer.rootBone = _boneArray[0];
        skinnedRenderer.sharedMaterials = GetSharedMaterials();
        skinnedRenderer.updateWhenOffscreen = true;
        skinnedRenderer.localBounds = new Bounds(new Vector3(0f, 1.39f, 0f), new Vector3(1.6f, 2.9f, 1.4f));

        // Wire Avatar.rend automatically if present on the same GameObject
        Avatar avatar = GetComponent<Avatar>();
        if (avatar != null)
        {
            avatar.rend = skinnedRenderer;
        }

        return true;
    }

    private bool TryRebindExistingHierarchy(CachedRigData data)
    {
        if (modelRoot == null)
        {
            modelRoot = transform.Find(ModelRootName);
        }
        if (modelRoot == null)
            return false;

        if (skinnedRenderer == null)
        {
            skinnedRenderer = modelRoot.GetComponentInChildren<SkinnedMeshRenderer>(true);
        }
        if (skinnedRenderer == null)
            return false;

        RebuildBoneMapFromHierarchy();
        int boneCount = data.bones.Length;
        if (_boneMap.Count < boneCount)
            return false;

        _boneArray = new Transform[boneCount];
        for (int i = 0; i < boneCount; i++)
        {
            if (!_boneMap.TryGetValue(data.bones[i].name, out Transform bone) || bone == null)
                return false;
            _boneArray[i] = bone;
        }

        for (int i = 0; i < boneCount; i++)
        {
            BoneDesc bd = data.bones[i];
            Vector3 localPos = (bd.parentIndex >= 0 && bd.parentIndex < i)
                ? (bd.restWorldPos - data.bones[bd.parentIndex].restWorldPos)
                : bd.restWorldPos;
            _boneArray[i].localPosition = localPos;
            _boneArray[i].localRotation = Quaternion.identity;
            _boneArray[i].localScale = Vector3.one;
        }

        skinnedRenderer.sharedMesh = data.sharedMesh;
        skinnedRenderer.bones = _boneArray;
        skinnedRenderer.rootBone = _boneArray[0];
        skinnedRenderer.sharedMaterials = GetSharedMaterials();
        skinnedRenderer.updateWhenOffscreen = true;

        Avatar avatar = GetComponent<Avatar>();
        if (avatar != null)
        {
            avatar.rend = skinnedRenderer;
        }
        return true;
    }

    private void RebuildBoneMapFromHierarchy()
    {
        _boneMap.Clear();
        if (modelRoot == null)
            return;

        Transform[] all = modelRoot.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i].name.StartsWith("mixamorig:", StringComparison.Ordinal))
            {
                _boneMap[all[i].name] = all[i];
            }
        }
    }

    public static Material[] GetSharedMaterials()
    {
        if (_sharedClayMat == null)
        {
            Shader clayShader = Shader.Find("BYOA/StylizedClay3D");
            if (clayShader == null) clayShader = Shader.Find("Standard");
            _sharedClayMat = new Material(clayShader) { name = "Avatar3D_MatteClay" };
            _sharedClayMat.SetColor("_Color", Color.white);
            _sharedClayMat.SetFloat("_WrapAmount", 0.58f);
            _sharedClayMat.SetFloat("_AmbientStrength", 0.45f);
            _sharedClayMat.SetFloat("_KeyStrength", 0.60f);
            _sharedClayMat.SetFloat("_RimStrength", 0.13f);
            _sharedClayMat.SetFloat("_SpecStrength", 0.04f);
            _sharedClayMat.SetFloat("_SpecPower", 22f);
        }

        if (_sharedGlossMat == null)
        {
            Shader glossShader = Shader.Find("BYOA/StylizedClay3D");
            if (glossShader == null) glossShader = Shader.Find("Standard");
            _sharedGlossMat = new Material(glossShader) { name = "Avatar3D_GlossAccent" };
            _sharedGlossMat.SetColor("_Color", Color.white);
            _sharedGlossMat.SetFloat("_WrapAmount", 0.48f);
            _sharedGlossMat.SetFloat("_AmbientStrength", 0.38f);
            _sharedGlossMat.SetFloat("_KeyStrength", 0.62f);
            _sharedGlossMat.SetFloat("_RimStrength", 0.10f);
            _sharedGlossMat.SetFloat("_SpecStrength", 0.42f);
            _sharedGlossMat.SetFloat("_SpecPower", 38f);
        }

        if (_sharedGlassMat == null)
        {
            Shader glassShader = Shader.Find("BYOA/StylizedGlass3D");
            if (glassShader == null) glassShader = Shader.Find("Sprites/Default");
            _sharedGlassMat = new Material(glassShader) { name = "Avatar3D_GlassesLens" };
            _sharedGlassMat.SetColor("_Color", new Color(0.86f, 0.94f, 1.0f, 0.18f));
            _sharedGlassMat.SetFloat("_SpecStrength", 0.55f);
            _sharedGlassMat.SetFloat("_SpecPower", 18f);
        }

        return new[] { _sharedClayMat, _sharedGlossMat, _sharedGlassMat };
    }

    private static CachedRigData LoadRigData(string path)
    {
        if (_cache.TryGetValue(path, out CachedRigData existing) && existing.sharedMesh != null)
        {
            return existing;
        }

        TextAsset asset = Resources.Load<TextAsset>(path);
        if (asset == null || asset.bytes == null || asset.bytes.Length < 16)
        {
            return null;
        }

        CachedRigData parsed = ParseAV3DBytes(asset.bytes, "StylizedAvatar3D_RuntimeMesh");
        if (parsed != null)
        {
            _cache[path] = parsed;
        }
        return parsed;
    }

    private static CachedRigData ParseAV3DBytes(byte[] rawBytes, string meshName)
    {
        if (rawBytes == null || rawBytes.Length < 16)
            return null;

        using (MemoryStream ms = new MemoryStream(rawBytes))
        using (BinaryReader br = new BinaryReader(ms, Encoding.UTF8))
        {
            byte[] magic = br.ReadBytes(4);
            if (magic.Length != 4 || magic[0] != 'A' || magic[1] != 'V' || magic[2] != '3' || magic[3] != 'D')
            {
                Debug.LogError("Avatar3DRig: Invalid AV3D magic header.");
                return null;
            }

            uint version = br.ReadUInt32();
            if (version != 1)
            {
                Debug.LogError($"Avatar3DRig: Unsupported AV3D version {version}.");
                return null;
            }

            uint numBones = br.ReadUInt32();
            BoneDesc[] bones = new BoneDesc[numBones];
            Matrix4x4[] bindPoses = new Matrix4x4[numBones];

            for (int i = 0; i < numBones; i++)
            {
                ushort nameLen = br.ReadUInt16();
                string bName = Encoding.UTF8.GetString(br.ReadBytes(nameLen));
                int parentIdx = br.ReadInt32();
                float px = br.ReadSingle();
                float py = br.ReadSingle();
                float pz = br.ReadSingle();
                Vector3 restPos = new Vector3(px, py, pz);

                bones[i] = new BoneDesc
                {
                    name = bName,
                    parentIndex = parentIdx,
                    restWorldPos = restPos
                };
                bindPoses[i] = Matrix4x4.Translate(-restPos);
            }

            int numVerts = (int)br.ReadUInt32();
            Vector3[] verts = new Vector3[numVerts];
            Vector3[] norms = new Vector3[numVerts];
            Color[] colors = new Color[numVerts];
            Vector2[] uvs = new Vector2[numVerts];
            BoneWeight[] weights = new BoneWeight[numVerts];

            for (int i = 0; i < numVerts; i++)
                verts[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
            for (int i = 0; i < numVerts; i++)
                norms[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
            for (int i = 0; i < numVerts; i++)
                colors[i] = new Color(br.ReadSingle(), br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
            for (int i = 0; i < numVerts; i++)
                uvs[i] = new Vector2(br.ReadSingle(), br.ReadSingle());

            int[] bIdxRaw = new int[numVerts * 4];
            for (int i = 0; i < bIdxRaw.Length; i++)
                bIdxRaw[i] = br.ReadInt32();

            for (int i = 0; i < numVerts; i++)
            {
                int k = i * 4;
                weights[i] = new BoneWeight
                {
                    boneIndex0 = bIdxRaw[k],
                    boneIndex1 = bIdxRaw[k + 1],
                    boneIndex2 = bIdxRaw[k + 2],
                    boneIndex3 = bIdxRaw[k + 3],
                    weight0 = br.ReadSingle(),
                    weight1 = br.ReadSingle(),
                    weight2 = br.ReadSingle(),
                    weight3 = br.ReadSingle()
                };
            }

            int numSubmeshes = (int)br.ReadUInt32();
            Mesh mesh = new Mesh
            {
                name = string.IsNullOrEmpty(meshName) ? "StylizedAvatar3D_RuntimeMesh" : meshName,
                indexFormat = numVerts > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16
            };
            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.colors = colors;
            mesh.uv = uvs;
            mesh.boneWeights = weights;
            mesh.bindposes = bindPoses;
            mesh.subMeshCount = numSubmeshes;

            for (int s = 0; s < numSubmeshes; s++)
            {
                int idxCount = (int)br.ReadUInt32();
                int[] indices = new int[idxCount];
                for (int j = 0; j < idxCount; j++)
                    indices[j] = br.ReadInt32();
                mesh.SetTriangles(indices, s, false);
            }

            mesh.RecalculateBounds();

            return new CachedRigData
            {
                bones = bones,
                sharedMesh = mesh,
                bindPoses = bindPoses
            };
        }
    }
}
