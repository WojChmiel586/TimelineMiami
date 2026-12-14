// =============================================================================
// ProjectileViews.cs  --  DRAWS THE REAL BULLETS  (new in v2)
// =============================================================================
// Bullets appear and disappear constantly, so unlike actors they can't each have
// a hand-attached view. This manager keeps one small sphere per bullet, matched
// up by the bullet's sim ID:
//   * ID seen for the first time  -> create a sphere
//   * ID still in the sim         -> move it (interpolated, like ActorView)
//   * ID gone from the sim        -> destroy its sphere
// Stable IDs are why ProjectileState has an Id field: list positions shift
// whenever a bullet is removed, so the index can't identify a bullet.
// =============================================================================

using System.Collections.Generic;
using UnityEngine;

public class ProjectileViews : MonoBehaviour
{
    class Bullet
    {
        public GameObject Go;
        public Vector2 Prev;
        public Vector2 Curr;
        public bool Seen;   // scratch flag used while syncing
    }

    readonly Dictionary<int, Bullet> bullets = new Dictionary<int, Bullet>();
    readonly List<int> staleIds = new List<int>();

    GameController game;
    WorldState lastWorld;
    int lastTick = -1;

    void Awake() { game = GetComponent<GameController>(); }

    void LateUpdate()
    {
        WorldState w = game.World;
        if (w == null) return;

        // The level was restarted: the old bullets belong to a world that no longer exists.
        if (w != lastWorld)
        {
            ClearAll();
            lastWorld = w;
            lastTick = -1;
        }

        if (w.Tick != lastTick)
        {
            SyncToSim(w);
            lastTick = w.Tick;
        }

        foreach (Bullet b in bullets.Values)
        {
            Vector2 p = Vector2.Lerp(b.Prev, b.Curr, game.Alpha);
            b.Go.transform.position = Coords.ToWorld(p, 1f);
        }
    }

    void SyncToSim(WorldState w)
    {
        foreach (Bullet b in bullets.Values) b.Seen = false;

        for (int i = 0; i < w.Projectiles.Count; i++)
        {
            ProjectileState p = w.Projectiles[i];

            if (bullets.TryGetValue(p.Id, out Bullet existing))
            {
                existing.Prev = existing.Curr;
                existing.Curr = p.Pos;
                existing.Seen = true;
            }
            else
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = "Bullet " + p.Id;
                go.transform.localScale = Vector3.one * 0.22f;
                go.GetComponent<Renderer>().material.color = new Color(1f, 0.85f, 0.1f);
                Destroy(go.GetComponent<Collider>());

                bullets[p.Id] = new Bullet { Go = go, Prev = p.Pos, Curr = p.Pos, Seen = true };
            }
        }

        // Remove views whose bullet no longer exists in the sim.
        // (Collect IDs first: you can't remove from a Dictionary while looping over it.)
        staleIds.Clear();
        foreach (var kv in bullets)
            if (!kv.Value.Seen) staleIds.Add(kv.Key);

        foreach (int id in staleIds)
        {
            Destroy(bullets[id].Go);
            bullets.Remove(id);
        }
    }

    void ClearAll()
    {
        foreach (Bullet b in bullets.Values) Destroy(b.Go);
        bullets.Clear();
    }
}
