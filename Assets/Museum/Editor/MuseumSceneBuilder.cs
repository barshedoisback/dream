using UnityEngine.SceneManagement;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>Builds a playable first-person museum scene from the imported Blender FBX.</summary>
public static class MuseumSceneBuilder
{
    const string FbxPath = "Assets/MUSEUM_MainHallSlice_V003.fbx";
    const string ScenePath = "Assets/Scenes/Museum_V003.unity";
    const string DataFolder = "Assets/Museum/Data";

    [MenuItem("Museum/Build Playable Scene")]
    public static void Build()
    {
        GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
        if (source == null)
        {
            EditorUtility.DisplayDialog("Museum", "FBX not found: " + FbxPath, "OK");
            return;
        }
        if (File.Exists(ScenePath) && !EditorUtility.DisplayDialog("Museum", "Rebuild the generated scene " + ScenePath + "?", "Rebuild", "Cancel")) return;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        Directory.CreateDirectory(DataFolder);
        AssetDatabase.Refresh();
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        GameObject museum = (GameObject)PrefabUtility.InstantiatePrefab(source);
        PrefabUtility.UnpackPrefabInstance(museum, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        museum.name = "MUSEUM_ROOT";

        FixMaterials();
        Renderer[] renderers = museum.GetComponentsInChildren<Renderer>(true);
        Dictionary<string, Transform> byName = IndexTransforms(museum.transform);

        Transform floor = Require(byName, "MUSEUM_MainHall_Floor_01");
        Transform table = Require(byName, "MUSEUM_MainHall_ReadingTable_01");
        Transform hero = Require(byName, "MUSEUM_MainHall_HeroStatue_01_Root");
        float floorY = floor.GetComponent<Renderer>().bounds.max.y;

        int colliders = AddColliders(renderers, floor);
        int staticCount = SetStaticFlags(renderers);
        SetShadowModes(renderers);

        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.34f, 0.2f, 0.13f);
        RenderSettings.fog = false;

        Light sun = CreateSun();
        List<Light> practical = CreatePracticalLights(museum.transform, renderers, hero);
        ReflectionProbe probe = CreateProbe(renderers);
        CreateDust(floor.GetComponent<Renderer>().bounds, floorY);

        Volume day = CreateVolume("Museum_Volume_Golden", 1f, -0.05f, 8f, 1.08f, new Color(1f, 0.91f, 0.78f), 0.8f, 0.24f);
        Volume dusk = CreateVolume("Museum_Volume_Dusk", 0f, -0.45f, 14f, 1f, new Color(0.78f, 0.78f, 1f), 0.65f, 0.36f);

        Vector3 flatForward = hero.position - table.position;
        flatForward.y = 0f;
        Vector3 spawn = table.position - flatForward.normalized * 1.95f;
        spawn.y = floorY + 0.03f;
        GameObject player = CreatePlayer(spawn, flatForward.normalized);

        GameObject systems = new GameObject("MUSEUM_Systems");
        MuseumAmbientMotion motion = systems.AddComponent<MuseumAmbientMotion>();
        motion.Configure(Find(byName, "MUSEUM_MainHall_Orrery_01_Root"), FindRings(byName), FindBooks(byName));
        Renderer dome = Find(byName, "MUSEUM_MainHall_Dome_Glass")?.GetComponent<Renderer>();
        MuseumDuskToggle toggle = systems.AddComponent<MuseumDuskToggle>();
        toggle.Configure(sun, practical.ToArray(), dome, day, dusk);

        EditorSceneManager.SaveScene(scene, ScenePath);
        bool baked = false;
        try
        {
            baked = Lightmapping.BakeReflectionProbe(probe, DataFolder + "/Museum_Reflection.exr");
        }
        catch (System.Exception exception)
        {
            Debug.LogWarning("Reflection bake skipped: " + exception.Message);
        }
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        AssetDatabase.SaveAssets();

        StringBuilder report = new StringBuilder();
        report.AppendLine("MUSEUM_BUILD_OK");
        report.AppendLine("unity=" + Application.unityVersion);
        report.AppendLine("renderers=" + renderers.Length + " colliders=" + colliders + " static=" + staticCount + " practicalLights=" + practical.Count + " reflectionBaked=" + baked);
        report.AppendLine("spawn=" + spawn + " floorY=" + floorY + " hero=" + hero.position + " table=" + table.position);
        report.AppendLine("museumBounds=" + Encapsulate(renderers));
        File.WriteAllText("Logs/MuseumBuild.log", report.ToString());
        Debug.Log(report.ToString());
        Selection.activeGameObject = player;
    }

