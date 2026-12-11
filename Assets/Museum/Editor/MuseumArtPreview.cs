using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Lays out imported art assets in a temporary row so their real shape can be judged.</summary>
public static class MuseumArtPreview
{
    const string Folder = "Assets/Museum/Imported";

    [MenuItem("Museum/Art Preview")]
    public static void Preview()
    {
        GameObject old = GameObject.Find("MUSEUM_ArtPreview");
        if (old != null) Object.DestroyImmediate(old);
        GameObject root = new GameObject("MUSEUM_ArtPreview");
        Material stone = AssetDatabase.LoadAssetAtPath<Material>("Assets/M_Marble_Ivory.mat");
        StringBuilder log = new StringBuilder();
        float x = 0f;
        foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { Folder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            GameObject item = (GameObject)PrefabUtility.InstantiatePrefab(asset, root.transform);
            Renderer[] renderers = item.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) { Object.DestroyImmediate(item); continue; }
            Bounds bounds = renderers[0].bounds;
            foreach (Renderer renderer in renderers) { bounds.Encapsulate(renderer.bounds); renderer.sharedMaterial = stone; }
            log.AppendLine(Path.GetFileNameWithoutExtension(path) + " size=" + bounds.size + " renderers=" + renderers.Length + " rot=" + item.transform.eulerAngles);
            float scale = 2.4f / Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
            item.transform.localScale *= scale;
            bounds = renderers[0].bounds;
            foreach (Renderer renderer in renderers) bounds.Encapsulate(renderer.bounds);
            item.transform.position += new Vector3(x - bounds.center.x, -bounds.min.y, 30f - bounds.center.z);
            x += 3f;
        }
        File.WriteAllText("Logs/MuseumArtPreview.log", log.ToString());
        Debug.Log(log.ToString());
        Selection.activeGameObject = root;
        SceneView view = SceneView.lastActiveSceneView;
        if (view != null) view.FrameSelected();
    }
}
