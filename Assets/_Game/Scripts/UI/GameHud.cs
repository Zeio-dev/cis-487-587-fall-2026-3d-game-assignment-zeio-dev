using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// Builds the whole HUD from the mock-up in one go. Make an empty GameObject called "HUD" and
/// Add Component > UI > Game HUD. It creates (and saves in the scene, so you can move/resize/restyle it):
///   - Portrait (bottom-left)         - drag your character picture into Portrait > Picture
///   - Status Panel: hearts + segmented magic meter under the portrait
///   - Skills: three round skill buttons (bottom-right): the ultimate abilities, keys 1 / 2 / 3
///   - (while playing) control tips that pop up as the battle goes on, and the Esc pause menu with all controls
///   - Mini Map (top-right) with a menu button that zooms the map in/out
/// Placeholder art lives in Assets/_Game/UI/Art/Placeholders: swap sprites on the Images / components,
/// or overwrite those PNGs with your own art of the same name.
/// Right-click the component title > Rebuild HUD to start over (deletes the HUD's children).
/// </summary>
[AddComponentMenu("UI/Game HUD")]
[DisallowMultipleComponent]
public class GameHud : MonoBehaviour
{
    [Header("Built parts (filled in automatically)")]
    public Image portrait;
    public HeartHealthBar hearts;
    public MagicMeterBar magicMeter;
    public SkillButton[] skills = new SkillButton[0];
    public MiniMap miniMap;

    public UltimateMeterBar ultimateMeter;

    static readonly string[] PartNames = { "Portrait", "Status Panel", "Ultimate Meter", "Skills", "Mini Map" };

    static readonly (string name, float cost, float cooldown, Color color)[] DefaultSkills =
    {
        ("Skill 1", 10f, 3f,  new Color(1f, 0.62f, 0.25f)),
        ("Skill 2", 25f, 6f,  new Color(0.40f, 0.80f, 1f)),
        ("Skill 3", 50f, 12f, new Color(0.80f, 0.50f, 1f)),
    };

    private void Awake()
    {
        if (!transform.Find("Status Panel")) Build();   // e.g. added from code at runtime
        else if (!transform.Find("Ultimate Meter")) { BuildUltimate(); ultimateMeter = GetComponentInChildren<UltimateMeterBar>(true); }  // HUDs made before the ultimate existed
        if (Application.isPlaying)
        {
            ControlHints.Ensure(transform);    // control tips that pop up as the battle goes on
            DeathScreen.Ensure(transform);     // "YOU DIED" + respawn prompt
            ExitScreen.Ensure(transform);      // shown after the exit portal (your PNG)
            PauseMenu.Ensure(transform);       // Esc: pause + the full controls list (made last: drawn on top)
        }
    }

#if UNITY_EDITOR
    private void Reset()
    {
        UnityEditor.EditorApplication.delayCall += () => { if (this) Build(); };
    }
#endif

    [ContextMenu("Rebuild HUD")]
    void Rebuild()
    {
        foreach (string n in PartNames)
        {
            var t = transform.Find(n);
            if (!t) continue;
#if UNITY_EDITOR
            if (!Application.isPlaying) { UnityEditor.Undo.DestroyObjectImmediate(t.gameObject); continue; }
#endif
            Destroy(t.gameObject);
        }
        Build();
    }

    void Build()
    {
        // ---------- canvas
        gameObject.layer = 5; // UI
        var canvas = GetOrAdd<Canvas>(gameObject);
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;
        var scaler = GetOrAdd<CanvasScaler>(gameObject);
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        GetOrAdd<GraphicRaycaster>(gameObject);
        EnsureEventSystem();

        // ---------- player needs Health (hearts) and Player Magic (meter + skills)
        Health health = null;
        PlayerMagic magic = null;
        var player = HudUtil.FindPlayer();
        if (player)
        {
            health = GetOrAdd<Health>(player);
            magic = GetOrAdd<PlayerMagic>(player);
            Record(magic);
            magic.showBar = false;
        }
        else Debug.LogWarning("[Game HUD] No player found; tag it 'Player'. The HUD will look again when the game starts.", this);

        if (!transform.Find("Portrait")) BuildPortrait();
        if (!transform.Find("Status Panel")) BuildStatusPanel(health, magic);
        if (!transform.Find("Ultimate Meter")) BuildUltimate();
        if (!transform.Find("Skills")) BuildSkills();
        if (!transform.Find("Mini Map")) BuildMiniMap();

        portrait = Find<Image>("Portrait/Picture");
        hearts = GetComponentInChildren<HeartHealthBar>(true);
        magicMeter = GetComponentInChildren<MagicMeterBar>(true);
        ultimateMeter = GetComponentInChildren<UltimateMeterBar>(true);
        skills = GetComponentsInChildren<SkillButton>(true);
        miniMap = GetComponentInChildren<MiniMap>(true);
        Record(this);

#if UNITY_EDITOR
        if (!Application.isPlaying)
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
#endif
    }

