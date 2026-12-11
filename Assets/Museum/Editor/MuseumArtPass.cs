using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Adds the user's own high-quality assets to the museum. Old objects are hidden, never deleted.</summary>
public static class MuseumArtPass
{
    const string Imported = "Assets/Museum/Imported/";
    const string ArtData = "Assets/Museum/Data/Art";
    const string RootName = "MUSEUM_ArtPass";
    static readonly StringBuilder Report = new StringBuilder();

    [MenuItem("Museum/Apply Art Pass")]
    public static void Apply()
    {
        Report.Clear();
        GameObject museum = GameObject.Find("MUSEUM_ROOT");
        if (museum == null) { Debug.LogError("Open Museum_V003 first."); return; }
        foreach (string name in new[] { RootName, "MUSEUM_ArtPreview" })
        {
            GameObject old = GameObject.Find(name);
            if (old != null) Object.DestroyImmediate(old);
        }
        System.IO.Directory.CreateDirectory(ArtData);
        AssetDatabase.Refresh();
        NormalMaps();

        Material glass = Lit("M_Art_StainedGlass", "T_StainedGlass_BaseAlpha.png", "T_StainedGlass_N.png", 0.6f, new Color(1.75f, 1.45f, 1.2f));
        Material guardStone = Lit("M_Art_StoneGuard", "T_StoneGuard_Base.png", "T_StoneGuard_N.png", 0.34f, Color.black);
        Material sculptureStone = Lit("M_Art_StoneSculpture", "T_StoneSculptures_Base.png", "T_StoneSculptures_N.png", 0.42f, Color.black);
        Material wave = Lit("M_Art_FriezeWave", "T_Frieze_Wave.png", "T_Frieze_Wave_N.png", 0.62f, Color.black);
        Material key = Lit("M_Art_FriezeKey", "T_Frieze_Key.png", "T_Frieze_Key_N.png", 0.62f, Color.black);
        Material marble = AssetDatabase.LoadAssetAtPath<Material>("Assets/M_Marble_Ivory.mat");

        Dictionary<string, Transform> map = new Dictionary<string, Transform>();
        foreach (Transform item in museum.GetComponentsInChildren<Transform>(true)) map[item.name] = item;
        GameObject root = new GameObject(RootName);

        HideMatching(museum.transform, "UpperNiche", "UpperArch", "MUSEUM_MainHall_Frieze_", "MUSEUM_MainHall_FriezeGold_", "MUSEUM_FriezeRosette_");
        Hide(map, "MUSEUM_MainHall_KnightStatue_01_Root", "MUSEUM_MainHall_Plant_04", "MUSEUM_MainHall_Plant_05");
        HideChildren(map, "MUSEUM_MainHall_HeroStatue_01_Root", "Robe", "Body", "Hair", "Sash", "Wand", "Star", "Eye", "Mouth");
        foreach (string bust in new[] { "MUSEUM_MainHall_Bust_01", "MUSEUM_MainHall_Bust_02", "MUSEUM_MainHall_Bust_03" })
        {
            HideChildren(map, bust + "_Root", "_Chest", "_Head", "_Hair", "_Eye", "_Mouth");
        }

        FaceInward(map, "MUSEUM_MainHall_Ceiling_01", new Vector3(0f, 3f, 0f));
        FaceInward(map, "MUSEUM_MainHall_Dome_Glass", new Vector3(0f, 3f, 0f));
        FaceInward(map, "MUSEUM_GalleryCorridor_Vault", new Vector3(0f, 2f, -19f));
        FaceInward(map, "MUSEUM_GalleryCorridor_EndGlow", new Vector3(0f, 2f, -19f));
        Hide(map, "MUSEUM_HeroStatue_Plaque");
        WindowsAndLight(root.transform, glass);
        Guards(root.transform, map, guardStone, marble);
        Sculptures(root.transform, map, sculptureStone);
        Friezes(root.transform, wave, key);

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        GameObject probeObject = GameObject.Find("MUSEUM_ReflectionProbe");
        if (probeObject != null) Report.AppendLine("reflection=" + Lightmapping.BakeReflectionProbe(probeObject.GetComponent<ReflectionProbe>(), "Assets/Museum/Data/Museum_Reflection.exr"));
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        System.IO.File.WriteAllText("Logs/MuseumArtPass.log", "MUSEUM_ART_OK\n" + Report);
        Debug.Log("MUSEUM_ART_OK");
    }

