using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Binds the player in white rings of light for a few seconds (can't move or attack). When it ends the rings turn
/// black and seep into the floor; the black pool slides off and the callback gets where it stopped.
/// </summary>
[AddComponentMenu("")]
public class PlayerBind : MonoBehaviour
{
    static readonly List<PlayerBind> active = new List<PlayerBind>();
    float until = -1f;
    bool cancelled;

    public static bool IsBound(GameObject p) => p && p.TryGetComponent(out PlayerBind b) && Time.time < b.until;

    public static void Bind(GameObject player, float seconds, Vector3 arenaCentre, float arenaRadius, Action<Vector3> onSeeped)
    {
        var go = new GameObject("Binding");
        var b = go.AddComponent<PlayerBind>();
        active.Add(b);
        b.StartCoroutine(b.Run(player, seconds, arenaCentre, arenaRadius, onSeeped));
    }

    /// <summary>Ends every binding now (no shadow comes out).</summary>
    public static void CancelAll()
    {
        foreach (var b in active.ToArray()) if (b) b.Cancel();
        active.Clear();
    }

    Transform target;
    PlayerStun stun;
    bool stars, label;

    void Cancel()
    {
        cancelled = true;
        Restore();
        Destroy(gameObject);
    }

    void Restore()
    {
        if (stun) { stun.Clear(); stun.showStars = stars; stun.showLabel = label; stun = null; }
    }

    private void OnDestroy() { active.Remove(this); if (stun) { stun.showStars = stars; stun.showLabel = label; } }

    static LineRenderer Ring(Transform parent)
    {
        var go = new GameObject("Ring");
        go.transform.SetParent(parent, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = false; lr.loop = true; lr.positionCount = 40;
        lr.widthMultiplier = 0.07f;
        lr.material = new Material(Shader.Find("Sprites/Default"));
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        for (int i = 0; i < 40; i++)
        {
            float a = i / 40f * Mathf.PI * 2f;
            lr.SetPosition(i, new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)));
        }
        return lr;
    }

    IEnumerator Run(GameObject player, float seconds, Vector3 arenaCentre, float arenaRadius, Action<Vector3> onSeeped)
    {
        target = player.transform;
        var hp = player.GetComponent<Health>();
        stun = PlayerStun.On(player);
        stars = stun.showStars; label = stun.showLabel;
        stun.showStars = false; stun.showLabel = false;
        stun.Stun(seconds);
        until = Time.time + seconds;

        float[] heights = { 0.35f, 0.95f, 1.5f };
        var rings = new LineRenderer[3];
        for (int i = 0; i < 3; i++) rings[i] = Ring(transform);
        var light = FxUtil.PointLight(transform, Color.white, 4f, 3f);
        light.transform.localPosition = Vector3.up * 1f;
        PlaceholderSparkle.Spawn(target.position + Vector3.up, new Vector3(1.4f, 2f, 1.4f), Color.white, new Color(0.8f, 0.9f, 1f), 60);

        // bound: white rings spin around the player, pulling tight
        for (float t = 0f; t < seconds; t += Time.deltaTime)
        {
            if (cancelled || !target || (hp && hp.IsDead)) { Cancel(); yield break; }
            transform.position = target.position;
            float tight = Mathf.Lerp(0.95f, 0.5f, Mathf.Clamp01(t / 0.35f));
            for (int i = 0; i < 3; i++)
            {
                var r = rings[i].transform;
                r.localPosition = Vector3.up * heights[i];
                r.localScale = Vector3.one * tight * (1f + 0.04f * Mathf.Sin(Time.time * 8f + i));
                r.localRotation = Quaternion.Euler(8f * Mathf.Sin(Time.time * 2f + i), Time.time * (i % 2 == 0 ? 160f : -160f), 0f);
                rings[i].startColor = rings[i].endColor = Color.white;
            }
            if (!stun.IsStunned) stun.Stun(seconds - t);
            yield return null;
        }
        Restore();          // free to move again

        // the rings turn black...
        Vector3 at = target.position;
        for (float t = 0f; t < 0.7f; t += Time.deltaTime)
        {
            float k = t / 0.7f;
            Color c = Color.Lerp(Color.white, new Color(0.02f, 0f, 0.04f), k);
            foreach (var r in rings) r.startColor = r.endColor = c;
            light.color = Color.Lerp(Color.white, AbyssDrakeAI.Purple, k);
            light.intensity = Mathf.Lerp(3f, 1f, k);
            yield return null;
        }
        // ...and seep down into the floor, leaving a black pool
        var pool = FxUtil.Shape(PrimitiveType.Cylinder, "Shadow Pool", transform, FxUtil.Unlit(new Color(0f, 0f, 0f, 0.85f), true)).transform;
        pool.position = at + Vector3.up * 0.03f;
        for (float t = 0f; t < 0.8f; t += Time.deltaTime)
        {
            float k = t / 0.8f;
            for (int i = 0; i < 3; i++)
            {
                var r = rings[i].transform;
                r.position = at + Vector3.up * Mathf.Lerp(heights[i], -0.1f, k * k);
                r.localScale = Vector3.one * Mathf.Lerp(0.5f, 0.9f, k);
            }
            pool.localScale = new Vector3(1.6f, 0.01f, 1.6f) * k;
            yield return null;
        }
        foreach (var r in rings) r.gameObject.SetActive(false);
        PlaceholderSparkle.Spawn(at + Vector3.up * 0.2f, new Vector3(1.4f, 0.3f, 1.4f), AbyssDrakeAI.Purple, Color.black, 30);

        // the pool slides off a few metres (towards the middle of the room)
        Vector3 dir = arenaCentre - at; dir.y = 0f;
        if (dir.magnitude < 1.5f) { dir = target ? -target.forward : Vector3.forward; dir.y = 0f; }
        dir.Normalize();
        Vector3 end = at + dir * 3.5f;
        if (arenaRadius > 0f)
        {
            Vector3 d = end - arenaCentre; d.y = 0f;
            if (d.magnitude > arenaRadius - 2f) end = new Vector3(arenaCentre.x, end.y, arenaCentre.z) + d.normalized * (arenaRadius - 2f);
        }
        end = EnemyFinder.Ground(end, 2f, 4f);
        for (float t = 0f; t < 0.7f; t += Time.deltaTime)
        {
            if (cancelled) yield break;
            pool.position = Vector3.Lerp(at, end, Mathf.SmoothStep(0f, 1f, t / 0.7f)) + Vector3.up * 0.03f;
            light.transform.position = pool.position + Vector3.up * 0.5f;
            yield return null;
        }
        if (cancelled) yield break;
        onSeeped?.Invoke(end);
        for (float t = 0f; t < 0.5f; t += Time.deltaTime) { pool.localScale = new Vector3(1.6f, 0.01f, 1.6f) * (1f - t / 0.5f); light.intensity = 1f - t / 0.5f; yield return null; }
        Destroy(gameObject);
    }

    private void OnGUI()
    {
        if (!target || Time.time >= until || cancelled) return;
        var cam = Camera.main;
        if (!cam) return;
        Vector3 sp = cam.WorldToScreenPoint(target.position + Vector3.up * 2.6f);
        if (sp.z < 0f) return;
        var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = 18 };
        var r = new Rect(sp.x - 80f, Screen.height - sp.y - 15f, 160f, 30f);
        string text = $"BOUND {until - Time.time:0.0}";
        style.normal.textColor = Color.black;
        GUI.Label(new Rect(r.x + 2f, r.y + 2f, r.width, r.height), text, style);
        style.normal.textColor = Color.white;
        GUI.Label(r, text, style);
    }
}

