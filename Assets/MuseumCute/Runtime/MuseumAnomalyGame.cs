using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Random = UnityEngine.Random;

/// <summary>
/// The anomaly game. Ten floors, top to bottom. On each floor the elevator opens onto the lobby, the rotunda and one gallery.
/// Look for what is wrong, hold E on it to put it right, return to the elevator and press the left or right button.
/// Touching the wrong thing, or pressing the wrong button, sends you back to the top.
/// Creates itself when Museum_Cute starts, so the museum and its light bakes do not need rebuilding.
/// Menus and the HUD live in MuseumGameUI.
/// </summary>
public class MuseumAnomalyGame : MonoBehaviour
{
    // ---- Rules ----
    const int Floors = 10, MinAnomalies = 5, MaxAnomalies = 8;
    const bool FirstFloorIsNormal = false;   // true = the first floor is always clean
    // ---- Feel ----
    const float HoldSeconds = 1f, ReachMetres = 4.5f, ButtonReach = 2.6f;
    const float RideHeight = 9f, RideSeconds = 6f, DoorSeconds = 1.4f, FadeSeconds = 0.4f;
    const int NoMirrorLayer = 30;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Spawn()
    {
        if (SceneManager.GetActiveScene().name != "Museum_Cute") return;
        MuseumCuteIntro found = FindFirstObjectByType<MuseumCuteIntro>(FindObjectsInactive.Include);
        if (found == null) return;
        if (!found.gameObject.activeSelf)
        {
            // switched off in the hierarchy means "skip the long descent", but the elevator is still needed
            found.playOnStart = false;
            found.gameObject.SetActive(true);
        }
        new GameObject("MUSEUM_AnomalyGame").AddComponent<MuseumAnomalyGame>();
    }

    enum State { Waiting, Exploring, Busy }

    class Anomaly
    {
        public string id;
        public Action<Live> apply;
        public Anomaly(string id, Action<Live> apply) { this.id = id; this.apply = apply; }
    }

    /// <summary>The anomaly currently on this floor: what fixes it and how to undo it.</summary>
    class Live
    {
        public readonly HashSet<string> fixers = new HashSet<string>();
        public readonly List<Action> undo = new List<Action>();
        public Action tick;
        public Renderer entity;
        public bool fixedByPlayer;
        public void Undo() { for (int i = undo.Count - 1; i >= 0; i--) undo[i](); undo.Clear(); tick = null; }
    }

    MuseumCuteIntro intro;
    MuseumCuteTimeOfDay tod;
    MuseumCuteReflection mirror;
    MuseumPlayerController walker;
    CharacterController body;
    Transform player;
    Camera cam;
    Volume volume;
    AudioSource audioOut;
    AudioClip clipDing, clipClick, clipFix, clipRumble, clipShriek, clipHum, clipStab, clipHeart;

    readonly Dictionary<string, Renderer> byName = new Dictionary<string, Renderer>();
    readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
    readonly List<Renderer> touchables = new List<Renderer>();
    readonly List<Renderer> statues = new List<Renderer>();
    readonly List<GameObject> shaft = new List<GameObject>();
    readonly Dictionary<string, GameObject> curtains = new Dictionary<string, GameObject>();
    readonly List<GameObject> temporary = new List<GameObject>();
    readonly RaycastHit[] hits = new RaycastHit[16];

    List<Anomaly> pool;
    List<Anomaly> run;
    Live live;
    State state = State.Waiting;
    int floorIndex, streak;
    string openGallery = "";
    Renderer buttonNo, buttonYes, aimed;
    float hold, fade, shake;
    string banner = "";
    MuseumGameUI ui;
    bool wantLocked;
    int attempts = 1;
    float playStart;

    // ------------------------------------------------------------------ setup
    IEnumerator Start()
    {
        intro = FindFirstObjectByType<MuseumCuteIntro>();
        tod = FindFirstObjectByType<MuseumCuteTimeOfDay>();
        mirror = FindFirstObjectByType<MuseumCuteReflection>();
        volume = FindFirstObjectByType<Volume>();
        GameObject p = GameObject.Find("PLAYER_FirstPerson");
        player = p.transform;
        walker = p.GetComponent<MuseumPlayerController>();
        body = p.GetComponent<CharacterController>();
        cam = p.GetComponentInChildren<Camera>();
        if (tod != null) tod.keyCycle = false;
        if (mirror != null) mirror.reflectLayers &= ~(1 << NoMirrorLayer);

        Index();
        BuildSounds();
        BuildPanel();
        pool = BuildPool();
        NewRun();
        SetupFloor();

        ui = MuseumGameUI.Create(cam, walker, intro);
        ui.Changed = Refresh;
        ui.RestartRequested = () => { if (state == State.Exploring) StartCoroutine(ManualRestart()); };
        bool test = false;
#if UNITY_EDITOR
        test = System.IO.File.Exists(TestFlag);
#endif
        // main menu: the elevator waits while the camera drifts around the rotunda
        fade = 1f;
        intro.enabled = false;
        ui.OpenMain();
        yield return null;   // let the time of day pick its default first
        ApplyTime();
        yield return Fade(1f, 0f, 0.9f);
        float shown = 0f; bool shot = false;
        while (!ui.StartPressed)
        {
            shown += Time.unscaledDeltaTime;
            if (test && !shot && shown > 2.5f) { shot = true; ScreenCapture.CaptureScreenshot("Renders/Game/ui_menu.png"); }
            if (test && shown > 3.5f) break;
            yield return null;
        }
        yield return Fade(0f, 1f, 0.6f);
        ui.CloseMain();
        intro.enabled = true;
        yield return null;   // the intro places the cabin and the player
        Refresh();
        ui.CanPause = true;
#if UNITY_EDITOR
        if (test) StartCoroutine(SelfTest());
#endif
        yield return Fade(1f, 0f, 0.6f);
        while (!intro.Done) yield return null;
        Debug.Log("MUSEUM_GAME_READY pool=" + pool.Count);
        state = State.Exploring;
        playStart = Time.time;
        ui.ShowHint("Katı dolaş, tuhaf bir şey ara.\nBulursan E tuşunu basılı tutup düzelt.\nSonra asansöre dön, doğru düğmeye bas.", 16f);
    }

    void Index()
    {
        GameObject root = GameObject.Find("MUSEUM_Cute");
        string[] touch = { "Deco_Painting_", "Deco_Hall_", "Deco_Head_", "Prop_Case_", "Deco_Case_", "Prop_Hall_", "Deco_Banner_", "Deco_Sconce_", "Deco_Chandelier" };
        string[] living = { "Deco_Hall_Stag", "Deco_Hall_Bear", "Deco_Hall_BlackBear", "Deco_Hall_Wolf", "Deco_Hall_Boar", "Deco_Hall_Fox", "Deco_Hall_Elk", "Deco_Hall_Moose", "Deco_Hall_Goat", "Deco_Hall_Bighorn", "Deco_Head_" };
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
        {
            byName[r.name] = r;
            foreach (Material m in r.sharedMaterials) if (m != null) materials[m.name] = m;
            if (r.name == "Deco_Intro_Shaft" || r.name == "Deco_Intro_ShaftLamps") shaft.Add(r.gameObject);
            foreach (string k in touch) if (r.name.StartsWith(k)) { touchables.Add(r); break; }
            foreach (string k in living) if (r.name.StartsWith(k)) { statues.Add(r); break; }
        }
    }

    Material Mat(params string[] names)
    {
        foreach (string n in names) if (materials.TryGetValue(n, out Material m)) return m;
        foreach (Material m in materials.Values) return m;
        return null;
    }

