using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>Rerunnable lighting, grading and set dressing pass. Reads original light values from a snapshot, so repeated runs do not stack.</summary>
public static class MuseumLookPass
{
    const string SourceRoot = @"C:\Users\reall\maybeoneday\Assets\SimpleFantasyInteriors";
    const string Target = "Assets/Museum/Imported/SFI/";
    const string Snapshot = "Assets/Museum/Data/Art/LightSnapshot.txt";
    const string RootName = "MUSEUM_LookPass";
    static readonly StringBuilder Report = new StringBuilder();

    [MenuItem("Museum/Apply Look Pass")]
    public static void Apply()
    {
        Report.Clear();
        GameObject old = GameObject.Find(RootName);
        if (old != null) Object.DestroyImmediate(old);
        GameObject root = new GameObject(RootName);

        Lights();
        Glass();
        Grade();
        AmbientOcclusion();
        LogMaterials();
        Dress(root.transform);

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        GameObject probe = GameObject.Find("MUSEUM_ReflectionProbe");
        if (probe != null) Report.AppendLine("reflection=" + Lightmapping.BakeReflectionProbe(probe.GetComponent<ReflectionProbe>(), "Assets/Museum/Data/Museum_Reflection.exr"));
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        File.WriteAllText("Logs/MuseumLookPass.log", "MUSEUM_LOOK_OK\n" + Report);
        Debug.Log("MUSEUM_LOOK_OK");
    }

    [MenuItem("Museum/Capture Beauty Shots")]
    public static void Capture()
    {
        Camera camera = Camera.main;
        if (camera == null) { Debug.LogError("No main camera."); return; }
        Vector3 position = camera.transform.position;
        Quaternion rotation = camera.transform.rotation;
        float fov = camera.fieldOfView;
        Directory.CreateDirectory("Renders");
        Vector3[,] shots =
        {
            { new Vector3(2.38f, 1.65f, 9.44f), new Vector3(0f, 3.2f, 0f) },
            { new Vector3(-7f, 1.6f, 7.2f), new Vector3(2f, 4f, -6f) },
            { new Vector3(0.6f, 1.2f, 4.6f), new Vector3(0f, 11f, -1.5f) },
            { new Vector3(0f, 1.6f, -6.2f), new Vector3(0f, 1.8f, -26f) },
            { new Vector3(8.9f, 7.7f, 8.9f), new Vector3(-2f, 3f, -4f) },
            { new Vector3(-6f, 7.7f, -9f), new Vector3(6f, 3f, 5f) },
            { new Vector3(6f, 1.6f, 2.5f), new Vector3(6.8f, 1.7f, 7.5f) },
        };
        RenderTexture target = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
        Texture2D image = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
        camera.fieldOfView = 62f;
        for (int i = 0; i < shots.GetLength(0); i++)
        {
            camera.transform.position = shots[i, 0];
            camera.transform.rotation = Quaternion.LookRotation(shots[i, 1] - shots[i, 0], Vector3.up);
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
            image.Apply();
            File.WriteAllBytes("Renders/shot_0" + (i + 1) + ".png", image.EncodeToPNG());
        }
        RenderTexture.active = null;
        camera.targetTexture = null;
        camera.transform.position = position;
        camera.transform.rotation = rotation;
        camera.fieldOfView = fov;
        Object.DestroyImmediate(target);
        Object.DestroyImmediate(image);
        Debug.Log("MUSEUM_SHOTS_OK");
    }

