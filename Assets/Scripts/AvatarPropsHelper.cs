using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Procedural props for Avatar behaviors: skiing sunglasses, ski poles, and floating music notes.
/// </summary>
public static class AvatarPropsHelper
{
    private static Material _frameMat;
    private static Material _visorMat;
    private static Material _poleShaftMat;
    private static Material _poleAccentMat;
    private static Material _zzzMat;
    private static readonly Material[] _noteMaterials = new Material[4];

    private static Material GetMat(ref Material cached, Color color)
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

    private static Material GetNoteMaterial(int index)
    {
        Color[] palette =
        {
            new Color(0.18f, 0.88f, 1.0f),   // bright cyan
            new Color(1.0f, 0.36f, 0.72f),   // bright pink
            new Color(1.0f, 0.86f, 0.22f),   // warm gold
            new Color(0.55f, 1.0f, 0.45f)    // fresh mint
        };

        int idx = Mathf.Abs(index) % palette.Length;
        return GetMat(ref _noteMaterials[idx], palette[idx]);
    }

    private static GameObject CreatePart(
        PrimitiveType primitive,
        string name,
        Transform parent,
        Vector3 localPos,
        Quaternion localRot,
        Vector3 localScale,
        Material mat)
    {
        GameObject part = GameObject.CreatePrimitive(primitive);
        part.name = name;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = localPos;
        part.transform.localRotation = localRot;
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

    public static GameObject CreateSkiSunglasses(
        Transform headBone,
        Transform headTopBone,
        Vector3 planeNormal,
        Vector3 avatarUp)
    {
        if (headBone == null)
            return null;

        Material frameMat = GetMat(ref _frameMat, new Color(0.08f, 0.09f, 0.12f));
        Material visorMat = GetMat(ref _visorMat, new Color(1.0f, 0.42f, 0.08f));

        float headSpan = headTopBone != null
            ? Mathf.Clamp(Vector3.Distance(headBone.position, headTopBone.position), 0.35f, 1.2f)
            : 0.65f;

        Vector3 eyeCenter = headTopBone != null
            ? Vector3.Lerp(headBone.position, headTopBone.position, 0.44f)
            : headBone.position + avatarUp * (headSpan * 0.44f);

        GameObject root = new GameObject("SkiSunglasses");
        root.transform.position = eyeCenter + planeNormal.normalized * 0.08f;
        root.transform.rotation = Quaternion.LookRotation(planeNormal.normalized, avatarUp.normalized);

        float width = headSpan * 0.72f;
        float height = headSpan * 0.22f;
        float depth = headSpan * 0.08f;

        // Sporty ski goggle frame + wrap strap tabs
        CreatePart(
            PrimitiveType.Cube,
            "GoggleFrame",
            root.transform,
            Vector3.zero,
            Quaternion.identity,
            new Vector3(width, height, depth),
            frameMat);

        // Reflective orange-tinted ski visor lens sitting just in front of the frame
        CreatePart(
            PrimitiveType.Cube,
            "VisorLens",
            root.transform,
            new Vector3(0f, 0f, depth * 0.38f),
            Quaternion.identity,
            new Vector3(width * 0.88f, height * 0.74f, depth * 0.55f),
            visorMat);

        // Nose bridge notch detail
        CreatePart(
            PrimitiveType.Cube,
            "NoseBridge",
            root.transform,
            new Vector3(0f, -height * 0.36f, depth * 0.45f),
            Quaternion.identity,
            new Vector3(width * 0.14f, height * 0.28f, depth * 0.6f),
            frameMat);

        root.transform.SetParent(headBone, true);
        return root;
    }

    public static GameObject CreateSkiPole(
        Transform handBone,
        bool isLeft,
        float poleLength,
        Vector3 planeNormal,
        Vector3 avatarUp,
        Vector3 avatarRight)
    {
        if (handBone == null)
            return null;

        Material shaftMat = GetMat(ref _poleShaftMat, new Color(0.84f, 0.88f, 0.92f));
        Material accentMat = GetMat(ref _poleAccentMat, new Color(0.12f, 0.14f, 0.18f));

        Vector3 safeNormal = planeNormal.normalized;
        Vector3 safeUp = avatarUp.normalized;
        Vector3 safeRight = avatarRight.normalized;

        // Angle poles gently outward in the 2D plane like a skier holding poles
        float outwardSign = isLeft ? -1f : 1f;
        Vector3 poleDownDir = (-safeUp + safeRight * (outwardSign * 0.30f)).normalized;

        GameObject root = new GameObject(isLeft ? "SkiPole_L" : "SkiPole_R");
        root.transform.position = handBone.position + safeNormal * 0.06f;
        root.transform.rotation = Quaternion.FromToRotation(Vector3.down, poleDownDir);

        float safeLen = Mathf.Max(0.45f, poleLength);
        float radius = 0.022f;

        // Grip at the hand
        CreatePart(
            PrimitiveType.Cylinder,
            "Grip",
            root.transform,
            new Vector3(0f, -0.04f, 0f),
            Quaternion.identity,
            new Vector3(radius * 2.1f, 0.07f, radius * 2.1f),
            accentMat);

        // Long metallic shaft extending downward
        CreatePart(
            PrimitiveType.Cylinder,
            "Shaft",
            root.transform,
            new Vector3(0f, -safeLen * 0.5f, 0f),
            Quaternion.identity,
            new Vector3(radius, safeLen * 0.5f, radius),
            shaftMat);

        // Snow basket near the bottom tip
        CreatePart(
            PrimitiveType.Cylinder,
            "SnowBasket",
            root.transform,
            new Vector3(0f, -safeLen + 0.06f, 0f),
            Quaternion.identity,
            new Vector3(radius * 4.5f, 0.012f, radius * 4.5f),
            accentMat);

        root.transform.SetParent(handBone, true);
        return root;
    }

    public static GameObject CreateMusicNote(
        Vector3 position,
        Vector3 planeNormal,
        Vector3 avatarUp,
        bool doubleNote,
        int colorIndex)
    {
        Material mat = GetNoteMaterial(colorIndex);

        GameObject root = new GameObject("MusicNote");
        root.transform.position = position;
        root.transform.rotation = Quaternion.LookRotation(planeNormal.normalized, avatarUp.normalized);

        if (!doubleNote)
        {
            // Single eighth note (♪)
            CreatePart(
                PrimitiveType.Sphere,
                "Head",
                root.transform,
                new Vector3(-0.04f, -0.07f, 0f),
                Quaternion.Euler(0f, 0f, 22f),
                new Vector3(0.11f, 0.08f, 0.05f),
                mat);

            CreatePart(
                PrimitiveType.Cube,
                "Stem",
                root.transform,
                new Vector3(0.01f, 0.03f, 0f),
                Quaternion.identity,
                new Vector3(0.026f, 0.21f, 0.04f),
                mat);

            CreatePart(
                PrimitiveType.Cube,
                "Flag",
                root.transform,
                new Vector3(0.06f, 0.10f, 0f),
                Quaternion.Euler(0f, 0f, -32f),
                new Vector3(0.10f, 0.035f, 0.04f),
                mat);
        }
        else
        {
            // Beamed double eighth note (♫)
            CreatePart(
                PrimitiveType.Sphere,
                "HeadL",
                root.transform,
                new Vector3(-0.08f, -0.08f, 0f),
                Quaternion.Euler(0f, 0f, 20f),
                new Vector3(0.10f, 0.075f, 0.05f),
                mat);

            CreatePart(
                PrimitiveType.Sphere,
                "HeadR",
                root.transform,
                new Vector3(0.07f, -0.06f, 0f),
                Quaternion.Euler(0f, 0f, 20f),
                new Vector3(0.10f, 0.075f, 0.05f),
                mat);

            CreatePart(
                PrimitiveType.Cube,
                "StemL",
                root.transform,
                new Vector3(-0.035f, 0.02f, 0f),
                Quaternion.identity,
                new Vector3(0.024f, 0.20f, 0.04f),
                mat);

            CreatePart(
                PrimitiveType.Cube,
                "StemR",
                root.transform,
                new Vector3(0.115f, 0.04f, 0f),
                Quaternion.identity,
                new Vector3(0.024f, 0.20f, 0.04f),
                mat);

            CreatePart(
                PrimitiveType.Cube,
                "Beam",
                root.transform,
                new Vector3(0.04f, 0.13f, 0f),
                Quaternion.Euler(0f, 0f, 9f),
                new Vector3(0.175f, 0.038f, 0.04f),
                mat);
        }

        return root;
    }

    public static IEnumerator FloatMusicNoteRoutine(
        Vector3 startPos,
        Vector3 planeNormal,
        Vector3 avatarUp,
        Vector3 avatarRight,
        bool doubleNote,
        int colorIndex,
        float scaleMultiplier,
        Action<GameObject> onCreated,
        Action<GameObject> onDestroyed)
    {
        GameObject note = CreateMusicNote(startPos, planeNormal, avatarUp, doubleNote, colorIndex);
        onCreated?.Invoke(note);

        float duration = 1.25f;
        float elapsed = 0f;
        float swayPhase = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
        float swayAmp = UnityEngine.Random.Range(0.12f, 0.24f);
        float riseDistance = UnityEngine.Random.Range(0.85f, 1.25f);

        Quaternion baseRot = note.transform.rotation;

        while (elapsed < duration && note != null)
        {
            float t = elapsed / duration;
            float easeOut = 1f - Mathf.Pow(1f - t, 2f);

            Vector3 sway = avatarRight * (Mathf.Sin(t * Mathf.PI * 2.5f + swayPhase) * swayAmp);
            Vector3 rise = avatarUp * (easeOut * riseDistance);
            note.transform.position = startPos + rise + sway;
            note.transform.rotation = baseRot * Quaternion.Euler(0f, 0f, Mathf.Sin(t * Mathf.PI * 2f + swayPhase) * 14f);

            float popScale = t < 0.15f
                ? Mathf.Lerp(0.1f, 1f, t / 0.15f)
                : (t > 0.72f ? Mathf.Lerp(1f, 0f, (t - 0.72f) / 0.28f) : 1f);
            note.transform.localScale = Vector3.one * (scaleMultiplier * popScale);

            elapsed += Time.deltaTime;
            yield return null;
        }

        if (note != null)
        {
            onDestroyed?.Invoke(note);
            UnityEngine.Object.Destroy(note);
        }
    }

    public static GameObject CreateSleepZ(Vector3 position, Vector3 planeNormal, Vector3 avatarUp)
    {
        Material zMat = GetMat(ref _zzzMat, new Color(0.82f, 0.93f, 1.0f));

        GameObject root = new GameObject("SleepZ");
        root.transform.position = position;
        root.transform.rotation = Quaternion.LookRotation(planeNormal.normalized, avatarUp.normalized);

        const float w = 0.11f;
        const float h = 0.13f;
        const float t = 0.028f;
        const float d = 0.035f;

        // Top bar, diagonal stroke, bottom bar forming a clean 'Z'
        CreatePart(
            PrimitiveType.Cube,
            "ZTop",
            root.transform,
            new Vector3(0f, h * 0.5f, 0f),
            Quaternion.identity,
            new Vector3(w, t, d),
            zMat);

        CreatePart(
            PrimitiveType.Cube,
            "ZDiag",
            root.transform,
            Vector3.zero,
            Quaternion.Euler(0f, 0f, 48f),
            new Vector3(t, Mathf.Sqrt(w * w + h * h) * 0.95f, d),
            zMat);

        CreatePart(
            PrimitiveType.Cube,
            "ZBot",
            root.transform,
            new Vector3(0f, -h * 0.5f, 0f),
            Quaternion.identity,
            new Vector3(w, t, d),
            zMat);

        return root;
    }

    public static IEnumerator FloatSleepZRoutine(
        Vector3 startPos,
        Vector3 planeNormal,
        Vector3 avatarUp,
        Vector3 avatarRight,
        float scaleMultiplier,
        Action<GameObject> onCreated,
        Action<GameObject> onDestroyed)
    {
        GameObject zObj = CreateSleepZ(startPos, planeNormal, avatarUp);
        onCreated?.Invoke(zObj);

        float duration = 1.35f;
        float elapsed = 0f;
        float riseDistance = UnityEngine.Random.Range(0.65f, 0.95f);
        float driftRight = UnityEngine.Random.Range(0.14f, 0.28f);
        float swayPhase = UnityEngine.Random.Range(0f, Mathf.PI * 2f);

        Quaternion baseRot = zObj.transform.rotation;

        while (elapsed < duration && zObj != null)
        {
            float t = elapsed / duration;
            float easeOut = 1f - Mathf.Pow(1f - t, 2f);

            Vector3 rise = avatarUp * (easeOut * riseDistance);
            Vector3 drift = avatarRight * (easeOut * driftRight + Mathf.Sin(t * Mathf.PI * 2f + swayPhase) * 0.05f);
            zObj.transform.position = startPos + rise + drift;
            zObj.transform.rotation = baseRot * Quaternion.Euler(0f, 0f, Mathf.Sin(t * Mathf.PI * 1.5f + swayPhase) * 8f);

            float sizeCurve = t < 0.2f
                ? Mathf.Lerp(0.25f, 0.95f, t / 0.2f)
                : (t < 0.75f ? Mathf.Lerp(0.95f, 1.15f, (t - 0.2f) / 0.55f) : Mathf.Lerp(1.15f, 0f, (t - 0.75f) / 0.25f));
            zObj.transform.localScale = Vector3.one * (scaleMultiplier * sizeCurve);

            elapsed += Time.deltaTime;
            yield return null;
        }

        if (zObj != null)
        {
            onDestroyed?.Invoke(zObj);
            UnityEngine.Object.Destroy(zObj);
        }
    }
}
