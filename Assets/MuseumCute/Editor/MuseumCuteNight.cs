using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The fourth time of day: a night with amber lamps inside and moonlight outside.
/// Every look value lives in Tune(), so changing the mood only means editing that function and running
/// "Museum > Cute > 6 Retune Night + Bake".
/// </summary>
public static class MuseumCuteNight
{
    const string Folder = "Assets/MuseumCute/";
    const string NightSkyPath = Folder + "Textures/T_NightSky.png";

    /// <summary>All the numbers for the night look. Baked data is left alone.</summary>
    public static void Tune(MuseumCuteTimeOfDay.Preset night, MuseumCuteTimeOfDay.Preset noon)
    {
        // Moon: replaces the sun, low and pale so the amber lamps stay the main light
        night.sunEuler = new Vector3(58f, 200f, 0f);
        night.sunColor = new Color(0.55f, 0.66f, 1f);
        night.sunIntensity = 0.35f;
        night.shaftAlpha = 0.5f;
        night.shaftTint = new Color(0.55f, 0.66f, 1f);

        // Skylights and dome only let in a little blue moonlight
        night.skylightScale = 0.22f;
        night.skylightColor = new Color(0.5f, 0.6f, 1f);

        // Amber lamps
        night.lampWarmth = 0.9f;
        night.lampScale = 0.95f;        // chandeliers, balcony lamps, wall sconces
        night.daylightLampScale = 0.22f; // the lamps that fake daylight under the skylights
        night.artSpotScale = 0.75f;     // paintings and statues stay readable
        night.heroSpotScale = 0.55f;    // the big statue in the rotunda
        night.vitrineScale = 1.6f;      // little lamps inside the glass cases
        night.flicker = 0.12f;          // wall sconces only; 0 turns the candle effect off

        // Air and colour: dim, never fully black
        night.ambientTint = new Color(0.22f, 0.18f, 0.24f);
        night.hazeColor = new Color(0.22f, 0.15f, 0.2f);
        night.hazeDensity = 0.006f;
        night.colorFilter = noon.colorFilter * new Color(0.94f, 1f, 0.86f);   // pulls the pink walls toward honey
        night.postExposure = noon.postExposure + 0.05f;
        night.backdrop = new Color(0.03f, 0.04f, 0.12f, 1f);

        // Sky and glowing objects
        night.skyTint = new Color(1.4f, 1.4f, 1.5f);
        night.glowTint = new Color(1.25f, 0.62f, 0.3f);  // lamp bulbs turn amber
        night.starTint = new Color(5f, 5f, 5f);          // hanging stars light up
        night.paneTint = new Color(0.16f, 0.2f, 0.4f);   // stained glass is no longer backlit by the sun
        night.waterTint = new Color(0.6f, 0.8f, 1.6f);   // moonlit fountain water
        night.nightExtras = true;
        Material firefly = AssetDatabase.LoadAssetAtPath<Material>(Folder + "Materials/M_VFX_Firefly.mat");
        if (firefly != null) firefly.SetColor("_BaseColor", new Color(2f, 2f, 2f, 1f));
    }

    /// <summary>Called by MuseumCuteTimeBake.Setup after the three day presets exist.</summary>
    public static void Setup(MuseumCuteTimeOfDay t)
    {
        CollectLamps(t);
        CollectEmissive(t);

        t.ambientSkyBase = RenderSettings.ambientSkyColor;
        t.ambientEquatorBase = RenderSettings.ambientEquatorColor;
        t.ambientGroundBase = RenderSettings.ambientGroundColor;
        if (t.skyMaterial != null) t.daySky = t.skyMaterial.GetTexture("_BaseMap");
        GameObject cam = GameObject.Find("PLAYER_Camera");
        t.playerCamera = cam != null ? cam.GetComponent<Camera>() : null;
        t.cameraBackdropBase = t.playerCamera != null ? t.playerCamera.backgroundColor : Color.black;
        t.probeBackdropBase = new Color(0.9f, 0.8f, 0.9f);

        t.nightRoot = NightExtras();
        t.nightRoot.SetActive(false);

        MuseumCuteTimeOfDay.Preset night = new MuseumCuteTimeOfDay.Preset { name = "Night", skyTexture = NightSky() };
        Tune(night, t.presets[t.Index("Noon")]);
        t.presets.Add(night);
        MuseumCuteBuilder.Log("night lamps=" + t.lamps.Count + " emissive=" + t.emissive.Count);
    }

