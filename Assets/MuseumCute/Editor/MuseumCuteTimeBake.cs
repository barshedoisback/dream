using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Creates the time-of-day presets and bakes each one in turn (Morning, Sunset, Night, then Noon last so the saved scene ends on noon).
/// Every bake's lightmaps, probe SH and reflection cubemaps are copied to Assets/MuseumCute/TimeOfDay/&lt;preset&gt;/.
/// </summary>
public static class MuseumCuteTimeBake
{
    const string Folder = "Assets/MuseumCute/";
    const string LogPath = "Logs/MuseumCuteTimeOfDay.log";
    static readonly int[] KeyShots = { 1, 3, 4, 5 };
    static readonly int[] NightShots = { 1, 3, 4, 5, 6, 7, 8 };

    static Queue<int> queue;
    static int current;
    static MuseumCuteTimeOfDay tod;
    static double started;

    /// <summary>Called by the builder: adds the component and fills the three looks (baked data comes later).</summary>
    public static void Setup()
    {
        GameObject go = new GameObject("MUSEUM_TimeOfDay");
        MuseumCuteTimeOfDay t = go.AddComponent<MuseumCuteTimeOfDay>();
        GameObject sunGo = GameObject.Find("LIGHT_Sun");
        t.sun = sunGo != null ? sunGo.GetComponent<Light>() : null;
        t.volume = Object.FindFirstObjectByType<Volume>();
        GameObject atm = GameObject.Find("MUSEUM_Atmosphere");
        t.atmosphere = atm != null ? atm.transform : null;
        t.skyMaterial = AssetDatabase.LoadAssetAtPath<Material>(Folder + "Materials/M_SkyPane.mat");
        t.shaftMaterial = AssetDatabase.LoadAssetAtPath<Material>(Folder + "Materials/M_VFX_SunShaft.mat");

        Color noonFilter = Color.white; float noonExposure = 0f;
        if (t.volume != null && t.volume.sharedProfile != null && t.volume.sharedProfile.TryGet(out ColorAdjustments c)) { noonFilter = c.colorFilter.value; noonExposure = c.postExposure.value; }

        t.presets.Add(new MuseumCuteTimeOfDay.Preset
        {
            name = "Morning", sunEuler = new Vector3(30f, 300f, 0f), sunColor = new Color(1f, 0.9f, 0.82f), sunIntensity = 1.25f,
            skyTint = new Color(0.93f, 0.96f, 1.05f), colorFilter = noonFilter * new Color(0.97f, 0.98f, 1.03f), postExposure = noonExposure + 0.05f,
            hazeColor = new Color(0.86f, 0.84f, 0.95f), hazeDensity = 0.009f, shaftAlpha = 0.6f, skylightScale = 0.85f, skylightColor = new Color(0.95f, 0.96f, 1f)
        });
        t.presets.Add(new MuseumCuteTimeOfDay.Preset
        {
            name = "Noon", sunEuler = new Vector3(68f, 24f, 0f), sunColor = new Color(1f, 0.86f, 0.68f), sunIntensity = 1.5f,
            skyTint = Color.white, colorFilter = noonFilter, postExposure = noonExposure,
            hazeColor = RenderSettings.fogColor, hazeDensity = RenderSettings.fogDensity, shaftAlpha = 1f, skylightScale = 1f, skylightColor = new Color(1f, 0.95f, 0.92f)
        });
        t.presets.Add(new MuseumCuteTimeOfDay.Preset
        {
            name = "Sunset", sunEuler = new Vector3(14f, 110f, 0f), sunColor = new Color(1f, 0.55f, 0.36f), sunIntensity = 1.7f,
            skyTint = new Color(1.05f, 0.78f, 0.72f), colorFilter = noonFilter * new Color(1.05f, 0.9f, 0.82f), postExposure = noonExposure - 0.1f,
            hazeColor = new Color(0.98f, 0.74f, 0.7f), hazeDensity = 0.009f, shaftAlpha = 0f, skylightScale = 0.45f, skylightColor = new Color(1f, 0.78f, 0.7f)
        });
        t.defaultPreset = 1;
        MuseumCuteNight.Setup(t);
        AnomanimalLodge.Retheme(t);   // Anomanimal: dusk to deep night instead of morning to night
        MuseumCuteBuilder.Log("timeOfDay presets=" + t.presets.Count);
    }

    [MenuItem("Museum/Cute/4 Bake Time of Day (4 bakes) + Capture")]
    public static void BakeAll() { Run("Morning", "Sunset", "Night", "Noon"); }

    /// <summary>Re-reads MuseumCuteNight.Tune and bakes only Night (and Noon again, so the saved scene still ends on noon).</summary>
    [MenuItem("Museum/Cute/6 Retune Night + Bake")]
    public static void RetuneNight()
    {
        MuseumCuteTimeOfDay t = Object.FindFirstObjectByType<MuseumCuteTimeOfDay>();
        if (t == null || t.Index("Night") < 0) { Debug.LogError("No Night preset: run 0 Build + Bake Time of Day first."); return; }
        MuseumCuteNight.Tune(t.presets[t.Index("Night")], t.presets[t.Index("Noon")]);
        Run("Night", "Noon");
    }

