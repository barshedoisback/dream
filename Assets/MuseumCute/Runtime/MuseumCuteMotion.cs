using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Gentle ambient life for the cute museum: chandeliers and lanterns sway, planets spin, balloons and the whale float,
/// armillary spheres turn. Pure decoration, no gameplay. Objects are found by name under MUSEUM_Cute.
/// Rotations are applied around world axes (pre-multiplied) because FBX objects keep an axis-conversion rotation.
/// </summary>
public class MuseumCuteMotion : MonoBehaviour
{
    [SerializeField] float swayDegrees = 0.8f;
    [SerializeField] float swayPeriod = 7f;
    [SerializeField] float spinSpeed = 6f;
    
    enum Kind { Sway, Spin, Float, Turn, Flutter, Swim }

    struct Item { public Transform t; public Kind kind; public Vector3 pos; public Quaternion rot; public float phase; public float scale; }

    readonly List<Item> items = new List<Item>();

    void Start()
    {
        GameObject root = GameObject.Find("MUSEUM_Cute");
        if (root == null) { enabled = false; return; }
        Random.State saved = Random.state; Random.InitState(5);
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            string n = t.name;
            Kind kind;
            float scale = 1f;
            if (n.StartsWith("Deco_Chandelier_")) kind = Kind.Sway;
            else if (n.StartsWith("Deco_Lantern_")) { kind = Kind.Sway; scale = 1.6f; }
            else if (n.StartsWith("Deco_HangStar_") || n.StartsWith("Deco_HangCloud_")) { kind = Kind.Sway; scale = 2.2f; }
            else if (n.StartsWith("Deco_FlyButterfly_")) kind = Kind.Flutter;
            else if (n.StartsWith("Deco_Intro_Fish_")) { kind = Kind.Swim; scale = Random.Range(0.7f, 1.3f); }
            else if (n.StartsWith("Deco_Planet_") && !n.Contains("Wire")) kind = Kind.Spin;
            // wires are separate static meshes, so hung things only turn gently (no bobbing away from the wire)
            else if (n.StartsWith("Deco_Balloon") && !n.Contains("Wire")) kind = Kind.Float;
            else if (n == "Deco_Whale") { kind = Kind.Float; scale = 0.5f; }
            else if (n.Contains("Armillary") && n.StartsWith("Deco_")) kind = Kind.Turn;
            else continue;
            items.Add(new Item { t = t, kind = kind, pos = t.localPosition, rot = t.localRotation, phase = Random.Range(0f, 100f), scale = scale });
        }
        Random.state = saved;
    }

    void Update()
    {
        float time = Time.time;
        float w = Mathf.PI * 2f / swayPeriod;
        for (int i = 0; i < items.Count; i++)
        {
            Item it = items[i];
            if (it.t == null) continue;
            float p = time + it.phase;
            switch (it.kind)
            {
                case Kind.Sway:
                    // pendulum around the ceiling hook (object origin)
                    float a = swayDegrees * it.scale;
                    it.t.localRotation = Quaternion.Euler(Mathf.Sin(p * w) * a, 0f, Mathf.Sin(p * w * 0.73f + 1.3f) * a * 0.7f) * it.rot;
                    break;
                case Kind.Spin:
                    it.t.localRotation = Quaternion.Euler(0f, p * spinSpeed, 0f) * it.rot;
                    break;
                case Kind.Float:
                    it.t.localRotation = Quaternion.Euler(0f, Mathf.Sin(p * 0.37f) * 4f * it.scale, Mathf.Sin(p * 0.45f) * 1.5f * it.scale) * it.rot;
                    break;
                case Kind.Flutter:
                    // small looping flight around the spawn point with a quick wing-beat bob
                    Vector3 loop = new Vector3(Mathf.Sin(p * 0.7f) * 0.45f, Mathf.Sin(p * 9f) * 0.035f + Mathf.Sin(p * 0.9f) * 0.25f, Mathf.Cos(p * 0.55f) * 0.45f);
                    it.t.localPosition = it.pos + loop;
                    it.t.localRotation = Quaternion.Euler(Mathf.Sin(p * 9f) * 12f, p * 40f, 0f) * it.rot;
                    break;
                case Kind.Swim:
                    // back and forth along the tank; heads point -X at rest, so turn 180 when swimming +X
                    float sp = 0.35f * it.scale, v = Mathf.Cos(p * sp);
                    it.t.localPosition = it.pos + new Vector3(Mathf.Sin(p * sp) * 2.4f, Mathf.Sin(p * 1.3f) * 0.12f, Mathf.Sin(p * 0.21f) * 0.4f);
                    it.t.localRotation = Quaternion.Euler(0f, 90f + 90f * Mathf.Clamp(v * 4f, -1f, 1f), Mathf.Sin(p * 2.5f) * 6f) * it.rot;
                    break;
                case Kind.Turn:
                    it.t.localRotation = Quaternion.Euler(0f, p * spinSpeed * 0.6f, 0f) * it.rot;
                    break;
            }
        }
    }
}
