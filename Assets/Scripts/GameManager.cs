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

    private readonly Dictionary<string, long> _knownFileWriteTicks = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Avatar> _avatarDictionary = new Dictionary<string, Avatar>(StringComparer.OrdinalIgnoreCase);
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

        folderPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
            folderName
        );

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

    string[] GetFiles()
    {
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
            if (avatar != null && avatar != requester && avatar.gameObject.activeInHierarchy)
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
                if (avatar != null) avatar.PlayEmote(command);
            }
            return;
        }

        if (_avatarDictionary.TryGetValue(targetName, out Avatar targetAvatar))
        {
            if (targetAvatar != null) targetAvatar.PlayEmote(command);
        }
        else
        {
            Debug.LogWarning("Avatar " + targetName + " not found in dictionary!");
        }
    }
}
