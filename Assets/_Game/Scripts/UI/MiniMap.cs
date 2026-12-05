using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// Round mini map in the corner. A second camera looks straight down on the player and draws into
/// Map Image; the player arrow in the middle turns to face the way you move, and enemies show as dots
/// (clamped to the rim when they're off the map). The map turns with the Top Down Camera so "up" on the
/// map is "up" on screen.
/// Built by Game HUD (Add Component > UI > Game HUD). The camera is made when the game starts.
/// </summary>
[AddComponentMenu("UI/Mini Map")]
public class MiniMap : MonoBehaviour
{
    [Tooltip("Left empty = the Player.")]
    public Transform player;

    [Header("View")]
    [Tooltip("How many metres across the map shows.")]
    [Min(5f)] public float viewSize = 30f;
    [Tooltip("View Size used when zoomed out (the menu button toggles it).")]
    [Min(5f)] public float zoomedOutViewSize = 60f;
    [Tooltip("How high above the player the map camera sits.")]
    [Min(5f)] public float cameraHeight = 40f;
    [Tooltip("Colour where there's nothing (outside the dungeon).")]
    public Color backgroundColor = new Color(0.55f, 0.36f, 0.16f);
    [Tooltip("Tint over the map picture.")]
    public Color mapTint = Color.white;
    [Tooltip("Layers the map camera draws. Untick ones you don't want on the map.")]
    public LayerMask visibleLayers = ~(1 << 5);   // everything except UI
    [Tooltip("Turn the map with the Top Down Camera so it matches the screen.")]
    public bool turnWithCamera = true;
    [Range(128, 1024)] public int resolution = 512;

    [Header("Markers")]
    public Color playerColor = new Color(0.95f, 0.15f, 0.2f);
    public bool showEnemies = true;
    public Sprite enemySprite;
    public Color enemyColor = new Color(0.25f, 0.6f, 1f);
    [Min(4f)] public float enemyMarkerSize = 22f;
    [Tooltip("Colour for bosses (anything in MiniMap.Tracked, e.g. the Cinder Warden).")]
    public Color bossColor = new Color(1f, 0.55f, 0.1f);

    /// <summary>Extra things to show as (bigger) markers. Bosses add themselves here.</summary>
    public static readonly List<Transform> Tracked = new List<Transform>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Tracked.Clear();

    [Header("Parts (set up by Game HUD)")]
    public RawImage mapImage;
    public RectTransform playerMarker;
    public RectTransform markerLayer;

    Camera mapCam;
    RenderTexture rt;
    Rigidbody playerRb;
    TopDownCamera topDown;
    float facingYaw;
    bool zoomedOut;
    readonly List<Image> enemyMarkers = new List<Image>();

    public Camera MapCamera => mapCam;

    private void Start()
    {
        if (!player)
        {
            var p = HudUtil.FindPlayer();
            if (p) player = p.transform;
            else { Debug.LogWarning("[Mini Map] Couldn't find the player (tag it 'Player').", this); enabled = false; return; }
        }
        playerRb = player.GetComponent<Rigidbody>();
        topDown = FindAnyObjectByType<TopDownCamera>();
        if (playerMarker && playerMarker.TryGetComponent(out Image pm)) pm.color = playerColor;

        rt = new RenderTexture(resolution, resolution, 16) { name = "MiniMap" };
        var go = new GameObject("MiniMap Camera");
        mapCam = go.AddComponent<Camera>();
        mapCam.orthographic = true;
        mapCam.orthographicSize = viewSize * 0.5f;
        mapCam.clearFlags = CameraClearFlags.SolidColor;
        mapCam.targetTexture = rt;
        mapCam.depth = -50;
        mapCam.nearClipPlane = 0.3f;
        mapCam.allowHDR = false;
        mapCam.allowMSAA = false;
        var urp = mapCam.GetUniversalAdditionalCameraData();
        urp.renderShadows = false;
        urp.renderPostProcessing = false;

        if (mapImage) mapImage.texture = rt;
        LateUpdate();
    }

    private void OnDestroy()
    {
        if (mapCam) Destroy(mapCam.gameObject);
        if (rt) { rt.Release(); Destroy(rt); }
    }

    /// <summary>Switches between View Size and Zoomed Out View Size (hooked to the menu button).</summary>
    public void ToggleZoom() => zoomedOut = !zoomedOut;

    private void LateUpdate()
    {
        if (!player || !mapCam) return;

        float size = zoomedOut ? zoomedOutViewSize : viewSize;
        float yaw = turnWithCamera && topDown ? topDown.yaw : 0f;

        mapCam.orthographicSize = Mathf.Lerp(mapCam.orthographicSize, size * 0.5f, 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime));
        mapCam.backgroundColor = backgroundColor;
        mapCam.cullingMask = visibleLayers;
        mapCam.farClipPlane = cameraHeight + 50f;
        mapCam.transform.SetPositionAndRotation(player.position + Vector3.up * cameraHeight, Quaternion.Euler(90f, yaw, 0f));
        if (mapImage) mapImage.color = mapTint;

        // player arrow: point where the player is moving
        Vector3 v = playerRb ? playerRb.linearVelocity : Vector3.zero;
        v.y = 0f;
        if (v.sqrMagnitude > 0.25f) facingYaw = Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
        if (playerMarker) playerMarker.localEulerAngles = new Vector3(0f, 0f, -(facingYaw - yaw));

        UpdateEnemies(yaw);
    }

    void UpdateEnemies(float yaw)
    {
        int used = 0;
        if (showEnemies && markerLayer)
        {
            float radius = markerLayer.rect.width * 0.5f;
            float pxPerMetre = markerLayer.rect.width / (mapCam.orthographicSize * 2f);
            Quaternion toMap = Quaternion.Euler(0f, -yaw, 0f);

            void Place(Transform e, Color color, float size)
            {
                Vector3 d = toMap * (e.position - player.position);
                var pos = new Vector2(d.x, d.z) * pxPerMetre;
                float edge = radius - size * 0.6f;
                bool offMap = pos.magnitude > edge;
                if (offMap) pos = pos.normalized * edge;

                Image m = Marker(used++);
                m.rectTransform.anchoredPosition = pos;
                m.rectTransform.sizeDelta = Vector2.one * size;
                m.rectTransform.localEulerAngles = new Vector3(0f, 0f, -(e.eulerAngles.y - yaw));
                if (offMap) color.a *= 0.55f;
                m.color = color;
            }

            foreach (var e in EnemyAI.Active)
                if (e && e.isActiveAndEnabled) Place(e.transform, enemyColor, enemyMarkerSize);
            foreach (var r in Rockling.All)
                if (r && r.isActiveAndEnabled) Place(r.transform, enemyColor, enemyMarkerSize);
            foreach (var t in Tracked)
                if (t && t.gameObject.activeInHierarchy) Place(t, bossColor, enemyMarkerSize * 1.5f);
        }
        for (int i = used; i < enemyMarkers.Count; i++) enemyMarkers[i].enabled = false;
    }

    Image Marker(int i)
    {
        while (enemyMarkers.Count <= i)
        {
            var go = new GameObject("Enemy Marker", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(markerLayer, false);
            var img = go.GetComponent<Image>();
            img.sprite = enemySprite;
            img.raycastTarget = false;
            img.rectTransform.sizeDelta = Vector2.one * enemyMarkerSize;
            enemyMarkers.Add(img);
        }
        enemyMarkers[i].enabled = true;
        return enemyMarkers[i];
    }
}
