using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Baked global illumination for the cute museum: light bouncing off pink walls, soft corner shading, daylight from the dome.
/// Architecture gets lightmaps, statues and small props read the same light from a probe grid.
/// </summary>
public static class MuseumCuteGI
{
    const string Folder = "Assets/MuseumCute/";
    const string LightingPath = Folder + "Museum_Cute_Lighting.lighting";
    const string LogPath = "Logs/MuseumCuteBake.log";

    // ---- Bake tuning ----
    const float TexelsPerUnit = 10f;
    const int MaxAtlas = 2048;
    const int IndirectSamples = 384;
    const int EnvironmentSamples = 384;
    const int Bounces = 3;
    const float IndirectScale = 2.0f;    // >1 brightens bounce light (1.35 left the rotunda ceiling brown)
    const float AlbedoBoost = 1.1f;
    const float AOMaxDistance = 1.2f;
    // Gallery skylights become soft baked area lights
    const float SkylightIntensity = 1.6f;
    // Soft daylight pouring down through the dome (baked only)
    const float RotundaSkyIntensity = 2.2f;
    // Probes inside the hero pedestal / statue read black and turn statues grey
    const float HeroClearRadius = 5.4f, HeroClearTop = 10.8f;
    const float ProbeClearance = 0.3f;
    // Objects whose size exceeds this (m) and are not too dense get lightmaps, everything else uses probes
    const float LightmapMinSize = 4f;
    const float LightmapMaxTrisPerMetre = 150f;

    static readonly string[] ProbeOnly = { "Ivy", "Rope_", "Leaf", "Plant", "Balusters", "Cherub", "Dino", "Whale", "Butterfl", "SpotCans", "Petals", "Coins", "CofferGold", "Chandelier", "Drape" };

    static double started;

