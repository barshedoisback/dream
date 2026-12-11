using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Everything the player reads: main menu, pause, settings, how-to-play, the end screen and the in-game HUD.
/// Built in code when the game starts, so the scene and its light bakes stay untouched.
/// Menus read the mouse and keyboard directly (no EventSystem), which keeps them working while time is frozen.
/// Fonts: Cormorant Garamond (SIL Open Font License) in Assets/MuseumCute/Resources/MuseumUI, Baloo 2 as fallback.
/// HUD art (HUD_*.png in the same folder) was made for Anomanimal with ChatGPT; every sprite falls back to the old shapes if missing.
/// </summary>
public class MuseumGameUI : MonoBehaviour
{
    public const string GameTitle = "ANOMANIMAL";   // change the game's name here
    const string Tagline = "On kat. Avcının köşkü. Bir şey yerinde değil.";

    static readonly Color Cream = new Color(1f, 0.95f, 0.86f);
    static readonly Color Gold = new Color(1f, 0.76f, 0.34f);
    static readonly Color Plum = new Color(0.13f, 0.06f, 0.13f);
    static readonly Color PlumSoft = new Color(0.27f, 0.13f, 0.25f);

    public enum Page { None, Main, Pause, Settings, HowTo, Ending }

    class Btn { public RectTransform rt; public Image bg; public Text label; public Action act; public float glow; }
    class Sld { public RectTransform hit, track, fill, knob; public Text value; public float t; public Func<float, string> show; public Action<float> set; }
    class Panel { public GameObject root; public readonly List<Btn> buttons = new List<Btn>(); public readonly List<Sld> sliders = new List<Sld>(); public int selected = -1; }

    /// <summary>Called whenever a menu opens or closes, so the game can freeze or free the player.</summary>
    public Action Changed;
    public Action RestartRequested;
    public bool CanPause;
    public bool StartPressed { get; private set; }
    public bool AgainPressed { get; private set; }
    public bool Blocking { get { return page != Page.None; } }

    Camera cam;
    MuseumPlayerController walker;
    MuseumCuteIntro intro;
    Font fontBold, fontBody;
    Sprite sRound, sPill, sCircle, sRing, sScrim;
    // HUD art (2026-11-20): the hunter's own things - brass plate, pinned note, red stamp, typewriter key, ink ring, leather
    Sprite sPlate, sPaper, sStamp, sKey, sLeather, sInk;
    static readonly Color InkRed = new Color(0.62f, 0.07f, 0.05f);
    static readonly Color InkDark = new Color(0.17f, 0.11f, 0.07f);