    static void Run(params string[] names)
    {
        if (!EditorSceneManager.GetActiveScene().path.EndsWith("Museum_Cute.unity")) { Debug.LogError("Open Assets/Scenes/Museum_Cute.unity first."); return; }
        tod = Object.FindFirstObjectByType<MuseumCuteTimeOfDay>();
        if (tod == null) { Debug.LogError("No MUSEUM_TimeOfDay in scene: run 1 Build Cute Museum first."); return; }
        queue = new Queue<int>();
        foreach (string n in names) queue.Enqueue(tod.Index(n));
        File.WriteAllText(LogPath, "TOD_STARTED\n");
        MuseumCuteFinal.GuardPlayMode(true);
        Lightmapping.lightingSettings = MuseumCuteGI.Settings();
        Next();
    }

    [MenuItem("Museum/Cute/0 Build + Bake Time of Day + Capture (all)")]
    public static void All()
    {
        MuseumCuteBuilder.Build();
        BakeAll();
    }

    static void Next()
    {
        if (queue.Count == 0) { Finish(); return; }
        current = queue.Dequeue();
        tod.ApplyLook(current);
        Lightmapping.bakeCompleted -= Done;
        Lightmapping.bakeCompleted += Done;
        started = EditorApplication.timeSinceStartup;
        bool ok = Lightmapping.BakeAsync();
        File.AppendAllText(LogPath, "BAKE " + tod.presets[current].name + " started=" + ok + "\n");
        Debug.Log("MUSEUM_TOD_BAKING " + tod.presets[current].name);
    }

    static void Done()
    {
        Lightmapping.bakeCompleted -= Done;
        MuseumCuteTimeOfDay.Preset p = tod.presets[current];
        string dir = Folder + "TimeOfDay/" + p.name + "/";
        Directory.CreateDirectory(dir);

        LightmapData[] maps = LightmapSettings.lightmaps;
        p.lightmapColor = new Texture2D[maps.Length];
        p.lightmapDir = new Texture2D[maps.Length];
        for (int k = 0; k < maps.Length; k++)
        {
            p.lightmapColor[k] = CopyTexture(maps[k].lightmapColor, dir + "Lightmap-" + k + "_light");
            p.lightmapDir[k] = CopyTexture(maps[k].lightmapDir, dir + "Lightmap-" + k + "_dir");
        }

        LightProbes lp = LightmapSettings.lightProbes;
        if (lp != null && lp.bakedProbes != null)
        {
            SphericalHarmonicsL2[] sh = lp.bakedProbes;
            p.probeSH = new float[sh.Length * 27];
            for (int n = 0; n < sh.Length; n++)
                for (int c = 0; c < 3; c++)
                    for (int k = 0; k < 9; k++) p.probeSH[n * 27 + c * 9 + k] = sh[n][c, k];
        }

        // reflection probes for this light (floor mirror hidden so it doesn't bake into them)
        GameObject mirror = GameObject.Find("MUSEUM_Reflection");
        if (mirror != null) mirror.SetActive(false);
        List<string> names = new List<string>(); List<Texture> textures = new List<Texture>();
        foreach (ReflectionProbe rp in Object.FindObjectsByType<ReflectionProbe>(FindObjectsInactive.Exclude))
        {
            rp.mode = ReflectionProbeMode.Baked;
            string path = dir + rp.name + ".exr";
            Lightmapping.BakeReflectionProbe(rp, path);
            AssetDatabase.ImportAsset(path);
            names.Add(rp.name); textures.Add(AssetDatabase.LoadAssetAtPath<Texture>(path));
        }
        if (mirror != null) mirror.SetActive(true);
        p.reflectionNames = names.ToArray(); p.reflectionTextures = textures.ToArray();
        EditorUtility.SetDirty(tod);

        MuseumCuteBuilder.CaptureSet("tod_" + p.name + "_", p.name == "Night" ? NightShots : KeyShots);
        File.AppendAllText(LogPath, "DONE " + p.name + " seconds=" + (int)(EditorApplication.timeSinceStartup - started) + " lightmaps=" + maps.Length + " probes=" + (p.probeSH != null ? p.probeSH.Length / 27 : 0) + " reflections=" + names.Count + "\n");
        Next();
    }

    static Texture2D CopyTexture(Texture2D source, string destNoExt)
    {
        if (source == null) return null;
        string src = AssetDatabase.GetAssetPath(source);
        if (string.IsNullOrEmpty(src)) return null;
        string dst = destNoExt + Path.GetExtension(src);
        AssetDatabase.DeleteAsset(dst);
        AssetDatabase.CopyAsset(src, dst);
        return AssetDatabase.LoadAssetAtPath<Texture2D>(dst);
    }

    static void Finish()
    {
        // the scene's own bake is noon (baked last); put noon reflections back in the default probe folder
        int noon = tod.Index("Noon");
        tod.SetPreset(noon);
        MuseumCuteBuilder.Bake();
        foreach (ReflectionProbe rp in Object.FindObjectsByType<ReflectionProbe>(FindObjectsInactive.Exclude)) rp.mode = ReflectionProbeMode.Baked;

        // switching test: swap to Morning through the runtime path and capture, then back to noon
        int morning = tod.Index("Morning");
        tod.SetPreset(morning);
        MuseumCuteBuilder.CaptureSet("tod_SwitchTest_Morning_", new[] { 1 });
        tod.SetPreset(noon);

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        MuseumCuteBuilder.Capture();
        MuseumCuteFinal.CaptureIntro();
        MuseumCuteFinal.GuardPlayMode(false);
        File.AppendAllText(LogPath, "TOD_DONE\n");
        Debug.Log("MUSEUM_TOD_DONE");
    }
}
