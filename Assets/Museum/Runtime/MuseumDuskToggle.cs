using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

/// <summary>Press N to switch between the golden and dusk museum lighting.</summary>
public class MuseumDuskToggle : MonoBehaviour
{
    [SerializeField] Light sun;
    [SerializeField] Light[] practicalLights = new Light[0];
    [SerializeField] Renderer domeGlass;
    [SerializeField] Volume dayVolume;
    [SerializeField] Volume duskVolume;

    Color dayAmbient;
    float daySun;
    float[] dayPractical;
    Color dayDome;
    Material domeMaterial;
    bool dusk;

    public void Configure(Light sunLight, Light[] lights, Renderer dome, Volume day, Volume night)
    {
        sun = sunLight;
        practicalLights = lights;
        domeGlass = dome;
        dayVolume = day;
        duskVolume = night;
    }

    void Start()
    {
        dayAmbient = RenderSettings.ambientLight;
        daySun = sun != null ? sun.intensity : 0f;
        dayPractical = new float[practicalLights.Length];
        for (int i = 0; i < practicalLights.Length; i++) dayPractical[i] = practicalLights[i].intensity;
        if (domeGlass != null)
        {
            domeMaterial = domeGlass.material;
            dayDome = domeMaterial.GetColor("_EmissionColor");
        }
    }

    void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null || !keyboard.nKey.wasPressedThisFrame) return;
        dusk = !dusk;
        if (sun != null) { sun.intensity = dusk ? daySun * 0.18f : daySun; }
        RenderSettings.ambientLight = dusk ? new Color(0.12f, 0.10f, 0.22f) : dayAmbient;
        for (int i = 0; i < practicalLights.Length; i++) practicalLights[i].intensity = dayPractical[i] * (dusk ? 0.68f : 1f);
        if (domeMaterial != null) domeMaterial.SetColor("_EmissionColor", dusk ? dayDome * 0.25f : dayDome);
        if (dayVolume != null) dayVolume.weight = dusk ? 0f : 1f;
        if (duskVolume != null) duskVolume.weight = dusk ? 1f : 0f;
    }
}