/// <summary>The white orb: drifts after the player; touching them binds them. Walls, a shield or a dodge stop it.</summary>
[AddComponentMenu("")]
public class BindingOrb : MonoBehaviour
{
    Transform target;
    Vector3 velocity;
    float speed, homing, life = 3f;
    Health owner;
    Action<bool> done;
    bool finished;

    public static void Fire(Vector3 from, Transform target, float speed, float homingDegrees, Health owner, Action<bool> done)
    {
        var go = new GameObject("White Orb");
        go.transform.position = from;
        var o = go.AddComponent<BindingOrb>();
        o.target = target; o.speed = speed; o.homing = homingDegrees; o.owner = owner; o.done = done;
        Vector3 aim = target ? target.position + Vector3.up * 1f - from : Vector3.forward;
        o.velocity = aim.normalized * speed;

        FxUtil.Shape(PrimitiveType.Sphere, "Core", go.transform, FxUtil.Glowing(Color.white, 3f)).transform.localScale = Vector3.one * 0.55f;
        FxUtil.Shape(PrimitiveType.Sphere, "Halo", go.transform, FxUtil.Unlit(new Color(0.85f, 0.92f, 1f, 0.3f), true)).transform.localScale = Vector3.one * 0.95f;
        FxUtil.PointLight(go.transform, Color.white, 6f, 4f);
        var trail = go.AddComponent<TrailRenderer>();
        trail.time = 0.4f; trail.widthMultiplier = 0.45f;
        trail.material = new Material(Shader.Find("Sprites/Default"));
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.7f, 0.8f, 1f), 1f) },
                  new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
        trail.colorGradient = g;
        trail.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);
    }

    private void Update()
    {
        if (finished) return;
        float dt = Time.deltaTime;
        life -= dt;
        if (life <= 0f || !owner || owner.IsDead) { Finish(false, true); return; }

        if (target)
        {
            Vector3 want = target.position + Vector3.up * 1f - transform.position;
            velocity = Vector3.RotateTowards(velocity, want.normalized * speed, homing * Mathf.Deg2Rad * dt, 0f);

            // reached the player?
            if (want.magnitude < 1.05f)
            {
                var h = target.GetComponent<Health>();
                if (!h || h.IsDead) { Finish(false, true); return; }
                if (h.IsInvulnerable) { homing = 0f; target = null; return; }           // dodged through it: it flies on
                var hit = new HitInfo { damage = 0.01f, point = transform.position, source = owner.gameObject };
                if (h.Blocker != null && h.Blocker(hit)) { Finish(false, true); return; }  // the shield stopped it
                Finish(true, false);
                return;
            }
        }

        Vector3 step = velocity * dt;
        if (Physics.SphereCast(transform.position, 0.25f, step.normalized, out RaycastHit wall, step.magnitude, ~0, QueryTriggerInteraction.Ignore))
        {
            bool mine = owner && wall.collider.transform.IsChildOf(owner.transform);
            bool isPlayer = target && wall.collider.transform.IsChildOf(target);
            if (!mine && !isPlayer) { transform.position = wall.point; Finish(false, true); return; }
        }
        transform.position += step;
    }

    void Finish(bool hit, bool shatter)
    {
        finished = true;
        if (shatter) PlaceholderSparkle.Spawn(transform.position, Vector3.one * 0.8f, Color.white, new Color(0.7f, 0.8f, 1f), 40);
        done?.Invoke(hit);
        Destroy(gameObject);
    }
}
