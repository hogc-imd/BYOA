using System.Collections;
using UnityEngine;

/// <summary>
/// Shared helper for creating and animating procedural white snowball projectiles.
/// </summary>
public static class SnowballHelper
{
    private static Material _cachedWhiteMaterial;

    private static Material GetWhiteMaterial()
    {
        if (_cachedWhiteMaterial != null)
            return _cachedWhiteMaterial;

        Shader shader = Shader.Find("Unlit/Color");
        if (shader == null)
        {
            shader = Shader.Find("Standard");
        }

        _cachedWhiteMaterial = new Material(shader);
        _cachedWhiteMaterial.color = Color.white;
        return _cachedWhiteMaterial;
    }

    public static GameObject CreateSnowball(Vector3 position, float scale)
    {
        GameObject snowball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        snowball.name = "Snowball";
        snowball.transform.position = position;
        snowball.transform.localScale = Vector3.one * scale;

        Collider col = snowball.GetComponent<Collider>();
        if (col != null)
        {
            Object.Destroy(col);
        }

        Renderer rend = snowball.GetComponent<Renderer>();
        if (rend != null)
        {
            rend.sharedMaterial = GetWhiteMaterial();
        }

        return snowball;
    }

    public static IEnumerator ThrowRoutine(
        Vector3 startPos,
        Transform targetTransform,
        Vector3 fallbackTargetPos,
        float scale,
        float duration,
        System.Action<GameObject> onCreated = null)
    {
        GameObject snowball = CreateSnowball(startPos, scale);
        onCreated?.Invoke(snowball);
        float safeDuration = Mathf.Max(0.15f, duration);

        Vector3 initialTarget = (targetTransform != null ? targetTransform.position : fallbackTargetPos) + Vector3.up * 0.9f;
        float distance = Vector3.Distance(startPos, initialTarget);
        float arcHeight = Mathf.Clamp(distance * 0.25f, 0.8f, 3.0f);

        float elapsed = 0f;
        while (elapsed < safeDuration && snowball != null)
        {
            float t = elapsed / safeDuration;
            Vector3 currentTarget = (targetTransform != null ? targetTransform.position : fallbackTargetPos) + Vector3.up * 0.9f;

            Vector3 pos = Vector3.Lerp(startPos, currentTarget, t);
            pos.y += Mathf.Sin(Mathf.PI * t) * arcHeight;
            snowball.transform.position = pos;

            elapsed += Time.deltaTime;
            yield return null;
        }

        // Brief impact puff before destroying the snowball.
        if (snowball != null)
        {
            Vector3 hitPos = (targetTransform != null ? targetTransform.position : fallbackTargetPos) + Vector3.up * 0.9f;
            snowball.transform.position = hitPos;

            float puffElapsed = 0f;
            const float puffDuration = 0.12f;
            while (puffElapsed < puffDuration && snowball != null)
            {
                float s = Mathf.Lerp(scale, scale * 1.8f, puffElapsed / puffDuration);
                snowball.transform.localScale = Vector3.one * s;
                puffElapsed += Time.deltaTime;
                yield return null;
            }

            if (snowball != null)
            {
                Object.Destroy(snowball);
            }
        }
    }
}
