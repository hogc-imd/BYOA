using NUnit.Framework;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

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
    public GameObject PlayerPrefab;
    public GameObject SpectatorPrefab;
    public GameObject ConfettiPrefab;
    public Transform confettiSpawnPos;
    public Animator goalAnim;
    public SoccerBall soccerBall;
    public Color TeamAColor;
    public Color TeamBColor;
    public Color NeutralColor;
    public AudioSource cheerSfx;

    [Header("Spawn Positions")]
    public List<PlayerPos> playerPos = new List<PlayerPos>();
    public List<Transform> spectatorPos = new List<Transform>();
    private List<Transform> spectatorPosCache = new List<Transform>();

    [NonSerialized]
    public List<SoccerPlayer> players = new List<SoccerPlayer>();
    [NonSerialized]
    public List<Spectator> spectators = new List<Spectator>();
    [NonSerialized]
    public List<string> activeAvatars = new List<string>();

    [NonSerialized]
    public int goalCount = 0;


    [Header("Folder Settings")]
    public string folderName = "avatar";
    [NonSerialized]
    public string folderPath;
    public float checkInterval = 2f;

    private string lastFilePath = "";
    private float lastWriteTime = -1f;


    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);

        for (int i = 0; i < spectatorPos.Count; i++)
        {
            spectatorPosCache.Add(spectatorPos[i]);
        }

        folderPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
            folderName
        );
    }

    void Start()
    {
        TryAddExistingAvatars();
        StartCoroutine(FolderWatcher());
    }

    public void Update()
    {
        if (activeAvatars.Count > playerPos.Count + spectatorPos.Count || Input.GetKeyDown(KeyCode.T))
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
        GameObject newConfetti = Instantiate(ConfettiPrefab, confettiSpawnPos);

        yield return new WaitForSeconds(1f);
        for (int i = 0; i < players.Count; i++)
        {
            players[i].agent.enabled = false;
            players[i].animator.Play("Idle");
            players[i].isCarryingBall = false;
        }
        soccerBall.playerAttached = null;

        yield return new WaitForSeconds(4f);

        for (int i = 0; i < players.Count; i++)
        {
            players[i].gameObject.transform.position = players[i].homePosition;
        }
        soccerBall.gameObject.GetComponent<Rigidbody>().linearVelocity = Vector3.zero;
        soccerBall.gameObject.transform.position = soccerBall.originalPosition;

        yield return new WaitForSeconds(2f);

        for (int i = 0; i < players.Count; i++)
        {
            players[i].agent.enabled = true;
            players[i].StartWandering();
        }
    }

    IEnumerator GoalScoreReshuffleSequence()
    {
        GameObject newConfetti = Instantiate(ConfettiPrefab, confettiSpawnPos);
        for (int i = 0; i < players.Count; i++)
        {
            players[i].agent.enabled = false;
            players[i].animator.Play("Idle");
            players[i].isCarryingBall = false;
        }
        soccerBall.playerAttached = null;

        yield return new WaitForSeconds(5f);

        soccerBall.gameObject.GetComponent<Rigidbody>().linearVelocity = Vector3.zero;
        soccerBall.gameObject.transform.position = soccerBall.originalPosition;

        ReshuffleAvatars();
    }


    public void SpawnAvatar(string file = null)
    {
        if (players.Count < playerPos.Count)
        {
            SpawnPlayer(file);
        }
        else if (spectators.Count < spectatorPos.Count)
        {
            SpawnSpectator(file);
        }
    }

    public void ReshuffleAvatars()
    {
        for (int s = 0;  s < spectators.Count; s++)
        {
            Destroy(spectators[s].gameObject);
        }
        for (int p = 0; p < players.Count; p++)
        {
            Destroy(players[p].gameObject);
        }
        spectators.Clear();
        players.Clear();

        spectatorPosCache.Clear();
        for (int i = 0; i < spectatorPos.Count; i++)
        {
            spectatorPosCache.Add(spectatorPos[i]);
        }

        for (int i = activeAvatars.Count - 1; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            (activeAvatars[i], activeAvatars[j]) = (activeAvatars[j], activeAvatars[i]);
        }

        for (int i = 0; i < activeAvatars.Count; i++)
        {
            SpawnAvatar(activeAvatars[i]);
        }
    }

    public void ClearAll()
    {
        for (int s = 0;  s < spectators.Count; s++)
        {
            Destroy(spectators[s].gameObject);
        }
        for (int p = 0; p < players.Count; p++)
        {
            Destroy(players[p].gameObject);
        }
        spectators.Clear();
        players.Clear();

        spectatorPosCache.Clear();
        for (int i = 0; i < spectatorPos.Count; i++)
        {
            spectatorPosCache.Add(spectatorPos[i]);
        }

        activeAvatars.Clear();
        _avatarDictionary.Clear();
        OnAvatarsChanged?.Invoke();
    }


    public void SpawnPlayer(string file = null)
    {
        PlayerPos newPos = playerPos[players.Count];
        GameObject newplayer = Instantiate(PlayerPrefab, newPos.transform.position, Quaternion.identity);
        SoccerPlayer newPlayerScript = newplayer.GetComponent<SoccerPlayer>();
        players.Add(newPlayerScript);

        newPlayerScript.team = playerPos[players.Count - 1].team;
        newPlayerScript.role = playerPos[players.Count - 1].role;

        if (file != null)
        {
            newPlayerScript.rend.material.mainTexture = LoadTexture(file);
            string name = Path.GetFileNameWithoutExtension(file).Split('_')[0];
            newPlayerScript.nameTag.text = name;
            newPlayerScript.avatarName = name; 
        }

        if (newPlayerScript.team == Team.TeamA)
        {
            newPlayerScript.nameTag.color = TeamAColor;
        }
        else if (newPlayerScript.team == Team.TeamB)
        {
            newPlayerScript.nameTag.color = TeamBColor;
        }

        newPlayerScript.originalY = newplayer.transform.position.y;

        if (!string.IsNullOrEmpty(newPlayerScript.avatarName))
        {
            _avatarDictionary[newPlayerScript.avatarName] = newPlayerScript;
        }
        OnAvatarsChanged?.Invoke();
    }

    public void SpawnSpectator(string file = null)
    {
        int randomIndex = UnityEngine.Random.Range(0, spectatorPosCache.Count);
        Transform newPos = spectatorPosCache[randomIndex];
        spectatorPosCache.RemoveAt(randomIndex);

        GameObject newSpectator = Instantiate(SpectatorPrefab, newPos.transform.position, newPos.transform.rotation);
        Spectator newSpectatorScript = newSpectator.GetComponent<Spectator>();
        spectators.Add(newSpectatorScript);

        if (file != null)
        {
            newSpectatorScript.rend.material.mainTexture = LoadTexture(file);
            string name = Path.GetFileNameWithoutExtension(file).Split('_')[0];
            newSpectatorScript.nameTag.text = name;
            newSpectatorScript.avatarName = name; 
        }

        newSpectatorScript.nameTag.color = NeutralColor;

        if (!string.IsNullOrEmpty(newSpectatorScript.avatarName))
        {
            _avatarDictionary[newSpectatorScript.avatarName] = newSpectatorScript;
        }
        OnAvatarsChanged?.Invoke();
    }

    IEnumerator FolderWatcher()
    {
        while (true)
        {
            TryAddNewAvatar();
            yield return new WaitForSeconds(checkInterval);
        }
    }


    void TryAddNewAvatar()
    {
        string[] files = GetFiles();

        if (files == null || files.Length == 0)
            return;

        string newestFile = files
            .OrderByDescending(f => File.GetLastWriteTime(f))
            .FirstOrDefault();

        float writeTime = File.GetLastWriteTime(newestFile).Ticks;

        if (newestFile == lastFilePath && writeTime == lastWriteTime)
            return;

        lastFilePath = newestFile;
        lastWriteTime = writeTime;

        SpawnAvatar(newestFile);
        activeAvatars.Add(newestFile);
    }

    void TryAddExistingAvatars()
    {
        string[] files = GetFiles();

        if (files == null || files.Length == 0)
            return;

        for (int i = 0; i < files.Length; i++)
        {
            string newestFile = files[i];
            float writeTime = File.GetLastWriteTime(newestFile).Ticks;

            if (newestFile == lastFilePath && writeTime == lastWriteTime)
                return;

            lastFilePath = newestFile;
            lastWriteTime = writeTime;

            SpawnAvatar(newestFile);
            activeAvatars.Add(newestFile);
        }
    }

    string[] GetFiles()
    {
        if (string.IsNullOrEmpty(folderPath) || !Directory.Exists(folderPath))
            return null;

        string[] files = Directory.GetFiles(folderPath)
            .Where(f =>
            {
                string ext = Path.GetExtension(f).ToLower();
                return ext == ".png" || ext == ".jpg" || ext == ".jpeg";
            })
            .ToArray();

        return files;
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
        for (int i = 0; i < spectators.Count + playerPos.Count; i++)
        {
            SpawnAvatar();
        }
    }

    private Dictionary<string, object> _avatarDictionary = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
    public event Action OnAvatarsChanged;

    public List<string> GetActiveAvatarNames()
    {
        return _avatarDictionary.Keys.ToList();
    }

    public void HandleEmote(string name, string emote)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(emote))
            return;

        string targetName = name.Trim();
        string command = emote.Trim();

        if (targetName.Equals("all", StringComparison.OrdinalIgnoreCase) || targetName == "*")
        {
            foreach (SoccerPlayer sp in players)
            {
                if (sp != null) sp.PlayEmote(command);
            }

            foreach (Spectator s in spectators)
            {
                if (s != null) s.PlayEmote(command);
            }
            return;
        }

        if (_avatarDictionary.TryGetValue(targetName, out object avatar))
        {
            if (avatar is SoccerPlayer sp) sp.PlayEmote(command);
            else if (avatar is Spectator s) s.PlayEmote(command);
        }
        else
        {
            Debug.LogWarning("Avatar " + targetName + " not found in dictionary!");
        }
    }
}