    // ======================================================================== parts
    void BuildPortrait()
    {
        var root = Box("Portrait", transform, Vector2.zero, new Vector2(48, 142), new Vector2(220, 220));
        var pic = Stretch("Picture", root, 4f);
        AddImage(pic, HudArt.PortraitPlaceholder, Color.white);
        var frame = Stretch("Frame", root, 0f);
        var img = AddImage(frame, HudArt.PortraitFrame, Color.white);
        img.type = Image.Type.Sliced;
        img.fillCenter = false;
        Created(root);
    }

    void BuildStatusPanel(Health health, PlayerMagic magic)
    {
        var panel = Box("Status Panel", transform, Vector2.zero, new Vector2(40, 24), new Vector2(620, 118));
        var bg = AddImage(panel, HudArt.Panel, Color.white);
        bg.type = Image.Type.Sliced;

        // hearts row along the top
        var heartsRt = NewRect("Hearts", panel);
        heartsRt.anchorMin = new Vector2(0, 1); heartsRt.anchorMax = new Vector2(1, 1);
        heartsRt.pivot = new Vector2(0, 1);
        heartsRt.offsetMin = new Vector2(16, -62); heartsRt.offsetMax = new Vector2(-16, -12);
        var hb = heartsRt.gameObject.AddComponent<HeartHealthBar>();
        hb.health = health;
        hb.fullHeart = HudArt.HeartFull;
        hb.halfHeart = HudArt.HeartHalf;
        hb.emptyHeart = HudArt.HeartEmpty;
        hb.heartSize = 46f;
        hb.spacing = 2f;
        hb.Refresh();

        // segmented meter along the bottom
        var meterRt = NewRect("Magic Meter", panel);
        meterRt.anchorMin = new Vector2(0, 0); meterRt.anchorMax = new Vector2(1, 0);
        meterRt.pivot = new Vector2(0, 0);
        meterRt.offsetMin = new Vector2(16, 16); meterRt.offsetMax = new Vector2(-16, 42);
        var mb = meterRt.gameObject.AddComponent<MagicMeterBar>();
        mb.magic = magic;
        mb.segmentBack = HudArt.MeterBack;
        mb.segmentFill = HudArt.MeterFill;
        mb.Rebuild();

        Created(panel);
    }

    // third meter: a long bar just above the hearts / magic panel, right of the portrait
    void BuildUltimate()
    {
        var root = Box("Ultimate Meter", transform, Vector2.zero, new Vector2(284, 150), new Vector2(376, 32));
        var bar = root.gameObject.AddComponent<UltimateMeterBar>();
        bar.Build();
        Created(root);
    }

    void BuildSkills()
    {
        const float size = 120f, step = 210f;
        int n = DefaultSkills.Length;
        var root = Box("Skills", transform, new Vector2(1, 0), new Vector2(-50, 50),
                       new Vector2(size + step * (n - 1), size));

        for (int i = 0; i < n; i++)
        {
            var (skillName, cost, cooldown, color) = DefaultSkills[i];
            var b = NewRect(skillName, root);
            b.anchorMin = b.anchorMax = new Vector2(0, 0.5f);
            b.sizeDelta = new Vector2(size, size);
            b.anchoredPosition = new Vector2(size * 0.5f + step * i, 0);
            var baseImg = AddImage(b, HudArt.SkillBase, Color.white, raycast: true);
            var button = b.gameObject.AddComponent<Button>();
            button.targetGraphic = baseImg;
            button.transition = Selectable.Transition.None;
            button.navigation = new Navigation { mode = Navigation.Mode.None };

            var icon = AddImage(Stretch("Icon", b, 26f), HudArt.SkillIcon, color);
            icon.preserveAspect = true;

            var cd = AddImage(Stretch("Cooldown", b, 6f), HudArt.Circle, new Color(0f, 0f, 0f, 0.6f));
            cd.type = Image.Type.Filled;
            cd.fillMethod = Image.FillMethod.Radial360;
            cd.fillOrigin = (int)Image.Origin360.Top;
            cd.fillClockwise = false;
            cd.fillAmount = 0f;

            AddImage(Stretch("Frame", b, -10f), HudArt.SkillFrame, Color.white);

            var cdText = AddText(Stretch("Cooldown Text", b, 0f), 46, TextAnchor.MiddleCenter, Color.white);
            var keyText = AddText(Corner("Key", b, new Vector2(0, 0), new Vector2(-4, -4), new Vector2(40, 40)),
                                  26, TextAnchor.MiddleCenter, Color.white);
            var costText = AddText(Corner("Cost", b, new Vector2(1, 1), new Vector2(6, 6), new Vector2(50, 34)),
                                   22, TextAnchor.MiddleCenter, Color.white);

            var s = b.gameObject.AddComponent<SkillButton>();
            s.skillName = skillName;
            s.skillSlot = i;
            s.fallbackKey = KeyCode.Alpha1 + i;
            s.magicCost = cost;
            s.cooldown = cooldown;
            s.readyTint = color;
            s.effectColor = color;
            s.icon = icon;
            s.cooldownOverlay = cd;
            s.cooldownText = cdText;
            s.keyLabel = keyText;
            s.costLabel = costText;
            keyText.text = (i + 1).ToString();
            costText.text = Mathf.RoundToInt(cost).ToString();
        }
        Created(root);
    }