    void BuildPanel()
    {
        // brass plate on the elevator's left wall, parented to the cabin so it rides along
        Transform cabin = byName["Deco_Intro_CabinTrim"].transform;
        Material gold = Mat("M_Gold"), wood = Mat("M_WoodDark", "M_Wood");
        Quaternion facing = Quaternion.LookRotation(Vector3.right);   // +z of these parts points into the wall
        Vector3 centre = new Vector3(1.38f, 1.35f, 44.1f);
        if (byName.TryGetValue("Deco_Intro_CabinBtnNo", out buttonNo) && byName.TryGetValue("Deco_Intro_CabinBtnYes", out buttonYes))
        {
            // the panel and its two buttons are part of the museum model; only the lettering is made here
            Label(cabin, centre + Vector3.forward * 0.26f + Vector3.left * 0.078f + Vector3.up * 0.2f, "ANOMALİ\nYOK", facing, "Panel_ButtonNo");
            Label(cabin, centre + Vector3.forward * -0.26f + Vector3.left * 0.078f + Vector3.up * 0.2f, "ANOMALİ\nVAR", facing, "Panel_ButtonYes");
            return;
        }
        GameObject plate = Part(PrimitiveType.Cube, "Panel_Plate", cabin, centre, facing, new Vector3(1.05f, 0.62f, 0.05f), wood);
        Part(PrimitiveType.Cube, "Panel_Trim", cabin, centre + Vector3.right * 0.012f, facing, new Vector3(1.12f, 0.69f, 0.04f), gold);
        buttonNo = Button(cabin, centre + Vector3.forward * 0.26f, new Color(0.15f, 0.9f, 0.35f), "ANOMALİ\nYOK", facing, "Panel_ButtonNo");
        buttonYes = Button(cabin, centre + Vector3.forward * -0.26f, new Color(1f, 0.12f, 0.1f), "ANOMALİ\nVAR", facing, "Panel_ButtonYes");
        plate.name = "Panel_Plate";
    }

    Renderer Button(Transform cabin, Vector3 pos, Color c, string label, Quaternion facing, string name)
    {
        Material m = new Material(Mat("M_Gold"));
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Metallic", 0f);
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", c * 1.6f);
        Quaternion lying = facing * Quaternion.Euler(90f, 0f, 0f);
        GameObject b = Part(PrimitiveType.Cylinder, name, cabin, pos + Vector3.left * 0.05f + Vector3.down * 0.07f, lying, new Vector3(0.2f, 0.035f, 0.2f), m);
        GameObject t = new GameObject(name + "_Label");
        t.transform.SetPositionAndRotation(pos + Vector3.left * 0.03f + Vector3.up * 0.2f, facing);
        t.transform.SetParent(cabin, true);
        TextMesh text = t.AddComponent<TextMesh>();
        text.text = label; text.anchor = TextAnchor.MiddleCenter; text.alignment = TextAlignment.Center;
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 64; text.characterSize = 0.012f; text.color = new Color(1f, 0.92f, 0.72f);
        t.GetComponent<MeshRenderer>().sharedMaterial = text.font.material;
        return b.GetComponent<Renderer>();
    }

    static void Label(Transform cabin, Vector3 pos, string label, Quaternion facing, string name)
    {
        GameObject t = new GameObject(name + "_Label");
        t.transform.SetPositionAndRotation(pos, facing);
        t.transform.SetParent(cabin, true);
        TextMesh text = t.AddComponent<TextMesh>();
        Font font = Resources.Load<Font>("MuseumUI/Baloo2_Bold");
        if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.text = label; text.anchor = TextAnchor.MiddleCenter; text.alignment = TextAlignment.Center;
        text.font = font; text.fontSize = 72; text.characterSize = 0.0085f; text.lineSpacing = 0.8f; text.color = new Color(1f, 0.93f, 0.78f);
        t.GetComponent<MeshRenderer>().sharedMaterial = font.material;
    }

    /// <summary>The pressed button dips into its bezel and comes back.</summary>
    IEnumerator Tap(Renderer b)
    {
        Transform t = b.transform;
        Vector3 home = t.position;
        for (float k = 0f; k < 1f; k += Time.deltaTime / 0.2f) { t.position = home + Vector3.right * 0.022f * Mathf.Sin(k * Mathf.PI); yield return null; }
        t.position = home;
    }

    static GameObject Part(PrimitiveType type, string name, Transform parent, Vector3 pos, Quaternion rot, Vector3 size, Material m)
    {
        GameObject g = GameObject.CreatePrimitive(type);
        g.name = name;
        Destroy(g.GetComponent<Collider>());
        g.transform.SetPositionAndRotation(pos, rot);
        g.transform.localScale = size;
        g.transform.SetParent(parent, true);
        g.GetComponent<Renderer>().sharedMaterial = m;
        return g;
    }