    static Transform Require(Dictionary<string, Transform> map, string name)
    {
        if (map.TryGetValue(name, out Transform value)) return value;
        throw new System.InvalidOperationException("Missing FBX object: " + name);
    }

    static Transform Find(Dictionary<string, Transform> map, string name)
    {
        return map.TryGetValue(name, out Transform value) ? value : null;
    }

    static Dictionary<string, Transform> IndexTransforms(Transform root)
    {
        Dictionary<string, Transform> map = new Dictionary<string, Transform>();
        foreach (Transform item in root.GetComponentsInChildren<Transform>(true)) map[item.name] = item;
        return map;
    }

    static Transform[] FindRings(Dictionary<string, Transform> map)
    {
        List<Transform> rings = new List<Transform>();
        for (int i = 0; i < 4; i++)
        {
            Transform ring = Find(map, "MUSEUM_Orrery_Ring_" + i);
            if (ring != null) rings.Add(ring);
        }
        return rings.ToArray();
    }

    static Transform[] FindBooks(Dictionary<string, Transform> map)
    {
        List<Transform> books = new List<Transform>();
        for (int i = 0; i < 16; i++)
        {
            Transform book = Find(map, "ANOMALY_FloatingBook_" + i.ToString("00"));
            if (book != null) books.Add(book);
        }
        return books.ToArray();
    }

    static void FixMaterials()
    {
        Material glass = AssetDatabase.LoadAssetAtPath<Material>("Assets/M_Glass_Clear.mat");
        if (glass != null)
        {
            glass.SetFloat("_Surface", 1f);
            glass.SetFloat("_Blend", 0f);
            glass.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            glass.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            glass.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            glass.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            glass.SetFloat("_ZWrite", 0f);
            glass.SetColor("_BaseColor", new Color(1f, 0.95f, 0.86f, 0.14f));
            glass.SetOverrideTag("RenderType", "Transparent");
            glass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            glass.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(glass);
        }
        Material sky = AssetDatabase.LoadAssetAtPath<Material>("Assets/M_Sky_Glass.mat");
        if (sky != null)
        {
            sky.SetColor("_EmissionColor", new Color(1.8f, 1.35f, 0.9f));
            EditorUtility.SetDirty(sky);
        }
    }

    static bool Has(string name, params string[] parts)
    {
        foreach (string part in parts)
        {
            if (name.Contains(part)) return true;
        }
        return false;
    }

    static int AddColliders(Renderer[] renderers, Transform floor)
    {
        int count = 0;
        BoxCollider floorBox = floor.gameObject.AddComponent<BoxCollider>();
        floorBox.size = new Vector3(floorBox.size.x, floorBox.size.y, Mathf.Max(floorBox.size.z, 0.2f));
        count++;
        foreach (Renderer item in renderers)
        {
            string name = item.name;
            if (item.transform == floor) continue;
            if (Has(name, "Wall_North", "Wall_Side", "GalleryCorridor_Walls", "GalleryCorridor_Floor"))
            {
                item.gameObject.AddComponent<MeshCollider>();
                count++;
            }
            else if (Has(name, "_Pilaster_", "_PilasterBase_", "GalleryCorridor_Pier", "HeroStatue_Plinth", "HeroStatue_Drum", "_Pedestal", "_Bust", "DisplayCase", "Bench", "ReadingTable_Top", "KnightStatue", "_Plant_", "_Stanchion_", "OrbLamp"))
            {
                if (!Has(name, "Leaf", "Glass", "Plaque", "Post", "Vase", "Crown", "Cushion", "Band", "Leg", "Glow") && item.GetComponent<Collider>() == null)
                {
                    item.gameObject.AddComponent<BoxCollider>();
                    count++;
                }
            }
        }
        return count;
    }

