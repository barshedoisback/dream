using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Polished-marble mirror for the museum floors (all at y = 0). A hidden camera renders the scene from below the floor
/// into a texture every frame; thin overlay meshes on the floors blend it in with a fresnel falloff.
/// The reflection camera uses a mirrored position with a proper rotation (no negative scale), so the image is flipped
/// horizontally and the shader samples it at (1 - u, v).
/// </summary>
[ExecuteAlways]
public class MuseumCuteReflection : MonoBehaviour
{
    public const int OverlayLayer = 4;   // built-in "Water" layer: never rendered into the reflection itself
    static readonly int ReflectionTex = Shader.PropertyToID("_PlanarReflectionTex");
    static readonly int ReflectionOn = Shader.PropertyToID("_PlanarReflectionOn");

    [Range(0.25f, 1f)] public float resolutionScale = 0.6f;
    public float floorHeight = 0f;
    public float clipOffset = 0.02f;
    public LayerMask reflectLayers = ~(1 << OverlayLayer);

    Camera reflectionCamera;
    RenderTexture target;

    void OnEnable() { Invalidate(); }

    /// <summary>Hides the overlay until a fresh reflection exists (edit mode, after captures).</summary>
    public void Invalidate()
    {
        Shader.SetGlobalTexture(ReflectionTex, Texture2D.blackTexture);
        Shader.SetGlobalFloat(ReflectionOn, 0f);
    }

    void OnDisable()
    {
        Invalidate();
        if (target != null) { target.Release(); DestroyImmediate(target); target = null; }
        if (reflectionCamera != null) { DestroyImmediate(reflectionCamera.gameObject); reflectionCamera = null; }
    }

    void LateUpdate()
    {
        if (!Application.isPlaying) return;
        Camera main = Camera.main;
        if (main != null) RenderFor(main);
    }

    /// <summary>Renders the reflection as seen by <paramref name="source"/>. Called every frame in play mode and by the capture tool.</summary>
    public void RenderFor(Camera source)
    {
        int w = Mathf.Max(64, (int)(source.pixelWidth * resolutionScale));
        int h = Mathf.Max(64, (int)(source.pixelHeight * resolutionScale));
        if (target == null || target.width != w || target.height != h)
        {
            if (target != null) { target.Release(); DestroyImmediate(target); }
            target = new RenderTexture(w, h, 24, RenderTextureFormat.DefaultHDR) { name = "RT_PlanarReflection", hideFlags = HideFlags.DontSave };
            target.Create();
        }
        if (reflectionCamera == null)
        {
            GameObject go = new GameObject("CAM_PlanarReflection") { hideFlags = HideFlags.HideAndDontSave };
            reflectionCamera = go.AddComponent<Camera>();
            reflectionCamera.enabled = false;
            UniversalAdditionalCameraData data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderShadows = true;
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.None;
            data.requiresDepthTexture = false;
            data.requiresColorTexture = false;
        }

        Camera rc = reflectionCamera;
        rc.CopyFrom(source);
        rc.enabled = false;
        rc.cullingMask = reflectLayers;
        rc.targetTexture = target;
        rc.clearFlags = CameraClearFlags.SolidColor;
        rc.backgroundColor = source.backgroundColor;

        // mirror the pose across the floor plane
        Vector3 p = source.transform.position; p.y = 2f * floorHeight - p.y;
        Vector3 f = source.transform.forward; f.y = -f.y;
        Vector3 u = source.transform.up; u.y = -u.y;
        rc.transform.SetPositionAndRotation(p, Quaternion.LookRotation(f, u));
        rc.ResetWorldToCameraMatrix();
        rc.ResetProjectionMatrix();
        rc.projectionMatrix = source.projectionMatrix;

        // oblique near plane = the floor, so nothing below it leaks into the reflection
        Vector4 plane = CameraSpacePlane(rc, new Vector3(0f, floorHeight, 0f), Vector3.up);
        rc.projectionMatrix = rc.CalculateObliqueMatrix(plane);

        rc.Render();
        Shader.SetGlobalTexture(ReflectionTex, target);
        Shader.SetGlobalFloat(ReflectionOn, 1f);
    }

    Vector4 CameraSpacePlane(Camera cam, Vector3 pos, Vector3 normal)
    {
        Matrix4x4 m = cam.worldToCameraMatrix;
        Vector3 cpos = m.MultiplyPoint(pos + normal * clipOffset);
        Vector3 cnormal = m.MultiplyVector(normal).normalized;
        return new Vector4(cnormal.x, cnormal.y, cnormal.z, -Vector3.Dot(cpos, cnormal));
    }
}
