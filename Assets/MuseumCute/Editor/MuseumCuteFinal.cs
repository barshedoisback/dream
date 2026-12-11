using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Final pass helpers: backup / restore of the whole cute museum, the arrival elevator setup (lights for the glimpse
/// floors and the cabin), intro captures, and a guard so nobody enters Play mode while lighting is baking.
/// </summary>
public static class MuseumCuteFinal
{
    public const string BackupRoot = "Backups/2026-11-07_before_final";
    const string ScenePath = "Assets/Scenes/Museum_Cute.unity";
    static readonly float[] FloorBases = { 45f, 34f, 23f, 12f };

    // ------------------------------------------------------------------ backup / restore
    /// <summary>Copies the current museum next to the source files Claude pre-copied, never overwriting them.</summary>
    public static void EnsureBackup()
    {
        if (File.Exists(BackupRoot + "/Assets/Scenes/Museum_Cute.unity")) return;
        CopyTree("Assets/MuseumCute", BackupRoot + "/Assets/MuseumCute", false);
        CopyTree("Assets/Scenes/Museum_Cute", BackupRoot + "/Assets/Scenes/Museum_Cute", false);
        foreach (string f in new[] { ScenePath, ScenePath + ".meta", "Assets/Scenes/Museum_Cute.meta" }) CopyFile(f, BackupRoot + "/" + f, false);
        File.WriteAllText(BackupRoot + "/README.txt", "Cute museum before the final pass (2026-11-07).\nRestore: Museum > Cute > Backup > Restore 2026-11-07 (before final).\n");
        MuseumCuteBuilder.Log("backup=" + BackupRoot);
    }

    [MenuItem("Museum/Cute/Backup/Make Backup Now")]
    public static void BackupNow()
    {
        string root = "Backups/" + System.DateTime.Now.ToString("yyyy-MM-dd_HHmm");
        CopyTree("Assets/MuseumCute", root + "/Assets/MuseumCute", true);
        CopyTree("Assets/Scenes/Museum_Cute", root + "/Assets/Scenes/Museum_Cute", true);
        foreach (string f in new[] { ScenePath, ScenePath + ".meta", "Assets/Scenes/Museum_Cute.meta" }) CopyFile(f, root + "/" + f, true);
        Debug.Log("MUSEUM_BACKUP " + root);
    }

    [MenuItem("Museum/Cute/Backup/Restore 2026-11-07 (before final)")]
    public static void Restore()
    {
        if (!Directory.Exists(BackupRoot + "/Assets")) { Debug.LogError("No backup at " + BackupRoot); return; }
        if (!EditorUtility.DisplayDialog("Restore museum", "Put the museum back to how it was before the final pass? Current files will be overwritten.", "Restore", "Cancel")) return;
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        CopyTree(BackupRoot + "/Assets", "Assets", true);
        AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
        EditorSceneManager.OpenScene(ScenePath);
        Debug.Log("MUSEUM_RESTORED from " + BackupRoot);
    }

    static void CopyTree(string src, string dst, bool overwrite)
    {
        if (!Directory.Exists(src)) return;
        foreach (string file in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
            CopyFile(file, Path.Combine(dst, Path.GetRelativePath(src, file)), overwrite);
    }

    static void CopyFile(string src, string dst, bool overwrite)
    {
        if (!File.Exists(src) || (!overwrite && File.Exists(dst))) return;
        Directory.CreateDirectory(Path.GetDirectoryName(dst));
        File.Copy(src, dst, true);
    }

    // ------------------------------------------------------------------ elevator setup
    public static void Setup()
    {
        GameObject root = new GameObject("MUSEUM_Intro");
        MuseumCuteIntro intro = root.AddComponent<MuseumCuteIntro>();
        intro.cabinLight = MakeLight(root.transform, "LIGHT_IntroCabin", new Vector3(0f, 2.75f, 44.45f), new Color(1f, 0.88f, 0.74f), 2.2f, 5f);
        foreach (float b in FloorBases)
        {
            foreach (float x in new[] { -3f, 3f }) MakeLight(root.transform, "LIGHT_IntroRoom", new Vector3(x, b + 4.6f, 36.85f), new Color(1f, 0.9f, 0.8f), 3f, 10f);
            if (Mathf.Approximately(b, 45f)) MakeLight(root.transform, "LIGHT_IntroTank", new Vector3(0f, b + 2.6f, 33.6f), new Color(0.55f, 0.8f, 1f), 2.4f, 8f);
            if (Mathf.Approximately(b, 23f)) MakeLight(root.transform, "LIGHT_IntroFire", new Vector3(-0.6f, b + 0.9f, 38.25f), new Color(1f, 0.6f, 0.3f), 2f, 6f);
        }
        MuseumCuteBuilder.Log("intro=ok");
    }

    static Light MakeLight(Transform parent, string name, Vector3 pos, Color c, float intensity, float range)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        Light l = go.AddComponent<Light>();
        l.type = LightType.Point; l.color = c; l.intensity = intensity; l.range = range;
        l.shadows = LightShadows.None;
        l.lightmapBakeType = LightmapBakeType.Realtime;   // never baked: these rooms only exist during the intro
        return l;
    }

    // ------------------------------------------------------------------ intro captures
    [MenuItem("Museum/Cute/5 Capture Intro")]
    public static void CaptureIntro()
    {
        MuseumCuteIntro intro = Object.FindFirstObjectByType<MuseumCuteIntro>();
        Camera cam = Camera.main;
        if (intro == null || cam == null) { Debug.LogError("Build the museum first."); return; }
        Transform pivot = cam.transform; Quaternion rot = pivot.localRotation;
        float[] heights = { 45.3f, 34.3f, 23.3f, 12.3f, 0f, 0f };
        for (int i = 0; i < heights.Length; i++)
        {
            intro.SetHeight(heights[i]);
            intro.SetDoors(i == heights.Length - 1 ? 1f : 0f);
            pivot.localRotation = Quaternion.Euler(i < 4 ? 6f : 2f, 0f, 0f);
            Render(cam, "Renders/Cute/intro_" + (i + 1).ToString("00") + ".png");
        }
        intro.SetHeight(0f); intro.SetDoors(0f); pivot.localRotation = rot;
        Debug.Log("MUSEUM_INTRO_SHOTS_OK");
    }

    static void Render(Camera camera, string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        UniversalAdditionalCameraData extra = camera.GetUniversalAdditionalCameraData();
        AntialiasingMode aa = extra.antialiasing; extra.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        UniversalRenderPipelineAsset asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        UpscalingFilterSelection filter = asset != null ? asset.upscalingFilter : UpscalingFilterSelection.Auto;
        if (asset != null) asset.upscalingFilter = UpscalingFilterSelection.Auto;
        RenderTexture target = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
        Texture2D image = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
        camera.targetTexture = target;
        MuseumCuteReflection mirror = Object.FindFirstObjectByType<MuseumCuteReflection>();
        if (mirror != null) mirror.RenderFor(camera);
        camera.Render();
        RenderTexture.active = target; image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); image.Apply();
        File.WriteAllBytes(file, image.EncodeToPNG());
        RenderTexture.active = null; camera.targetTexture = null;
        if (mirror != null) mirror.Invalidate();
        extra.antialiasing = aa;
        if (asset != null) asset.upscalingFilter = filter;
        Object.DestroyImmediate(target); Object.DestroyImmediate(image);
    }

    // ------------------------------------------------------------------ play-mode guard while baking
    static bool guarding;
    public static void GuardPlayMode(bool on)
    {
        if (on == guarding) return;
        guarding = on;
        if (on) EditorApplication.playModeStateChanged += BlockPlay; else EditorApplication.playModeStateChanged -= BlockPlay;
    }

    static void BlockPlay(PlayModeStateChange s)
    {
        if (s == PlayModeStateChange.ExitingEditMode)
        {
            EditorApplication.isPlaying = false;
            Debug.LogWarning("MUSEUM: lighting is still baking - Play mode blocked until MUSEUM_TOD_DONE / MUSEUM_BAKE_DONE.");
            EditorUtility.DisplayDialog("Işık pişiyor", "Pişirme bitmeden Play'e girilemez. Console'da MUSEUM_TOD_DONE yazınca tekrar dene.", "Tamam");
        }
    }
}