    static Sprite Art(string name, float border)
    {
        Texture2D t = Resources.Load<Texture2D>("MuseumUI/HUD_" + name);
        if (t == null) { Debug.LogWarning("MUSEUM_UI art missing: MuseumUI/HUD_" + name); return null; }
        t.wrapMode = TextureWrapMode.Clamp;
        return Sprite.Create(t, new Rect(0f, 0f, t.width, t.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(border, border, border, border));
    }
    readonly Dictionary<Page, Panel> panels = new Dictionary<Page, Panel>();
    Page page = Page.None, backTo = Page.None;
    Sld dragging;
    float orbit = 200f, savedTimeScale = 1f;
    bool pausedIntro, paused;

    // HUD
    CanvasGroup hudGroup, floorGroup, promptGroup, hintGroup, bannerGroup, crossGroup;
    Image fadeImage, ring, ringBack, dot, cap;
    Text floorText, capText, promptText, hintText, bannerTitle, bannerSub, endingStats;
    readonly List<Image> dots = new List<Image>();
    string shownKey = "", shownLabel = "", shownBanner = "";
    float floorTarget, promptTarget, bannerTarget, hintTimer, crossTarget;
    bool aimedNow;
    int floorDone;

    public static MuseumGameUI Create(Camera cam, MuseumPlayerController walker, MuseumCuteIntro intro)
    {
        MuseumGameUI ui = new GameObject("MUSEUM_UI").AddComponent<MuseumGameUI>();
        ui.cam = cam; ui.walker = walker; ui.intro = intro;
        ui.Build();
        return ui;
    }

    // ------------------------------------------------------------------ building blocks
    static Sprite Rounded(int size, int radius, float inner)
    {
        Texture2D t = new Texture2D(size, size, TextureFormat.RGBA32, false);
        t.wrapMode = TextureWrapMode.Clamp; t.filterMode = FilterMode.Bilinear; t.hideFlags = HideFlags.DontSave;
        Color32[] px = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float cx = x + 0.5f, cy = y + 0.5f;
                float dx = Mathf.Max(0f, Mathf.Max(radius - cx, cx - (size - radius)));
                float dy = Mathf.Max(0f, Mathf.Max(radius - cy, cy - (size - radius)));
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(radius - d + 0.5f);
                if (inner > 0f) a *= Mathf.Clamp01(d - inner + 0.5f);   // hollow: a ring
                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        t.SetPixels32(px); t.Apply();
        float b = Mathf.Min(radius, size * 0.5f - 2f);
        return Sprite.Create(t, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
    }

    static Sprite Scrim()
    {
        Texture2D t = new Texture2D(256, 1, TextureFormat.RGBA32, false);
        t.wrapMode = TextureWrapMode.Clamp; t.hideFlags = HideFlags.DontSave;
        Color32[] px = new Color32[256];
        for (int x = 0; x < 256; x++)
        {
            float k = 1f - x / 255f;
            px[x] = new Color32(255, 255, 255, (byte)(Mathf.SmoothStep(0f, 1f, k) * 255f));
        }
        t.SetPixels32(px); t.Apply();
        return Sprite.Create(t, new Rect(0f, 0f, 256f, 1f), new Vector2(0.5f, 0.5f), 100f);
    }

    static RectTransform Node(string name, Transform parent)
    {
        GameObject g = new GameObject(name, typeof(RectTransform));
        g.transform.SetParent(parent, false);
        return (RectTransform)g.transform;
    }

    static RectTransform Put(Component c, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        RectTransform r = (RectTransform)c.transform;
        r.anchorMin = anchor; r.anchorMax = anchor; r.pivot = pivot; r.anchoredPosition = pos; r.sizeDelta = size;
        return r;
    }

    static RectTransform Fill(Component c)
    {
        RectTransform r = (RectTransform)c.transform;
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = Vector2.zero; r.offsetMax = Vector2.zero;
        return r;
    }

    static Image Img(string name, Transform parent, Sprite sprite, Color colour, bool sliced)
    {
        Image i = Node(name, parent).gameObject.AddComponent<Image>();
        i.sprite = sprite; i.color = colour; i.raycastTarget = false;
        if (sliced) i.type = Image.Type.Sliced;
        return i;
    }

    Text Txt(string name, Transform parent, string s, int size, bool bold, Color colour, TextAnchor align, bool shadow)
    {
        Text t = Node(name, parent).gameObject.AddComponent<Text>();
        t.font = bold ? fontBold : fontBody; t.fontSize = size; t.color = colour; t.alignment = align; t.text = s;
        t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false; t.supportRichText = true;
        if (shadow)
        {
            Shadow sh = t.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0f, 0f, 0.55f); sh.effectDistance = new Vector2(2f, -3f);
        }
        return t;
    }

    static CanvasGroup Group(Component c, float alpha)
    {
        CanvasGroup g = c.gameObject.AddComponent<CanvasGroup>();
        g.alpha = alpha; g.interactable = false; g.blocksRaycasts = false;
        return g;
    }

    Btn AddButton(Panel p, Transform parent, string label, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, Action act)
    {
        Btn b = new Btn();
        b.bg = Img("Button_" + label, parent, sRound, PlumSoft, true);
        b.rt = Put(b.bg, anchor, pivot, pos, size);
        b.label = Txt("Label", b.rt, label, 34, true, Cream, TextAnchor.MiddleCenter, false);
        Fill(b.label);
        b.label.rectTransform.offsetMin = new Vector2(0f, -4f);   // Baloo sits a little high in its line box
        b.act = act;
        p.buttons.Add(b);
        return b;
    }

    Sld AddSlider(Panel p, Transform parent, string label, float y, float t, Func<float, string> show, Action<float> set)
    {
        Sld s = new Sld { t = Mathf.Clamp01(t), show = show, set = set };
        Text name = Txt("Name_" + label, parent, label, 30, false, Cream, TextAnchor.MiddleLeft, false);
        Put(name, new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(64f, y), new Vector2(300f, 50f));
        s.hit = Node("Hit_" + label, parent);
        Put(s.hit, new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(340f, y), new Vector2(380f, 56f));
        Image track = Img("Track", s.hit, sPill, new Color(1f, 1f, 1f, 0.18f), true);
        s.track = Put(track, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(350f, 12f));
        Image fill = Img("Fill", s.track, sPill, Gold, true);
        s.fill = fill.rectTransform;
        Image knob = Img("Knob", s.track, sCircle, Cream, false);
        s.knob = knob.rectTransform; s.knob.sizeDelta = new Vector2(30f, 30f);
        s.value = Txt("Value", parent, "", 30, true, Gold, TextAnchor.MiddleRight, false);
        Put(s.value, new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(-64f, y), new Vector2(140f, 50f));
        p.sliders.Add(s);
        Draw(s);
        return s;
    }

    static void Draw(Sld s)
    {
        s.fill.anchorMin = Vector2.zero; s.fill.anchorMax = new Vector2(s.t, 1f); s.fill.offsetMin = Vector2.zero; s.fill.offsetMax = Vector2.zero;
        s.knob.anchorMin = s.knob.anchorMax = new Vector2(s.t, 0.5f); s.knob.anchoredPosition = Vector2.zero;
        s.value.text = s.show(s.t);
    }

    Panel NewPanel(Page which, Transform canvas)
    {
        Panel p = new Panel();
        p.root = Fill(Node("Panel_" + which, canvas)).gameObject;
        p.root.SetActive(false);
        panels[which] = p;
        return p;
    }

    /// <summary>A dimmed screen with a rounded card in the middle.</summary>
    RectTransform Card(Panel p, Vector2 size, string title)
    {
        Fill(Img("Dim", p.root.transform, null, new Color(0.02f, 0.01f, 0.03f, 0.72f), false));
        Image edge = Img("CardEdge", p.root.transform, sRound, new Color(Gold.r, Gold.g, Gold.b, sLeather != null ? 0f : 0.55f), true);
        Put(edge, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, size + new Vector2(6f, 6f));
        Image card = Img("Card", p.root.transform, sLeather != null ? sLeather : sRound, sLeather != null ? Color.white : new Color(Plum.r, Plum.g, Plum.b, 0.97f), true);
        card.pixelsPerUnitMultiplier = 1.4f;
        RectTransform r = Put(card, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, size);
        Text t = Txt("Title", r, title, 58, true, Gold, TextAnchor.MiddleCenter, false);
        Put(t, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -34f), new Vector2(size.x, 80f));
        return r;
    }

