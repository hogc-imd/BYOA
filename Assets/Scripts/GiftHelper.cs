using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Procedural wrapped square gift boxes in multiple color combinations with centered
/// vertical and horizontal ribbon stripes and a sparkle burst effect when opened.
/// </summary>
public static class GiftHelper
{
    private readonly struct PresentStyle
    {
        public readonly Color32 boxColor;
        public readonly Color32 stripeColor;

        public PresentStyle(Color32 boxColor, Color32 stripeColor)
        {
            this.boxColor = boxColor;
            this.stripeColor = stripeColor;
        }
    }

    private static readonly PresentStyle[] PresentStyles =
    {
        // Green present with red stripes
        new PresentStyle(new Color32(28, 143, 56, 255), new Color32(214, 31, 36, 255)),
        // White present with red stripes
        new PresentStyle(new Color32(244, 246, 250, 255), new Color32(214, 31, 36, 255)),
        // Blue present with yellow stripes
        new PresentStyle(new Color32(36, 108, 222, 255), new Color32(252, 212, 36, 255)),
        // Red present with white stripes
        new PresentStyle(new Color32(214, 31, 36, 255), new Color32(246, 248, 252, 255)),
    };

    private static readonly Dictionary<int, Material> _colorMaterials = new Dictionary<int, Material>();

    private struct SparkleParticle
    {
        public GameObject go;
        public Vector3 velocity;
        public float spinSpeed;
        public float baseScale;
        public float delay;
    }

    private static Material GetColorMaterial(Color32 color)
    {
        int key = (color.r << 24) | (color.g << 16) | (color.b << 8) | color.a;
        if (_colorMaterials.TryGetValue(key, out Material cached) && cached != null)
            return cached;

        Shader shader = Shader.Find("Unlit/Color");
        if (shader == null)
        {
            shader = Shader.Find("Standard");
        }

        var mat = new Material(shader);
        mat.color = color;
        _colorMaterials[key] = mat;
        return mat;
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
        PresentStyle style = PresentStyles[UnityEngine.Random.Range(0, PresentStyles.Length)];
        Material boxMat = GetColorMaterial(style.boxColor);
        Material stripeMat = GetColorMaterial(style.stripeColor);

        GameObject root = new GameObject("PresentBox");
        root.transform.position = position;

        float bodyHeight = size * 0.78f;
        float lidHeight = size * 0.22f;
        float stripeThickness = size * 0.20f;

        // Square box body
        CreateBoxPart(
            "BoxBody",
            root.transform,
            new Vector3(0f, bodyHeight * 0.5f, 0f),
            new Vector3(size, bodyHeight, size),
            boxMat);

        // Vertical stripe centered on the box
        CreateBoxPart(
            "VerticalStripe",
            root.transform,
            new Vector3(0f, bodyHeight * 0.5f, 0f),
            new Vector3(stripeThickness, bodyHeight * 1.02f, size * 1.04f),
            stripeMat);

        // Horizontal stripe centered on the box
        CreateBoxPart(
            "HorizontalStripe",
            root.transform,
            new Vector3(0f, bodyHeight * 0.5f, 0f),
            new Vector3(size * 1.04f, stripeThickness, size * 1.04f),
            stripeMat);

        // Lid with matching square cap + cross stripes
        GameObject lid = new GameObject("Lid");
        lid.transform.SetParent(root.transform, false);
        lid.transform.localPosition = new Vector3(0f, bodyHeight + lidHeight * 0.5f, 0f);

        float lidWidth = size * 1.06f;
        CreateBoxPart("LidCap", lid.transform, Vector3.zero, new Vector3(lidWidth, lidHeight, lidWidth), boxMat);
        CreateBoxPart("LidStripeX", lid.transform, Vector3.zero, new Vector3(stripeThickness, lidHeight * 1.05f, lidWidth * 1.03f), stripeMat);
        CreateBoxPart("LidStripeZ", lid.transform, Vector3.zero, new Vector3(lidWidth * 1.03f, lidHeight * 1.05f, stripeThickness), stripeMat);

        lidTransform = lid.transform;
        return root;
    }