    /// <summary>A pleated velvet curtain that closes a gallery for this floor.</summary>
    GameObject Curtain(string gallery)
    {
        const float Width = 15f, Height = 8.4f; const int Segments = 120;
        List<Vector3> v = new List<Vector3>(); List<Vector2> uv = new List<Vector2>(); List<int> t = new List<int>();
        for (int i = 0; i <= Segments; i++)
        {
            float u = i / (float)Segments, x = (u - 0.5f) * Width, z = Mathf.Sin(u * Mathf.PI * 34f) * 0.14f;
            v.Add(new Vector3(x, 0f, z)); v.Add(new Vector3(x, Height, z * 0.6f));
            uv.Add(new Vector2(u * 8f, 0f)); uv.Add(new Vector2(u * 8f, 4f));
            if (i == Segments) continue;
            int a = i * 2;
            t.Add(a); t.Add(a + 1); t.Add(a + 2); t.Add(a + 2); t.Add(a + 1); t.Add(a + 3);
        }
        Mesh mesh = new Mesh { name = "Curtain" };
        mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0); mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
        GameObject g = new GameObject("Curtain_" + gallery);
        Vector3 d = GalleryDirection(gallery);
        g.transform.SetPositionAndRotation(d * 21f, Quaternion.LookRotation(d));
        g.AddComponent<MeshFilter>().sharedMesh = mesh;
        g.AddComponent<MeshRenderer>().sharedMaterial = byName.TryGetValue("Deco_ThroneDrape", out Renderer drape) ? drape.sharedMaterial : Mat("M_Velvet");
        BoxCollider box = g.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, Height * 0.5f, 0f); box.size = new Vector3(Width, Height, 0.5f);
        return g;
    }

    static Vector3 GalleryDirection(string g)
    {
        return g == "Royal" ? Vector3.back : g == "Nature" ? Vector3.left : g == "Sky" ? Vector3.right : Vector3.forward;
    }

    static string RegionOf(Vector3 c)
    {
        if (new Vector2(c.x, c.z).magnitude < 20f) return "";
        if (Mathf.Abs(c.x) > Mathf.Abs(c.z)) return c.x < 0f ? "Nature" : "Sky";
        return c.z < 0f ? "Royal" : "";
    }

    // ------------------------------------------------------------------ the 15 anomalies
    // Anomanimal (2026-11-19): the hunter's trophy hall. Every anomaly is fixed by holding E on the changed thing (or what it stands on).
    List<Anomaly> BuildPool()
    {
        return new List<Anomaly>
        {
            new Anomaly("Yamuk tablo", l => { Renderer r = PickPainting(); Turn(l, r, WallNormal(r), 13f); Fixed(l, r.name); l.entity = r; }),
            new Anomaly("Arkasını dönmüş kurt", l => { Renderer r = Named("Deco_Hall_Wolf"); Turn(l, r, Vector3.up, 180f); Fixed(l, r.name, "Prop_Hall_WolfBase"); l.entity = r; }),
            new Anomaly("Seni izleyen kara ayı", l => { Renderer r = Named("Deco_Hall_BlackBear"); Stare(l, r, false); Fixed(l, r.name, "Prop_Hall_BlackBearBase"); l.entity = r; }),
            new Anomaly("Bakmayınca dönen geyik", l => { Renderer r = Named("Deco_Hall_Stag"); Stare(l, r, true); Fixed(l, r.name, "Prop_Hall_StagPlinth"); l.entity = r; }),
            new Anomaly("Dev tilki", l => { Renderer r = Named("Deco_Hall_Fox"); Grow(l, r, 1.7f); Fixed(l, r.name, "Prop_Hall_FoxTable"); l.entity = r; }),
            new Anomaly("Bembeyaz ayı", l => { Renderer r = Named("Deco_Hall_Bear"); Tint(l, r, new Color(2.4f, 2.4f, 2.4f)); Fixed(l, r.name, "Prop_Hall_BearBase"); l.entity = r; }),
            new Anomaly("Boş vitrin", l => { EmptyVitrine(l); }),
            new Anomaly("Yer değiştirmiş resim", l => { SwapArt(l); }),
            new Anomaly("Baş aşağı asılmış kafa", l => { Renderer r = Any("Deco_Head_"); Turn(l, r, WallNormal(r), 180f); Fixed(l, r.name); l.entity = r; }),
            new Anomaly("Büyümüş kafa", l => { Renderer r = Any("Deco_Head_"); Grow(l, r, 1.6f); Fixed(l, r.name); l.entity = r; }),
            new Anomaly("Yeri değişmiş bank", l => { Renderer r = Named("Prop_Hall_Bench"); Shift(l, r, Vector3.left * 1.2f); Fixed(l, r.name); l.entity = r; }),
            new Anomaly("Kapanmış arka kapı", l => { Renderer r = Named("Prop_Hall_BackDoor"); Remember(l, r.transform); r.transform.Rotate(Vector3.up, -70f, Space.World); Fixed(l, r.name); l.entity = r; }),
            new Anomaly("Arkası dönük yaban domuzu", l => { Renderer r = Named("Deco_Hall_Boar"); Turn(l, r, Vector3.up, 180f); Fixed(l, r.name, "Prop_Hall_BoarBase"); l.entity = r; }),
            new Anomaly("Rengi değişmiş halı", l => { Renderer r = Named("Deco_Hall_Rug"); Tint(l, r, new Color(0.25f, 0.55f, 0.3f)); Fixed(l, r.name); l.entity = r; }),
            new Anomaly("Kızıl gözler", l => { string[] pick = RedEyePairs[Random.Range(0, RedEyePairs.Length)]; Renderer r = Named(pick[0]); GlowEyes(l, r, new Color(1f, 0.05f, 0.02f)); Fixed(l, pick); l.entity = r; }),
            new Anomaly("Kaybolan sülün", l => { Hide(l, "Deco_Hall_Pheasant"); Fixed(l, "Prop_Hall_PheasantTable"); Need("Prop_Hall_PheasantTable"); l.entity = byName["Prop_Hall_PheasantTable"]; }),
        };
    }

    const float HallCentreZ = 27.95f;   // Unity z of the stag plinth

    Renderer Named(string n) { Need(n); return byName[n]; }

    /// <summary>Horizontal axis pointing out of the wall a thing hangs on.</summary>
    static Vector3 WallNormal(Renderer r) { Vector3 c = r.bounds.center; return Mathf.Abs(c.x) > 9.5f ? Vector3.right : Vector3.forward; }

    Renderer Current;
    void Need(string name) { Current = byName[name]; }
    void Fixed(Live l, params string[] names) { foreach (string n in names) l.fixers.Add(n); }

    Renderer Any(string prefix)
    {
        List<Renderer> list = new List<Renderer>();
        foreach (Renderer r in touchables) if (r.name.StartsWith(prefix) && Reachable(r)) list.Add(r);
        Renderer pick = list[Random.Range(0, list.Count)];
        Current = pick;
        return pick;
    }

    static bool Reachable(Renderer r) { return r.bounds.center.y < 3.6f; }   // ground floor only: the balcony cannot be reached
    Renderer PickPainting() { return Any("Deco_Painting_"); }

    static Vector3 Flat(Renderer r)
    {
        Vector3 s = r.bounds.size;   // a painting is thinnest along its wall normal
        return s.x < s.z ? Vector3.right : Vector3.forward;
    }

    static void Remember(Live l, Transform t)
    {
        Vector3 p = t.position; Quaternion q = t.rotation; Vector3 s = t.localScale;
        l.undo.Add(() => { t.SetPositionAndRotation(p, q); t.localScale = s; });
    }

    static void Turn(Live l, Renderer r, Vector3 axis, float degrees)
    {
        Remember(l, r.transform);
        r.transform.RotateAround(r.bounds.center, axis, degrees);
    }

    static void Shift(Live l, Renderer r, Vector3 by) { Remember(l, r.transform); r.transform.position += by; }

    static void Grow(Live l, Renderer r, float factor)
    {
        Remember(l, r.transform);
        Vector3 foot = r.bounds.center; foot.y = r.bounds.min.y;
        Transform t = r.transform;
        Vector3 offset = t.position - foot;
        t.localScale *= factor;
        t.position = foot + offset * factor;
    }

    void Hide(Live l, string name)
    {
        GameObject g = byName[name].gameObject;
        g.SetActive(false);
        l.undo.Add(() => g.SetActive(true));
        Current = byName[name];
    }

    static void Tint(Live l, Renderer r, Color c)
    {
        Material[] old = r.sharedMaterials;
        Material[] copy = new Material[old.Length];
        for (int i = 0; i < old.Length; i++) { copy[i] = new Material(old[i]); copy[i].SetColor("_BaseColor", c); }
        r.sharedMaterials = copy;
        l.undo.Add(() => r.sharedMaterials = old);
    }

    // Round 2: the glass eyes (material GlassEye) of one of these animals start to glow red.
    static readonly string[][] RedEyePairs = {
        new[] { "Deco_Hall_Wolf", "Prop_Hall_WolfBase" }, new[] { "Deco_Hall_Stag", "Prop_Hall_StagPlinth" },
        new[] { "Deco_Hall_Fox", "Prop_Hall_FoxTable" }, new[] { "Deco_Hall_Boar", "Prop_Hall_BoarBase" } };

    static void GlowEyes(Live l, Renderer r, Color c)
    {
        Material[] old = r.sharedMaterials;
        Material[] copy = (Material[])old.Clone();
        for (int i = 0; i < old.Length; i++)
        {
            if (old[i] == null || !old[i].name.Contains("GlassEye")) continue;
            copy[i] = new Material(old[i]);
            copy[i].SetColor("_BaseColor", c);
            copy[i].EnableKeyword("_EMISSION");
            copy[i].globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            copy[i].SetColor("_EmissionColor", c * 14f);
        }
        r.sharedMaterials = copy;
        l.undo.Add(() => r.sharedMaterials = old);
    }

    static void TintSlot(Live l, Renderer r, string slot, Color c)
    {
        Material[] old = r.sharedMaterials;
        Material[] copy = (Material[])old.Clone();
        for (int i = 0; i < old.Length; i++)
        {
            if (old[i] == null || !old[i].name.StartsWith(slot)) continue;
            copy[i] = new Material(old[i]);
            copy[i].SetColor("_BaseColor", c);
            copy[i].SetColor("_EmissionColor", c * 0.5f);
        }
        r.sharedMaterials = copy;
        l.undo.Add(() => r.sharedMaterials = old);
    }

    void EmptyVitrine(Live l)
    {
        string c = "Case_" + Random.Range(1, 5);
        Hide(l, "Deco_" + c + "_Item");
        Fixed(l, "Prop_" + c);
        Need("Prop_" + c);
        l.entity = byName["Prop_" + c];
    }

    void SwapArt(Live l)
    {
        Renderer a = Any("Deco_Painting_");
        Material art = null;
        foreach (Renderer r in touchables)
        {
            if (!r.name.StartsWith("Deco_Painting_") || r == a) continue;
            foreach (Material m in r.sharedMaterials)
                if (m != null && m.name.StartsWith("M_Art_") && Array.IndexOf(a.sharedMaterials, m) < 0 && (art == null || Random.value < 0.2f)) art = m;
        }
        Material[] old = a.sharedMaterials;
        Material[] copy = (Material[])old.Clone();
        for (int i = 0; i < copy.Length; i++) if (copy[i] != null && copy[i].name.StartsWith("M_Art_") && art != null) copy[i] = art;
        a.sharedMaterials = copy;
        l.undo.Add(() => a.sharedMaterials = old);
        Fixed(l, a.name);
        Current = a;
        l.entity = a;
    }

    void Stare(Live l, Renderer r, bool onlyWhenUnseen)
    {
        Transform t = r.transform;
        Remember(l, t);
        Vector3 centre = r.bounds.center, pos = t.position; Quaternion rot = t.rotation;
        Vector3 rest = Facing(centre);
        float applied = 0f;
        l.tick = () =>
        {
            Vector3 to = player.position - centre; to.y = 0f;
            float want = Vector3.SignedAngle(rest, to, Vector3.up);
            if (onlyWhenUnseen)
            {
                Vector3 vp = cam.WorldToViewportPoint(centre);
                if (vp.z > 0f && vp.x > -0.1f && vp.x < 1.1f && vp.y > -0.1f && vp.y < 1.1f) want = applied;
            }
            applied = onlyWhenUnseen ? want : Mathf.MoveTowardsAngle(applied, want, 120f * Time.deltaTime);
            Quaternion spin = Quaternion.AngleAxis(applied, Vector3.up);
            t.SetPositionAndRotation(centre + spin * (pos - centre), spin * rot);
        };
    }

    /// <summary>Trophies stand facing the middle of the hall; the stag in the middle faces the elevator.</summary>
    static Vector3 Facing(Vector3 c)
    {
        Vector3 d = new Vector3(-c.x, 0f, HallCentreZ - c.z);
        return d.sqrMagnitude < 4f ? Vector3.forward : d.normalized;
    }

    // ------------------------------------------------------------------ run and floors
    void NewRun()
    {
        streak = 0; floorIndex = 0;
        int count = Random.Range(MinAnomalies, MaxAnomalies + 1);
        List<Anomaly> shuffled = new List<Anomaly>(pool);
        Shuffle(shuffled);
        run = new List<Anomaly>(shuffled.GetRange(0, count));
        while (run.Count < Floors) run.Add(null);
        Shuffle(run);
        if (FirstFloorIsNormal && run[0] != null)
        {
            int empty = run.FindIndex(a => a == null);
            run[empty] = run[0]; run[0] = null;
        }
    }

    static void Shuffle<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--) { int j = Random.Range(0, i + 1); (list[i], list[j]) = (list[j], list[i]); }
    }

    void SetupFloor()
    {
        ClearFloor();
        Anomaly a = run[floorIndex];
        string region = "";
        if (a != null)
        {
            Current = null;
            live = new Live();
            a.apply(live);
            if (Current != null) region = RegionOf(Current.bounds.center);
            Debug.Log("MUSEUM_FLOOR " + (Floors - floorIndex) + " anomaly=" + a.id + " region=" + region);
        }
        else Debug.Log("MUSEUM_FLOOR " + (Floors - floorIndex) + " normal");
        if (region == "")
        {
            List<string> options = new List<string> { "Royal", "Nature", "Sky" };
            options.Remove(openGallery);
            region = options[Random.Range(0, options.Count)];
        }
        openGallery = region;
        foreach (KeyValuePair<string, GameObject> c in curtains) c.Value.SetActive(c.Key != openGallery);
        Physics.SyncTransforms();
    }

    void ClearFloor()
    {
        if (live != null) { live.Undo(); live = null; }
        foreach (GameObject g in temporary) if (g != null) Destroy(g);
        temporary.Clear();
    }

    void ApplyTime()
    {
        if (tod == null) return;
        string name = floorIndex < 3 ? "Morning" : floorIndex < 6 ? "Noon" : floorIndex < 8 ? "Sunset" : "Night";
        int i = tod.Index(name);
        if (i >= 0) tod.SetPreset(i);
    }

    // ------------------------------------------------------------------ frame
    void Update()
    {
        if (ui == null) return;
        PushHud();
        if (ui.Blocking)   // a menu is open
        {
            if (walker.enabled || body.enabled) Refresh();
            aimed = null; hold = 0f;
            return;
        }
        Step();
    }

    /// <summary>Tells the HUD what to show this frame.</summary>
    void PushHud()
    {
        ui.SetFade(fade);
        ui.SetBanner(banner);
        bool playing = state != State.Waiting;
        ui.SetFloor(Floors - floorIndex, floorIndex, playing && banner == "");
        string key = "", label = "";
        if (!playing && intro.enabled && !intro.Done && intro.playOnStart) { key = "BOŞLUK"; label = "Hızlı in"; }
        else if (state == State.Exploring && aimed != null)
        {
            key = "E";
            label = aimed == buttonNo ? "Anomali yok" : aimed == buttonYes ? "Anomali var" : "Basılı tut: dokun";
        }
        ui.SetAim(state == State.Exploring, aimed != null, hold / HoldSeconds, key, label);
    }

    void Step()
    {
        if (live != null && live.tick != null && state != State.Busy) live.tick();
        if (shake > 0f && cam != null)
        {
            shake = Mathf.Max(0f, shake - Time.deltaTime);
            cam.transform.localPosition = new Vector3(0f, 1.62f, 0f) + Random.insideUnitSphere * 0.05f * Mathf.Min(1f, shake * 4f);
        }
        if (state != State.Exploring) { aimed = null; hold = 0f; return; }
        Keyboard k = Keyboard.current;
        if (k == null) return;
        Ray ray = new Ray(cam.transform.position, cam.transform.forward);
        if (InCabin() && Aim(ray, buttonNo, ButtonReach)) { aimed = buttonNo; if (k.eKey.wasPressedThisFrame) Press(false); return; }
        if (InCabin() && Aim(ray, buttonYes, ButtonReach)) { aimed = buttonYes; if (k.eKey.wasPressedThisFrame) Press(true); return; }

        Renderer best = null; float bestSize = float.MaxValue;
        foreach (Renderer r in touchables)
        {
            if (!r.gameObject.activeInHierarchy) continue;
            Bounds b = r.bounds; b.Expand(0.15f);
            if (!b.IntersectRay(ray, out float d) || d > ReachMetres || Blocked(ray, d)) continue;
            float size = b.size.sqrMagnitude;
            if (size < bestSize) { bestSize = size; best = r; }
        }
        if (best != aimed) hold = 0f;
        aimed = best;
        if (best == null) return;
        if (k.eKey.isPressed)
        {
            hold += Time.deltaTime;
            if (hold >= HoldSeconds) { hold = 0f; Touch(best); }
        }
        else hold = 0f;
    }

    bool Blocked(Ray ray, float distance)
    {
        int n = Physics.RaycastNonAlloc(ray, hits, distance, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            string name = hits[i].collider.name;
            if (name.StartsWith("Arch_") && !name.StartsWith("Arch_Hero") && !name.StartsWith("Arch_Intro")) return true;
            if (name.StartsWith("Curtain_")) return true;
        }
        return false;
    }

    static bool Aim(Ray ray, Renderer r, float reach)
    {
        Bounds b = r.bounds; b.Expand(0.08f);
        return b.IntersectRay(ray, out float d) && d <= reach;
    }

    bool InCabin()
    {
        Vector3 p = player.position;
        return Mathf.Abs(p.x) < 1.75f && p.z > 42.9f && p.z < 46.05f;
    }

    // ------------------------------------------------------------------ decisions
    void Touch(Renderer r)
    {
        if (live != null && live.fixers.Contains(r.name))
        {
            if (live.fixedByPlayer) return;
            live.fixedByPlayer = true;
            live.Undo();
            Play(clipFix, 0.7f);
            return;
        }
        StartCoroutine(Punish());   // touched the wrong thing: Durum 1 on an anomaly floor, Durum 2 on a normal one
    }

    void Press(bool saidAnomaly)
    {
        Play(clipClick, 0.8f);
        StartCoroutine(Tap(saidAnomaly ? buttonYes : buttonNo));
        bool anomaly = live != null;
        if (anomaly && !saidAnomaly && !live.fixedByPlayer) { StartCoroutine(Jumpscare()); return; }   // Durum 3
        bool right = anomaly ? saidAnomaly && live.fixedByPlayer : !saidAnomaly;
        if (right) StartCoroutine(Advance()); else StartCoroutine(Punish());
    }

    void Lock(bool locked)
    {
        wantLocked = locked;
        Refresh();
    }

    /// <summary>The player walks only when the game allows it, no menu is open and the elevator has arrived.</summary>
    void Refresh()
    {
        bool free = !wantLocked && (ui == null || !ui.Blocking) && intro.Done;
        walker.enabled = free;
        body.enabled = free;
    }

    IEnumerator Advance()
    {
        state = State.Busy;
        Lock(true);
        Play(clipDing, 0.7f);
        streak++;
        yield return Doors(1f, 0f);
        if (streak >= Floors) { yield return Ending(); yield break; }
        floorIndex++;
        yield return Ride();
    }

    IEnumerator Doors(float from, float to)
    {
        for (float t = 0f; t < 1f; t += Time.deltaTime / DoorSeconds) { intro.SetDoors(Mathf.SmoothStep(from, to, t)); yield return null; }
        intro.SetDoors(to);
    }

    IEnumerator Fade(float from, float to, float seconds)
    {
        for (float t = 0f; t < 1f; t += Time.deltaTime / seconds) { fade = Mathf.Lerp(from, to, t); yield return null; }
        fade = to;
    }

    /// <summary>Screen goes dark, the next floor is prepared, and the cabin sinks down the shaft to the lobby.</summary>
    IEnumerator Ride()
    {
        state = State.Busy;
        Lock(true);
        if (fade < 1f) yield return Fade(fade, 1f, FadeSeconds);
        SetupFloor();
        ApplyTime();
        foreach (GameObject g in shaft) g.SetActive(true);
        intro.SetDoors(0f);
        intro.SetHeight(RideHeight);
        yield return null;
        audioOut.clip = clipHum; audioOut.loop = true; audioOut.volume = 0.35f; audioOut.Play();
        yield return Fade(1f, 0f, FadeSeconds);
        for (float t = 0f; t < 1f; t += Time.deltaTime / RideSeconds) { intro.SetHeight(RideHeight * (1f - Mathf.SmoothStep(0f, 1f, t))); yield return null; }
        intro.SetHeight(0f);
        audioOut.Stop(); audioOut.loop = false;
        foreach (GameObject g in shaft) g.SetActive(false);
        Play(clipDing, 0.8f);
        yield return Doors(0f, 1f);
        Lock(false);
        state = State.Exploring;
    }

    IEnumerator Ending()
    {
        yield return Fade(0f, 1f, 1.5f);
        ClearFloor();
        ui.CanPause = false;
        int seconds = Mathf.RoundToInt(Time.time - playStart);
        ui.OpenEnding("Süre  " + (seconds / 60) + ":" + (seconds % 60).ToString("00") + "          Deneme  " + attempts);
        while (!ui.AgainPressed) yield return null;
        ui.CloseAll();
        ui.CanPause = true;
        attempts = 1;
        playStart = Time.time;
        NewRun();
        yield return Ride();
    }

    // ------------------------------------------------------------------ punishments
    void SetExposure(float value)
    {
        if (volume != null && volume.profile.TryGet(out ColorAdjustments c)) c.postExposure.Override(value);
    }

    float Exposure()
    {
        return volume != null && volume.profile.TryGet(out ColorAdjustments c) ? c.postExposure.value : 0f;
    }

    IEnumerator Darken(float from, float to, float seconds)
    {
        for (float t = 0f; t < 1f; t += Time.deltaTime / seconds) { SetExposure(Mathf.Lerp(from, to, t)); yield return null; }
        SetExposure(to);
    }

    // ---- the darkness: everything that gets taken away, and how to give it back ----
    readonly Live punishUndo = new Live();
    bool lookSaved, lampsOff;
    float savedExposure, savedSaturation, savedContrast, savedVignette, savedFog;
    Vector4 savedLift; Color savedVignetteColor, savedFogColor;

    void SaveLook()
    {
        if (lookSaved || volume == null) return;
        lookSaved = true;
        VolumeProfile v = volume.profile;
        if (v.TryGet(out ColorAdjustments c)) { savedExposure = c.postExposure.value; savedSaturation = c.saturation.value; savedContrast = c.contrast.value; }
        if (v.TryGet(out LiftGammaGain l)) savedLift = l.lift.value;
        if (v.TryGet(out Vignette g)) { savedVignette = g.intensity.value; savedVignetteColor = g.color.value; }
        savedFog = RenderSettings.fogDensity; savedFogColor = RenderSettings.fogColor;
    }

    /// <summary>0 = normal, 1 = pitch dark but for what glows.</summary>
    void Darkness(float amount, float exposureDrop)
    {
        VolumeProfile v = volume.profile;
        if (v.TryGet(out ColorAdjustments c))
        {
            c.postExposure.Override(savedExposure - exposureDrop);
            c.saturation.Override(Mathf.Lerp(savedSaturation, -55f, amount));
            c.contrast.Override(Mathf.Lerp(savedContrast, 40f, amount));
        }
        if (v.TryGet(out LiftGammaGain l)) l.lift.Override(Vector4.Lerp(savedLift, new Vector4(1f, 1f, 1f, -0.05f), amount));
        if (v.TryGet(out Vignette g)) { g.intensity.Override(Mathf.Lerp(savedVignette, 0.66f, amount)); g.color.Override(Color.Lerp(savedVignetteColor, Color.black, amount)); }
        RenderSettings.fogColor = Color.Lerp(savedFogColor, Color.black, amount);
        RenderSettings.fogDensity = Mathf.Lerp(savedFog, 0.05f, amount);
    }

    void LampsOn(bool on)
    {
        lampsOff = !on;
        if (tod == null) return;
        if (tod.sun != null) tod.sun.enabled = on;
        foreach (MuseumCuteTimeOfDay.Lamp lamp in tod.lamps) if (lamp.light != null) lamp.light.enabled = on;
    }

    void RestoreLook()
    {
        if (lampsOff) LampsOn(true);
        if (lookSaved) { Darkness(0f, 0f); RenderSettings.fogColor = savedFogColor; RenderSettings.fogDensity = savedFog; lookSaved = false; }
        punishUndo.Undo();
    }

    /// <summary>Durum 1 and 2: the lights stutter and die, the statues have turned to you, silhouettes stand in the dark, and the eyes open one by one.</summary>
    IEnumerator Punish()
    {
        state = State.Busy;
        Lock(true);
        SaveLook();
        Play(clipRumble, 1f);
        for (float t = 0f; t < 0.6f; t += 0.07f)
        {
            bool dark = Random.value < 0.55f;
            Darkness(dark ? 0.7f : 0f, dark ? 4.5f : 0f);
            LampsOn(!dark);
            yield return new WaitForSeconds(0.07f);
        }
        fade = 1f;
        LampsOn(false);
        Darkness(1f, 4.6f);
        Eye(0f);
        List<Renderer> near = new List<Renderer>();
        foreach (Renderer r in statues)
            if (r.gameObject.activeInHierarchy && Vector3.Distance(r.bounds.center, player.position) < 45f) near.Add(r);
        near.Sort((a, b) => Vector3.Distance(a.bounds.center, player.position).CompareTo(Vector3.Distance(b.bounds.center, player.position)));
        foreach (Renderer r in near) FaceThePlayer(r);
        List<Renderer> watchers = new List<Renderer>(near);
        watchers.AddRange(Silhouettes());

        yield return new WaitForSeconds(0.25f);
        fade = 0f;
        yield return new WaitForSeconds(0.35f);
        Play(clipStab, 0.9f);
        shake = 0.35f;
        float step = 1.1f / Mathf.Max(1, watchers.Count);
        foreach (Renderer r in watchers)
        {
            OpenEyes(r, 60f);
            yield return new WaitForSeconds(step);
        }
        Play(clipHeart, 1f);
        for (float t = 0f; t < 2.4f; t += Time.deltaTime)
        {
            Darkness(1f, 4.6f + Mathf.Sin(t * 7f) * 0.35f);   // the darkness breathes
            yield return null;
        }
        yield return Restart();
    }

    void FaceThePlayer(Renderer r)
    {
        EyeSpots(r, out _, out _, out Vector3 normal);
        Vector3 to = player.position - r.bounds.center; to.y = 0f;
        Remember(punishUndo, r.transform);
        r.transform.RotateAround(r.bounds.center, Vector3.up, Vector3.SignedAngle(normal, to, Vector3.up));
    }

    /// <summary>Tall black figures that were not there a moment ago, standing wherever there is room around the player.</summary>
    List<Renderer> Silhouettes()
    {
        List<Renderer> made = new List<Renderer>();
        Renderer model = null;
        foreach (Renderer r in statues) if (r.name.StartsWith("Deco_Statue_")) { model = r; break; }
        if (model == null) return made;
        // unlit and faintly red: lit black figures vanished completely once the lights were out
        Eye(0f);
        Material black = new Material(eyeMaterial);
        black.SetColor("_BaseColor", new Color(2.4f, 0.07f, 0.05f, 1f));
        Vector3 eye = cam.transform.position;
        float start = Random.Range(0f, 360f);
        for (int k = 0; k < 7; k++)
        {
            Vector3 dir = Quaternion.AngleAxis(start + k * 51.4f, Vector3.up) * Vector3.forward;
            Vector3 foot = new Vector3(player.position.x, 0f, player.position.z) + dir * Random.Range(3.5f, 7.5f);
            if (Physics.Linecast(eye, foot + Vector3.up * 1.2f) || Physics.CheckSphere(foot + Vector3.up * 1.2f, 0.35f)) continue;
            Renderer c = Instantiate(model);
            c.gameObject.name = "Silhouette";
            Material[] slots = new Material[c.sharedMaterials.Length];
            for (int i = 0; i < slots.Length; i++) slots[i] = black;
            c.sharedMaterials = slots;
            float scale = 1.95f / Mathf.Max(0.3f, c.bounds.size.y);
            c.transform.localScale *= scale;
            EyeSpots(c, out _, out _, out Vector3 normal);
            c.transform.rotation = Quaternion.FromToRotation(normal, -dir) * c.transform.rotation;
            Bounds b = c.bounds;
            c.transform.position += new Vector3(foot.x - b.center.x, foot.y - b.min.y, foot.z - b.center.z);
            temporary.Add(c.gameObject);
            made.Add(c);
        }
        return made;
    }

    /// <summary>Burns the eyes into the figure's own face: the painted line slot turns red and a glowing bead sits on each eye.</summary>
    void OpenEyes(Renderer r, float intensity)
    {
        bool drawn = EyeSpots(r, out Vector3 a, out Vector3 b, out Vector3 normal);
        Eye(intensity);
        if (drawn)
        {
            Material[] old = r.sharedMaterials, copy = (Material[])old.Clone();
            for (int i = 0; i < copy.Length; i++) if (copy[i] != null && copy[i].name.StartsWith("M_Line")) copy[i] = eyeMaterial;
            r.sharedMaterials = copy;
            punishUndo.undo.Add(() => { if (r != null) r.sharedMaterials = old; });
        }
        float spacing = Vector3.Distance(a, b);
        foreach (Vector3 spot in new[] { a, b })
        {
            GameObject bead = Bead(spacing * 0.3f);
            bead.transform.position = spot + normal * spacing * 0.08f;
            temporary.Add(bead);
        }
    }

    GameObject Bead(float size)
    {
        GameObject g = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        g.name = "Eye";
        Destroy(g.GetComponent<Collider>());
        g.transform.localScale = Vector3.one * Mathf.Clamp(size, 0.03f, 0.7f);
        g.GetComponent<Renderer>().sharedMaterial = eyeMaterial;
        return g;
    }

    Material eyeMaterial;
    void Eye(float intensity)
    {
        if (eyeMaterial == null)
        {
            eyeMaterial = new Material(Mat("M_SkyPane").shader);   // unlit: burns through the darkness, bloom makes the glow
            eyeMaterial.SetTexture("_BaseMap", null);
        }
        eyeMaterial.SetColor("_BaseColor", new Color(intensity, intensity * 0.012f, intensity * 0.006f, 1f));
    }

    /// <summary>
    /// Where a figure's two eyes are. Museum statues have their eyes modelled in the M_Line material, so those vertices give the exact spots.
    /// Anything without them (porcelain heroes, paintings, benches) gets a face on its most prominent side. Returns true for real eyes.
    /// </summary>
    static bool EyeSpots(Renderer r, out Vector3 a, out Vector3 b, out Vector3 normal)
    {
        Bounds box = r.bounds;
        Vector3 flatCentre = new Vector3(box.center.x, 0f, box.center.z);
        MeshFilter f = r.GetComponent<MeshFilter>();
        Material[] slots = r.sharedMaterials;
        if (f != null && f.sharedMesh != null && f.sharedMesh.isReadable)
        {
            Mesh mesh = f.sharedMesh;
            for (int s = 0; s < slots.Length && s < mesh.subMeshCount; s++)
            {
                if (slots[s] == null || !slots[s].name.StartsWith("M_Line")) continue;
                Matrix4x4 world = r.transform.localToWorldMatrix;
                Vector3[] v = mesh.vertices;
                List<Vector3> points = new List<Vector3>();
                float low = float.MaxValue, high = float.MinValue;
                foreach (int i in mesh.GetIndices(s))
                {
                    Vector3 w = world.MultiplyPoint3x4(v[i]);
                    points.Add(w); low = Mathf.Min(low, w.y); high = Mathf.Max(high, w.y);
                }
                points.RemoveAll(w => w.y < low + (high - low) * 0.5f);   // the smile sits below the eyes
                if (points.Count < 4) break;
                Vector3 mid = Vector3.zero;
                foreach (Vector3 w in points) mid += w;
                mid /= points.Count;
                // eyes lie along the widest horizontal direction of these points
                float xx = 0f, zz = 0f, xz = 0f;
                foreach (Vector3 w in points) { float dx = w.x - mid.x, dz = w.z - mid.z; xx += dx * dx; zz += dz * dz; xz += dx * dz; }
                float angle = 0.5f * Mathf.Atan2(2f * xz, xx - zz);
                Vector3 axis = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 left = Vector3.zero, right = Vector3.zero; int nl = 0, nr = 0;
                foreach (Vector3 w in points)
                {
                    if (Vector3.Dot(w - mid, axis) < 0f) { left += w; nl++; } else { right += w; nr++; }
                }
                if (nl == 0 || nr == 0) break;
                a = left / nl; b = right / nr;
                Vector3 between = (a + b) * 0.5f;
                normal = new Vector3(between.x, 0f, between.z) - flatCentre;
                normal = normal.sqrMagnitude > 1e-4f ? normal.normalized : Facing(box.center);
                return true;
            }
        }
        normal = Facing(box.center);
        Vector3 front = FrontOf(r, normal);
        Vector3 side = Vector3.Cross(Vector3.up, normal);
        float spread = Mathf.Clamp(Mathf.Max(box.size.x, box.size.z) * 0.14f, 0.06f, 0.45f);
        a = front - side * spread; b = front + side * spread;
        return false;
    }

    /// <summary>The point on the upper part of a mesh that sticks out furthest in a direction.</summary>
    static Vector3 FrontOf(Renderer r, Vector3 direction)
    {
        Bounds b = r.bounds;
        MeshFilter f = r.GetComponent<MeshFilter>();
        if (f == null || f.sharedMesh == null || !f.sharedMesh.isReadable) return b.center + direction * b.extents.magnitude * 0.5f;
        Vector3[] v = f.sharedMesh.vertices;
        Matrix4x4 world = r.transform.localToWorldMatrix;
        float minY = b.min.y + b.size.y * 0.55f, best = float.MinValue;
        Vector3 result = b.center;
        for (int i = 0; i < v.Length; i++)
        {
            Vector3 w = world.MultiplyPoint3x4(v[i]);
            if (w.y < minY) continue;
            float d = Vector3.Dot(w, direction);
            if (d > best) { best = d; result = w; }
        }
        return result;
    }

    /// <summary>Durum 3: control is taken, you are spun around, and the thing you ignored turns into a monster and comes for you.</summary>
    IEnumerator Jumpscare()
    {
        state = State.Busy;
        Lock(true);
        Renderer source = live.entity != null ? live.entity : byName["Deco_KingCat"];
        live.Undo();
        SaveLook();
        Quaternion start = player.rotation, end = start * Quaternion.Euler(0f, 180f, 0f);
        cam.transform.localRotation = Quaternion.identity;
        Play(clipRumble, 0.7f);
        for (float t = 0f; t < 1f; t += Time.deltaTime / 0.26f) { player.rotation = Quaternion.Slerp(start, end, Mathf.SmoothStep(0f, 1f, t)); yield return null; }
        player.rotation = end;
        LampsOn(false);
        Darkness(0.4f, 1.4f);

        Vector3 eye = cam.transform.position, forward = player.forward;
        Eye(8f);
        Beast beast = MakeBeast(source, eye + forward * 1f + Vector3.down * 0.05f);
        Play(clipStab, 0.8f);
        // the change: colour drains, it swells and shudders, eyes open, teeth come out
        for (float t = 0f; t < 1f; t += Time.deltaTime / 0.5f)
        {
            float k = t * t;
            beast.pivot.localScale = Vector3.one * Mathf.Lerp(beast.scale * 0.6f, beast.scale, k) * (1f + Mathf.Sin(t * 60f) * 0.04f);
            for (int i = 0; i < beast.bodies.Length; i++) if (beast.bodies[i] != null) beast.bodies[i].SetColor("_BaseColor", Color.Lerp(beast.colours[i], new Color(0.07f, 0.03f, 0.04f), k));
            beast.face.gameObject.SetActive(t > 0.45f);
            beast.pivot.position = eye + forward * 1f + Vector3.down * 0.05f + Random.insideUnitSphere * 0.03f * k;
            yield return null;
        }
        Play(clipShriek, 1f);
        shake = 0.7f;
        Vector3 from = beast.pivot.position, to = eye + forward * 0.42f;
        for (float t = 0f; t < 1f; t += Time.deltaTime / 0.26f)
        {
            float k = t * t;
            beast.pivot.position = Vector3.Lerp(from, to, k);
            beast.pivot.localScale = Vector3.one * beast.scale * Mathf.Lerp(1f, 1.7f, k);
            yield return null;
        }
        fade = 1f;
        yield return new WaitForSeconds(0.9f);
        Destroy(beast.pivot.root.gameObject);
        yield return Restart();
    }

    class Beast { public Transform pivot, face; public float scale; public Material[] bodies; public Color[] colours; }

    /// <summary>A copy of the anomaly itself, turned so its own face looks at the player, with the eyes and teeth fitted to that face.</summary>
    Beast MakeBeast(Renderer source, Vector3 at)
    {
        Renderer copy = Instantiate(source);
        copy.gameObject.name = "Beast";
        copy.gameObject.layer = 0;
        Vector3 size = copy.bounds.size;
        EyeSpots(copy, out Vector3 a, out Vector3 b, out Vector3 normal);
        float spacing = Mathf.Max(0.02f, Vector3.Distance(a, b));
        Vector3 mid = (a + b) * 0.5f, side = (b - a).normalized;

        Beast beast = new Beast();
        beast.pivot = new GameObject("BeastPivot").transform;
        beast.pivot.position = mid;
        copy.transform.SetParent(beast.pivot, true);

        Material[] old = copy.sharedMaterials;
        beast.bodies = new Material[old.Length]; beast.colours = new Color[old.Length];
        Material[] mats = new Material[old.Length];
        for (int i = 0; i < old.Length; i++)
        {
            if (old[i] != null && old[i].name.StartsWith("M_Line")) { mats[i] = eyeMaterial; continue; }
            mats[i] = old[i] != null ? new Material(old[i]) : new Material(Mat("M_Marble", "M_Cream"));
            mats[i].SetFloat("_Smoothness", 0.25f);
            if (mats[i].IsKeywordEnabled("_EMISSION")) mats[i].SetColor("_EmissionColor", Color.black);
            beast.bodies[i] = mats[i];
            beast.colours[i] = mats[i].HasProperty("_BaseColor") ? mats[i].GetColor("_BaseColor") : Color.white;
        }
        copy.sharedMaterials = mats;

        beast.face = new GameObject("BeastFace").transform;
        beast.face.SetPositionAndRotation(mid + normal * spacing * 0.1f, Quaternion.LookRotation(-normal, Vector3.up));
        beast.face.SetParent(beast.pivot, true);
        foreach (float s in new[] { -0.5f, 0.5f })
        {
            GameObject bead = Bead(spacing * 0.42f);
            bead.transform.SetParent(beast.face, true);
            bead.transform.position = mid + side * spacing * s + normal * spacing * 0.14f;
        }
        Material mouth = new Material(eyeMaterial); mouth.SetColor("_BaseColor", new Color(0.03f, 0f, 0f));
        Material tooth = new Material(eyeMaterial); tooth.SetColor("_BaseColor", new Color(1.4f, 1.3f, 1.15f));
        Vector3 mouthCentre = mid + Vector3.down * spacing * 0.85f + normal * spacing * 0.9f;
        Block(beast.face, mouthCentre, new Vector3(spacing * 1.35f, spacing * 0.7f, spacing * 0.02f), 0f, mouth);
        for (int row = -1; row <= 1; row += 2)
            for (int i = -3; i <= 3; i++)
            {
                float w = spacing * Mathf.Lerp(0.19f, 0.13f, Mathf.Abs(i) / 3f);
                float h = spacing * Mathf.Lerp(0.34f, 0.2f, Mathf.Abs(i) / 3f);
                // upper teeth hang from the top of the mouth, lower teeth stand on the bottom
                Fang(beast.face, mouthCentre + side * (i * spacing * 0.19f) + Vector3.up * row * (spacing * 0.35f - h * 0.5f) + normal * spacing * 0.03f, new Vector3(w, h, spacing * 0.06f), row < 0, tooth);
            }
        beast.face.gameObject.SetActive(false);

        Vector3 toPlayer = -player.forward; toPlayer.y = 0f;
        beast.pivot.rotation = Quaternion.FromToRotation(normal, toPlayer.normalized);
        float reference = Mathf.Max(size.y, Mathf.Max(size.x, size.z) * 0.8f);
        beast.scale = Mathf.Min(2.3f / Mathf.Max(0.3f, reference), 0.6f / spacing);
        beast.pivot.localScale = Vector3.one * beast.scale * 0.6f;
        // the elevator is tight: squash the body along the view so it fills the frame instead of sinking into the back wall
        Transform holder = new GameObject("BeastHolder").transform;
        holder.SetPositionAndRotation(at, Quaternion.LookRotation(toPlayer.normalized));
        beast.pivot.position = at;
        beast.pivot.SetParent(holder, true);
        holder.localScale = new Vector3(1f, 1f, 0.22f);
        beast.pivot.position = at;
        return beast;
    }

    static void Block(Transform parent, Vector3 pos, Vector3 size, float spin, Material m)
    {
        GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(g.GetComponent<Collider>());
        g.transform.SetPositionAndRotation(pos, parent.rotation * Quaternion.Euler(0f, 0f, spin));
        g.transform.localScale = size;
        g.transform.SetParent(parent, true);
        g.GetComponent<Renderer>().sharedMaterial = m;
    }

    /// <summary>"Baştan Başla" in the pause menu: a fresh run without the punishment.</summary>
    IEnumerator ManualRestart()
    {
        state = State.Busy;
        Lock(true);
        yield return Fade(0f, 1f, FadeSeconds);
        yield return Restart("YENİ TUR");
    }

    static Mesh fangMesh;

    /// <summary>A pointed tooth: a four-sided spike whose tip points down (or up when flipped).</summary>
    static void Fang(Transform parent, Vector3 pos, Vector3 size, bool pointUp, Material m)
    {
        if (fangMesh == null)
        {
            fangMesh = new Mesh { name = "Fang" };
            fangMesh.SetVertices(new List<Vector3> { new Vector3(-0.5f, 0.5f, -0.5f), new Vector3(0.5f, 0.5f, -0.5f), new Vector3(0.5f, 0.5f, 0.5f), new Vector3(-0.5f, 0.5f, 0.5f), new Vector3(0f, -0.5f, 0f) });
            // both windings, so the tooth shows from either side
            fangMesh.SetTriangles(new[] { 0, 1, 4, 1, 2, 4, 2, 3, 4, 3, 0, 4, 0, 2, 1, 0, 3, 2, 1, 0, 4, 2, 1, 4, 3, 2, 4, 0, 3, 4, 0, 1, 2, 0, 2, 3 }, 0);
            fangMesh.RecalculateNormals(); fangMesh.RecalculateBounds();
        }
        GameObject g = new GameObject("Fang");
        g.transform.SetPositionAndRotation(pos, parent.rotation * Quaternion.Euler(0f, 0f, pointUp ? 180f : 0f));
        g.transform.localScale = size;
        g.transform.SetParent(parent, true);
        g.AddComponent<MeshFilter>().sharedMesh = fangMesh;
        g.AddComponent<MeshRenderer>().sharedMaterial = m;
    }

    IEnumerator Restart(string message = "EN BAŞA DÖNDÜN")
    {
        fade = 1f;
        attempts++;
        audioOut.Stop();
        RestoreLook();
        ClearFloor();
        banner = message;
        NewRun();
        yield return new WaitForSeconds(1.2f);
        banner = "";
        cam.transform.localPosition = new Vector3(0f, 1.62f, 0f);
        // the player may be anywhere: the cabin snap below brings them back inside
        SetupFloor();
        ApplyTime();
        foreach (GameObject g in shaft) g.SetActive(true);
        intro.SetDoors(0f);
        intro.SetHeight(RideHeight);
        player.rotation = Quaternion.Euler(0f, 180f, 0f);
        cam.transform.localRotation = Quaternion.identity;
        yield return null;
        audioOut.clip = clipHum; audioOut.loop = true; audioOut.volume = 0.35f; audioOut.Play();
        yield return Fade(1f, 0f, FadeSeconds);
        for (float t = 0f; t < 1f; t += Time.deltaTime / RideSeconds) { intro.SetHeight(RideHeight * (1f - Mathf.SmoothStep(0f, 1f, t))); yield return null; }
        intro.SetHeight(0f);
        audioOut.Stop(); audioOut.loop = false;
        foreach (GameObject g in shaft) g.SetActive(false);
        Play(clipDing, 0.8f);
        yield return Doors(0f, 1f);
        Lock(false);
        state = State.Exploring;
    }

    // ------------------------------------------------------------------ automatic test (editor only)
