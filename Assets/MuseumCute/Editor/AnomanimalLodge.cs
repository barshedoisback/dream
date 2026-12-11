using UnityEngine;

/// <summary>
/// Anomanimal (2026-11-19): the hunting lodge is never in daylight. The four presets keep their names, because the game asks for them
/// by name, but now run from the last red light of dusk (top floors) down to a deep, candle-only night (bottom floors).
/// MuseumCuteTimeBake.Setup calls Retheme after the original presets exist, so the bakes use these values.
/// </summary>
public static class AnomanimalLodge
{
    public static void Retheme(MuseumCuteTimeOfDay t)
    {
        MuseumCuteTimeOfDay.Preset noon = t.presets[t.Index("Noon")];
        MuseumCuteTimeOfDay.Preset night = t.presets[t.Index("Night")];
        Color filter = noon.colorFilter; float exposure = noon.postExposure;

        // floors 10-8: the last red light of dusk through the windows
        Set(t, "Morning", p =>
        {
            p.sunEuler = new Vector3(7f, 285f, 0f); p.sunColor = new Color(1f, 0.42f, 0.2f); p.sunIntensity = 0.9f;
            p.skyTint = new Color(0.95f, 0.55f, 0.45f); p.shaftAlpha = 0.45f; p.shaftTint = new Color(1f, 0.5f, 0.3f);
            p.skylightScale = 0.22f; p.skylightColor = new Color(1f, 0.55f, 0.35f);
            p.lampScale = 1.2f; p.daylightLampScale = 0.12f; p.artSpotScale = 1.15f; p.heroSpotScale = 1.1f; p.vitrineScale = 1.3f;
            p.lampWarmth = 0.5f; p.flicker = 0.12f;
            p.ambientTint = new Color(0.74f, 0.7f, 0.67f); p.hazeColor = new Color(0.26f, 0.24f, 0.22f); p.hazeDensity = 0.006f;
            p.colorFilter = filter * new Color(0.98f, 0.97f, 0.97f); p.postExposure = exposure + 0.25f;
            p.backdrop = new Color(0.16f, 0.07f, 0.05f, 1f);
        });
        // floors 7-5: blue twilight, the lamps take over
        Set(t, "Noon", p =>
        {
            p.sunEuler = new Vector3(3f, 270f, 0f); p.sunColor = new Color(0.55f, 0.5f, 0.78f); p.sunIntensity = 0.35f;
            p.skyTint = new Color(0.5f, 0.5f, 0.72f); p.shaftAlpha = 0.12f; p.shaftTint = new Color(0.6f, 0.6f, 0.9f);
            p.skylightScale = 0.14f; p.skylightColor = new Color(0.55f, 0.6f, 0.95f);
            p.lampScale = 1.15f; p.daylightLampScale = 0.08f; p.artSpotScale = 1.05f; p.heroSpotScale = 1f; p.vitrineScale = 1.3f;
            p.lampWarmth = 0.58f; p.flicker = 0.14f;
            p.ambientTint = new Color(0.66f, 0.65f, 0.66f); p.hazeColor = new Color(0.22f, 0.19f, 0.2f); p.hazeDensity = 0.007f;
            p.colorFilter = filter * new Color(0.96f, 0.97f, 1f); p.postExposure = exposure + 0.18f;
            p.backdrop = new Color(0.06f, 0.06f, 0.12f, 1f);
        });
        // floors 4-3: night, moonlight in the skylights
        Set(t, "Sunset", p =>
        {
            p.sunEuler = new Vector3(55f, 200f, 0f); p.sunColor = new Color(0.55f, 0.66f, 1f); p.sunIntensity = 0.28f;
            p.skyTint = new Color(1.2f, 1.2f, 1.35f); p.skyTexture = night.skyTexture; p.shaftAlpha = 0.35f; p.shaftTint = new Color(0.55f, 0.66f, 1f);
            p.skylightScale = 0.12f; p.skylightColor = new Color(0.5f, 0.6f, 1f);
            p.lampScale = 1.05f; p.daylightLampScale = 0.04f; p.artSpotScale = 0.95f; p.heroSpotScale = 0.85f; p.vitrineScale = 1.2f;
            p.lampWarmth = 0.66f; p.flicker = 0.18f;
            p.ambientTint = new Color(0.52f, 0.51f, 0.54f); p.hazeColor = new Color(0.16f, 0.14f, 0.15f); p.hazeDensity = 0.008f;
            p.colorFilter = filter * new Color(0.95f, 0.96f, 1f); p.postExposure = exposure + 0.1f;
            p.backdrop = new Color(0.03f, 0.035f, 0.08f, 1f);
            p.glowTint = new Color(1.2f, 0.62f, 0.3f); p.paneTint = new Color(0.18f, 0.2f, 0.36f);
        });
        // floors 2-1: deep night, almost only candles
        Set(t, "Night", p =>
        {
            p.sunIntensity = 0.12f; p.shaftAlpha = 0.15f;
            p.skylightScale = 0.05f;
            p.lampScale = 0.95f; p.daylightLampScale = 0f; p.artSpotScale = 0.8f; p.heroSpotScale = 0.7f; p.vitrineScale = 1.1f;
            p.lampWarmth = 0.75f; p.flicker = 0.26f;
            p.ambientTint = new Color(0.36f, 0.35f, 0.38f); p.hazeColor = new Color(0.12f, 0.09f, 0.09f); p.hazeDensity = 0.009f;
            p.colorFilter = filter * new Color(0.94f, 0.95f, 1f); p.postExposure = exposure;
            p.backdrop = new Color(0.015f, 0.015f, 0.03f, 1f);
            p.starTint = Color.white; p.nightExtras = false;
        });
        Atmosphere();
        MuseumCuteBuilder.Log("anomanimal lodge presets=" + t.presets.Count);
    }

