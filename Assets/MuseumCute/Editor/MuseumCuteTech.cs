using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>Rendering tech for the cute museum: mirror floors, STP anti-aliasing, depth haze. Called by MuseumCuteBuilder.</summary>
public static class MuseumCuteTech
{
    const string Folder = "Assets/MuseumCute/";

    // ---- Mirror floor ----
    const float RotundaStrength = 0.30f, RotundaGrazing = 0.62f;
    const float GalleryStrength = 0.16f, GalleryGrazing = 0.42f;
    const float OverlayHeight = 0.004f;      // carpets sit at 0.02, so they stay matte
    const float RotundaRadius = 19.6f;
    const float GalleryStart = 19.6f, GalleryEnd = 46.0f, GalleryHalfWidth = 6.95f;
    // ---- Depth haze (exp2 fog) ----
    static readonly Color HazeColor = new Color(0.3f, 0.29f, 0.28f);   // Anomanimal: cold smoke
    const float HallStrength = 0.13f, HallGrazing = 0.32f;           // polished stone, not wet glass
    const float HazeDensity = 0.0075f;

    public static void Apply(GameObject player)
    {
        HallReflection();   // Anomanimal round 1: polished slate floor reflects the candles; the runner sits above the mirror
        Haze();
        Stp(player);
    }

    static void Reflection()
    {
        Shader shader = Shader.Find("MuseumCute/PlanarReflection");
        if (shader == null) { MuseumCuteBuilder.Log("reflection=MISSING_SHADER"); return; }
        Material rot = OverlayMaterial("M_FX_FloorMirror_Rotunda", shader, RotundaStrength, RotundaGrazing);
        Material gal = OverlayMaterial("M_FX_FloorMirror_Gallery", shader, GalleryStrength, GalleryGrazing);

        GameObject root = new GameObject("MUSEUM_Reflection");
        root.AddComponent<MuseumCuteReflection>();
        Overlay(root.transform, "FX_FloorMirror_Rotunda", Disc(RotundaRadius, 128), rot);
        Quaternion[] turns = { Quaternion.identity, Quaternion.Euler(0f, 90f, 0f), Quaternion.Euler(0f, 180f, 0f), Quaternion.Euler(0f, 270f, 0f) };
        Mesh rect = Rect();
        for (int i = 0; i < 4; i++)
        {
            GameObject o = Overlay(root.transform, "FX_FloorMirror_Gallery_" + i, rect, gal);
            o.transform.rotation = turns[i];
        }
        MuseumCuteBuilder.Log("reflection=ok");
    }

    static void HallReflection()
    {
        Shader shader = Shader.Find("MuseumCute/PlanarReflection");
        if (shader == null) { MuseumCuteBuilder.Log("reflection=MISSING_SHADER"); return; }
        Material m = OverlayMaterial("M_FX_FloorMirror_Hall", shader, HallStrength, HallGrazing);
        GameObject root = new GameObject("MUSEUM_Reflection");
        root.AddComponent<MuseumCuteReflection>();
        List<Vector3> v = new List<Vector3> { new Vector3(-11f, OverlayHeight, 10.95f), new Vector3(11f, OverlayHeight, 10.95f), new Vector3(11f, OverlayHeight, 42.95f), new Vector3(-11f, OverlayHeight, 42.95f) };
        Overlay(root.transform, "FX_FloorMirror_Hall", SaveMesh("MESH_FloorMirror_Hall", v, new List<int> { 0, 2, 1, 0, 3, 2 }), m);
        MuseumCuteBuilder.Log("reflection=hall");
    }

    static Material OverlayMaterial(string name, Shader shader, float strength, float grazing)
    {
        string path = Folder + "Materials/" + name + ".mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
        m.shader = shader;
        m.SetFloat("_Strength", strength);
        m.SetFloat("_Grazing", grazing);
        EditorUtility.SetDirty(m);
        return m;
    }

    static GameObject Overlay(Transform parent, string name, Mesh mesh, Material material)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.layer = MuseumCuteReflection.OverlayLayer;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.lightProbeUsage = LightProbeUsage.Off;
        r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        return go;
    }

    static Mesh Disc(float radius, int segments)
    {
        List<Vector3> v = new List<Vector3> { new Vector3(0f, OverlayHeight, 0f) };
        List<int> t = new List<int>();
        for (int i = 0; i <= segments; i++)
        {
            float a = i * Mathf.PI * 2f / segments;
            v.Add(new Vector3(Mathf.Cos(a) * radius, OverlayHeight, Mathf.Sin(a) * radius));
            if (i > 0) { t.Add(0); t.Add(i + 1); t.Add(i); }
        }
        return SaveMesh("MESH_FloorMirror_Rotunda", v, t);
    }

    static Mesh Rect()
    {
        List<Vector3> v = new List<Vector3>
        {
            new Vector3(-GalleryHalfWidth, OverlayHeight, GalleryStart), new Vector3(GalleryHalfWidth, OverlayHeight, GalleryStart),
            new Vector3(GalleryHalfWidth, OverlayHeight, GalleryEnd), new Vector3(-GalleryHalfWidth, OverlayHeight, GalleryEnd)
        };
        List<int> t = new List<int> { 0, 2, 1, 0, 3, 2 };
        return SaveMesh("MESH_FloorMirror_Gallery", v, t);
    }

    static Mesh SaveMesh(string name, List<Vector3> v, List<int> t)
    {
        Mesh mesh = new Mesh { name = name };
        mesh.SetVertices(v); mesh.SetTriangles(t, 0);
        Vector3[] n = new Vector3[v.Count]; for (int i = 0; i < n.Length; i++) n[i] = Vector3.up;
        mesh.normals = n; mesh.RecalculateBounds();
        string path = Folder + "Materials/" + name + ".asset";
        AssetDatabase.DeleteAsset(path); AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    static void Haze()
    {
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = HazeColor;
        RenderSettings.fogDensity = HazeDensity;
        MuseumCuteBuilder.Log("haze density=" + HazeDensity);
    }

    /// <summary>Spatial-Temporal Post-processing: Unity 6's temporal AA/upscaler, much cleaner than SMAA on thin rails and ivy.</summary>
    static void Stp(GameObject player)
    {
        UniversalRenderPipelineAsset asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (asset != null)
        {
            asset.upscalingFilter = UpscalingFilterSelection.STP;
            asset.renderScale = 1f;
            EditorUtility.SetDirty(asset);
        }
        Camera cam = player != null ? player.GetComponentInChildren<Camera>() : null;
        if (cam != null)
        {
            UniversalAdditionalCameraData data = cam.GetUniversalAdditionalCameraData();
            data.antialiasing = AntialiasingMode.TemporalAntiAliasing;
            cam.allowHDR = true;
        }
        MuseumCuteBuilder.Log("stp=" + (asset != null) + " playerTAA=" + (cam != null));
    }
}