#if UNITY_EDITOR
    const string TestFlag = "MuseumGameTest.flag";

    void Snap(string name)
    {
        System.IO.Directory.CreateDirectory("Renders/Game");
        RenderTexture rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.DefaultHDR);
        Texture2D image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        cam.targetTexture = rt;
        if (mirror != null) mirror.RenderFor(cam);
        cam.Render();
        RenderTexture.active = rt; image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); image.Apply();
        System.IO.File.WriteAllBytes("Renders/Game/" + name + ".png", image.EncodeToPNG());
        RenderTexture.active = null; cam.targetTexture = null;
        Destroy(rt); Destroy(image);
    }

    void View(Vector3 from, Vector3 at)
    {
        player.position = new Vector3(from.x, 0f, from.z);
        Vector3 d = at - from; Vector3 flat = new Vector3(d.x, 0f, d.z);
        player.rotation = Quaternion.LookRotation(flat.sqrMagnitude > 0.01f ? flat : Vector3.forward);
        Vector3 eye = new Vector3(from.x, 1.62f, from.z);
        Vector3 aim = at - eye;
        cam.transform.localRotation = Quaternion.Euler(-Mathf.Atan2(aim.y, new Vector2(aim.x, aim.z).magnitude) * Mathf.Rad2Deg, 0f, 0f);
        Physics.SyncTransforms();
    }

    IEnumerator SelfTest()
    {
        System.IO.File.Delete(TestFlag);
        Time.timeScale = 12f;
        while (state != State.Exploring) yield return null;
        Time.timeScale = 1f;
        Lock(true);
        yield return new WaitForSecondsRealtime(1.2f);
        ScreenCapture.CaptureScreenshot("Renders/Game/ui_hud.png");
        yield return new WaitForSecondsRealtime(0.3f);
        ui.OpenPause();
        yield return new WaitForSecondsRealtime(0.6f);
        ScreenCapture.CaptureScreenshot("Renders/Game/ui_pause.png");
        yield return new WaitForSecondsRealtime(0.3f);
        ui.Show(MuseumGameUI.Page.Settings);
        yield return new WaitForSecondsRealtime(0.4f);
        ScreenCapture.CaptureScreenshot("Renders/Game/ui_settings.png");
        yield return new WaitForSecondsRealtime(0.3f);
        ui.Show(MuseumGameUI.Page.HowTo);
        yield return new WaitForSecondsRealtime(0.4f);
        ScreenCapture.CaptureScreenshot("Renders/Game/ui_howto.png");
        yield return new WaitForSecondsRealtime(0.3f);
        ui.CloseAll();
        ui.OpenEnding("Süre  4:12          Deneme  2");
        yield return new WaitForSecondsRealtime(0.5f);
        ScreenCapture.CaptureScreenshot("Renders/Game/ui_ending.png");
        yield return new WaitForSecondsRealtime(0.3f);
        ui.CloseAll();
        View(new Vector3(0f, 0f, 44.45f), new Vector3(1.58f, 1.4f, 44.1f));
        cam.transform.localPosition = new Vector3(0f, 1.62f, 0f);
        yield return null;
        Snap("panel");
        int failures = 0;
        for (int i = 0; i < pool.Count; i++)
        {
            ClearFloor();
            try { Current = null; live = new Live(); pool[i].apply(live); }
            catch (Exception e) { failures++; Debug.LogError("MUSEUM_TEST_FAIL " + pool[i].id + " " + e); continue; }
            Renderer target = Current;
            if (target == null) { Debug.Log("MUSEUM_TEST_NOTARGET " + pool[i].id); continue; }
            foreach (KeyValuePair<string, GameObject> c in curtains) c.Value.SetActive(false);
            Vector3 at = target.bounds.center;
            Vector3 away = new Vector3(0f, 0f, HallCentreZ + 4f) - new Vector3(at.x, 0f, at.z);   // look from the middle of the hall, a little towards the elevator
            View(new Vector3(at.x, 0f, at.z) + (away.sqrMagnitude > 0.01f ? away.normalized : Vector3.forward) * Mathf.Max(3f, target.bounds.size.magnitude * 1.2f), at);
            yield return null;
            if (live.tick != null) live.tick();
            Snap("anomaly_" + (i + 1).ToString("00"));
        }
        ClearFloor();
        View(new Vector3(0f, 0f, 37f), new Vector3(0f, 2f, 28f));
        live = null;
        yield return null;
        StartCoroutine(Punish());
        yield return new WaitForSeconds(3.4f);
        Snap("punish");
        while (state != State.Exploring) yield return null;
        foreach (string who in new[] { "Deco_Hall_Wolf", "Deco_Hall_Bear", "Deco_Painting_Castle" })
        {
            Lock(true);
            View(new Vector3(0f, 0f, 44.45f), new Vector3(0f, 1.62f, 40f));
            yield return null;
            live = new Live { entity = byName[who] };
            StartCoroutine(Jumpscare());
            yield return new WaitForSeconds(0.72f);
            Snap("jumpscare_" + who);
            while (state != State.Exploring) yield return null;
        }
        System.IO.File.WriteAllText("Logs/MuseumGameTest.log", "TEST_DONE failures=" + failures + " pool=" + pool.Count + "\n");
        Debug.Log("MUSEUM_GAME_TEST_DONE");
        UnityEditor.EditorApplication.isPlaying = false;
    }
