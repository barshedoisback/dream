using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Surface detail for the cute museum: tileable normal maps on every material family.
/// Untextured materials use _BumpMap directly (UVs are 2 m box projections). Materials whose base map already spans a
/// whole floor or carpet use the Lit detail-normal slot with its own tiling, so the grain stays the right size.
/// </summary>
public static class MuseumCuteDetail
{
    const string Tex = "Assets/MuseumCute/Textures/";

    struct Bump { public string tex; public float scale; public Bump(string t, float s) { tex = t; scale = s; } }
    struct Detail { public string tex; public float scale; public Vector2 tiling; public Detail(string t, float s, Vector2 tl) { tex = t; scale = s; tiling = tl; } }

    static readonly Dictionary<string, Bump> Bumps = new Dictionary<string, Bump>
    {
        // statues share Marble/Cream: keep these gentle (0.35 made the porcelain look lumpy)
        { "M_Marble", new Bump("T_N_Marble", 0.12f) }, { "M_Cream", new Bump("T_N_Marble", 0.08f) },
        // round 2: Poly Haven scans (CC0) with their own normal maps
        { "M_Wood", new Bump("T_N_PH_DarkWood", 1f) }, { "M_WoodDark", new Bump("T_N_PH_DarkWood", 1f) },
        { "M_Beam", new Bump("T_N_PH_DarkWood", 1f) }, { "M_Plank", new Bump("T_N_PH_DarkWood", 1f) }, { "M_Rail", new Bump("T_N_PH_DarkWood", 1f) },
        { "M_Stone", new Bump("T_N_PH_Stone", 1f) }, { "M_StoneDark", new Bump("T_N_PH_Stone", 1f) },
        { "M_HR_Floor", new Bump("T_N_PH_FloorPlanks", 1f) }, { "M_HR_Wall", new Bump("T_N_PH_PlankWall", 1f) },
        { "M_PH_ArmChair_01", new Bump("T_N_PH_ArmChair_01", 1f) }, { "M_PH_GothicCabinet_01", new Bump("T_N_PH_GothicCabinet_01", 1f) },
        { "M_PH_ClassicConsole_01", new Bump("T_N_PH_ClassicConsole_01", 1f) }, { "M_PH_WoodenChair_01", new Bump("T_N_PH_WoodenChair_01", 1f) },
        { "M_PH_WoodenTable_03", new Bump("T_N_PH_WoodenTable_03", 1f) },
        { "M_Velvet", new Bump("T_N_Fabric", 0.6f) }, { "M_Rose", new Bump("T_N_Fabric", 0.6f) }, { "M_Plum", new Bump("T_N_Fabric", 0.5f) }, { "M_Rope", new Bump("T_N_Fabric", 0.5f) },
        { "M_Gold", new Bump("T_N_Hammered", 0.35f) }, { "M_Brass", new Bump("T_N_Hammered", 0.4f) }, { "M_Silver", new Bump("T_N_Hammered", 0.3f) },
        { "M_Wall_Pink", new Bump("T_N_Plaster", 0.45f) }, { "M_Terracotta", new Bump("T_N_Plaster", 0.6f) },
        { "M_Wall_Peach", new Bump("T_N_Wallpaper_Peach", 0.7f) }, { "M_Wall_Mint", new Bump("T_N_Wallpaper_Mint", 0.7f) },
        { "M_Wall_Sky", new Bump("T_N_Wallpaper_Sky", 0.7f) }, { "M_Wall_PinkPaper", new Bump("T_N_Wallpaper_Pink", 0.7f) },
        { "M_Wall_Lilac", new Bump("T_N_Wallpaper_Lilac", 0.7f) },
    };

    static readonly Dictionary<string, Detail> Details = new Dictionary<string, Detail>
    {
        { "M_FloorRound", new Detail("T_N_Marble", 0.45f, new Vector2(20f, 20f)) },   // base map spans the 40 m rotunda
        { "M_FloorTile", new Detail("T_N_Marble", 0.4f, new Vector2(4f, 4f)) },       // base UV = metres / 8
        { "M_Carpet", new Detail("T_N_Fabric", 0.8f, new Vector2(1.7f, 2f)) },
        { "M_Doormat", new Detail("T_N_Fabric", 1f, new Vector2(2f, 1f)) },
        { "M_BannerRed", new Detail("T_N_Fabric", 0.6f, new Vector2(1.2f, 2.4f)) },
        { "M_BannerPurple", new Detail("T_N_Fabric", 0.6f, new Vector2(1.2f, 2.4f)) },
    };

    public static bool IsNormalMap(string path) { return System.IO.Path.GetFileName(path).StartsWith("T_N_"); }
    public static bool IsTiling(string path) { string f = System.IO.Path.GetFileName(path); return f.StartsWith("T_N_") || f.StartsWith("T_PH_") || f.StartsWith("T_Wallpaper_") || f == "T_Sky.png"; }   // gallery skylight UVs run past 0..1

    public static void Apply(Dictionary<string, Material> map)
    {
        int bumps = 0, details = 0;
        foreach (KeyValuePair<string, Material> kv in map)
        {
            Material m = kv.Value;
            // materials are reused between builds: clear old detail first so removed entries really go away
            m.SetTexture("_BumpMap", null); m.DisableKeyword("_NORMALMAP");
            m.SetTexture("_DetailNormalMap", null); m.DisableKeyword("_DETAIL_MULX2");
            if (Bumps.TryGetValue(kv.Key, out Bump b))
            {
                Texture2D t = Load(b.tex); if (t == null) continue;
                m.SetTexture("_BumpMap", t); m.SetFloat("_BumpScale", b.scale); m.EnableKeyword("_NORMALMAP");
                bumps++;
            }
            if (Details.TryGetValue(kv.Key, out Detail d))
            {
                Texture2D t = Load(d.tex); if (t == null) continue;
                m.SetTexture("_DetailNormalMap", t); m.SetFloat("_DetailNormalMapScale", d.scale);
                m.SetFloat("_DetailAlbedoMapScale", 0f);
                m.SetTextureScale("_DetailAlbedoMap", d.tiling);
                m.EnableKeyword("_DETAIL_MULX2");
                details++;
            }
            EditorUtility.SetDirty(m);
        }
        MuseumCuteBuilder.Log("normalMaps=" + bumps + " detailNormals=" + details);
    }

    static Texture2D Load(string name)
    {
        Texture2D t = AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + name + ".png");
        if (t == null) MuseumCuteBuilder.Log("missingNormal=" + name);
        return t;
    }
}