    private static List<SparkleParticle> SpawnSparkles(Transform parent, float boxSize, int count)
    {
        Material goldMat = GetColorMaterial(new Color32(255, 224, 64, 255));
        Material whiteMat = GetColorMaterial(new Color32(255, 250, 217, 255));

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
        float holdDuration = 2f,
        float shakeDuration = 1f,
        Action<GameObject> onCreated = null)
    {
        GameObject box = CreatePresentBox(position, size, out Transform lid);
        onCreated?.Invoke(box);

        // 1. Pop in and hold the present steadily in front of the avatar (2s).
        float holdTime = Mathf.Max(0.2f, holdDuration);
        float appearDuration = Mathf.Min(0.18f, holdTime * 0.25f);
        float holdElapsed = 0f;
        while (holdElapsed < holdTime && box != null)
        {
            float scale = (holdElapsed < appearDuration && appearDuration > 0.001f)
                ? Mathf.Sin((holdElapsed / appearDuration) * Mathf.PI * 0.5f)
                : 1f;
            box.transform.localScale = Vector3.one * scale;

            float gentleBob = Mathf.Sin(holdElapsed * 2.5f) * size * 0.035f;
            box.transform.position = position + new Vector3(0f, gentleBob, 0f);
            box.transform.localRotation = Quaternion.identity;

            holdElapsed += Time.deltaTime;
            yield return null;
        }

        // 2. Present shakes with building suspense before opening (1s).
        float shakeTime = Mathf.Max(0.1f, shakeDuration);
        float shakeElapsed = 0f;
        while (shakeElapsed < shakeTime && box != null)
        {
            float t = Mathf.Clamp01(shakeElapsed / shakeTime);
            float intensity = 0.35f + 0.65f * t;

            float offsetX = Mathf.Sin(shakeElapsed * 52f) * size * 0.085f * intensity;
            float offsetY = Mathf.Abs(Mathf.Sin(shakeElapsed * 38f)) * size * 0.06f * intensity;
            float tiltZ = Mathf.Sin(shakeElapsed * 46f) * 14f * intensity;
            float tiltY = Mathf.Cos(shakeElapsed * 34f) * 8f * intensity;

            box.transform.position = position + new Vector3(offsetX, offsetY, 0f);
            box.transform.localRotation = Quaternion.Euler(0f, tiltY, tiltZ);
            box.transform.localScale = Vector3.one * (1f + t * 0.08f);

            shakeElapsed += Time.deltaTime;
            yield return null;
        }

        if (box != null)
        {
            box.transform.position = position;
            box.transform.localRotation = Quaternion.identity;
            box.transform.localScale = Vector3.one;
        }

        // 3. Present lid pops open and sparkles fly out.
        List<SparkleParticle> sparkles = box != null ? SpawnSparkles(box.transform, size, 18) : null;
        Vector3 lidStartPos = lid != null ? lid.localPosition : Vector3.zero;
        Vector3 sparkleOrigin = new Vector3(0f, size * 0.75f, 0f);

        float openElapsed = 0f;
        const float openAndSparkleDuration = 1.05f;
        const float lidOpenDuration = 0.35f;

        while (openElapsed < openAndSparkleDuration && box != null)
        {
            if (lid != null)
            {
                float lidT = Mathf.Clamp01(openElapsed / lidOpenDuration);
                float eased = 1f - Mathf.Pow(1f - lidT, 3f);
                lid.localPosition = lidStartPos + new Vector3(0f, eased * size * 0.72f, eased * size * 0.25f);
                lid.localRotation = Quaternion.Euler(-42f * eased, 0f, 20f * eased);
                box.transform.localScale = Vector3.one * (1f + Mathf.Sin(lidT * Mathf.PI) * 0.18f);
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