#endif

    // ------------------------------------------------------------------ placeholder sounds, made in code until real ones are chosen
    void Play(AudioClip clip, float volume) { audioOut.PlayOneShot(clip, volume); }

    void BuildSounds()
    {
        audioOut = gameObject.AddComponent<AudioSource>();
        audioOut.spatialBlend = 0f;
        clipDing = Tone("ding", 1.1f, t => Mathf.Sin(t * 880f * 6.283f) * Mathf.Exp(-t * 3.5f) * 0.5f + Mathf.Sin(t * 1320f * 6.283f) * Mathf.Exp(-t * 5f) * 0.25f);
        clipClick = Tone("click", 0.08f, t => Mathf.Sin(t * 1400f * 6.283f) * Mathf.Exp(-t * 70f));
        clipFix = Tone("fix", 0.7f, t => Mathf.Sin(t * Mathf.Lerp(660f, 990f, t * 2f) * 6.283f) * Mathf.Exp(-t * 5f) * 0.5f);
        clipHum = Tone("hum", 2f, t => Mathf.Sin(t * 70f * 6.283f) * 0.4f + Mathf.Sin(t * 105f * 6.283f) * 0.15f);
        clipRumble = Tone("rumble", 3.8f, t => (Mathf.Sin(t * 46f * 6.283f) * 0.6f + Mathf.Sin(t * 233f * 6.283f) * 0.18f + Mathf.Sin(t * 247f * 6.283f) * 0.18f + Mathf.Sin(t * 311f * 6.283f + Mathf.Sin(t * 7f) * 4f) * 0.1f) * Mathf.Min(1f, t * 3f) * Mathf.Clamp01((3.8f - t) * 2f));
        clipStab = Tone("stab", 1.2f, t => (Mathf.Sin(t * 311f * 6.283f) + Mathf.Sin(t * 329.6f * 6.283f) + Mathf.Sin(t * 466f * 6.283f) + Mathf.Sin(t * 58f * 6.283f) * 1.5f) * 0.25f * Mathf.Exp(-t * 2.6f));
        clipHeart = Tone("heart", 2.4f, t => { float p = Mathf.Repeat(t, 0.8f); return Mathf.Sin(p * 55f * 6.283f) * (Mathf.Exp(-p * 18f) + Mathf.Exp(-Mathf.Max(0f, p - 0.22f) * 18f) * (p > 0.22f ? 0.7f : 0f)) * 0.9f; });
        clipShriek = Tone("shriek", 0.9f, t => ((Random.value * 2f - 1f) * 0.55f + Mathf.Sin(t * Mathf.Lerp(900f, 2400f, t) * 6.283f) * 0.45f + Mathf.Sin(t * 1130f * 6.283f) * 0.3f) * Mathf.Clamp01((0.9f - t) * 6f));
    }

    static AudioClip Tone(string name, float seconds, Func<float, float> wave)
    {
        const int Rate = 44100;
        int n = (int)(seconds * Rate);
        float[] data = new float[n];
        for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(wave(i / (float)Rate), -1f, 1f);
        AudioClip clip = AudioClip.Create(name, n, 1, Rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