    void BuildMiniMap()
    {
        var root = Box("Mini Map", transform, new Vector2(1, 1), new Vector2(-40, -40), new Vector2(280, 280));

        var maskRt = Stretch("Map Mask", root, 16f);
        AddImage(maskRt, HudArt.Circle, Color.white);
        maskRt.gameObject.AddComponent<Mask>().showMaskGraphic = false;

        var mapRt = Stretch("Map", maskRt, 0f);
        var raw = mapRt.gameObject.AddComponent<RawImage>();
        raw.raycastTarget = false;
        raw.color = new Color(0.55f, 0.36f, 0.16f);          // shows until the game starts

        var markers = Stretch("Markers", maskRt, 0f);

        var arrow = NewRect("Player Marker", maskRt);
        arrow.sizeDelta = new Vector2(38, 38);
        var arrowImg = AddImage(arrow, HudArt.MarkerArrow, new Color(0.95f, 0.15f, 0.2f));
        arrowImg.preserveAspect = true;

        AddImage(Stretch("Glass", root, 0f), HudArt.MapGlass, Color.white);
        AddImage(Stretch("Frame", root, 0f), HudArt.MapFrame, Color.white);

        var mm = root.gameObject.AddComponent<MiniMap>();
        mm.mapImage = raw;
        mm.playerMarker = arrow;
        mm.markerLayer = markers;
        mm.enemySprite = HudArt.MarkerArrow;

        var menu = Corner("Menu Button", root, new Vector2(1, 1), new Vector2(4, 4), new Vector2(60, 60));
        var menuImg = AddImage(menu, HudArt.MenuIcon, Color.white, raycast: true);
        var btn = menu.gameObject.AddComponent<Button>();
        btn.targetGraphic = menuImg;
        btn.navigation = new Navigation { mode = Navigation.Mode.None };
#if UNITY_EDITOR
        if (!Application.isPlaying) UnityEditor.Events.UnityEventTools.AddPersistentListener(btn.onClick, mm.ToggleZoom);
        else
#endif
            btn.onClick.AddListener(mm.ToggleZoom);

        Created(root);
    }

    // ======================================================================== helpers
    static void EnsureEventSystem()
    {
        if (FindAnyObjectByType<EventSystem>(FindObjectsInactive.Include)) return;
        var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        Created(es.transform);
    }

    static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform)) { layer = 5 };
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    // fixed-size box anchored to a screen corner
    static RectTransform Box(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        var rt = NewRect(name, parent);
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = anchor;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return rt;
    }

    // fills the parent, shrunk by inset on every side (negative = grows past it)
    static RectTransform Stretch(string name, Transform parent, float inset)
    {
        var rt = NewRect(name, parent);
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(inset, inset);
        rt.offsetMax = new Vector2(-inset, -inset);
        return rt;
    }

    // small box sitting on a corner of the parent, pushed outward by "out"
    static RectTransform Corner(string name, Transform parent, Vector2 corner, Vector2 outward, Vector2 size)
    {
        var rt = NewRect(name, parent);
        rt.anchorMin = rt.anchorMax = rt.pivot = corner;
        rt.sizeDelta = size;
        rt.anchoredPosition = new Vector2(corner.x > 0.5f ? outward.x : -outward.x, corner.y > 0.5f ? outward.y : -outward.y);
        return rt;
    }

    static Image AddImage(RectTransform rt, Sprite sprite, Color color, bool raycast = false)
    {
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        img.raycastTarget = raycast;
        return img;
    }

    static Text AddText(RectTransform rt, int size, TextAnchor align, Color color)
    {
        var t = rt.gameObject.AddComponent<Text>();
        t.font = HudUtil.Font;
        t.fontSize = size;
        t.fontStyle = FontStyle.Bold;
        t.alignment = align;
        t.color = color;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        var outline = rt.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
        outline.effectDistance = new Vector2(2f, -2f);
        return t;
    }

    T Find<T>(string path) where T : Component
    {
        var t = transform.Find(path);
        return t ? t.GetComponent<T>() : null;
    }

    static T GetOrAdd<T>(GameObject go) where T : Component
    {
        if (go.TryGetComponent(out T existing)) return existing;
#if UNITY_EDITOR
        if (!Application.isPlaying) return UnityEditor.Undo.AddComponent<T>(go);
#endif
        return go.AddComponent<T>();
    }

    static void Created(Transform t)
    {
#if UNITY_EDITOR
        if (!Application.isPlaying) UnityEditor.Undo.RegisterCreatedObjectUndo(t.gameObject, "Build HUD");
#endif
    }

    static void Record(Object o)
    {
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            UnityEditor.Undo.RecordObject(o, "Build HUD");
            UnityEditor.EditorUtility.SetDirty(o);
        }
#endif
    }
}
