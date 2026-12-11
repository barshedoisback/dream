using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>Builds the sweet low-poly museum in its own scene. Rerunnable. Never touches Museum_V003.</summary>
public static class MuseumCuteBuilder
{
    const string Folder = "Assets/MuseumCute/";
    const string ScenePath = "Assets/Scenes/Museum_Cute.unity";
    const string ModelPath = Folder + "MUSEUM_Cute_V004.fbx";
    static readonly StringBuilder Report = new StringBuilder();

    // ---- Look tuning (light pass 2026-11-06) ----
    // Sun: 2.0 pushed the sunlit rotunda floor to ~2.5 linear, Neutral tonemapping then washed it out.
    const float SunIntensity = 1.5f;
    const float SunShadowStrength = 0.85f;
    // Sky panes (dome + gallery skylights): Unlit, so lights/ambient/bloom no longer turn the sky milky.
    const float SkyBrightness = 1.0f;   // >1.05 starts blooming again
    // Post: less bloom haze, a bit more contrast.
    const float BloomThreshold = 1.2f;
    const float BloomIntensity = 0.45f;
    const float PostExposure = 0.35f;   // Anomanimal round 1: the hall was too dark
    const float Contrast = 16f;
    // Near-white albedos (255) blow out under the sun; real marble/plaster sits around 0.8-0.85.
    const float BrightAlbedo = 0.85f;
    static readonly HashSet<string> BrightMaterials = new HashSet<string> { "M_FloorRound", "M_Marble", "M_Cream" };

    [System.Serializable] class LightData { public float[] p; public float[] c; public float i; public float r; public float[] spot; }

    public static void Log(string line) { Report.AppendLine(line); }