    /// <summary>Slow dust drifting through the candlelight, and embers rising from the fireplace (Unity x 10.55, z 27.95).</summary>
    static void Atmosphere()
    {
        Material dust = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/MuseumCute/Materials/M_VFX_DustMote.mat");
        if (dust == null) { MuseumCuteBuilder.Log("anomanimal noDustMaterial"); return; }
        GameObject root = new GameObject("MUSEUM_HallAtmosphere");
        Particles(root.transform, "VFX_HallDust", new Vector3(0f, 4.2f, 26.95f), new Vector3(20f, 7f, 30f), dust, new Color(1f, 0.85f, 0.65f, 0.35f), 0.02f, 0.05f, 10f, 18f, 260, 0f, 0.05f);
        Material ember = new Material(dust); ember.name = "M_VFX_Ember";
        UnityEditor.AssetDatabase.DeleteAsset("Assets/MuseumCute/Materials/M_VFX_Ember.mat");
        UnityEditor.AssetDatabase.CreateAsset(ember, "Assets/MuseumCute/Materials/M_VFX_Ember.mat");
        ember.SetColor("_BaseColor", new Color(3f, 1.2f, 0.35f, 1f));
        Particles(root.transform, "VFX_FireEmbers", new Vector3(10.4f, 0.55f, 27.95f), new Vector3(0.4f, 0.1f, 1.4f), ember, Color.white, 0.015f, 0.035f, 1.2f, 2.4f, 40, 0.5f, 0.35f);
    }

    static void Particles(Transform parent, string name, Vector3 pos, Vector3 box, Material m, Color colour, float sizeMin, float sizeMax, float lifeMin, float lifeMax, int max, float rise, float noise)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false); go.transform.position = pos;
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ParticleSystem.MainModule main = ps.main;
        main.loop = true; main.prewarm = true; main.playOnAwake = true; main.duration = 10f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
        main.startSpeed = 0f; main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
        main.startColor = colour; main.simulationSpace = ParticleSystemSimulationSpace.World; main.maxParticles = max;
        main.gravityModifier = -rise * 0.1f;
        ParticleSystem.EmissionModule emission = ps.emission; emission.rateOverTime = max / ((lifeMin + lifeMax) * 0.5f);
        ParticleSystem.ShapeModule shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = box;
        ParticleSystem.VelocityOverLifetimeModule vel = ps.velocityOverLifetime; vel.enabled = rise > 0f;
        if (rise > 0f) { vel.space = ParticleSystemSimulationSpace.World; vel.x = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f); vel.y = new ParticleSystem.MinMaxCurve(rise * 0.6f, rise * 1.4f); vel.z = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f); }
        ParticleSystem.NoiseModule n = ps.noise; n.enabled = true; n.strength = noise; n.frequency = 0.4f; n.scrollSpeed = 0.15f; n.damping = true;
        ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime; col.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(g);
        ParticleSystemRenderer r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = m; r.renderMode = ParticleSystemRenderMode.Billboard;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
    }

    static void Set(MuseumCuteTimeOfDay t, string name, System.Action<MuseumCuteTimeOfDay.Preset> change)
    {
        int i = t.Index(name);
        if (i >= 0) change(t.presets[i]);
        else MuseumCuteBuilder.Log("anomanimal missingPreset=" + name);
    }
}
