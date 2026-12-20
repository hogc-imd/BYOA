using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using NativeWebSocket;

public class WebSocketManager : MonoBehaviour
{
    [Serializable]
    private class EmotePayload
    {
        public string type;
        public string file;
        public string avatarId;
        public string name;
        public string target;
        public string emote;
        public string action;
        public string actionId;
        public string command;
        public long timestamp;
    }

    [Serializable]
    private class AvatarListMessage
    {
        public string type = "avatars";
        public List<string> avatars;
    }

    private WebSocket _socket;
    [SerializeField] private string serverUrl = "ws://localhost:3000/ws";
    [SerializeField] private float reconnectDelay = 3f;
    public GameManager gameManager;

    private bool _isQuitting;
    private bool _isConnecting;
    private Coroutine _reconnectCoroutine;

    void Start()
    {
        Application.runInBackground = true;

        if (gameManager == null)
        {
            gameManager = GameManager.Instance;
        }

        if (gameManager != null)
        {
            gameManager.OnAvatarsChanged += SendAvatarList;
        }

        ConnectWebSocket();
    }

    void Update()
    {
#if !UNITY_WEBGL || UNITY_EDITOR
        _socket?.DispatchMessageQueue();
#endif
    }

    private async void ConnectWebSocket()
    {
        if (_isQuitting || _isConnecting)
            return;

        _isConnecting = true;

        try
        {
            _socket = new WebSocket(serverUrl);

            _socket.OnOpen += () =>
            {
                Debug.Log("Connected to WebSocket Server: " + serverUrl);
                SendAvatarList();
            };

            _socket.OnError += (errorMsg) =>
            {
                Debug.LogWarning("WebSocket Error: " + errorMsg);
            };

            _socket.OnClose += (closeCode) =>
            {
                Debug.Log("WebSocket Closed: " + closeCode);
                ScheduleReconnect();
            };

            _socket.OnMessage += HandleIncomingBytes;

            await _socket.Connect();
        }
        catch (Exception ex)
        {
            Debug.LogWarning("WebSocket connection failed: " + ex.Message);
            ScheduleReconnect();
        }
        finally
        {
            _isConnecting = false;
        }
    }

    private void HandleIncomingBytes(byte[] bytes)
    {
        string message = Encoding.UTF8.GetString(bytes).Trim();
        if (string.IsNullOrEmpty(message))
            return;

        Debug.Log("Received WebSocket message: " + message);

        if (gameManager == null)
        {
            gameManager = GameManager.Instance;
        }

        if (message.Equals("get_avatars", StringComparison.OrdinalIgnoreCase) ||
            message.Equals("list_avatars", StringComparison.OrdinalIgnoreCase))
        {
            SendAvatarList();
            return;
        }

        if (message.StartsWith("{"))
        {
            TryHandleJsonMessage(message);
            return;
        }

        int separatorIndex = message.IndexOf(':');
        if (separatorIndex > 0 && separatorIndex < message.Length - 1)
        {
            string targetName = message.Substring(0, separatorIndex).Trim();
            string emote = message.Substring(separatorIndex + 1).Trim();
            gameManager?.HandleEmote(targetName, emote);
        }
    }

    private void TryHandleJsonMessage(string json)
    {
        try
        {
            EmotePayload payload = JsonUtility.FromJson<EmotePayload>(json);
            if (payload == null)
                return;

            if (!string.IsNullOrEmpty(payload.type) &&
                payload.type.Equals("avatar_launched", StringComparison.OrdinalIgnoreCase))
            {
                gameManager?.TriggerImmediateFolderScan();
                return;
            }

            if (!string.IsNullOrEmpty(payload.type) &&
                (payload.type.Equals("get_avatars", StringComparison.OrdinalIgnoreCase) ||
                 payload.type.Equals("list_avatars", StringComparison.OrdinalIgnoreCase)))
            {
                SendAvatarList();
                return;
            }

            string targetName = !string.IsNullOrEmpty(payload.name) ? payload.name : payload.target;
            string emote = !string.IsNullOrEmpty(payload.actionId)
                ? payload.actionId
                : (!string.IsNullOrEmpty(payload.emote)
                    ? payload.emote
                    : (!string.IsNullOrEmpty(payload.action) ? payload.action : payload.command));

            bool hasTarget = !string.IsNullOrEmpty(payload.avatarId) ||
                             !string.IsNullOrEmpty(payload.file) ||
                             !string.IsNullOrEmpty(targetName);

            if (hasTarget && !string.IsNullOrEmpty(emote))
            {
                gameManager?.HandleAvatarAction(payload.avatarId, payload.file, targetName, emote);
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning("Invalid JSON WebSocket message: " + ex.Message);
        }
    }

    public async void SendAvatarList()
    {
        if (_socket == null || _socket.State != WebSocketState.Open)
            return;

        if (gameManager == null)
        {
            gameManager = GameManager.Instance;
        }

        if (gameManager == null)
            return;

        try
        {
            AvatarListMessage msg = new AvatarListMessage
            {
                avatars = gameManager.GetActiveAvatarNames()
            };
            await _socket.SendText(JsonUtility.ToJson(msg));
        }
        catch (Exception ex)
        {
            Debug.LogWarning("Failed to send avatar list: " + ex.Message);
        }
    }

    private void ScheduleReconnect()
    {
        if (_isQuitting || !gameObject.activeInHierarchy)
            return;

        if (_reconnectCoroutine == null)
        {
            _reconnectCoroutine = StartCoroutine(ReconnectRoutine());
        }
    }

    private IEnumerator ReconnectRoutine()
    {
        yield return new WaitForSeconds(reconnectDelay);
        _reconnectCoroutine = null;

        if (!_isQuitting && (_socket == null || _socket.State == WebSocketState.Closed))
        {
            ConnectWebSocket();
        }
    }

    private void OnDestroy()
    {
        if (gameManager != null)
        {
            gameManager.OnAvatarsChanged -= SendAvatarList;
        }
    }

    private async void OnApplicationQuit()
    {
        _isQuitting = true;
        if (_socket != null)
        {
            await _socket.Close();
        }
    }
}