    /// <summary>Called by the builder after the scene is assembled.</summary>
    public static void Prepare(GameObject model, string lightsFile)
    {
        int lightmapped = 0, probed = 0;
        foreach (MeshRenderer r in model.GetComponentsInChildren<MeshRenderer>(true))
        {
            GameObject go = r.gameObject; string n = go.name;
            if (n.Contains("Intro") && !n.StartsWith("Glass_"))
            {
                // the elevator and its glimpse floors move or vanish: never static, never baked
                GameObjectUtility.SetStaticEditorFlags(go, 0);
                bool cabin = n.Contains("Cabin") || n.Contains("Door") || n.Contains("Dial");
                r.lightProbeUsage = cabin ? LightProbeUsage.BlendProbes : LightProbeUsage.Off;
                continue;
            }
            if (n.StartsWith("Glass_"))
            {
                // glass lets sky and sun through the bake
                GameObjectUtility.SetStaticEditorFlags(go, 0);
                r.lightProbeUsage = LightProbeUsage.Off;
                continue;
            }
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.ContributeGI | StaticEditorFlags.ReflectionProbeStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
            if (UseLightmap(r)) { r.receiveGI = ReceiveGI.Lightmaps; r.scaleInLightmap = n.StartsWith("Arch_") ? 1f : 0.7f; lightmapped++; }
            else { r.receiveGI = ReceiveGI.LightProbes; r.lightProbeUsage = LightProbeUsage.BlendProbes; probed++; }
        }
        foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude)) l.lightmapBakeType = LightmapBakeType.Mixed;
        Skylights(lightsFile);
        ProbeGrid();
        Lightmapping.lightingSettings = Settings();
        MuseumCuteBuilder.Log("gi lightmapped=" + lightmapped + " probed=" + probed);
    }

    static bool UseLightmap(MeshRenderer r)
    {
        string n = r.gameObject.name;
        foreach (string key in ProbeOnly) if (n.Contains(key)) return false;
        if (n.StartsWith("Arch_")) return true;
        Vector3 s = r.bounds.size; float size = Mathf.Max(s.x, Mathf.Max(s.y, s.z));
        if (size < LightmapMinSize) return false;
        MeshFilter f = r.GetComponent<MeshFilter>();
        if (f == null || f.sharedMesh == null) return false;
        float tris = f.sharedMesh.triangles.Length / 3f;
        return tris / size < LightmapMaxTrisPerMetre;
    }

    static void Skylights(string lightsFile)
    {
        Transform group = new GameObject("MUSEUM_Skylights_Baked").transform;
        int count = 0;
        foreach (string line in File.ReadAllLines(lightsFile))
        {
            string[] p = line.Trim().Split('|');
            if (p.Length != 8) continue;
            float F(int i) => float.Parse(p[i], System.Globalization.CultureInfo.InvariantCulture);
            // gallery skylight lamps are exported at 6.6 m with intensity 12 / range 12
            if (Mathf.Abs(F(2) - 6.6f) > 0.01f || Mathf.Abs(F(6) - 12f) > 0.01f) continue;
            Vector3 pos = new Vector3(-F(0), 7.72f, -F(1));
            bool alongZ = Mathf.Abs(pos.x) < 0.01f;
            GameObject go = new GameObject("LIGHT_Skylight");
            go.transform.SetParent(group, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
            Light light = go.AddComponent<Light>();
            light.type = LightType.Rectangle;
            light.lightmapBakeType = LightmapBakeType.Baked;
            light.areaSize = alongZ ? new Vector2(6.8f, 5.2f) : new Vector2(5.2f, 6.8f);
            light.color = new Color(1f, 0.95f, 0.92f);
            light.intensity = SkylightIntensity;
            count++;
        }
        GameObject sky = new GameObject("LIGHT_RotundaSky");
        sky.transform.SetParent(group, false);
        sky.transform.position = new Vector3(0f, 16.8f, 0f);
        sky.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
        Light dome = sky.AddComponent<Light>();
        dome.type = LightType.Rectangle;
        dome.lightmapBakeType = LightmapBakeType.Baked;
        dome.areaSize = new Vector2(17f, 17f);
        dome.color = new Color(0.97f, 0.95f, 1f);
        dome.intensity = RotundaSkyIntensity;
        MuseumCuteBuilder.Log("skylights=" + count);
    }

    static void ProbeGrid()
    {
        List<Vector3> pts = new List<Vector3>();
        // Anomanimal: a grid over the trophy hall, both floors, plus a column down the elevator
        foreach (float y in new[] { 0.6f, 2.2f, 3.8f, 5.6f, 7.6f, 9.4f })
            for (float z = 11.5f; z <= 42.5f; z += 2.4f)
                for (float x = -10.4f; x <= 10.41f; x += 2.08f)
                    pts.Add(new Vector3(x, y, z));
        foreach (float y in new[] { 0.6f, 1.8f, 2.8f }) pts.Add(new Vector3(0f, y, 44.45f));
        // round 2: the corridor and the hunter's room behind the back arch (z 10.65 .. -0.35)
        foreach (float y in new[] { 0.6f, 1.8f, 3.2f })
        {
            for (float z = 9.9f; z >= 7.9f; z -= 1f) foreach (float x in new[] { -1f, 0f, 1f }) pts.Add(new Vector3(x, y, z));
            for (float z = 7.1f; z >= 0.1f; z -= 1.4f)
                for (float x = -4f; x <= 4.01f; x += 1.6f) pts.Add(new Vector3(x, y, z));
        }
        Physics.SyncTransforms();
        int before = pts.Count;
        pts.RemoveAll(p => (new Vector2(p.x, p.z).magnitude < HeroClearRadius && p.y < HeroClearTop) || Physics.CheckSphere(p, ProbeClearance));
        MuseumCuteBuilder.Log("probesRemovedInside=" + (before - pts.Count));
        GameObject go = new GameObject("MUSEUM_LightProbes");
        LightProbeGroup group = go.AddComponent<LightProbeGroup>();
        group.probePositions = pts.ToArray();
        MuseumCuteBuilder.Log("probes=" + pts.Count);
    }

    static void Ring(List<Vector3> pts, float r, int n, float y)
    {
        for (int k = 0; k < n; k++)
        {
            float a = (k + 0.5f) * Mathf.PI * 2f / n;
            pts.Add(new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r));
        }
    }

    public static LightingSettings Settings()
    {
        LightingSettings s = AssetDatabase.LoadAssetAtPath<LightingSettings>(LightingPath);
        if (s == null) { s = new LightingSettings { name = "Museum_Cute_Lighting" }; AssetDatabase.CreateAsset(s, LightingPath); }
        s.bakedGI = true;
        s.realtimeGI = false;
        s.mixedBakeMode = MixedLightingMode.IndirectOnly;
        s.lightmapper = LightingSettings.Lightmapper.ProgressiveGPU;
        s.lightmapResolution = TexelsPerUnit;
        s.lightmapPadding = 4;
        s.lightmapMaxSize = MaxAtlas;
        s.lightmapCompression = LightmapCompression.HighQuality;
        s.directionalityMode = LightmapsMode.CombinedDirectional;
        s.directSampleCount = 32;
        s.indirectSampleCount = IndirectSamples;
        s.environmentSampleCount = EnvironmentSamples;
        s.maxBounces = Bounces;
        s.filteringMode = LightingSettings.FilterMode.Auto;
        s.ao = true; s.aoMaxDistance = AOMaxDistance; s.aoExponentIndirect = 1.2f; s.aoExponentDirect = 0f;
        s.indirectScale = IndirectScale;
        s.albedoBoost = AlbedoBoost;
        EditorUtility.SetDirty(s);
        return s;
    }

    [MenuItem("Museum/Cute/3 Bake Lighting + Capture")]
    public static void BakeAndCapture()
    {
        if (!EditorSceneManager.GetActiveScene().path.EndsWith("Museum_Cute.unity")) { Debug.LogError("Open Assets/Scenes/Museum_Cute.unity first."); return; }
        Lightmapping.lightingSettings = Settings();
        Lightmapping.bakeCompleted -= OnBaked;
        Lightmapping.bakeCompleted += OnBaked;
        started = EditorApplication.timeSinceStartup;
        bool ok = Lightmapping.BakeAsync();
        MuseumCuteFinal.GuardPlayMode(true);
        File.WriteAllText(LogPath, "BAKE_STARTED ok=" + ok + "\n");
        Debug.Log("MUSEUM_BAKE_STARTED (watch the progress bar bottom-right)");
    }

    [MenuItem("Museum/Cute/0 Build + Bake + Capture (all)")]
    public static void All()
    {
        MuseumCuteBuilder.Build();
        BakeAndCapture();
    }

    static void OnBaked()
    {
        Lightmapping.bakeCompleted -= OnBaked;
        MuseumCuteFinal.GuardPlayMode(false);
        MuseumCuteBuilder.Bake();   // reflection probes now see the bounced light
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        MuseumCuteBuilder.Capture();
        File.AppendAllText(LogPath, "BAKE_DONE seconds=" + (int)(EditorApplication.timeSinceStartup - started) + " lightmaps=" + LightmapSettings.lightmaps.Length + "\n");
        Debug.Log("MUSEUM_BAKE_DONE");
    }
}