    static void CollectLamps(MuseumCuteTimeOfDay t)
    {
        t.lamps.Clear();
        Random.State saved = Random.state; Random.InitState(11);
        foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude))
        {
            MuseumCuteTimeOfDay.LampKind kind;
            float y = l.transform.position.y;
            if (l.name == "LIGHT_ArtSpot") kind = MuseumCuteTimeOfDay.LampKind.Art;
            else if (l.name == "LIGHT_Spot") kind = MuseumCuteTimeOfDay.LampKind.Hero;
            else if (l.name != "LIGHT_Point") continue;
            else if (Mathf.Approximately(l.range, 12f) && Mathf.Abs(y - 6.6f) < 0.05f) kind = MuseumCuteTimeOfDay.LampKind.Daylight;
            else if (Mathf.Approximately(l.range, 1.4f)) kind = MuseumCuteTimeOfDay.LampKind.Vitrine;
            else if (l.range <= 7f || Mathf.Approximately(l.range, 13.5f)) kind = MuseumCuteTimeOfDay.LampKind.Sconce;   // Anomanimal: candles and the fireplace (range 13.5) flicker
            else kind = MuseumCuteTimeOfDay.LampKind.Warm;
            t.lamps.Add(new MuseumCuteTimeOfDay.Lamp { light = l, kind = kind, color = l.color, intensity = l.intensity, seed = Random.Range(0f, 100f) });
        }
        Random.state = saved;
    }

    static void CollectEmissive(MuseumCuteTimeOfDay t)
    {
        t.emissive.Clear();
        Add(t, "M_Glow", MuseumCuteTimeOfDay.GlowKind.Lamp);
        Add(t, "M_StarGlow", MuseumCuteTimeOfDay.GlowKind.Star);
        foreach (string pane in new[] { "M_PaneRose", "M_PaneViolet", "M_PaneBlue", "M_PaneGold" }) Add(t, pane, MuseumCuteTimeOfDay.GlowKind.Pane);
        Add(t, "M_Water", MuseumCuteTimeOfDay.GlowKind.Water);
    }

    static void Add(MuseumCuteTimeOfDay t, string name, MuseumCuteTimeOfDay.GlowKind kind)
    {
        Material m = AssetDatabase.LoadAssetAtPath<Material>(Folder + "Materials/" + name + ".mat");
        if (m != null) t.emissive.Add(new MuseumCuteTimeOfDay.Emissive { material = m, kind = kind, color = m.GetColor("_EmissionColor") });
        else MuseumCuteBuilder.Log("night missingMaterial=" + name);
    }

    // ------------------------------------------------------------------ things that only exist at night
    static GameObject NightExtras()
    {
        GameObject root = new GameObject("MUSEUM_Night");
        Fireflies(root.transform);
        FountainMoon(root.transform);
        return root;
    }

    static void FountainMoon(Transform root)
    {
        GameObject go = new GameObject("LIGHT_NightFountain");
        go.transform.SetParent(root, false);
        go.transform.SetPositionAndRotation(new Vector3(-42.2f, 7.4f, 0f), Quaternion.LookRotation(Vector3.down, Vector3.forward));
        Light l = go.AddComponent<Light>();
        l.type = LightType.Spot; l.spotAngle = 40f; l.innerSpotAngle = 18f;
        l.range = 10f; l.intensity = 14f; l.color = new Color(0.62f, 0.74f, 1f);
        l.shadows = LightShadows.None;
        l.lightmapBakeType = LightmapBakeType.Realtime;
    }

    static void Fireflies(Transform root)
    {
        GameObject go = new GameObject("VFX_Fireflies");
        go.transform.SetParent(root, false);
        go.transform.position = new Vector3(-32.5f, 1.6f, 0f);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ParticleSystem.MainModule main = ps.main;
        main.loop = true; main.prewarm = true; main.playOnAwake = true;
        main.duration = 8f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(4f, 8f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.1f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.82f, 0.25f), new Color(0.75f, 1f, 0.3f));
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 150;
        ParticleSystem.EmissionModule emission = ps.emission; emission.rateOverTime = 15f;
        ParticleSystem.ShapeModule shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(25f, 2.8f, 12f);
        ParticleSystem.NoiseModule noise = ps.noise;
        noise.enabled = true; noise.strength = 0.5f; noise.frequency = 0.35f; noise.scrollSpeed = 0.2f; noise.damping = true;
        ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient pulse = new Gradient();
        pulse.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0.2f, 0.4f), new GradientAlphaKey(1f, 0.65f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(pulse);
        ParticleSystemRenderer r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = FireflyMaterial();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
    }

    static Material FireflyMaterial()
    {
        string path = Folder + "Materials/M_VFX_Firefly.mat";
        Material dust = AssetDatabase.LoadAssetAtPath<Material>(Folder + "Materials/M_VFX_DustMote.mat");
        AssetDatabase.DeleteAsset(path);
        Material m = new Material(dust);
        m.SetColor("_BaseColor", new Color(2f, 2f, 2f, 1f));
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    // ------------------------------------------------------------------ painted night sky
    static Texture2D NightSky()
    {
        const int Size = 1024;
        Texture2D image = new Texture2D(Size, Size, TextureFormat.RGB24, false);
        Color deep = new Color32(8, 12, 38, 255), plum = new Color32(34, 22, 66, 255);
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
                image.SetPixel(x, y, Color.Lerp(deep, plum, Mathf.PerlinNoise(x * 0.006f + 3f, y * 0.006f + 7f)));
        Random.State saved = Random.state; Random.InitState(42);
        for (int i = 0; i < 260; i++) Star(image, Random.Range(4, Size - 4), Random.Range(4, Size - 4), Random.value < 0.15f ? 3 : 1, Random.Range(0.5f, 1f));
        Random.state = saved;
        image.Apply();
        File.WriteAllBytes(NightSkyPath, image.EncodeToPNG());
        Object.DestroyImmediate(image);
        AssetDatabase.ImportAsset(NightSkyPath);
        return AssetDatabase.LoadAssetAtPath<Texture2D>(NightSkyPath);
    }

    static void Star(Texture2D image, int cx, int cy, int radius, float brightness)
    {
        Color warm = new Color(1f, 0.93f, 0.76f);
        for (int y = -radius; y <= radius; y++)
            for (int x = -radius; x <= radius; x++)
            {
                float fade = Mathf.Clamp01(1f - new Vector2(x, y).magnitude / (radius + 0.5f)) * brightness;
                image.SetPixel(cx + x, cy + y, Color.Lerp(image.GetPixel(cx + x, cy + y), warm, fade));
            }
    }
}