    static void Lights()
    {
        Light[] lights = Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude);
        Dictionary<string, string> saved = new Dictionary<string, string>();
        if (File.Exists(Snapshot))
        {
            foreach (string line in File.ReadAllLines(Snapshot))
            {
                string[] parts = line.Split('|');
                if (parts.Length == 5) saved[parts[0]] = line;
            }
        }
        List<string> output = new List<string>(saved.Values);
        Color warm = new Color(1f, 0.84f, 0.68f);
        Color[] glassColors = { new Color(0.55f, 0.68f, 1f), new Color(1f, 0.75f, 0.45f), new Color(1f, 0.58f, 0.5f), new Color(0.6f, 0.95f, 0.75f) };
        int glassIndex = 0;
        int flashlights = 0;
        foreach (Light light in lights)
        {
            if (light.transform.root.name == RootName) continue;
            if (light.name == "PLAYER_Flashlight") { light.gameObject.SetActive(false); flashlights++; continue; }
            if (light.name.StartsWith("ART_WindowLight"))
            {
                light.intensity = 7f;
                light.spotAngle = 40f;
                light.innerSpotAngle = 12f;
                light.color = glassColors[glassIndex++ % 4];
                continue;
            }
            string key = PathOf(light.transform);
            if (!saved.ContainsKey(key))
            {
                string line = string.Join("|", key, light.intensity.ToString(System.Globalization.CultureInfo.InvariantCulture), light.color.r.ToString(System.Globalization.CultureInfo.InvariantCulture), light.color.g.ToString(System.Globalization.CultureInfo.InvariantCulture), light.color.b.ToString(System.Globalization.CultureInfo.InvariantCulture));
                saved[key] = line;
                output.Add(line);
            }
            string[] parts = saved[key].Split('|');
            float intensity = float.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
            Color color = new Color(F(parts[2]), F(parts[3]), F(parts[4]));
            float scale = light.type == LightType.Directional ? 1f : 0.5f;
            light.intensity = intensity * scale;
            light.color = light.type == LightType.Directional ? color : Color.Lerp(color, warm, 0.5f);
            Report.AppendLine("light " + light.type + " " + key + " i=" + light.intensity + " r=" + light.range + " shadows=" + light.shadows);
        }
        File.WriteAllLines(Snapshot, output);
        Report.AppendLine("flashlightsDisabled=" + flashlights + " cameras=" + Object.FindObjectsByType<Camera>(FindObjectsInactive.Include).Length);

        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.30f, 0.34f, 0.46f);
        RenderSettings.ambientEquatorColor = new Color(0.25f, 0.21f, 0.19f);
        RenderSettings.ambientGroundColor = new Color(0.11f, 0.08f, 0.08f);
    }

    static float F(string value) { return float.Parse(value, System.Globalization.CultureInfo.InvariantCulture); }

    static string PathOf(Transform item)
    {
        string path = item.name;
        while (item.parent != null) { item = item.parent; path = item.name + "/" + path; }
        return path;
    }

    static void Glass()
    {
        Material glass = AssetDatabase.LoadAssetAtPath<Material>("Assets/Museum/Data/Art/M_Art_StainedGlass.mat");
        if (glass == null) { Report.AppendLine("missing=glass"); return; }
        Texture2D jewel = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Museum/Imported/T_StainedGlass_Jewel.png");
        if (jewel == null) { Report.AppendLine("missing=jewel"); return; }
        glass.SetTexture("_BaseMap", jewel);
        glass.SetTexture("_EmissionMap", jewel);
        glass.SetColor("_BaseColor", Color.white);
        glass.SetColor("_EmissionColor", new Color(1.5f, 1.42f, 1.32f));
        glass.SetFloat("_Smoothness", 0.7f);
        EditorUtility.SetDirty(glass);
    }

    static void Grade()
    {
        foreach (Volume volume in Object.FindObjectsByType<Volume>(FindObjectsInactive.Include))
        {
            if (!volume.name.Contains("Golden")) continue;
            VolumeProfile profile = volume.sharedProfile;
            if (profile.TryGet(out Tonemapping tonemapping)) tonemapping.mode.Override(TonemappingMode.ACES);
            if (profile.TryGet(out Bloom bloom))
            {
                bloom.intensity.Override(0.42f);
                bloom.threshold.Override(1.15f);
                bloom.scatter.Override(0.62f);
            }
            if (profile.TryGet(out ColorAdjustments colors))
            {
                colors.postExposure.Override(0.3f);
                colors.contrast.Override(12f);
                colors.saturation.Override(-8f);
                colors.colorFilter.Override(new Color(1f, 0.97f, 0.93f));
            }
            if (profile.TryGet(out Vignette vignette)) vignette.intensity.Override(0.2f);
            EditorUtility.SetDirty(profile);
            foreach (VolumeComponent component in profile.components) EditorUtility.SetDirty(component);
            Report.AppendLine("graded=" + volume.name);
        }
    }

    static void AmbientOcclusion()
    {
        UniversalRenderPipelineAsset asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (asset == null) { Report.AppendLine("ssao=noAsset"); return; }
        SerializedObject serialized = new SerializedObject(asset);
        ScriptableRendererData data = serialized.FindProperty("m_RendererDataList").GetArrayElementAtIndex(0).objectReferenceValue as ScriptableRendererData;
        if (data == null) { Report.AppendLine("ssao=noRenderer"); return; }
        foreach (ScriptableRendererFeature existing in data.rendererFeatures)
        {
            if (existing != null) Report.AppendLine("feature=" + existing.GetType().Name + " active=" + existing.isActive);
            if (existing != null && existing.GetType().Name == "ScreenSpaceAmbientOcclusion") { existing.SetActive(true); return; }
        }
        System.Type type = typeof(ScriptableRendererFeature).Assembly.GetType("UnityEngine.Rendering.Universal.ScreenSpaceAmbientOcclusion");
        if (type == null) { Report.AppendLine("ssao=noType"); return; }
        ScriptableRendererFeature feature = (ScriptableRendererFeature)ScriptableObject.CreateInstance(type);
        feature.name = "ScreenSpaceAmbientOcclusion";
        AssetDatabase.AddObjectToAsset(feature, data);
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out string guid, out long localId);
        data.rendererFeatures.Add(feature);
        SerializedObject dataObject = new SerializedObject(data);
        SerializedProperty map = dataObject.FindProperty("m_RendererFeatureMap");
        dataObject.Update();
        map.arraySize = data.rendererFeatures.Count;
        map.GetArrayElementAtIndex(map.arraySize - 1).longValue = localId;
        dataObject.ApplyModifiedPropertiesWithoutUndo();
        data.SetDirty();
        EditorUtility.SetDirty(data);
        Report.AppendLine("ssao=added");
    }

    static void LogMaterials()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (Path.GetDirectoryName(path).Replace('\\', '/') != "Assets") continue;
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material.HasProperty("_BaseColor")) Report.AppendLine("mat " + material.name + " base=" + material.GetColor("_BaseColor") + " smooth=" + (material.HasProperty("_Smoothness") ? material.GetFloat("_Smoothness") : -1f) + " tex=" + (material.HasProperty("_BaseMap") && material.GetTexture("_BaseMap") != null));
        }
    }

    static void Dress(Transform root)
    {
        Directory.CreateDirectory(Target);
        string[] models = { "SM_Prop_Chandelier_01", "SM_Prop_Chandelier_02", "SM_Prop_Banner_01", "SM_Prop_Banner_02", "SM_Prop_Rug_Large_01", "SM_Prop_Vase_Large_01", "SM_Prop_CandleStand_01" };
        foreach (string model in models) Copy(model);
        string textureTarget = Target + "SimpleFantasyInteriorsTexture.png";
        if (!File.Exists(textureTarget)) File.Copy(Path.Combine(SourceRoot, "Textures", "SimpleFantasyInteriorsTexture.png"), textureTarget);
        AssetDatabase.Refresh();

        foreach (string guid in AssetDatabase.FindAssets("SM_Prop_Chandelier_01", new[] { "Assets/Museum/Imported/SFI" }))
        {
            ModelImporter importer = AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid)) as ModelImporter;
            if (importer != null && !importer.isReadable) { importer.isReadable = true; importer.SaveAndReimport(); }
        }

        string materialPath = Target + "M_Art_SFI.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(material, materialPath);
        }
        material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(textureTarget));
        material.SetFloat("_Smoothness", 0.3f);
        EditorUtility.SetDirty(material);

        Material metal = AssetDatabase.LoadAssetAtPath<Material>("Assets/M_Bronze_Dark.mat");
        Material gold = AssetDatabase.LoadAssetAtPath<Material>("Assets/M_Gold_Honey.mat");
        Material glow = AssetDatabase.LoadAssetAtPath<Material>("Assets/M_Orb_Glow.mat");
        foreach (Vector2 spot in new[] { new Vector2(-5.4f, -5.4f), new Vector2(5.4f, -5.4f), new Vector2(-5.4f, 5.4f), new Vector2(5.4f, 5.4f) })
        {
            GameObject chandelier = Place("SM_Prop_Chandelier_01", root, metal, new Vector3(spot.x, 7.7f, spot.y), 0f, 1.7f, false);
            if (chandelier == null) continue;
            Bounds bounds = BoundsOf(chandelier);
            float wide = 2.6f / Mathf.Max(bounds.size.x, bounds.size.z);
            chandelier.transform.localScale = new Vector3(chandelier.transform.localScale.x * wide, chandelier.transform.localScale.y, chandelier.transform.localScale.z * wide);
            bounds = BoundsOf(chandelier);
            chandelier.transform.position += new Vector3(spot.x, 7.7f, spot.y) - bounds.center;
            bounds = BoundsOf(chandelier);
            Report.AppendLine("chandelier=" + bounds.size);
            GameObject chain = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            chain.name = "ART_ChandelierChain";
            chain.transform.SetParent(root, false);
            Object.DestroyImmediate(chain.GetComponent<Collider>());
            float top = 13f;
            chain.transform.position = new Vector3(spot.x, (bounds.max.y + top) * 0.5f, spot.y);
            chain.transform.localScale = new Vector3(0.05f, (top - bounds.max.y) * 0.5f, 0.05f);
            if (metal != null) chain.GetComponent<Renderer>().sharedMaterial = metal;
            foreach (Vector3 tip in CandleTips(chandelier, bounds))
            {
                GameObject flame = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                flame.name = "ART_ChandelierFlame";
                flame.transform.SetParent(root, false);
                Object.DestroyImmediate(flame.GetComponent<Collider>());
                flame.transform.position = tip + Vector3.up * 0.08f;
                flame.transform.localScale = new Vector3(0.055f, 0.13f, 0.055f);
                if (glow != null) flame.GetComponent<Renderer>().sharedMaterial = glow;
            }
            AddLight(root, "ART_ChandelierLight", LightType.Point, bounds.center + Vector3.down * 0.3f, Vector3.zero, new Color(1f, 0.8f, 0.6f), 8f, 10f, false);
        }
        MirrorSculpture(root);
        Vector3 heroChest = new Vector3(0f, 5.2f, 0f);
        AddLight(root, "ART_HeroKey", LightType.Spot, new Vector3(3f, 7.4f, 6.5f), heroChest, new Color(1f, 0.9f, 0.78f), 34f, 16f, true);
        foreach (float x in new[] { -3.35f, 3.35f })
        {
            AddLight(root, "ART_GuardAccent", LightType.Spot, new Vector3(x * 0.7f, 5.4f, -5.6f), new Vector3(x, 2.4f, -9.05f), new Color(1f, 0.86f, 0.7f), 16f, 9f, false);
        }

        Place("SM_Prop_Banner_01", root, material, new Vector3(-2.65f, 3.5f, -9.75f), 0f, 3.5f, false);
        Place("SM_Prop_Banner_01", root, material, new Vector3(2.65f, 3.5f, -9.75f), 0f, 3.5f, false);
        GameObject rug = Place("SM_Prop_Rug_Large_01", root, material, new Vector3(-0.2f, 0.015f, 6.9f), 0f, 0.03f, true);
        if (rug != null)
        {
            Bounds bounds = BoundsOf(rug);
            rug.transform.localScale = new Vector3(rug.transform.localScale.x * 1.9f / bounds.size.x, rug.transform.localScale.y, rug.transform.localScale.z * 6.2f / bounds.size.z);
            bounds = BoundsOf(rug);
            rug.transform.position += new Vector3(-0.2f, 0.015f, 6.9f) - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            Report.AppendLine("rug=" + BoundsOf(rug).size);
        }
        foreach (float x in new[] { -6.6f, 6.6f })
        {
            Place("SM_Prop_Vase_Large_01", root, material, new Vector3(x, 0.02f, -8.9f), 0f, 1.5f, true);
        }
    }

    static List<Vector3> CandleTips(GameObject item, Bounds bounds)
    {
        Dictionary<Vector2Int, Vector3> cells = new Dictionary<Vector2Int, Vector3>();
        foreach (MeshFilter filter in item.GetComponentsInChildren<MeshFilter>())
        {
            Mesh mesh = filter.sharedMesh;
            if (!mesh.isReadable) { Report.AppendLine("chandelierMeshNotReadable"); continue; }
            foreach (Vector3 vertex in mesh.vertices)
            {
                Vector3 world = filter.transform.TransformPoint(vertex);
                Vector2Int cell = new Vector2Int(Mathf.RoundToInt(world.x / 0.3f), Mathf.RoundToInt(world.z / 0.3f));
                if (!cells.TryGetValue(cell, out Vector3 best) || world.y > best.y) cells[cell] = world;
            }
        }
        List<Vector3> tips = new List<Vector3>();
        foreach (Vector3 point in cells.Values)
        {
            float radius = new Vector2(point.x - bounds.center.x, point.z - bounds.center.z).magnitude;
            if (radius < 0.7f) continue;
            bool highest = true;
            foreach (Vector3 other in cells.Values)
            {
                if (other.y > point.y + 0.02f && new Vector2(other.x - point.x, other.z - point.z).magnitude < 0.5f) { highest = false; break; }
            }
            if (highest) tips.Add(point);
        }
        Report.AppendLine("candleTips=" + tips.Count + " cells=" + cells.Count + " filters=" + item.GetComponentsInChildren<MeshFilter>().Length + " boundsMin=" + bounds.min);
        return tips;
    }

    static void MirrorSculpture(Transform root)
    {
        GameObject group = GameObject.Find("ART_Sculptures");
        if (group == null) return;
        foreach (string name in new[] { "sculpture_01", "sculpture_02", "sculpture_03" })
        {
            Transform restored = group.transform.Find(name);
            if (restored != null) restored.gameObject.SetActive(true);
        }
        Transform gargoyle = group.transform.Find("sculpture_04");
        GameObject museum = GameObject.Find("MUSEUM_ROOT");
        if (gargoyle == null || museum == null) { Report.AppendLine("missing=sculpture"); return; }
        int hidden = 0;
        foreach (Transform item in museum.GetComponentsInChildren<Transform>(true))
        {
            if (item.name.StartsWith("MUSEUM_MainHall_Statue_01")) { item.gameObject.SetActive(false); hidden++; }
        }
        Report.AppendLine("catParts=" + hidden);
        GameObject copy = Object.Instantiate(gargoyle.gameObject, root);
        copy.name = "ART_GargoyleMirror";
        copy.transform.rotation = Quaternion.Euler(0f, -gargoyle.eulerAngles.y, 0f);
        Vector3 scale = copy.transform.localScale;
        copy.transform.localScale = new Vector3(-scale.x, scale.y, scale.z);
        Bounds placed = BoundsOf(copy);
        copy.transform.position += new Vector3(-3.75f, 1.0f, 4.7f) - new Vector3(placed.center.x, placed.min.y, placed.center.z);
    }

    static void AddLight(Transform parent, string name, LightType type, Vector3 from, Vector3 to, Color color, float intensity, float range, bool shadows)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = from;
        if (type == LightType.Spot) go.transform.rotation = Quaternion.LookRotation(to - from, Vector3.up);
        Light light = go.AddComponent<Light>();
        light.type = type;
        light.color = color;
        light.intensity = intensity;
        light.range = range;
        if (type == LightType.Spot) { light.spotAngle = 34f; light.innerSpotAngle = 12f; }
        light.shadows = shadows ? LightShadows.Soft : LightShadows.None;
    }

    static void Copy(string model)
    {
        string[] found = Directory.GetFiles(Path.Combine(SourceRoot, "Models"), model + ".*", SearchOption.AllDirectories);
        foreach (string file in found)
        {
            if (file.EndsWith(".meta")) continue;
            string destination = Target + Path.GetFileName(file);
            if (!File.Exists(destination)) File.Copy(file, destination);
            return;
        }
        Report.AppendLine("missingModel=" + model);
    }

    static GameObject Place(string model, Transform parent, Material material, Vector3 point, float yaw, float height, bool onBase)
    {
        string path = null;
        foreach (string guid in AssetDatabase.FindAssets(model, new[] { "Assets/Museum/Imported/SFI" })) path = AssetDatabase.GUIDToAssetPath(guid);
        GameObject asset = path == null ? null : AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (asset == null) { Report.AppendLine("cannotLoad=" + model); return null; }
        GameObject item = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
        PrefabUtility.UnpackPrefabInstance(item, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        item.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * item.transform.rotation;
        foreach (Renderer renderer in item.GetComponentsInChildren<Renderer>(true))
        {
            Material[] slots = renderer.sharedMaterials;
            for (int i = 0; i < slots.Length; i++) slots[i] = material;
            renderer.sharedMaterials = slots;
        }
        Bounds bounds = BoundsOf(item);
        item.transform.localScale *= height / bounds.size.y;
        bounds = BoundsOf(item);
        Vector3 anchor = onBase ? new Vector3(bounds.center.x, bounds.min.y, bounds.center.z) : bounds.center;
        item.transform.position += point - anchor;
        Report.AppendLine(model + " size=" + BoundsOf(item).size);
        return item;
    }

    static Bounds BoundsOf(GameObject item)
    {
        Renderer[] renderers = item.GetComponentsInChildren<Renderer>(false);
        Bounds bounds = renderers[0].bounds;
        foreach (Renderer renderer in renderers) bounds.Encapsulate(renderer.bounds);
        return bounds;
    }
}
