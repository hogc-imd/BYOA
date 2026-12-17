using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Procedural green square gift box with red horizontal and vertical center stripes
/// and a sparkle burst effect when opened.
/// </summary>
public static class GiftHelper
{
    private static Material _greenMaterial;
    private static Material _redMaterial;
    private static Material _goldSparkleMaterial;
    private static Material _whiteSparkleMaterial;

    private struct SparkleParticle
    {
        public GameObject go;
        public Vector3 velocity;
        public float spinSpeed;
        public float baseScale;
        public float delay;
    }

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

    private static List<SparkleParticle> SpawnSparkles(Transform parent, float boxSize, int count)
    {
        Material goldMat = GetColorMaterial(ref _goldSparkleMaterial, new Color(1.0f, 0.88f, 0.25f));
        Material whiteMat = GetColorMaterial(ref _whiteSparkleMaterial, new Color(1.0f, 0.98f, 0.85f));

        var sparkles = new List<SparkleParticle>(count);
        Vector3 origin = new Vector3(0f, boxSize * 0.75f, 0f);

        for (int i = 0; i < count; i++)
        {
            GameObject sp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            sp.name = "GiftSparkle";
            sp.transform.SetParent(parent, false);
            sp.transform.localPosition = origin;

            float baseScale = boxSize * UnityEngine.Random.Range(0.11f, 0.20f);
            sp.transform.localScale = Vector3.zero;
            sp.transform.localRotation = Quaternion.Euler(45f, 45f, UnityEngine.Random.Range(0f, 90f));

            Collider col = sp.GetComponent<Collider>();
            if (col != null)
            {
                UnityEngine.Object.Destroy(col);
            }

            Renderer rend = sp.GetComponent<Renderer>();
            if (rend != null)
            {
                rend.sharedMaterial = (i % 2 == 0) ? goldMat : whiteMat;
            }

            float angle = (i / (float)count) * Mathf.PI * 2f + UnityEngine.Random.Range(-0.25f, 0.25f);
            float outward = UnityEngine.Random.Range(0.6f, 1.4f) * boxSize;
            float upward = UnityEngine.Random.Range(1.6f, 2.8f) * boxSize;

            sparkles.Add(new SparkleParticle
            {
                go = sp,
                velocity = new Vector3(Mathf.Cos(angle) * outward, upward, Mathf.Sin(angle) * outward * 0.5f),
                spinSpeed = UnityEngine.Random.Range(180f, 380f),
                baseScale = baseScale,
                delay = UnityEngine.Random.Range(0f, 0.14f)
            });
        }

        return sparkles;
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

        // Open the lid and emit sparkles
        List<SparkleParticle> sparkles = box != null ? SpawnSparkles(box.transform, size, 14) : null;
        Vector3 lidStartPos = lid != null ? lid.localPosition : Vector3.zero;
        Vector3 sparkleOrigin = new Vector3(0f, size * 0.75f, 0f);

        float openElapsed = 0f;
        const float openAndSparkleDuration = 0.95f;
        const float lidOpenDuration = 0.4f;

        while (openElapsed < openAndSparkleDuration && box != null)
        {
            if (lid != null)
            {
                float lidT = Mathf.Clamp01(openElapsed / lidOpenDuration);
                float eased = 1f - Mathf.Pow(1f - lidT, 3f);
                lid.localPosition = lidStartPos + new Vector3(0f, eased * size * 0.65f, eased * size * 0.25f);
                lid.localRotation = Quaternion.Euler(-38f * eased, 0f, 18f * eased);
                box.transform.localScale = Vector3.one * (1f + Mathf.Sin(lidT * Mathf.PI) * 0.14f);
            }

            if (sparkles != null)
            {
                for (int i = 0; i < sparkles.Count; i++)
                {
                    SparkleParticle sp = sparkles[i];
                    if (sp.go == null) continue;

                    float localTime = openElapsed - sp.delay;
                    if (localTime <= 0f)
                    {
                        sp.go.transform.localScale = Vector3.zero;
                        continue;
                    }

                    float life = Mathf.Clamp01(localTime / (openAndSparkleDuration - sp.delay));
                    Vector3 offset = sp.velocity * localTime + new Vector3(0f, -1.8f * size * localTime * localTime, 0f);
                    sp.go.transform.localPosition = sparkleOrigin + offset;
                    sp.go.transform.Rotate(0f, sp.spinSpeed * Time.deltaTime, sp.spinSpeed * 0.6f * Time.deltaTime, Space.Self);

                    float twinkle = 0.75f + 0.25f * Mathf.Sin(localTime * 28f);
                    float envelope = Mathf.Sin(life * Mathf.PI);
                    sp.go.transform.localScale = Vector3.one * (sp.baseScale * envelope * twinkle);
                }
            }

            openElapsed += Time.deltaTime;
            yield return null;
        }

        if (box != null)
        {
            UnityEngine.Object.Destroy(box);
        }
    }
}
