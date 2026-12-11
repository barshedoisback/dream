using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Time of day for the cute museum: Morning / Noon / Sunset / Night. Each preset carries its own sun, sky tint, haze, grading
/// and its own baked lighting (lightmaps, light probes, reflection cubemaps) produced by "Museum > Cute > 4 Bake Time of Day".
/// Press T in play mode to cycle. SetPreset(int) is public so a later "museum gets darker" idea can drive it.
/// </summary>
public class MuseumCuteTimeOfDay : MonoBehaviour
{
    [Serializable]
    public class Preset
    {
        public string name;
        [Header("Sun")] public Vector3 sunEuler; public Color sunColor = Color.white; public float sunIntensity = 1.5f;
        [Header("Look")] public Color skyTint = Color.white; public Color colorFilter = Color.white; public float postExposure;
        public Color hazeColor = Color.white; public float hazeDensity = 0.0075f; public float shaftAlpha = 1f;
        [Header("Baked daylight (skylights + dome)")] public float skylightScale = 1f; public Color skylightColor = Color.white;
        [Header("Lamps")] public float lampScale = 1f, daylightLampScale = 1f, artSpotScale = 1f, heroSpotScale = 1f, vitrineScale = 1f;
        [Range(0f, 1f)] public float lampWarmth; public float flicker;
        [Header("Air and glow")] public Color ambientTint = Color.white; public Color shaftTint = Color.white;
        public Color glowTint = Color.white, starTint = Color.white, paneTint = Color.white, waterTint = Color.white;
        [Tooltip("Alpha 0 keeps the normal background.")] public Color backdrop = Color.clear;
        public Texture2D skyTexture; public bool nightExtras;
        [Header("Baked data (filled by the editor)")]
        public Texture2D[] lightmapColor; public Texture2D[] lightmapDir;
        public float[] probeSH;
        public string[] reflectionNames; public Texture[] reflectionTextures;
    }

    public enum LampKind { Warm, Sconce, Daylight, Art, Hero, Vitrine }
    public enum GlowKind { Lamp, Star, Pane, Water }
    [Serializable] public class Lamp { public Light light; public LampKind kind; public Color color; public float intensity; public float seed; }
    [Serializable] public class Emissive { public Material material; public GlowKind kind; public Color color; }

    static readonly Color Amber = new Color(1f, 0.74f, 0.38f);

    public List<Preset> presets = new List<Preset>();
    public List<Lamp> lamps = new List<Lamp>();
    public List<Emissive> emissive = new List<Emissive>();
    public GameObject nightRoot;
    public Texture daySky;
    public Camera playerCamera;
    public Color ambientSkyBase, ambientEquatorBase, ambientGroundBase, cameraBackdropBase, probeBackdropBase;
    public int defaultPreset = 1;
    public bool keyCycle = true;   // the anomaly game turns this off and drives the time itself
    public Light sun;
    public Volume volume;
    public Transform atmosphere;
    public Material skyMaterial;
    public Material shaftMaterial;
    public Vector3 shaftPivot = new Vector3(0f, 21f, 0f);
    public float skylightBase = 1.6f, domeSkyBase = 2.2f;

    public int Current { get; private set; } = -1;

    public int Index(string presetName) { return presets.FindIndex(p => p.name == presetName); }

    void Start() { SetPreset(defaultPreset); }

    void Update()
    {
        Keyboard k = Keyboard.current;
        if (keyCycle && k != null && k.tKey.wasPressedThisFrame && presets.Count > 0) SetPreset((Current + 1) % presets.Count);
        Flicker();
    }

    /// <summary>Candle-like wobble on the wall sconces. Only brightness changes, so it costs almost nothing.</summary>
    void Flicker()
    {
        if (Current < 0 || presets[Current].flicker <= 0f) return;
        Preset p = presets[Current];
        float time = Time.time;
        foreach (Lamp lamp in lamps)
        {
            if (lamp.kind != LampKind.Sconce || lamp.light == null) continue;
            float wobble = (Mathf.PerlinNoise(time * 3.1f + lamp.seed, lamp.seed) - 0.5f) * 2f;
            lamp.light.intensity = lamp.intensity * p.lampScale * (1f + p.flicker * wobble);
        }
    }

    void OnDisable()
    {
        // material assets are shared: put noon back so the editor is not left tinted after play mode
        if (Application.isPlaying && presets.Count > 0) ApplyLook(defaultPreset);
    }

    public void SetPreset(int i)
    {
        if (i < 0 || i >= presets.Count) return;
        ApplyLook(i);
        ApplyBaked(i);
        Current = i;
    }

