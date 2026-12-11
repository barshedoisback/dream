using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>Atmosphere for the cute museum: colour grading, sun shafts under the dome, dust motes. Called by MuseumCuteBuilder.</summary>
public static class MuseumCuteLook
{
    const string Folder = "Assets/MuseumCute/";

    // ---- Grading: purple-pink shadows, honey highlights (a soft "painted" look) ----
    const float WhiteBalanceTemp = -6f;   // Anomanimal fine-tune: cooler, colder dread
    const float WhiteBalanceTint = 0f;    // Anomanimal: no magenta
    static readonly Color SplitShadows = new Color(0.42f, 0.45f, 0.48f);   // Anomanimal: cold grey shadows
    static readonly Color SplitHighlights = new Color(0.56f, 0.53f, 0.49f);
    const float SplitBalance = -15f;

    // ---- Sun shafts ----
    const int ShaftCount = 8;
    const float ShaftAlphaMin = 0.025f, ShaftAlphaMax = 0.05f;
    const float DomeY = 21f;           // where shafts start (inside the glass dome)
    const float DomeRadius = 10.5f;    // stay inside the glass
    // ---- Dust ----
    const int DustRate = 140;

    public static void Grade(VolumeProfile profile)
    {
        WhiteBalance wb = profile.Add<WhiteBalance>(true);
        wb.temperature.Override(WhiteBalanceTemp); wb.tint.Override(WhiteBalanceTint);
        SplitToning split = profile.Add<SplitToning>(true);
        split.shadows.Override(SplitShadows); split.highlights.Override(SplitHighlights); split.balance.Override(SplitBalance);
        LiftGammaGain lgg = profile.Add<LiftGammaGain>(true);
        lgg.lift.Override(new Vector4(0.98f, 1f, 1.02f, 0f));
        lgg.gamma.Override(new Vector4(1f, 1f, 1f, -0.02f));
        lgg.gain.Override(new Vector4(1.02f, 1f, 0.97f, 0.02f));
    }

    /// <summary>HDR grading mode keeps highlight colour through the grade.</summary>
    public static void Pipeline(UniversalRenderPipelineAsset asset)
    {
        SerializedObject so = new SerializedObject(asset);
        SerializedProperty grading = so.FindProperty("m_ColorGradingMode");
        if (grading != null) grading.intValue = 1;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    public static void Effects(Vector3 sunDirection)
    {
        Transform root = new GameObject("MUSEUM_Atmosphere").transform;
        Shafts(root, sunDirection);
        Dust(root, sunDirection);
    }

    static void Shafts(Transform root, Vector3 d)
    {
        Material material = ParticleMaterial("M_VFX_SunShaft", "T_Shaft");
        Random.State saved = Random.state; Random.InitState(23);
        List<Vector3> v = new List<Vector3>(); List<Vector2> uv = new List<Vector2>(); List<Color> c = new List<Color>(); List<int> t = new List<int>();
        float length = (DomeY - 0.2f) / -d.y;
        for (int i = 0; i < ShaftCount; i++)
        {
            Vector2 p = Random.insideUnitCircle * DomeRadius;
            Vector3 top = new Vector3(p.x, DomeY, p.y);
            Vector3 bottom = top + d * length;
            float width = Random.Range(2.6f, 5.2f);
            float alpha = Random.Range(ShaftAlphaMin, ShaftAlphaMax);
            Color tint = Color.Lerp(new Color(1f, 0.93f, 0.8f), new Color(1f, 0.86f, 0.9f), Random.value);
            tint.a = alpha;
            float spin = Random.Range(0f, 60f);
            for (int k = 0; k < 3; k++)
            {
                // three planes at 60 deg around the ray so the shaft reads from every angle
                Vector3 side = Quaternion.AngleAxis(spin + k * 60f, d) * Vector3.Cross(d, Vector3.up).normalized * (width * 0.5f);
                int b = v.Count;
                v.Add(bottom - side); v.Add(bottom + side); v.Add(top + side); v.Add(top - side);
                uv.Add(new Vector2(0f, 0f)); uv.Add(new Vector2(1f, 0f)); uv.Add(new Vector2(1f, 1f)); uv.Add(new Vector2(0f, 1f));
                for (int q = 0; q < 4; q++) c.Add(tint);
                t.Add(b); t.Add(b + 1); t.Add(b + 2); t.Add(b); t.Add(b + 2); t.Add(b + 3);
            }
        }
        Random.state = saved;
        Mesh mesh = new Mesh { name = "MESH_SunShafts" };
        mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetColors(c); mesh.SetTriangles(t, 0); mesh.RecalculateBounds();
        string path = Folder + "Materials/MESH_SunShafts.asset";
        AssetDatabase.DeleteAsset(path); AssetDatabase.CreateAsset(mesh, path);
        GameObject go = new GameObject("VFX_SunShafts");
        go.transform.SetParent(root, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = material; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
        r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
    }

    static void Dust(Transform root, Vector3 d)
    {
        Material material = ParticleMaterial("M_VFX_DustMote", "T_Dust");
        GameObject go = new GameObject("VFX_DustMotes");
        go.transform.SetParent(root, false);
        // a box that follows the sunbeam from the dome to the floor
        float length = DomeY / -d.y;
        go.transform.position = new Vector3(0f, DomeY, 0f) + d * (length * 0.5f);
        go.transform.rotation = Quaternion.LookRotation(d, Vector3.up);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ParticleSystem.MainModule main = ps.main;
        main.loop = true; main.prewarm = true; main.playOnAwake = true;
        main.duration = 10f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(9f, 16f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.075f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.95f, 0.82f, 0.9f), new Color(1f, 0.84f, 0.92f, 0.55f));
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 2500;
        ParticleSystem.EmissionModule emission = ps.emission; emission.rateOverTime = DustRate;
        ParticleSystem.ShapeModule shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(2f * DomeRadius, 2f * DomeRadius, length);
        ParticleSystem.NoiseModule noise = ps.noise;
        noise.enabled = true; noise.strength = 0.12f; noise.frequency = 0.18f; noise.scrollSpeed = 0.06f; noise.damping = true;
        ParticleSystem.VelocityOverLifetimeModule velocity = ps.velocityOverLifetime;
        velocity.enabled = true; velocity.space = ParticleSystemSimulationSpace.World;
        velocity.x = new ParticleSystem.MinMaxCurve(-0.03f, 0.03f);
        velocity.y = new ParticleSystem.MinMaxCurve(-0.025f, 0.02f);
        velocity.z = new ParticleSystem.MinMaxCurve(-0.03f, 0.03f);
        ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient fade = new Gradient();
        fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                     new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(fade);
        ParticleSystemRenderer r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = material; r.renderMode = ParticleSystemRenderMode.Billboard;
        r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
    }

    static Material ParticleMaterial(string name, string texture)
    {
        string path = Folder + "Materials/" + name + ".mat";
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
        else m.shader = shader;
        m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "Textures/" + texture + ".png"));
        m.SetColor("_BaseColor", Color.white);
        // additive transparent
        m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 2f);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.One);
        m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); m.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
        m.SetFloat("_ZWrite", 0f); m.SetFloat("_Cull", 0f);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        m.renderQueue = (int)RenderQueue.Transparent; m.SetOverrideTag("RenderType", "Transparent");
        EditorUtility.SetDirty(m);
        return m;
    }
}