    static void FaceInward(Dictionary<string, Transform> map, string name, Vector3 inside)
    {
        if (!map.TryGetValue(name, out Transform item)) { Report.AppendLine("missing=" + name); return; }
        MeshFilter filter = item.GetComponent<MeshFilter>();
        Mesh source = filter.sharedMesh;
        Vector3[] vertices = source.vertices;
        Vector3[] normals = source.normals;
        float facing = 0f;
        for (int i = 0; i < vertices.Length; i++)
        {
            Vector3 world = item.TransformPoint(vertices[i]);
            facing += Vector3.Dot(item.TransformDirection(normals[i]), (inside - world).normalized);
        }
        Report.AppendLine(name + " facing=" + facing);
        if (facing > 0f) return;
        Mesh flipped = Object.Instantiate(source);
        flipped.name = name + "_Inward";
        for (int i = 0; i < normals.Length; i++) normals[i] = -normals[i];
        flipped.normals = normals;
        for (int sub = 0; sub < flipped.subMeshCount; sub++)
        {
            int[] triangles = flipped.GetTriangles(sub);
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int swap = triangles[i];
                triangles[i] = triangles[i + 1];
                triangles[i + 1] = swap;
            }
            flipped.SetTriangles(triangles, sub);
        }
        flipped.RecalculateTangents();
        string path = ArtData + "/" + name + "_Inward.asset";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(flipped, path);
        filter.sharedMesh = flipped;
    }

    static void NormalMaps()
    {
        foreach (string file in new[] { "T_StainedGlass_N.png", "T_StoneGuard_N.png", "T_StoneSculptures_N.png", "T_Frieze_Wave_N.png", "T_Frieze_Key_N.png" })
        {
            TextureImporter importer = AssetImporter.GetAtPath(Imported + file) as TextureImporter;
            if (importer == null || importer.textureType == TextureImporterType.NormalMap) continue;
            importer.textureType = TextureImporterType.NormalMap;
            importer.SaveAndReimport();
        }
    }

    static Material Lit(string name, string baseMap, string normal, float smoothness, Color emission)
    {
        string path = ArtData + "/" + name + ".mat";
        AssetDatabase.DeleteAsset(path);
        Material material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(Imported + baseMap);
        material.SetTexture("_BaseMap", texture);
        material.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Imported + normal));
        material.EnableKeyword("_NORMALMAP");
        material.SetFloat("_Smoothness", smoothness);
        material.SetFloat("_Cull", (float)CullMode.Off);
        if (emission.maxColorComponent > 0f)
        {
            material.SetTexture("_EmissionMap", texture);
            material.SetColor("_EmissionColor", emission);
            material.EnableKeyword("_EMISSION");
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    static void HideMatching(Transform root, params string[] parts)
    {
        int count = 0;
        foreach (Transform item in root.GetComponentsInChildren<Transform>(true))
        {
            foreach (string part in parts)
            {
                if (item.name.Contains(part)) { item.gameObject.SetActive(false); count++; break; }
            }
        }
        Report.AppendLine("hiddenMatching=" + count);
    }

    static void Hide(Dictionary<string, Transform> map, params string[] names)
    {
        foreach (string name in names)
        {
            if (map.TryGetValue(name, out Transform item)) item.gameObject.SetActive(false);
            else Report.AppendLine("missing=" + name);
        }
    }

    static void HideChildren(Dictionary<string, Transform> map, string rootName, params string[] parts)
    {
        if (!map.TryGetValue(rootName, out Transform root)) { Report.AppendLine("missing=" + rootName); return; }
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            if (child == root) continue;
            foreach (string part in parts)
            {
                if (child.name.Contains(part)) { child.gameObject.SetActive(false); break; }
            }
        }
    }

    static GameObject Place(string model, Transform parent, Material material, Vector3 basePoint, float yaw, float height, bool centerOnBase)
    {
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(Imported + model + ".fbx");
        GameObject item = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
        PrefabUtility.UnpackPrefabInstance(item, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        foreach (Transform child in item.GetComponentsInChildren<Transform>(true))
        {
            if (child.name.Contains("_LOD") && !child.name.EndsWith("_LOD0")) child.gameObject.SetActive(false);
        }
        item.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        foreach (Renderer renderer in item.GetComponentsInChildren<Renderer>(true))
        {
            Material[] slots = renderer.sharedMaterials;
            for (int i = 0; i < slots.Length; i++) slots[i] = material;
            renderer.sharedMaterials = slots;
        }
        Bounds bounds = BoundsOf(item);
        item.transform.localScale *= height / bounds.size.y;
        bounds = BoundsOf(item);
        Vector3 anchor = centerOnBase ? new Vector3(bounds.center.x, bounds.min.y, bounds.center.z) : bounds.center;
        item.transform.position += basePoint - anchor;
        Report.AppendLine(model + " final=" + BoundsOf(item).size + " at=" + basePoint);
        return item;
    }

    static Bounds BoundsOf(GameObject item)
    {
        Renderer[] renderers = item.GetComponentsInChildren<Renderer>(false);
        Bounds bounds = renderers[0].bounds;
        foreach (Renderer renderer in renderers) bounds.Encapsulate(renderer.bounds);
        return bounds;
    }

    static void WindowsAndLight(Transform parent, Material glass)
    {
        GameObject group = new GameObject("ART_StainedGlass");
        group.transform.SetParent(parent, false);
        Color[] colors = { new Color(0.25f, 0.45f, 1f), new Color(1f, 0.55f, 0.12f), new Color(0.9f, 0.14f, 0.1f), new Color(0.35f, 0.9f, 0.55f) };
        int i = 0;
        foreach (float x in new[] { -6.2f, -1.4f, 1.4f, 6.2f })
        {
            Place("glass_window_08a", group.transform, glass, new Vector3(x, 9.05f, -9.96f), 0f, 5.2f, false);
            Spot(group.transform, new Vector3(x, 9f, -9.3f), new Vector3(x * 0.8f, 0f, -3.8f), colors[i % 4], "ART_WindowLight_N" + i);
            i++;
        }
        foreach (float side in new[] { -1f, 1f })
        {
            foreach (float z in new[] { -2.2f, 2.2f })
            {
                Place("glass_window_08a", group.transform, glass, new Vector3(side * 9.96f, 9.05f, z), 90f, 5.2f, false);
                Spot(group.transform, new Vector3(side * 9.3f, 9f, z), new Vector3(side * 4f, 0f, z * 1.2f), colors[i % 4], "ART_WindowLight_S" + i);
                i++;
            }
        }
        Place("glass_window_06a", group.transform, glass, new Vector3(0f, 10.35f, -9.94f), 0f, 2.2f, false);
    }

    static void Spot(Transform parent, Vector3 from, Vector3 to, Color color, string name)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = from;
        go.transform.rotation = Quaternion.LookRotation(to - from, Vector3.up);
        Light light = go.AddComponent<Light>();
        light.type = LightType.Spot;
        light.color = color;
        light.intensity = 26f;
        light.range = 16f;
        light.spotAngle = 26f;
        light.innerSpotAngle = 8f;
        light.shadows = LightShadows.None;
    }

    static void Guards(Transform parent, Dictionary<string, Transform> map, Material stone, Material marble)
    {
        GameObject group = new GameObject("ART_StoneGuards");
        group.transform.SetParent(parent, false);
        foreach (float x in new[] { -3.35f, 3.35f })
        {
            GameObject plinth = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plinth.name = "ART_GuardPlinth";
            plinth.transform.SetParent(group.transform, false);
            plinth.transform.position = new Vector3(x, 0.22f, -9.05f);
            plinth.transform.localScale = new Vector3(1.5f, 0.44f, 1.2f);
            plinth.GetComponent<Renderer>().sharedMaterial = marble;
            Guard(group.transform, stone, new Vector3(x, 0.44f, -9.05f), 3.3f);
        }
        Vector3 hero = map["MUSEUM_MainHall_HeroStatue_01_Root"].position;
        Guard(group.transform, stone, hero + new Vector3(0f, 2.26f, 0f), 4.25f);
    }

    static void Guard(Transform parent, Material stone, Vector3 basePoint, float height)
    {
        GameObject body = Place("stone_guard_01_body", parent, stone, basePoint, 0f, height, true);
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(Imported + "stone_guard_01_shield.fbx");
        GameObject shield = (GameObject)PrefabUtility.InstantiatePrefab(asset, body.transform);
        PrefabUtility.UnpackPrefabInstance(shield, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        shield.transform.localPosition = new Vector3(-0.572f, 1.132f, 0.372f);
        shield.transform.localRotation = Quaternion.identity;
        foreach (Transform child in shield.GetComponentsInChildren<Transform>(true))
        {
            if (child.name.Contains("_LOD") && !child.name.EndsWith("_LOD0")) child.gameObject.SetActive(false);
        }
        foreach (Renderer renderer in shield.GetComponentsInChildren<Renderer>(true))
        {
            Material[] slots = renderer.sharedMaterials;
            for (int i = 0; i < slots.Length; i++) slots[i] = stone;
            renderer.sharedMaterials = slots;
        }
    }

    static void Sculptures(Transform parent, Dictionary<string, Transform> map, Material stone)
    {
        GameObject group = new GameObject("ART_Sculptures");
        group.transform.SetParent(parent, false);
        Transform bustOne = map["MUSEUM_MainHall_Bust_01_Root"];
        Transform bustTwo = map["MUSEUM_MainHall_Bust_02_Root"];
        Transform bustThree = map["MUSEUM_MainHall_Bust_03_Root"];
        Place("sculpture_04", group.transform, stone, TopOf(bustOne), 25f, 1.5f, true);
        Place("sculpture_03", group.transform, stone, TopOf(bustTwo), 0f, 1.25f, true);
        Place("sculpture_02", group.transform, stone, TopOf(bustThree), 0f, 1.1f, true);
        Transform knight = map["MUSEUM_MainHall_KnightStatue_01_Root"];
        Place("sculpture_01", group.transform, stone, knight.position + Vector3.up * 0.02f, -90f, 1.6f, true);
    }

    static Vector3 TopOf(Transform root)
    {
        Bounds bounds = new Bounds(root.position, Vector3.zero);
        bool first = true;
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(false))
        {
            if (!renderer.enabled) continue;
            if (first) { bounds = renderer.bounds; first = false; }
            else bounds.Encapsulate(renderer.bounds);
        }
        return new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
    }

    static void Friezes(Transform parent, Material wave, Material key)
    {
        GameObject group = new GameObject("ART_Friezes");
        group.transform.SetParent(parent, false);
        Band(group.transform, wave, new Vector3(0f, 5.72f, -8.17f), Vector3.right, 16.4f, 0.42f, "ART_FriezeNorth");
        Band(group.transform, wave, new Vector3(0f, 5.72f, 8.17f), Vector3.left, 16.4f, 0.42f, "ART_FriezeSouth");
        Band(group.transform, wave, new Vector3(-8.17f, 5.72f, 0f), Vector3.back, 16.4f, 0.42f, "ART_FriezeWest");
        Band(group.transform, wave, new Vector3(8.17f, 5.72f, 0f), Vector3.forward, 16.4f, 0.42f, "ART_FriezeEast");
        Band(group.transform, key, new Vector3(0f, 11.72f, -9.97f), Vector3.right, 19.9f, 0.46f, "ART_UpperKeyNorth");
        Band(group.transform, key, new Vector3(0f, 11.72f, 9.97f), Vector3.left, 19.9f, 0.46f, "ART_UpperKeySouth");
        Band(group.transform, key, new Vector3(-9.97f, 11.72f, 0f), Vector3.back, 19.9f, 0.46f, "ART_UpperKeyWest");
        Band(group.transform, key, new Vector3(9.97f, 11.72f, 0f), Vector3.forward, 19.9f, 0.46f, "ART_UpperKeyEast");
    }

    static void Band(Transform parent, Material material, Vector3 center, Vector3 along, float length, float height, string name)
    {
        GameObject go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(parent, false);
        Vector3 half = along * length * 0.5f;
        Vector3 up = Vector3.up * height * 0.5f;
        float repeat = length / (height * 8f);
        Mesh mesh = new Mesh { name = name };
        mesh.vertices = new[] { center - half - up, center + half - up, center + half + up, center - half + up };
        mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(repeat, 0f), new Vector2(repeat, 1f), new Vector2(0f, 1f) };
        mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        string path = ArtData + "/" + name + ".asset";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mesh, path);
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        go.GetComponent<MeshRenderer>().sharedMaterial = material;
    }
}