    static int SetStaticFlags(Renderer[] renderers)
    {
        int count = 0;
        foreach (Renderer item in renderers)
        {
            if (Has(item.name, "Orrery", "FloatingBook", "HeroStatue", "ANOMALY", "Statue_01", "Armillary", "Telescope")) continue;
            GameObjectUtility.SetStaticEditorFlags(item.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.ReflectionProbeStatic);
            count++;
        }
        return count;
    }

    static void SetShadowModes(Renderer[] renderers)
    {
        foreach (Renderer item in renderers)
        {
            if (item.name.Contains("Dome_Glass") || item.name.Contains("_Glass") || Has(item.name, "EndGlow", "Lantern")) item.shadowCastingMode = ShadowCastingMode.Off;
            else if (Has(item.name, "Ceiling", "Wall", "Balcony", "Carpet", "Floor")) item.shadowCastingMode = ShadowCastingMode.TwoSided;
        }
    }

    static Light CreateSun()
    {
        GameObject go = new GameObject("LIGHT_Sun_Golden");
        go.transform.rotation = Quaternion.LookRotation(new Vector3(0.1f, -1f, -0.22f).normalized, Vector3.forward);
        Light light = go.AddComponent<Light>();
        light.type = LightType.Directional;
        light.color = new Color(1f, 0.67f, 0.34f);
        light.intensity = 3.2f;
        light.shadows = LightShadows.Soft;
        return light;
    }

