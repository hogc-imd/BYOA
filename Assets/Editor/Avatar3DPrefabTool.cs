#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// Editor utility menu for inspecting, previewing, and refreshing the Stylized 3D Avatar prefab.
/// </summary>
public static class Avatar3DPrefabTool
{
    private const string PrefabPath = "Assets/Prefabs/Avatar3D.prefab";
    private const string ResourcePrefabPath = "Assets/Resources/Avatar3D/Avatar3D.prefab";

    [MenuItem("Tools/BYOA/Spawn 3D Avatar Preview in Scene")]
    public static void SpawnPreviewInScene()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null)
        {
            Debug.LogError("Could not find " + PrefabPath);
            return;
        }

        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        instance.name = "Avatar3D_Preview";

        // Place on floor near origin / ConfettiSpawnPos if present
        GameObject confettiPos = GameObject.Find("ConfettiSpawnPos");
        if (confettiPos != null)
        {
            instance.transform.position = confettiPos.transform.position;
        }
        else
        {
            instance.transform.position = new Vector3(0f, -2.89f, 5f);
        }

        Avatar3DRig rig = instance.GetComponent<Avatar3DRig>();
        if (rig != null)
        {
            rig.EnsureRigBuilt(forceRebuild: true);
        }

        Avatar3DAnimator anim = instance.GetComponent<Avatar3DAnimator>();
        if (anim != null)
        {
            anim.EnsureDefaultCalibration(forceReset: true);
            anim.BindCalibrationBones();
            anim.SnapFaceCamera();
        }

        Selection.activeGameObject = instance;
        SceneView.FrameLastActiveSceneView();
        Debug.Log("Spawned Avatar3D_Preview in scene (exact 0.56 scale matching 2D avatars).");
    }

    [MenuItem("Tools/BYOA/Sync Avatar3D to GameManager")]
    public static void SyncToGameManager()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null)
        {
            Debug.LogError("Could not find " + PrefabPath);
            return;
        }

        GameManager gm = Object.FindFirstObjectByType<GameManager>();
        if (gm == null)
        {
            Debug.LogWarning("No GameManager found in the active scene.");
            return;
        }

        Undo.RecordObject(gm, "Assign Avatar3DPrefab on GameManager");
        gm.Avatar3DPrefab = prefab;
        EditorUtility.SetDirty(gm);
        Debug.Log("Assigned Avatar3D.prefab to GameManager.Avatar3DPrefab! Press B in Play Mode to spawn it.");
    }
}
#endif