    [MenuItem("Museum/Cute/1 Build Cute Museum")]
    public static void Build()
    {
        MuseumCuteFinal.EnsureBackup();   // first build of the final pass keeps a copy of the old museum
        Report.Clear();
        ConfigureImporter();
        Dictionary<string, Material> materials = Materials();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath));
        PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        model.name = "MUSEUM_Cute";
        int colliders = 0;
        foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
        {
            Material[] slots = renderer.sharedMaterials;
            for (int i = 0; i < slots.Length; i++)
            {
                string key = slots[i] != null ? slots[i].name : "";
                if (materials.TryGetValue(key, out Material replacement)) slots[i] = replacement;
                else Report.AppendLine("unmapped=" + key + " on " + renderer.name);
            }
            renderer.sharedMaterials = slots;
            string n = renderer.gameObject.name;
            if (n.StartsWith("Glass_")) renderer.shadowCastingMode = ShadowCastingMode.Off;
            GameObject.DestroyImmediate(renderer.GetComponent<Collider>());
            if (n.StartsWith("Arch_")) { renderer.gameObject.AddComponent<MeshCollider>(); colliders++; }
            else if (n.StartsWith("Prop_") || n.StartsWith("Rope_")) { Collide(renderer); colliders++; }
        }
        Report.AppendLine("renderers=" + model.GetComponentsInChildren<Renderer>(true).Length + " colliders=" + colliders);
        Environment(model);
        Player();
        MuseumCuteTech.Apply(GameObject.Find("PLAYER_FirstPerson"));
        MuseumCuteTimeBake.Setup();
        MuseumCuteFinal.Setup();
        new GameObject("MUSEUM_Motion").AddComponent<MuseumCuteMotion>();
        EditorSceneManager.SaveScene(scene, ScenePath);
        Bake();
        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();
        File.WriteAllText("Logs/MuseumCute.log", "MUSEUM_CUTE_OK\n" + Report);
        Debug.Log("MUSEUM_CUTE_OK");
    }

    static void Collide(Renderer renderer)
    {
        BoxCollider box = renderer.gameObject.AddComponent<BoxCollider>();
        Mesh mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
        box.center = mesh.bounds.center;
        box.size = mesh.bounds.size;
    }

    static void ConfigureImporter()
    {
        AssetDatabase.Refresh();
        ModelImporter importer = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
        if (importer == null) throw new System.Exception("FBX missing: " + ModelPath);
        bool changed = importer.importNormals != ModelImporterNormals.Import || importer.materialImportMode != ModelImporterMaterialImportMode.ImportStandard || importer.importAnimation || importer.isReadable == false;
        changed |= !importer.generateSecondaryUV;
        importer.generateSecondaryUV = true;   // lightmap UVs for baked GI
        importer.importNormals = ModelImporterNormals.Import;
        importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
        importer.importAnimation = false;
        importer.isReadable = true;
        importer.importCameras = false;
        importer.importLights = false;
        if (changed) importer.SaveAndReimport();
        foreach (string file in Directory.GetFiles(Folder + "Textures", "T_*.png"))
        {
            TextureImporter texture = AssetImporter.GetAtPath(file.Replace('\\', '/')) as TextureImporter;
            if (texture == null) continue;
            int size = file.Contains("Floor") ? 4096 : 2048;
            bool normal = MuseumCuteDetail.IsNormalMap(file);
            TextureWrapMode wrap = file.Contains("Checker") || file.Contains("Carpet") || MuseumCuteDetail.IsTiling(file) ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            TextureImporterType type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (texture.maxTextureSize == size && texture.mipmapEnabled && texture.wrapMode == wrap && texture.textureType == type) continue;
            texture.maxTextureSize = size;
            texture.anisoLevel = 8;
            texture.wrapMode = wrap;
            texture.textureType = type;
            texture.SaveAndReimport();
        }
    }

    static Dictionary<string, Material> Materials()
    {
        Directory.CreateDirectory(Folder + "Materials");
        Dictionary<string, Material> map = new Dictionary<string, Material>();
        string json = File.ReadAllText(Folder + "layout_mats.txt");
        foreach (string line in json.Split('\n'))
        {
            string[] p = line.Trim().Split('|');
            if (p.Length < 10) continue;
            float F(int i) => float.Parse(p[i], System.Globalization.CultureInfo.InvariantCulture);
            string name = p[0];
            string path = Folder + "Materials/" + name + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            Color color = new Color(F(1) / 255f, F(2) / 255f, F(3) / 255f, F(8));
            if (BrightMaterials.Contains(name)) { color.r *= BrightAlbedo; color.g *= BrightAlbedo; color.b *= BrightAlbedo; }
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", F(4));
            material.SetFloat("_Metallic", F(5));
            Texture2D texture = p[9] == "-" ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "Textures/" + p[9] + ".png");
            material.SetTexture("_BaseMap", texture);
            if (F(6) > 0f)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", (texture != null ? Color.white : color) * F(6));
                material.SetTexture("_EmissionMap", texture);
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            else material.DisableKeyword("_EMISSION");
            if (F(8) < 1f)
            {
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_Blend", 0f);
                material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_ZWrite", 0f);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.renderQueue = (int)RenderQueue.Transparent;
                material.SetOverrideTag("RenderType", "Transparent");
            }
            if (name == "M_SkyPane")
            {
                // Painted sky shows exactly as drawn: no lighting, no emission spill into bloom.
                material.shader = Shader.Find("Universal Render Pipeline/Unlit");
                material.SetTexture("_BaseMap", texture);
                material.SetColor("_BaseColor", Color.white * SkyBrightness);
                material.DisableKeyword("_EMISSION");
            }
            material.SetFloat("_Cull", name.StartsWith("M_Leaf") ? 0f : 2f);
            EditorUtility.SetDirty(material);
            map[name] = material;
        }
        MuseumCuteDetail.Apply(map);
        Report.AppendLine("materials=" + map.Count);
        return map;
    }

    static void Environment(GameObject model)
    {
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.5f, 0.48f, 0.46f);       // Anomanimal: warm, neutral candlelight instead of the museum pink
        RenderSettings.ambientEquatorColor = new Color(0.4f, 0.37f, 0.34f);
        RenderSettings.ambientGroundColor = new Color(0.2f, 0.19f, 0.18f);
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
        RenderSettings.reflectionIntensity = 1f;
        RenderSettings.fog = false;

        GameObject sun = new GameObject("LIGHT_Sun");
        sun.transform.rotation = Quaternion.Euler(68f, 24f, 0f);
        Light light = sun.AddComponent<Light>();
        light.type = LightType.Directional;
        light.color = new Color(1f, 0.86f, 0.68f);
        light.intensity = SunIntensity;
        light.shadows = LightShadows.Soft;
        light.shadowStrength = SunShadowStrength;

        Transform group = new GameObject("MUSEUM_Lights").transform;
        foreach (string line in File.ReadAllLines(Folder + "layout_lights.txt"))
        {
            string[] p = line.Trim().Split('|');
            if (p.Length < 8) continue;
            float F(int i) => float.Parse(p[i], System.Globalization.CultureInfo.InvariantCulture);
            GameObject go = new GameObject("LIGHT_Point");
            go.transform.SetParent(group, false);
            go.transform.position = new Vector3(-F(0), F(2), -F(1));
            Light point = go.AddComponent<Light>();
            point.color = new Color(F(3), F(4), F(5));
            point.intensity = F(6) * 0.5f;
            point.range = F(7);
            point.type = LightType.Point;
            point.shadows = LightShadows.None;
            if (p.Length >= 11)
            {
                point.type = LightType.Spot;
                // optional 12th/13th fields: cone angle, shadows (artwork spots are shadowless for performance)
                point.spotAngle = p.Length >= 12 ? F(11) : 42f;
                point.innerSpotAngle = p.Length >= 12 ? F(11) * 0.55f : 16f;
                point.transform.rotation = Quaternion.LookRotation(new Vector3(-F(8), F(10), -F(9)) - go.transform.position, Vector3.up);
                point.shadows = p.Length >= 13 && F(12) < 0.5f ? LightShadows.None : LightShadows.Soft;
                go.name = p.Length >= 13 ? "LIGHT_ArtSpot" : "LIGHT_Spot";
            }
        }

        Volume();
        Probes();
        AssignForwardPlus();
        MuseumCuteLook.Effects(sun.transform.forward);
        // Anomanimal: the dome is gone, so its sun shafts and dust would float through the hall; AnomanimalLodge adds hall dust instead
        GameObject atmosphere = GameObject.Find("MUSEUM_Atmosphere");
        if (atmosphere != null) foreach (Transform child in atmosphere.transform) child.gameObject.SetActive(false);
        MuseumCuteGI.Prepare(model, Folder + "layout_lights.txt");
    }

    static void Volume()
    {
        string path = Folder + "Museum_Cute_Volume.asset";
        AssetDatabase.DeleteAsset(path);
        VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, path);
        Tonemapping tone = profile.Add<Tonemapping>(true); tone.mode.Override(TonemappingMode.Neutral);
        Bloom bloom = profile.Add<Bloom>(true); bloom.intensity.Override(0.55f); bloom.threshold.Override(BloomThreshold); bloom.scatter.Override(0.68f); bloom.tint.Override(new Color(1f, 0.88f, 0.76f));
        ColorAdjustments colors = profile.Add<ColorAdjustments>(true); colors.postExposure.Override(PostExposure); colors.contrast.Override(Contrast); colors.saturation.Override(-14f); colors.colorFilter.Override(new Color(0.97f, 0.97f, 0.98f));
        Vignette vignette = profile.Add<Vignette>(true); vignette.intensity.Override(0.22f); vignette.smoothness.Override(0.5f); vignette.color.Override(new Color(0.05f, 0.025f, 0.02f));
        MuseumCuteLook.Grade(profile);
        foreach (VolumeComponent component in profile.components) { AssetDatabase.AddObjectToAsset(component, profile); }
        EditorUtility.SetDirty(profile);
        GameObject go = new GameObject("MUSEUM_Volume");
        Volume volume = go.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.sharedProfile = profile;
    }

    static void Probes()
    {
        Probe("PROBE_Hall", new Vector3(0f, 5f, 26.95f), new Vector3(22.6f, 10.4f, 32.6f));   // Anomanimal: the whole trophy hall (22 x 32 m)
        Probe("PROBE_Hunter", new Vector3(0f, 2.2f, 4.65f), new Vector3(9.2f, 4.6f, 11.4f));   // round 2: corridor + hunter's room
    }

    static void Probe(string name, Vector3 position, Vector3 size)
    {
        GameObject go = new GameObject(name);
        go.transform.position = position;
        ReflectionProbe probe = go.AddComponent<ReflectionProbe>();
        probe.mode = ReflectionProbeMode.Baked;
        probe.size = size;
        probe.boxProjection = true;
        probe.resolution = 512;
        probe.hdr = true;
        probe.backgroundColor = new Color(0.9f, 0.8f, 0.9f);
        probe.clearFlags = ReflectionProbeClearFlags.SolidColor;
        probe.farClipPlane = 80f;
    }

    static void AssignForwardPlus()
    {
        UniversalRenderPipelineAsset asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (asset == null) { Report.AppendLine("noPipeline"); return; }
        SerializedObject serialized = new SerializedObject(asset);
        UniversalRendererData data = serialized.FindProperty("m_RendererDataList").GetArrayElementAtIndex(0).objectReferenceValue as UniversalRendererData;
        if (data != null && data.renderingMode != RenderingMode.ForwardPlus)
        {
            data.renderingMode = RenderingMode.ForwardPlus;
            EditorUtility.SetDirty(data);
        }
        if (data != null)
        {
            foreach (ScriptableRendererFeature feature in data.rendererFeatures)
            {
                if (feature == null || feature.GetType().Name != "ScreenSpaceAmbientOcclusion") continue;
                SerializedObject ao = new SerializedObject(feature);
                SerializedProperty intensity = ao.FindProperty("m_Settings.Intensity");
                SerializedProperty radius = ao.FindProperty("m_Settings.Radius");
                if (intensity != null) intensity.floatValue = 0.8f;
                if (radius != null) radius.floatValue = 0.35f;
                ao.ApplyModifiedPropertiesWithoutUndo();
                Report.AppendLine("ssaoTuned=" + (intensity != null));
            }
        }
        asset.shadowDistance = Mathf.Max(asset.shadowDistance, 90f);
        MuseumCuteLook.Pipeline(asset);
        EditorUtility.SetDirty(asset);
        Report.AppendLine("renderMode=" + (data != null ? data.renderingMode.ToString() : "null") + " shadowDistance=" + asset.shadowDistance);
    }

    public static void Bake()
    {
        Directory.CreateDirectory(Folder + "Probes");
        // the floor mirror overlay must not end up inside the reflection probes
        GameObject mirror = GameObject.Find("MUSEUM_Reflection");
        if (mirror != null) mirror.SetActive(false);
        foreach (ReflectionProbe probe in Object.FindObjectsByType<ReflectionProbe>(FindObjectsInactive.Exclude))
        {
            Report.AppendLine(probe.name + "=" + Lightmapping.BakeReflectionProbe(probe, Folder + "Probes/" + probe.name + ".exr"));
        }
        if (mirror != null) mirror.SetActive(true);
    }

    static void Player()
    {
        GameObject player = new GameObject("PLAYER_FirstPerson");
        player.transform.position = new Vector3(0f, 0.12f, 44.45f);   // inside the arrival elevator (lobby end)
        player.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
        CharacterController controller = player.AddComponent<CharacterController>();
        controller.height = 1.75f; controller.radius = 0.3f; controller.center = new Vector3(0f, 0.9f, 0f); controller.stepOffset = 0.3f;
        GameObject pivot = new GameObject("PLAYER_Camera");
        pivot.tag = "MainCamera";
        pivot.transform.SetParent(player.transform, false);
        pivot.transform.localPosition = new Vector3(0f, 1.62f, 0f);
        Camera camera = pivot.AddComponent<Camera>();
        camera.fieldOfView = 68f; camera.nearClipPlane = 0.05f; camera.farClipPlane = 200f;
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(0.82f, 0.74f, 0.9f);
        UniversalAdditionalCameraData extra = camera.GetUniversalAdditionalCameraData();
        extra.renderPostProcessing = true;
        extra.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        extra.antialiasingQuality = AntialiasingQuality.High;
        pivot.AddComponent<AudioListener>();
        MuseumPlayerController move = player.AddComponent<MuseumPlayerController>();
        SerializedObject serialized = new SerializedObject(move);
        serialized.FindProperty("cameraPivot").objectReferenceValue = pivot.transform;
        serialized.FindProperty("walkSpeed").floatValue = 4.2f;
        serialized.FindProperty("runSpeed").floatValue = 7.5f;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    [MenuItem("Museum/Cute/2 Capture Shots")]
    public static void Capture() { CaptureSet("shot_", null); }

    /// <summary>Renders the fixed shots (or only the 1-based indices in <paramref name="only"/>) to Renders/Cute/&lt;prefix&gt;NN.png.</summary>
    public static void CaptureSet(string prefix, int[] only)
    {
        Camera camera = Camera.main;
        if (camera == null) { Debug.LogError("Open Museum_Cute."); return; }
        Vector3 position = camera.transform.position; Quaternion rotation = camera.transform.rotation; float fov = camera.fieldOfView;
        Directory.CreateDirectory("Renders/Cute");
        Vector3[,] shots =
        {
            { new Vector3(0f, 1.62f, 42.1f), new Vector3(0f, 3.2f, 23.95f) },         // 1 the photo's view from the elevator
            { new Vector3(-9f, 2.2f, 40.45f), new Vector3(4f, 2.8f, 25.95f) },        // 2 from the east corner
            { new Vector3(4.5f, 1.7f, 32.45f), new Vector3(11f, 1.6f, 27.45f) },      // 3 the fireplace
            { new Vector3(0f, 1.7f, 14.45f), new Vector3(0f, 3f, 42.95f) },           // 4 back towards the elevator
            { new Vector3(3f, 1.7f, 33.5f), new Vector3(0f, 3.6f, 27.95f) },          // 5 the stag
            { new Vector3(1.5f, 1.7f, 39.5f), new Vector3(6.6f, 1.4f, 35.45f) },      // 6 the bear
            { new Vector3(-1.5f, 1.7f, 39.5f), new Vector3(-6.6f, 1.4f, 35.75f) },    // 7 the wolf
            { new Vector3(-8.8f, 6.1f, 16f), new Vector3(0f, 2f, 32f) },              // 8 from the balcony
            { new Vector3(-0.4f, 1.75f, 7.45f), new Vector3(0.6f, 1.3f, -0.35f) },    // 9 round 2: the hunter's room from its doorway
            { new Vector3(-4.69f, 2.01f, 36.81f), new Vector3(-5.83f, 1.91f, 36.18f) }, // 10 round 2: the wolf's glass eyes
        };
        RenderTexture target = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
        Texture2D image = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
        camera.fieldOfView = 68f;
        // still frames have no temporal history: use SMAA + no STP for captures, restore afterwards
        UniversalAdditionalCameraData extra = camera.GetUniversalAdditionalCameraData();
        AntialiasingMode aa = extra.antialiasing; extra.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        UniversalRenderPipelineAsset asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        UpscalingFilterSelection filter = asset != null ? asset.upscalingFilter : UpscalingFilterSelection.Auto;
        if (asset != null) asset.upscalingFilter = UpscalingFilterSelection.Auto;
        MuseumCuteReflection mirror = Object.FindFirstObjectByType<MuseumCuteReflection>();
        foreach (ParticleSystem ps in Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Exclude)) ps.Simulate(12f, true, true);
        for (int i = 0; i < shots.GetLength(0); i++)
        {
            if (only != null && System.Array.IndexOf(only, i + 1) < 0) continue;
            camera.transform.position = shots[i, 0];
            camera.transform.rotation = Quaternion.LookRotation(shots[i, 1] - shots[i, 0], Vector3.up);
            camera.targetTexture = target;
            if (mirror != null) mirror.RenderFor(camera);
            camera.Render();
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
            image.Apply();
            File.WriteAllBytes("Renders/Cute/" + prefix + (i + 1).ToString("00") + ".png", image.EncodeToPNG());
        }
        RenderTexture.active = null; camera.targetTexture = null;
        extra.antialiasing = aa;
        if (asset != null) asset.upscalingFilter = filter;
        if (mirror != null) mirror.Invalidate();
        camera.transform.position = position; camera.transform.rotation = rotation; camera.fieldOfView = fov;
        Object.DestroyImmediate(target); Object.DestroyImmediate(image);
        Debug.Log("MUSEUM_SHOTS_OK");
    }
}