    static Light AddPoint(string name, Vector3 position, Color color, float intensity, float range, Transform parent)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = position;
        Light light = go.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = color;
        light.intensity = intensity;
        light.range = range;
        light.shadows = LightShadows.None;
        return light;
    }

    static List<Light> CreatePracticalLights(Transform museum, Renderer[] renderers, Transform hero)
    {
        GameObject group = new GameObject("MUSEUM_PracticalLights");
        List<Light> lights = new List<Light>();
        Color warm = new Color(1f, 0.5f, 0.17f);
        foreach (Renderer item in renderers)
        {
            if (item.name.Contains("Lantern") && item.name.EndsWith("_Glass"))
            {
                lights.Add(AddPoint("LIGHT_" + item.name, item.bounds.center, warm, 7f, 7.5f, group.transform));
            }
            else if (item.name.Contains("OrbLamp") && item.name.EndsWith("_Glow"))
            {
                lights.Add(AddPoint("LIGHT_" + item.name, item.bounds.center, warm, 2.4f, 3.5f, group.transform));
            }
            else if (item.name == "MUSEUM_Orrery_Sun")
            {
                lights.Add(AddPoint("LIGHT_Orrery_Core", item.bounds.center, new Color(1f, 0.6f, 0.25f), 16f, 15f, group.transform));
            }
        }
        lights.Add(AddPoint("LIGHT_Hero_Key", hero.position + new Vector3(0f, 6f, 0f), new Color(1f, 0.67f, 0.34f), 11f, 12f, group.transform));
        return lights;
    }

    static ReflectionProbe CreateProbe(Renderer[] renderers)
    {
        Bounds all = Encapsulate(renderers);
        GameObject go = new GameObject("MUSEUM_ReflectionProbe");
        go.transform.position = new Vector3(all.center.x, all.min.y + 2.4f, all.center.z);
        ReflectionProbe probe = go.AddComponent<ReflectionProbe>();
        probe.mode = ReflectionProbeMode.Baked;
        probe.boxProjection = true;
        probe.size = new Vector3(21f, 16f, 40f);
        probe.resolution = 512;
        probe.hdr = true;
        probe.importance = 1;
        return probe;
    }

    static Bounds Encapsulate(Renderer[] renderers)
    {
        Bounds bounds = new Bounds();
        bool first = true;
        foreach (Renderer item in renderers)
        {
            if (first) { bounds = item.bounds; first = false; }
            else bounds.Encapsulate(item.bounds);
        }
        return bounds;
    }

    static void CreateDust(Bounds floor, float floorY)
    {
        GameObject go = new GameObject("VFX_GoldenDust");
        go.transform.position = new Vector3(floor.center.x, floorY + 6f, floor.center.z);
        ParticleSystem particles = go.AddComponent<ParticleSystem>();
        ParticleSystem.MainModule main = particles.main;
        main.duration = 10f;
        main.loop = true;
        main.prewarm = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(9f, 15f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.01f, 0.06f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.035f);
        main.startColor = new Color(1f, 0.78f, 0.44f, 0.32f);
        main.maxParticles = 450;
        ParticleSystem.EmissionModule emission = particles.emission;
        emission.rateOverTime = 34f;
        ParticleSystem.ShapeModule shape = particles.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(19f, 11f, 19f);
        ParticleSystem.NoiseModule noise = particles.noise;
        noise.enabled = true;
        noise.strength = 0.07f;
        noise.frequency = 0.16f;
        ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
        Material material = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", 1f);
        material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)BlendMode.One);
        material.SetFloat("_ZWrite", 0f);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = (int)RenderQueue.Transparent;
        Texture2D texture = AssetDatabase.GetBuiltinExtraResource<Texture2D>("Default-Particle.psd");
        if (texture != null) material.SetTexture("_BaseMap", texture);
        string path = DataFolder + "/M_VFX_Dust.mat";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(material, path);
        renderer.sharedMaterial = material;
    }

    static Volume CreateVolume(string name, float weight, float exposure, float contrast, float saturation, Color filter, float bloomIntensity, float vignette)
    {
        string path = DataFolder + "/" + name + ".asset";
        AssetDatabase.DeleteAsset(path);
        VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
        Tonemapping tonemapping = profile.Add<Tonemapping>(true);
        tonemapping.mode.Override(TonemappingMode.Neutral);
        Bloom bloom = profile.Add<Bloom>(true);
        bloom.threshold.Override(1.05f);
        bloom.intensity.Override(bloomIntensity);
        bloom.scatter.Override(0.68f);
        ColorAdjustments colors = profile.Add<ColorAdjustments>(true);
        colors.postExposure.Override(exposure);
        colors.contrast.Override(contrast);
        colors.saturation.Override((saturation - 1f) * 100f);
        colors.colorFilter.Override(filter);
        Vignette vignetteEffect = profile.Add<Vignette>(true);
        vignetteEffect.intensity.Override(vignette);
        vignetteEffect.smoothness.Override(0.45f);
        AssetDatabase.CreateAsset(profile, path);
        foreach (VolumeComponent component in profile.components) AssetDatabase.AddObjectToAsset(component, profile);
        AssetDatabase.SaveAssets();
        GameObject go = new GameObject(name);
        Volume volume = go.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = weight > 0.5f ? 1f : 2f;
        volume.weight = weight;
        volume.sharedProfile = profile;
        return volume;
    }

    static GameObject CreatePlayer(Vector3 position, Vector3 forward)
    {
        GameObject player = new GameObject("PLAYER_FirstPerson");
        player.transform.position = position;
        player.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
        CharacterController controller = player.AddComponent<CharacterController>();
        controller.height = 1.8f;
        controller.radius = 0.3f;
        controller.center = new Vector3(0f, 0.9f, 0f);
        controller.stepOffset = 0.3f;
        GameObject cameraObject = new GameObject("PLAYER_Camera");
        cameraObject.transform.SetParent(player.transform, false);
        cameraObject.transform.localPosition = new Vector3(0f, 1.7f, 0f);
        cameraObject.tag = "MainCamera";
        Camera camera = cameraObject.AddComponent<Camera>();
        camera.fieldOfView = 72f;
        camera.nearClipPlane = 0.05f;
        camera.farClipPlane = 120f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.03f, 0.02f, 0.02f);
        cameraObject.AddComponent<AudioListener>();
        UniversalAdditionalCameraData cameraData = camera.GetUniversalAdditionalCameraData();
        cameraData.renderPostProcessing = true;
        cameraData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        MuseumPlayerController controllerScript = player.AddComponent<MuseumPlayerController>();
        SerializedObject serialized = new SerializedObject(controllerScript);
        serialized.FindProperty("cameraPivot").objectReferenceValue = cameraObject.transform;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        return player;
    }
}