    /// <summary>Everything that is not baked: sun, sky tint, haze, grading, shafts, and the intensity of baked-only daylight lights.</summary>
    public void ApplyLook(int i)
    {
        Preset p = presets[i];
        if (sun != null) { sun.transform.rotation = Quaternion.Euler(p.sunEuler); sun.color = p.sunColor; sun.intensity = p.sunIntensity; }
        if (skyMaterial != null)
        {
            skyMaterial.SetColor("_BaseColor", p.skyTint);
            if (daySky != null) skyMaterial.SetTexture("_BaseMap", p.skyTexture != null ? p.skyTexture : daySky);
        }
        if (shaftMaterial != null) shaftMaterial.SetColor("_BaseColor", new Color(p.shaftTint.r, p.shaftTint.g, p.shaftTint.b, p.shaftAlpha));
        if (atmosphere != null)
        {
            int noon = Index("Noon");
            Vector3 d0 = Quaternion.Euler(noon >= 0 ? presets[noon].sunEuler : p.sunEuler) * Vector3.forward;
            Vector3 d1 = Quaternion.Euler(p.sunEuler) * Vector3.forward;
            Quaternion r = Quaternion.FromToRotation(d0, d1);
            atmosphere.SetPositionAndRotation(shaftPivot - r * shaftPivot, r);
            atmosphere.gameObject.SetActive(p.shaftAlpha > 0.001f);
        }
        RenderSettings.fogColor = p.hazeColor;
        RenderSettings.fogDensity = p.hazeDensity;
        if (ambientSkyBase.a > 0f)
        {
            RenderSettings.ambientSkyColor = ambientSkyBase * p.ambientTint;
            RenderSettings.ambientEquatorColor = ambientEquatorBase * p.ambientTint;
            RenderSettings.ambientGroundColor = ambientGroundBase * p.ambientTint;
        }
        ApplyLamps(p);
        ApplyGlow(p);
        if (nightRoot != null) nightRoot.SetActive(p.nightExtras);
        Color camBack = p.backdrop.a > 0f ? p.backdrop : cameraBackdropBase;
        if (playerCamera != null) playerCamera.backgroundColor = camBack;
        Color probeBack = p.backdrop.a > 0f ? p.backdrop : probeBackdropBase;
        foreach (ReflectionProbe rp in FindObjectsByType<ReflectionProbe>(FindObjectsInactive.Exclude)) rp.backgroundColor = probeBack;
        if (volume != null)
        {
            VolumeProfile profile = Application.isPlaying ? volume.profile : volume.sharedProfile;
            if (profile != null && profile.TryGet(out ColorAdjustments c)) { c.colorFilter.Override(p.colorFilter); c.postExposure.Override(p.postExposure); }
        }
        foreach (Light l in FindObjectsByType<Light>(FindObjectsInactive.Include))
        {
            if (l.name == "LIGHT_Skylight") { l.intensity = skylightBase * p.skylightScale; l.color = p.skylightColor; }
            else if (l.name == "LIGHT_RotundaSky") { l.intensity = domeSkyBase * p.skylightScale; l.color = p.skylightColor; }
        }
    }

    void ApplyLamps(Preset p)
    {
        foreach (Lamp lamp in lamps)
        {
            if (lamp.light == null) continue;
            float scale = lamp.kind == LampKind.Daylight ? p.daylightLampScale : lamp.kind == LampKind.Art ? p.artSpotScale
                : lamp.kind == LampKind.Hero ? p.heroSpotScale : lamp.kind == LampKind.Vitrine ? p.vitrineScale : p.lampScale;
            lamp.light.intensity = lamp.intensity * scale;
            // art lights keep some white so the paintings still show their colours
            lamp.light.color = Color.Lerp(lamp.color, Amber, lamp.kind == LampKind.Art || lamp.kind == LampKind.Hero ? p.lampWarmth * 0.6f : p.lampWarmth);
        }
    }

    void ApplyGlow(Preset p)
    {
        foreach (Emissive e in emissive)
        {
            if (e.material == null) continue;
            Color tint = e.kind == GlowKind.Lamp ? p.glowTint : e.kind == GlowKind.Star ? p.starTint : e.kind == GlowKind.Pane ? p.paneTint : p.waterTint;
            e.material.SetColor("_EmissionColor", e.color * tint);
        }
    }

    /// <summary>Swap baked lightmaps, probe lighting and reflection cubemaps to the preset's bake.</summary>
    public void ApplyBaked(int i)
    {
        Preset p = presets[i];
        if (p.lightmapColor != null && p.lightmapColor.Length > 0)
        {
            LightmapData[] maps = new LightmapData[p.lightmapColor.Length];
            for (int k = 0; k < maps.Length; k++)
                maps[k] = new LightmapData { lightmapColor = p.lightmapColor[k], lightmapDir = p.lightmapDir != null && k < p.lightmapDir.Length ? p.lightmapDir[k] : null };
            LightmapSettings.lightmaps = maps;
        }
        LightProbes lp = LightmapSettings.lightProbes;
        if (p.probeSH != null && lp != null)
        {
            SphericalHarmonicsL2[] sh = lp.bakedProbes;
            if (sh != null && sh.Length * 27 == p.probeSH.Length)
            {
                for (int n = 0; n < sh.Length; n++)
                    for (int c = 0; c < 3; c++)
                        for (int k = 0; k < 9; k++) sh[n][c, k] = p.probeSH[n * 27 + c * 9 + k];
                lp.bakedProbes = sh;
            }
        }
        if (p.reflectionNames != null && p.reflectionTextures != null)
        {
            Dictionary<string, Texture> map = new Dictionary<string, Texture>();
            for (int k = 0; k < p.reflectionNames.Length && k < p.reflectionTextures.Length; k++) map[p.reflectionNames[k]] = p.reflectionTextures[k];
            foreach (ReflectionProbe rp in FindObjectsByType<ReflectionProbe>(FindObjectsInactive.Exclude))
                if (map.TryGetValue(rp.name, out Texture t) && t != null) { rp.mode = ReflectionProbeMode.Custom; rp.customBakedTexture = t; }
        }
    }
}
