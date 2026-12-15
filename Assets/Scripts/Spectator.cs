using System.Collections;
using TMPro;
using UnityEngine;

public class Spectator : MonoBehaviour
{
    [Header("Object Refs")]
    public Renderer rend;
    public TextMeshProUGUI nameTag;
    public string avatarName;

    [Header("Jump Settings")]
    [SerializeField] private float jumpHeight = 1.0f;
    [SerializeField] private float jumpDuration = 0.65f;
    [SerializeField] private int jumpCount = 3;

    private float originalY;
    private Coroutine jumpCoroutine;

    void Awake()
    {
        originalY = transform.position.y;
    }

    void OnDisable()
    {
        ResetHeight();
    }

    public void PlayEmote(string emote)
    {
        if (string.IsNullOrWhiteSpace(emote))
            return;

        string normalized = emote.Trim().ToLowerInvariant();
        if (normalized == "jump" || normalized == "bounce")
        {
            TriggerJump();
        }
    }

    public void TriggerJump()
    {
        if (jumpCoroutine != null)
        {
            StopCoroutine(jumpCoroutine);
            ResetHeight();
        }

        jumpCoroutine = StartCoroutine(JumpRoutine());
    }

    private IEnumerator JumpRoutine()
    {
        int hops = Mathf.Max(1, jumpCount);
        float singleDuration = Mathf.Max(0.1f, jumpDuration);

        for (int i = 0; i < hops; i++)
        {
            float elapsed = 0f;
            while (elapsed < singleDuration)
            {
                float offset = Mathf.Sin(Mathf.PI * (elapsed / singleDuration)) * jumpHeight;
                Vector3 pos = transform.position;
                pos.y = originalY + offset;
                transform.position = pos;
                elapsed += Time.deltaTime;
                yield return null;
            }

            ResetHeight();
        }

        jumpCoroutine = null;
    }

    private void ResetHeight()
    {
        Vector3 pos = transform.position;
        pos.y = originalY;
        transform.position = pos;
    }
}
