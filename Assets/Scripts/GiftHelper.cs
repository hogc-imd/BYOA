using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Procedural green square gift box with red horizontal and vertical center stripes.
/// </summary>
public static class GiftHelper
{
    private static Material _greenMaterial;
    private static Material _redMaterial;

    private static Material GetColorMaterial(ref Material cached, Color color)
    {
        if (cached != null)
            return cached;

        Shader shader = Shader.Find("Unlit/Color");
        if (shader == null)
        {
            shader = Shader.Find("Standard");
        }

        cached = new Material(shader);
        cached.color = color;
        return cached;
    }

    private static GameObject CreateBoxPart(string name, Transform parent, Vector3 localPos, Vector3 localScale, Material mat)
    {
        GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = name;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = localPos;
        part.transform.localScale = localScale;

        Collider col = part.GetComponent<Collider>();
        if (col != null)
        {
            UnityEngine.Object.Destroy(col);
        }

        Renderer rend = part.GetComponent<Renderer>();
        if (rend != null)
        {
            rend.sharedMaterial = mat;
        }

        return part;
    }

    public static GameObject CreatePresentBox(Vector3 position, float size, out Transform lidTransform)
    {
        Material greenMat = GetColorMaterial(ref _greenMaterial, new Color(0.11f, 0.56f, 0.22f));
        Material redMat = GetColorMaterial(ref _redMaterial, new Color(0.84f, 0.12f, 0.14f));

        GameObject root = new GameObject("PresentBox");
        root.transform.position = position;

        float bodyHeight = size * 0.78f;
        float lidHeight = size * 0.22f;
        float stripeThickness = size * 0.20f;

        // Green square box body
        CreateBoxPart(
            "BoxBody",
            root.transform,
            new Vector3(0f, bodyHeight * 0.5f, 0f),
            new Vector3(size, bodyHeight, size),
            greenMat);

        // Red vertical stripe centered on the box
        CreateBoxPart(
            "VerticalStripe",
            root.transform,
            new Vector3(0f, bodyHeight * 0.5f, 0f),
            new Vector3(stripeThickness, bodyHeight * 1.02f, size * 1.04f),
            redMat);

        // Red horizontal stripe centered on the box
        CreateBoxPart(
            "HorizontalStripe",
            root.transform,
            new Vector3(0f, bodyHeight * 0.5f, 0f),
            new Vector3(size * 1.04f, stripeThickness, size * 1.04f),
            redMat);

        // Lid with matching green square + red cross stripes
        GameObject lid = new GameObject("Lid");
        lid.transform.SetParent(root.transform, false);
        lid.transform.localPosition = new Vector3(0f, bodyHeight + lidHeight * 0.5f, 0f);

        float lidWidth = size * 1.06f;
        CreateBoxPart("LidCap", lid.transform, Vector3.zero, new Vector3(lidWidth, lidHeight, lidWidth), greenMat);
        CreateBoxPart("LidStripeX", lid.transform, Vector3.zero, new Vector3(stripeThickness, lidHeight * 1.05f, lidWidth * 1.03f), redMat);
        CreateBoxPart("LidStripeZ", lid.transform, Vector3.zero, new Vector3(lidWidth * 1.03f, lidHeight * 1.05f, stripeThickness), redMat);

        lidTransform = lid.transform;
        return root;
    }

    public static IEnumerator OpenPresentRoutine(
        Vector3 position,
        float size,
        Action<GameObject> onCreated = null)
    {
        GameObject box = CreatePresentBox(position, size, out Transform lid);
        onCreated?.Invoke(box);

        // Pop-in scale animation
        float appearElapsed = 0f;
        const float appearDuration = 0.2f;
        while (appearElapsed < appearDuration && box != null)
        {
            float t = appearElapsed / appearDuration;
            box.transform.localScale = Vector3.one * Mathf.Sin(t * Mathf.PI * 0.5f);
            appearElapsed += Time.deltaTime;
            yield return null;
        }

        if (box != null)
        {
            box.transform.localScale = Vector3.one;
        }

        // Open the lid up and tilt it back
        Vector3 lidStartPos = lid != null ? lid.localPosition : Vector3.zero;
        float openElapsed = 0f;
        const float openDuration = 0.45f;
        while (openElapsed < openDuration && box != null && lid != null)
        {
            float t = openElapsed / openDuration;
            float eased = 1f - Mathf.Pow(1f - t, 3f);

            lid.localPosition = lidStartPos + new Vector3(0f, eased * size * 0.65f, eased * size * 0.25f);
            lid.localRotation = Quaternion.Euler(-38f * eased, 0f, 18f * eased);
            box.transform.localScale = Vector3.one * (1f + Mathf.Sin(t * Mathf.PI) * 0.14f);

            openElapsed += Time.deltaTime;
            yield return null;
        }

        if (box != null)
        {
            box.transform.localScale = Vector3.one;
        }

        yield return new WaitForSeconds(0.25f);

        if (box != null)
        {
            UnityEngine.Object.Destroy(box);
        }
    }
}
