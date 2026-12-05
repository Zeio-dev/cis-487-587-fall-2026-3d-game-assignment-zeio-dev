using UnityEngine;

/// <summary>
/// A rock thrown by the Cinder Warden's ranged attack. Made in code (no prefab needed): uses one of the
/// Warden's own rubble rocks as its look, tumbles through the air, hurts the player on contact and
/// shatters on walls. Cleans itself up.
/// </summary>
[AddComponentMenu("")]   // spawned by Cinder Warden, not added by hand
public class RockProjectile : MonoBehaviour
{
    float speed, damage, knockback, radius, life, gravity;
    Vector3 velocity, spinAxis;
    Transform player;
    Health playerHealth;
    Rigidbody playerRb;
    GameObject owner;
    static Material trailMat;

    /// <param name="look">An object whose mesh + materials the rock copies (e.g. a RubbleRock). Null = plain rock.</param>
    public static RockProjectile Throw(Vector3 from, Vector3 velocity, float gravity, float damage, float knockback,
                                       float radius, float lifetime, GameObject owner, MeshRenderer look)
    {
        GameObject go;
        if (look && look.TryGetComponent(out MeshFilter mf) && mf.sharedMesh)
        {
            go = new GameObject("Thrown Rock");
            go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = look.sharedMaterials;
            float meshSize = Mathf.Max(mf.sharedMesh.bounds.size.x, mf.sharedMesh.bounds.size.y, mf.sharedMesh.bounds.size.z);
            go.transform.localScale = Vector3.one * (radius * 2f / Mathf.Max(meshSize, 0.01f));
        }
        else
        {
            go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "Thrown Rock";
            Destroy(go.GetComponent<Collider>());
            go.transform.localScale = new Vector3(1.1f, 0.85f, 1f) * radius * 2f;
            var r = go.GetComponent<MeshRenderer>();
            r.material.color = new Color(0.22f, 0.18f, 0.17f);
        }
        go.transform.position = from;
        go.transform.rotation = Random.rotation;

        var trail = go.AddComponent<TrailRenderer>();
        trail.time = 0.2f;
        trail.startWidth = radius * 1.3f;
        trail.endWidth = 0f;
        trail.sharedMaterial = TrailMaterial();
        trail.startColor = new Color(1f, 0.5f, 0.15f, 0.7f);
        trail.endColor = new Color(0.4f, 0.35f, 0.3f, 0f);
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        var rock = go.AddComponent<RockProjectile>();
        rock.velocity = velocity;
        rock.gravity = gravity;
        rock.damage = damage; rock.knockback = knockback; rock.radius = radius; rock.life = lifetime;
        rock.owner = owner;
        rock.spinAxis = Random.onUnitSphere;
        rock.speed = Random.Range(360f, 720f);
        var p = HudUtil.FindPlayer();
        if (p) { rock.player = p.transform; rock.playerHealth = p.GetComponent<Health>(); rock.playerRb = p.GetComponent<Rigidbody>(); }
        return rock;
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        velocity += Vector3.down * gravity * dt;
        Vector3 pos = transform.position;
        Vector3 step = velocity * dt;

        if (player)
        {
            // player counted as a 1.8 m tall capsule
            Vector3 d = player.position - pos;
            float dy = pos.y - player.position.y;
            d.y = 0f;
            if (dy > -0.5f && dy < 2.2f && d.magnitude < radius + 0.5f) { HitPlayer(); return; }
        }

        if (Physics.SphereCast(pos, radius * 0.6f, step.normalized, out RaycastHit hit, step.magnitude, ~0, QueryTriggerInteraction.Ignore)
            && !IsOwnerOrPlayer(hit.collider))
        {
            transform.position = hit.point;
            Shatter();
            return;
        }

        transform.position = pos + step;
        transform.Rotate(spinAxis, speed * dt, Space.World);
        life -= dt;
        if (life <= 0f) Shatter();
    }

    bool IsOwnerOrPlayer(Collider c)
    {
        if (owner && c.transform.IsChildOf(owner.transform)) return true;
        return player && c.transform.IsChildOf(player);
    }

    void HitPlayer()
    {
        Vector3 push = velocity; push.y = 0f; push.Normalize();
        bool landed = !playerHealth || playerHealth.TakeHit(new HitInfo
            { damage = damage, knockback = push * knockback, point = transform.position, source = owner });
        if (landed && playerRb && knockback > 0f)
            playerRb.AddForce(push * knockback + Vector3.up * 1.5f, ForceMode.VelocityChange);
        Shatter();
    }

    void Shatter()
    {
        PlaceholderSparkle.Spawn(transform.position, Vector3.one * radius * 1.5f,
                                 new Color(0.45f, 0.38f, 0.34f), new Color(1f, 0.55f, 0.2f), 25);
        Destroy(gameObject);
    }

    static Material TrailMaterial()
    {
        if (trailMat) return trailMat;
        trailMat = new Material(Shader.Find("Sprites/Default")) { name = "Rock Trail (generated)" };
        return trailMat;
    }
}
