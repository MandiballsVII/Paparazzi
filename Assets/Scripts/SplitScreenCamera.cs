using UnityEngine;

/// <summary>
/// Viewport + FOV Hor+ solo en split vertical de 2 jugadores.
/// En 1, 3 o 4 jugadores se mantiene el FOV vertical de referencia (75).
/// </summary>
public static class SplitScreenCamera
{
    public const float ReferenceVerticalFov = 75f;
    public const float ReferenceAspect = 16f / 9f;
    const float TwoPlayerWidth = 0.5f;
    const float TwoPlayerHeight = 1f;
    const float MaxVerticalFov = 120f;

    public static void ApplyViewport(Camera camera, Rect viewport)
    {
        if (camera == null)
            return;

        camera.rect = viewport;
        camera.fieldOfView = VerticalFovForViewport(viewport);
    }

    public static float VerticalFovForViewport(Rect viewport)
    {
        if (!IsTwoPlayerSideBySide(viewport))
            return ReferenceVerticalFov;

        float screenAspect = Screen.height > 0
            ? (float)Screen.width / Screen.height
            : ReferenceAspect;
        float viewAspect = screenAspect * (viewport.width / Mathf.Max(0.01f, viewport.height));
        if (viewAspect < 0.05f)
            return ReferenceVerticalFov;

        float halfH = ReferenceVerticalFov * 0.5f * Mathf.Deg2Rad;
        float horizontalFov = 2f * Mathf.Atan(Mathf.Tan(halfH) * ReferenceAspect);
        float vertical = 2f * Mathf.Atan(Mathf.Tan(horizontalFov * 0.5f) / viewAspect) * Mathf.Rad2Deg;
        return Mathf.Clamp(vertical, ReferenceVerticalFov, MaxVerticalFov);
    }

    public static bool IsTwoPlayerSideBySide(Rect viewport)
    {
        return Mathf.Abs(viewport.width - TwoPlayerWidth) < 0.02f
               && Mathf.Abs(viewport.height - TwoPlayerHeight) < 0.02f;
    }
}
