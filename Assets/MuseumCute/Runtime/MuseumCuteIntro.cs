using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Arrival: a gilded cage elevator sinks slowly down its shaft past four hidden museum floors (aquarium, heroes,
/// forest, treasure store), lands in the lobby, and its doors slide open onto the museum. You can look around while
/// it moves; walking starts when the doors are open. Hold Space to fast-forward. The glimpse floors are switched off
/// after arrival so they cost nothing during play.
/// </summary>
public class MuseumCuteIntro : MonoBehaviour
{
    public bool playOnStart = true;
    public float startHeight = 52f;
    public float descentSeconds = 36f;
    public float settleSeconds = 1.2f;
    public float doorSeconds = 2.2f;
    public float doorTravel = 0.7f;
    public float lookSensitivity = 0.09f;
    public float fastForward = 6f;
    public Light cabinLight;

    readonly List<Transform> moving = new List<Transform>();
    readonly List<Vector3> movingBase = new List<Vector3>();
    readonly List<GameObject> hideAfter = new List<GameObject>();
    Transform doorL, doorR, needle, player, pivot;
    Vector3 doorLBase, doorRBase, cabinLightBase, playerBase;
    Quaternion needleBase;
    MuseumPlayerController walker;
    CharacterController body;
    float timer, pitch, height;
    int phase;   // 0 descend, 1 settle, 2 doors, 3 done
    bool collected;

    public bool Done => phase == 3;

    void Collect()
    {
        if (collected) return;
        collected = true;
        GameObject root = GameObject.Find("MUSEUM_Cute");
        if (root != null)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name;
                if (n.StartsWith("Arch_Intro_Cabin") || n.StartsWith("Deco_Intro_Cabin") || n.StartsWith("Deco_Intro_Dial") || n.StartsWith("Deco_Intro_Door"))
                {
                    moving.Add(t); movingBase.Add(t.position);
                    if (n == "Deco_Intro_DoorL") doorL = t;
                    else if (n == "Deco_Intro_DoorR") doorR = t;
                    else if (n == "Deco_Intro_DialNeedle") needle = t;
                }
                else if (n.StartsWith("Deco_Intro_") || n.StartsWith("Glass_Intro")) hideAfter.Add(t.gameObject);
            }
        }
        foreach (Light l in GetComponentsInChildren<Light>(true)) if (l != cabinLight) hideAfter.Add(l.gameObject);
        if (doorL != null) doorLBase = doorL.position;
        if (doorR != null) doorRBase = doorR.position;
        if (needle != null) needleBase = needle.rotation;
        if (cabinLight != null) cabinLightBase = cabinLight.transform.position;
        GameObject p = GameObject.Find("PLAYER_FirstPerson");
        if (p != null)
        {
            player = p.transform; playerBase = player.position;
            walker = p.GetComponent<MuseumPlayerController>();
            body = p.GetComponent<CharacterController>();
            Camera cam = p.GetComponentInChildren<Camera>();
            if (cam != null) pivot = cam.transform;
        }
    }

    void Start()
    {
        Collect();
        if (!playOnStart || player == null) { SetHeight(0f); SetDoors(1f); Finish(); return; }
        if (walker != null) walker.enabled = false;
        if (body != null) body.enabled = false;
        Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
        SetHeight(startHeight); SetDoors(0f);
    }

    void Update()
    {
        if (phase == 3) return;
        Look();
        Keyboard k = Keyboard.current;
        bool fast = k != null && k.spaceKey.isPressed;
        timer += Time.deltaTime * (fast ? fastForward : 1f);
        if (phase == 0)
        {
            float p = Mathf.Clamp01(timer / descentSeconds);
            SetHeight(startHeight * (1f - p * p * (3f - 2f * p)));
            if (p >= 1f) { phase = 1; timer = 0f; }
        }
        else if (phase == 1)
        {
            if (timer >= settleSeconds) { phase = 2; timer = 0f; }
        }
        else if (phase == 2)
        {
            float p = Mathf.Clamp01(timer / doorSeconds);
            SetDoors(p * p * (3f - 2f * p));
            pitch = Mathf.Lerp(pitch, 0f, Time.deltaTime * 3f);   // level the view so walking starts without a snap
            if (pivot != null) pivot.localEulerAngles = new Vector3(pitch, 0f, 0f);
            if (p >= 1f) Finish();
        }
    }

    void Look()
    {
        Keyboard k = Keyboard.current; Mouse m = Mouse.current;
        if (k != null && k.escapeKey.wasPressedThisFrame) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
        if (m != null && m.leftButton.wasPressedThisFrame) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
        if (m == null || player == null || Cursor.lockState != CursorLockMode.Locked) return;
        Vector2 d = m.delta.ReadValue() * lookSensitivity;
        player.Rotate(0f, d.x, 0f);
        pitch = Mathf.Clamp(pitch - d.y, -82f, 82f);
        if (pivot != null) pivot.localEulerAngles = new Vector3(pitch, 0f, 0f);
    }

    /// <summary>Cabin floor height above the lobby (0 = landed). Also used by the capture tool in edit mode.</summary>
    public void SetHeight(float h)
    {
        Collect();
        height = h;
        Vector3 up = Vector3.up * h;
        for (int i = 0; i < moving.Count; i++) if (moving[i] != null) moving[i].position = movingBase[i] + up;
        if (cabinLight != null) cabinLight.transform.position = cabinLightBase + up;
        if (player != null) player.position = playerBase + up;
        if (needle != null) needle.rotation = Quaternion.AngleAxis(Mathf.Lerp(-70f, 70f, 1f - h / Mathf.Max(1f, startHeight)), Vector3.forward) * needleBase;
    }

    /// <summary>0 = closed, 1 = open.</summary>
    public void SetDoors(float t)
    {
        Collect();
        Vector3 up = Vector3.up * height;
        if (doorL != null) doorL.position = doorLBase + up + Vector3.right * doorTravel * t;
        if (doorR != null) doorR.position = doorRBase + up + Vector3.left * doorTravel * t;
    }

    void Finish()
    {
        phase = 3;
        SetHeight(0f); SetDoors(1f);
        if (body != null) body.enabled = true;
        if (walker != null) walker.enabled = true;
        foreach (GameObject g in hideAfter) if (g != null) g.SetActive(false);
    }
}