    // ------------------------------------------------------------------ build
    void Build()
    {
        fontBold = Resources.Load<Font>("MuseumUI/CormorantGaramond-Bold");
        if (fontBold == null) fontBold = Resources.Load<Font>("MuseumUI/Baloo2_Bold");
        fontBody = Resources.Load<Font>("MuseumUI/CormorantGaramond-SemiBold");
        if (fontBody == null) fontBody = Resources.Load<Font>("MuseumUI/Baloo2_Medium");
        sPlate = Art("Plate", 60f); sPaper = Art("Paper", 110f); sStamp = Art("Stamp", 70f); sKey = Art("Key", 0f); sLeather = Art("Leather", 90f); sInk = Art("Ink", 0f);
        Font fallback = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (fontBold == null) { fontBold = fallback; Debug.LogWarning("MUSEUM_UI font missing: MuseumUI/Baloo2_Bold"); }
        if (fontBody == null) fontBody = fallback;
        sRound = Rounded(64, 22, 0f); sPill = Rounded(72, 32, 0f); sCircle = Rounded(64, 32, 0f); sRing = Rounded(128, 64, 54f); sScrim = Scrim();

        Canvas canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 100;
        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight; scaler.matchWidthOrHeight = 1f;

        BuildHud(transform);
        fadeImage = Img("Fade", transform, null, new Color(0f, 0f, 0f, 0f), false);
        Fill(fadeImage);
        BuildBanner(transform);
        BuildMain(NewPanel(Page.Main, transform));
        BuildPause(NewPanel(Page.Pause, transform));
        BuildSettings(NewPanel(Page.Settings, transform));
        BuildHowTo(NewPanel(Page.HowTo, transform));
        BuildEnding(NewPanel(Page.Ending, transform));
    }

    void BuildHud(Transform canvas)
    {
        RectTransform hud = Fill(Node("HUD", canvas));
        hudGroup = Group(hud, 1f);

        // floor badge, top right
        RectTransform floor = Put(Node("Floor", hud), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-44f, -36f), new Vector2(250f, 150f));
        floorGroup = Group(floor, 0f);
        Image badge = Img("Badge", floor, sPlate != null ? sPlate : sPill, sPlate != null ? Color.white : new Color(Plum.r, Plum.g, Plum.b, 0.82f), true);
        badge.pixelsPerUnitMultiplier = 2.5f;
        Put(badge, new Vector2(1f, 1f), new Vector2(1f, 1f), Vector2.zero, new Vector2(230f, 104f));
        floorText = Txt("FloorText", badge.transform, "KAT 10", 44, true, sPlate != null ? InkDark : Cream, TextAnchor.MiddleCenter, false);
        Fill(floorText); floorText.rectTransform.offsetMin = new Vector2(0f, -4f);
        for (int i = 0; i < 10; i++)
        {
            Image d = Img("Dot" + i, floor, sCircle, Cream, false);
            Put(d, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-(9 - i) * 21f - 14f, -120f), new Vector2(12f, 12f));
            dots.Add(d);
        }

        // crosshair with a ring that fills while E is held
        RectTransform cross = Put(Node("Crosshair", hud), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(64f, 64f));
        crossGroup = Group(cross, 0f);
        Sprite ink = sInk != null ? sInk : sRing;
        ringBack = Img("RingBack", cross, ink, new Color(1f, 1f, 1f, 0f), false);
        Put(ringBack, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(52f, 52f));
        ring = Img("Ring", cross, ink, sInk != null ? InkRed : Gold, false);
        Put(ring, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(52f, 52f));
        ring.type = Image.Type.Filled; ring.fillMethod = Image.FillMethod.Radial360; ring.fillOrigin = (int)Image.Origin360.Top; ring.fillClockwise = true; ring.fillAmount = 0f;
        dot = Img("Dot", cross, sCircle, new Color(Cream.r, Cream.g, Cream.b, 0.9f), false);
        Put(dot, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(7f, 7f));

        // key prompt under the crosshair
        RectTransform prompt = Put(Node("Prompt", hud), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -120f), new Vector2(600f, 56f));
        promptGroup = Group(prompt, 0f);
        cap = Img("KeyCap", prompt, sKey != null ? sKey : sRound, sKey != null ? Color.white : Cream, sKey == null);
        Put(cap, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(60f, 62f));
        capText = Txt("Key", cap.transform, "E", 34, true, sKey != null ? InkDark : Plum, TextAnchor.MiddleCenter, false);
        Fill(capText); capText.rectTransform.offsetMin = new Vector2(0f, -4f);
        promptText = Txt("PromptText", prompt, "", 32, false, Cream, TextAnchor.MiddleLeft, true);
        Put(promptText, new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(500f, 56f));

        // task card, top left
        bool paper = sPaper != null;
        Image hint = Img("Hint", hud, paper ? sPaper : sRound, paper ? Color.white : new Color(Plum.r, Plum.g, Plum.b, 0.86f), true);
        hint.pixelsPerUnitMultiplier = 2.2f;
        Put(hint, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40f, -30f), new Vector2(640f, 214f));
        hintGroup = Group(hint, 0f);
        Text head = Txt("Head", hint.transform, "GÖREV", 28, true, paper ? InkRed : Gold, TextAnchor.UpperLeft, false);
        Put(head, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(44f, -34f), new Vector2(400f, 36f));
        hintText = Txt("Body", hint.transform, "", 29, false, paper ? InkDark : Cream, TextAnchor.UpperLeft, false);
        Put(hintText, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(44f, -72f), new Vector2(552f, 120f));
        hintText.horizontalOverflow = HorizontalWrapMode.Wrap; hintText.lineSpacing = 0.9f;
    }

    void BuildBanner(Transform canvas)
    {
        RectTransform b = Fill(Node("Banner", canvas));
        bannerGroup = Group(b, 0f);
        if (sStamp != null)
        {
            Image stamp = Img("Stamp", b, sStamp, new Color(1f, 1f, 1f, 0.92f), true); stamp.pixelsPerUnitMultiplier = 1.4f;
            Put(stamp, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 6f), new Vector2(1180f, 270f));
        }
        bannerTitle = Txt("Title", b, "", 96, true, Cream, TextAnchor.MiddleCenter, true);
        Put(bannerTitle, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 40f), new Vector2(1600f, 130f));
        bannerSub = Txt("Sub", b, "", 38, false, Gold, TextAnchor.MiddleCenter, true);
        Put(bannerSub, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -56f), new Vector2(1600f, 60f));
    }

    void BuildMain(Panel p)
    {
        Transform r = p.root.transform;
        Image scrim = Img("Scrim", r, sScrim, new Color(0.05f, 0.02f, 0.06f, 0.9f), false);
        RectTransform s = scrim.rectTransform;
        s.anchorMin = Vector2.zero; s.anchorMax = new Vector2(0.66f, 1f); s.offsetMin = Vector2.zero; s.offsetMax = Vector2.zero;
        Text title = Txt("Title", r, GameTitle, 118, true, Cream, TextAnchor.UpperLeft, true);
        Put(title, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(130f, -150f), new Vector2(1100f, 150f));
        Image rule = Img("Rule", r, sPill, Gold, true);
        Put(rule, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(134f, -306f), new Vector2(120f, 8f));
        Text tag = Txt("Tagline", r, Tagline, 36, false, Gold, TextAnchor.UpperLeft, true);
        Put(tag, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(134f, -330f), new Vector2(1000f, 50f));
        string[] names = { "BAŞLA", "NASIL OYNANIR", "AYARLAR", "ÇIKIŞ" };
        Action[] acts = { () => StartPressed = true, () => Show(Page.HowTo), () => Show(Page.Settings), Quit };
        for (int i = 0; i < names.Length; i++)
            AddButton(p, r, names[i], new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(130f, -470f - i * 94f), new Vector2(420f, 76f), acts[i]);
        Text keys = Txt("Keys", r, "W A S D  yürü     ·     Fare  bak     ·     Shift  koş     ·     E  dokun     ·     Esc  duraklat", 24, false, new Color(Cream.r, Cream.g, Cream.b, 0.7f), TextAnchor.LowerLeft, true);
        Put(keys, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(134f, 56f), new Vector2(1400f, 40f));
    }

    void BuildPause(Panel p)
    {
        RectTransform card = Card(p, new Vector2(600f, 640f), "DURAKLATILDI");
        string[] names = { "DEVAM ET", "NASIL OYNANIR", "AYARLAR", "BAŞTAN BAŞLA", "ÇIKIŞ" };
        Action[] acts = { Resume, () => Show(Page.HowTo), () => Show(Page.Settings), () => { Resume(); if (RestartRequested != null) RestartRequested(); }, Quit };
        for (int i = 0; i < names.Length; i++)
            AddButton(p, card, names[i], new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -150f - i * 92f), new Vector2(440f, 74f), acts[i]);
    }

    void BuildSettings(Panel p)
    {
        RectTransform card = Card(p, new Vector2(900f, 560f), "AYARLAR");
        float sens = PlayerPrefs.GetFloat("museum.sens", walker != null ? walker.LookSensitivity : 0.09f);
        float fov = PlayerPrefs.GetFloat("museum.fov", cam != null ? cam.fieldOfView : 70f);
        float vol = PlayerPrefs.GetFloat("museum.volume", 0.8f);
        AddSlider(p, card, "Fare hassasiyeti", -170f, Mathf.InverseLerp(0.03f, 0.25f, sens), t => (Mathf.Lerp(0.03f, 0.25f, t) / 0.09f).ToString("0.0") + "x", t =>
        {
            float v = Mathf.Lerp(0.03f, 0.25f, t);
            if (walker != null) walker.LookSensitivity = v;
            if (intro != null) intro.lookSensitivity = v;
            PlayerPrefs.SetFloat("museum.sens", v);
        });
        AddSlider(p, card, "Görüş açısı", -260f, Mathf.InverseLerp(55f, 95f, fov), t => Mathf.RoundToInt(Mathf.Lerp(55f, 95f, t)) + "°", t =>
        {
            float v = Mathf.Round(Mathf.Lerp(55f, 95f, t));
            if (cam != null) cam.fieldOfView = v;
            PlayerPrefs.SetFloat("museum.fov", v);
        });
        AddSlider(p, card, "Ses", -350f, vol, t => Mathf.RoundToInt(t * 100f) + "%", t =>
        {
            AudioListener.volume = t;
            PlayerPrefs.SetFloat("museum.volume", t);
        });
        foreach (Sld s in p.sliders) s.set(s.t);   // apply the saved values now
        AddButton(p, card, "GERİ", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 44f), new Vector2(300f, 72f), Back);
    }

    void BuildHowTo(Panel p)
    {
        RectTransform card = Card(p, new Vector2(1100f, 700f), "NASIL OYNANIR");
        string body =
            "<color=#FFC257>1</color>   Asansör seni her katta köşke bırakır. Katı dolaş, dikkatle bak.\n" +
            "<color=#FFC257>2</color>   Tuhaf bir şey görürsen yanına git, <color=#FFC257>E</color> tuşunu basılı tutup düzelt.\n" +
            "<color=#FFC257>3</color>   Asansöre dön. Kat temizse <color=#5CE08A>yeşil</color> düğmeye, bir anomaliyi düzelttiysen <color=#FF6B6B>kırmızı</color> düğmeye bas.\n" +
            "<color=#FFC257>4</color>   Yanlış şeye dokunursan ya da yanlış düğmeye basarsan en üst kata dönersin.\n" +
            "<color=#FFC257>5</color>   On katı hatasız inersen sabah olur.";
        Text t = Txt("Body", card, body, 31, false, Cream, TextAnchor.UpperLeft, false);
        Put(t, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -140f), new Vector2(960f, 420f));
        t.horizontalOverflow = HorizontalWrapMode.Wrap; t.lineSpacing = 1.05f;
        AddButton(p, card, "GERİ", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 44f), new Vector2(300f, 72f), Back);
    }

    void BuildEnding(Panel p)
    {
        Transform r = p.root.transform;
        Fill(Img("Dim", r, null, new Color(0.02f, 0.01f, 0.03f, 0.8f), false));
        Text title = Txt("Title", r, "KÖŞK GÜVENDE", 120, true, Cream, TextAnchor.MiddleCenter, true);
        Put(title, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 190f), new Vector2(1600f, 150f));
        Text sub = Txt("Sub", r, "Sabah oldu. Trofeler yerinde, tablolar düz.", 38, false, Gold, TextAnchor.MiddleCenter, true);
        Put(sub, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 84f), new Vector2(1600f, 60f));
        endingStats = Txt("Stats", r, "", 34, true, Cream, TextAnchor.MiddleCenter, true);
        Put(endingStats, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -10f), new Vector2(1600f, 60f));
        AddButton(p, r, "TEKRAR OYNA", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-190f, -150f), new Vector2(340f, 78f), () => AgainPressed = true);
        AddButton(p, r, "ÇIKIŞ", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(190f, -150f), new Vector2(340f, 78f), Quit);
    }

    // ------------------------------------------------------------------ opening and closing
    public void Show(Page next)
    {
        if (next != Page.None && !panels.ContainsKey(next)) return;
        if (next == Page.Settings || next == Page.HowTo) backTo = page == Page.Settings || page == Page.HowTo ? backTo : page;
        foreach (KeyValuePair<Page, Panel> p in panels) p.Value.root.SetActive(p.Key == next);
        bool was = Blocking;
        page = next;
        dragging = null;
        if (next != Page.None) { panels[next].selected = -1; Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
        else if (was) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
        if (Changed != null) Changed();
    }

    public void OpenMain() { StartPressed = false; Show(Page.Main); }

    /// <summary>Leaves the main menu and hands the camera back to the player.</summary>
    public void CloseMain()
    {
        if (cam != null) { cam.transform.localPosition = new Vector3(0f, 1.62f, 0f); cam.transform.localRotation = Quaternion.identity; }
        Show(Page.None);
    }

    public void OpenPause()
    {
        if (paused) return;
        paused = true;
        savedTimeScale = Time.timeScale;
        Time.timeScale = 0f;
        AudioListener.pause = true;
        pausedIntro = intro != null && intro.enabled && !intro.Done;
        if (pausedIntro) intro.enabled = false;
        Show(Page.Pause);
    }

    public void Resume()
    {
        if (!paused) return;
        paused = false;
        Time.timeScale = savedTimeScale;
        AudioListener.pause = false;
        if (pausedIntro && intro != null) intro.enabled = true;
        pausedIntro = false;
        PlayerPrefs.Save();
        Show(Page.None);
    }

    public void OpenEnding(string stats)
    {
        AgainPressed = false;
        endingStats.text = stats;
        Show(Page.Ending);
    }

    public void CloseAll() { if (paused) Resume(); else Show(Page.None); }

    void Back()
    {
        if (page == Page.Pause) Resume();
        else if (page == Page.Settings || page == Page.HowTo) { PlayerPrefs.Save(); Show(backTo); }
    }

    static void Quit()
    {
        PlayerPrefs.Save();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // ------------------------------------------------------------------ what the game tells the HUD
    public void SetFade(float amount) { fadeImage.color = new Color(0f, 0f, 0f, Mathf.Clamp01(amount)); }

    public void SetBanner(string text)
    {
        if (text == shownBanner) return;
        shownBanner = text;
        bannerTarget = text != "" ? 1f : 0f;
        if (text == "") return;
        int cut = text.IndexOf('\n');
        bannerTitle.text = cut < 0 ? text : text.Substring(0, cut);
        bannerSub.text = cut < 0 ? "" : text.Substring(cut + 1);
        bannerGroup.alpha = 1f;
    }

    public void SetFloor(int number, int done, bool visible)
    {
        floorTarget = visible ? 1f : 0f;
        floorDone = done;
        string s = "KAT " + number;
        if (floorText.text != s) floorText.text = s;
    }

    public void SetAim(bool visible, bool aimed, float hold, string key, string label)
    {
        crossTarget = visible ? 1f : 0f;
        aimedNow = aimed;
        ring.fillAmount = Mathf.Clamp01(hold);
        promptTarget = key != "" ? 1f : 0f;
        if (key == "" || (key == shownKey && label == shownLabel)) return;
        shownKey = key; shownLabel = label;
        capText.text = key; promptText.text = label;
        float capWidth = Mathf.Max(52f, capText.preferredWidth + 30f);
        float total = capWidth + 16f + promptText.preferredWidth;
        cap.rectTransform.sizeDelta = new Vector2(capWidth, 52f);
        cap.rectTransform.anchoredPosition = new Vector2(-total * 0.5f + capWidth * 0.5f, 0f);
        promptText.rectTransform.anchoredPosition = new Vector2(-total * 0.5f + capWidth + 16f, 0f);
    }

    public void ShowHint(string text, float seconds) { hintText.text = text; hintTimer = seconds; }

    // ------------------------------------------------------------------ frame
    void Update()
    {
        if (panels.Count == 0) return;   // scripts were recompiled during play: the built menus are gone, nothing to drive
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        Animate(dt);
        Keyboard k = Keyboard.current; Mouse m = Mouse.current;
        if (page == Page.None)
        {
            if (CanPause && k != null && k.escapeKey.wasPressedThisFrame) OpenPause();
            return;
        }
        Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
        if (page == Page.Main) Orbit(dt);
        if (k != null && k.escapeKey.wasPressedThisFrame) { Back(); return; }

        Panel p = panels[page];
        Vector2 mouse = m != null ? m.position.ReadValue() : new Vector2(-1f, -1f);
        bool moved = m != null && m.delta.ReadValue().sqrMagnitude > 0.01f;
        bool click = m != null && m.leftButton.wasPressedThisFrame;

        // sliders
        if (click)
            foreach (Sld s in p.sliders)
                if (RectTransformUtility.RectangleContainsScreenPoint(s.hit, mouse, null)) dragging = s;
        if (dragging != null)
        {
            if (m == null || !m.leftButton.isPressed) dragging = null;
            else if (RectTransformUtility.ScreenPointToLocalPointInRectangle(dragging.track, mouse, null, out Vector2 local))
            {
                Rect r = dragging.track.rect;
                float t = Mathf.InverseLerp(r.xMin, r.xMax, local.x);
                if (!Mathf.Approximately(t, dragging.t)) { dragging.t = t; dragging.set(t); Draw(dragging); }
            }
        }

        // buttons: the mouse picks one when it moves or clicks, the keyboard walks the list
        int hover = -1;
        for (int i = 0; i < p.buttons.Count; i++)
            if (RectTransformUtility.RectangleContainsScreenPoint(p.buttons[i].rt, mouse, null)) hover = i;
        if (hover >= 0 && (moved || click)) p.selected = hover;
        else if (hover < 0 && moved) p.selected = -1;
        if (k != null && p.buttons.Count > 0)
        {
            int step = (k.downArrowKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame ? 1 : 0) - (k.upArrowKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame ? 1 : 0);
            if (step != 0) p.selected = p.selected < 0 ? (step > 0 ? 0 : p.buttons.Count - 1) : (p.selected + step + p.buttons.Count) % p.buttons.Count;
        }
        for (int i = 0; i < p.buttons.Count; i++)
        {
            Btn b = p.buttons[i];
            b.glow = Mathf.MoveTowards(b.glow, i == p.selected ? 1f : 0f, dt * 9f);
            b.bg.color = Color.Lerp(new Color(PlumSoft.r, PlumSoft.g, PlumSoft.b, 0.92f), Gold, b.glow);
            b.label.color = Color.Lerp(Cream, Plum, b.glow);
            b.rt.localScale = Vector3.one * (1f + 0.04f * b.glow);
        }
        bool enter = k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame);
        Btn chosen = null;
        if (click && hover >= 0 && dragging == null) chosen = p.buttons[hover];
        else if (enter && p.selected >= 0) chosen = p.buttons[p.selected];
        if (chosen != null && chosen.act != null) chosen.act();
    }

    /// <summary>Main menu backdrop: the player's own camera drifts slowly around the stag in the middle of the hall.</summary>
    void Orbit(float dt)
    {
        if (cam == null) return;
        orbit += dt * 3.5f;
        Vector3 hall = new Vector3(0f, 0f, 27.95f);
        Vector3 pos = hall + Quaternion.Euler(0f, orbit, 0f) * new Vector3(0f, 0f, 6.5f) + Vector3.up * 3.6f;
        Vector3 look = hall + new Vector3(0f, 3.0f, 0f) - pos;
        cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look) * Quaternion.Euler(0f, -13f, 0f));   // keeps the hero statue right of the menu
    }

    void Animate(float dt)
    {
        hudGroup.alpha = Mathf.MoveTowards(hudGroup.alpha, page == Page.None ? 1f : 0f, dt * 6f);
        floorGroup.alpha = Mathf.MoveTowards(floorGroup.alpha, floorTarget, dt * 3f);
        crossGroup.alpha = Mathf.MoveTowards(crossGroup.alpha, crossTarget, dt * 6f);
        promptGroup.alpha = Mathf.MoveTowards(promptGroup.alpha, promptTarget, dt * 8f);
        bannerGroup.alpha = Mathf.MoveTowards(bannerGroup.alpha, bannerTarget, dt * 2.5f);
        if (hintTimer > 0f && page == Page.None) hintTimer -= dt;
        hintGroup.alpha = Mathf.MoveTowards(hintGroup.alpha, hintTimer > 0f ? 1f : 0f, dt * 2f);

        float aim = aimedNow ? 1f : 0f;
        Color back = ringBack.color; back.a = Mathf.MoveTowards(back.a, aim * 0.3f, dt * 3f); ringBack.color = back;
        float size = Mathf.MoveTowards(dot.rectTransform.sizeDelta.x, aimedNow ? 11f : 7f, dt * 40f);
        dot.rectTransform.sizeDelta = new Vector2(size, size);

        float pulse = 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 4f);
        for (int i = 0; i < dots.Count; i++)
            dots[i].color = i < floorDone ? Gold : i == floorDone ? new Color(Cream.r, Cream.g, Cream.b, pulse) : new Color(Cream.r, Cream.g, Cream.b, 0.25f);
    }

    void OnDestroy()
    {
        if (paused) { Time.timeScale = savedTimeScale; AudioListener.pause = false; }
    }
}
