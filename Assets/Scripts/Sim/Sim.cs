// =============================================================================
// Sim.cs  --  THE RULES OF THE WORLD  (v2: AI, shooting, bullets)
// =============================================================================
// Step() is now a pipeline of PHASES, always in the same fixed order:
//
//   A. DECIDE   every actor decides what to do this tick (fire? notice?)
//   B. MOVE     every actor moves along its path
//   C. BULLETS  every bullet flies, and may hit a wall or an actor
//   D. BOOKKEEP tick counter, plan time cap
//
// WHY SEPARATE LOOPS instead of "do everything for actor 0, then actor 1"?
// Fairness and determinism. If actor 0 moved before actor 1 decided, actor 1
// would react to actor 0's NEW position while actor 0 reacted to actor 1's OLD
// one. Splitting the tick into phases means everyone decides from the same
// snapshot of the world ("start of tick"). Order inside a phase (index order)
// still matters a little, but it's fixed, so it's always the same.
// =============================================================================

using System.Collections.Generic;
using UnityEngine;

public static class Sim
{
    public static void Step(WorldState w)
    {
        // ---------------------------------------------------------------
        // PHASE A: DECIDE
        // ---------------------------------------------------------------
        // Why 'for' and not 'foreach'? Two separate reasons, both about structs in a List:
        //   1. The foreach loop variable is a read-only COPY, so you can't modify it.
        //   2. Even if you wrote the modified copy back with w.Actors[i] = a, List<T>
        //      bumps an internal version counter on every write, and foreach throws
        //      "Collection was modified" on its next iteration.
        // A 'for' loop has neither problem: copy out, modify, write back.
        for (int i = 0; i < w.Actors.Count; i++)
        {
            ActorState a = w.Actors[i];
            if (!a.Alive) continue;

            if (a.Cooldown > 0) a.Cooldown--;

            if (a.IsAI) RunEnemyAI(w, ref a);
            else        FireCommandedShots(w, ref a);

            w.Actors[i] = a;
        }

        // ---------------------------------------------------------------
        // PHASE B: MOVE
        // ---------------------------------------------------------------
        for (int i = 0; i < w.Actors.Count; i++)
        {
            ActorState a = w.Actors[i];
            if (!a.Alive) continue;

            MoveAlongPath(ref a, w.Walls);
            w.Actors[i] = a;
        }

        // ---------------------------------------------------------------
        // PHASE C: BULLETS
        // ---------------------------------------------------------------
        // We loop BACKWARDS so that RemoveAt(i) never shifts an element we haven't
        // visited yet. (Removing while looping forwards would skip items.)
        for (int i = w.Projectiles.Count - 1; i >= 0; i--)
        {
            ProjectileState p = w.Projectiles[i];

            // The bullet sweeps a SEGMENT this tick, from Pos to Pos + Dir * stepLen.
            // We ask "what is the first thing along that segment?" instead of just
            // teleporting to the end and checking overlap. That way a fast bullet can
            // never skip over a thin wall or a small target ("tunnelling").
            float stepLen = p.Speed * SimConfig.Dt;
            float tBest = stepLen;   // distance to the nearest thing hit so far
            int hitActor = -1;
            bool hitWall = false;

            float tWall = RaycastWalls(w.Walls, p.Pos, p.Dir, stepLen);
            if (tWall < tBest) { tBest = tWall; hitWall = true; }

            for (int j = 0; j < w.Actors.Count; j++)
            {
                ActorState target = w.Actors[j];
                if (!target.Alive || target.Team == p.OwnerTeam) continue;   // no friendly fire

                // Passing tBest as the max distance means we only accept actors
                // CLOSER than whatever we already hit (e.g. a wall in front of them).
                if (RayVsCircle(p.Pos, p.Dir, target.Pos, target.Radius, tBest, out float tActor) && tActor < tBest)
                {
                    tBest = tActor;
                    hitActor = j;
                    hitWall = false;
                }
            }

            if (hitActor >= 0)
            {
                ApplyDamage(w, hitActor, SimConfig.BulletDamage);
                w.Projectiles.RemoveAt(i);
            }
            else if (hitWall)
            {
                w.Events.Add(new SimEvent(w.Tick, SimEventType.WallImpact, p.Pos + p.Dir * tBest));
                w.Projectiles.RemoveAt(i);
            }
            else
            {
                p.Pos += p.Dir * stepLen;
                p.TicksLeft--;
                if (p.TicksLeft <= 0) w.Projectiles.RemoveAt(i);
                else                  w.Projectiles[i] = p;
            }
        }

        // ---------------------------------------------------------------
        // PHASE D: BOOKKEEPING
        // ---------------------------------------------------------------
        w.Tick++;

        if (w.Tick >= w.PlanEndTick)
            CancelAllPlans(w);
    }

    // -------------------------------------------------------------------------
    // TURN-LENGTH RULES (used by BOTH the real game loop and the preview)
    // -------------------------------------------------------------------------

    /// <summary>Does any living actor still have a path to walk or a shot to fire?</summary>
    public static bool AnyActorBusy(WorldState w)
    {
        for (int i = 0; i < w.Actors.Count; i++)
            if (w.Actors[i].Alive && w.Actors[i].HasPlan) return true;
        return false;
    }

    /// <summary>
    /// "Should the world pause for planning now?"  The action is over when:
    ///   * something dramatic happened (Interrupt), or
    ///   * the hard time limit passed, or
    ///   * nobody has a plan left AND no bullets are still flying
    ///     (so you always see where your last shot ends up).
    /// </summary>
    public static bool IsActionOver(WorldState w)
    {
        if (w.Interrupt) return true;
        if (w.Tick >= w.PlanEndTick + SimConfig.SettleTicks) return true;
        return !AnyActorBusy(w) && w.Projectiles.Count == 0;
    }

    static void CancelAllPlans(WorldState w)
    {
        for (int i = 0; i < w.Actors.Count; i++)
        {
            ActorState a = w.Actors[i];
            a.Path = null;
            a.PathIndex = 0;
            a.Shots = null;
            a.ShotIndex = 0;
            w.Actors[i] = a;
        }
    }

    // -------------------------------------------------------------------------
    // SHOOTING
    // -------------------------------------------------------------------------

    // The player's declared shots. Fires the next shot once its tick has arrived
    // AND the weapon is off cooldown. (If you queue two shots too close together,
    // the second one simply waits. The preview shows the true firing time.)
    static void FireCommandedShots(WorldState w, ref ActorState a)
    {
        if (!a.HasShots) return;

        ShotCommand cmd = a.Shots[a.ShotIndex];
        if (cmd.Tick > w.Tick || a.Cooldown > 0) return;

        Vector2 dir = cmd.Aim - a.Pos;
        if (dir.sqrMagnitude < 1e-6f) dir = a.Facing;   // aimed at own feet: use current facing
        else dir.Normalize();

        a.Facing = dir;
        SpawnProjectile(w, ref a, dir);
        a.ShotIndex++;
    }

    static void SpawnProjectile(WorldState w, ref ActorState shooter, Vector2 dir)
    {
        var p = new ProjectileState
        {
            Id = w.NextProjectileId++,
            OwnerId = shooter.Id,
            OwnerTeam = shooter.Team,
            // Start just outside the shooter's body so it doesn't hit its own owner.
            Pos = shooter.Pos + dir * (shooter.Radius + 0.1f),
            Dir = dir,
            Speed = SimConfig.BulletSpeed,
            TicksLeft = SimConfig.BulletLifetimeTicks
        };
        w.Projectiles.Add(p);
        shooter.Cooldown = shooter.FireCooldownTicks;
        w.Events.Add(new SimEvent(w.Tick, SimEventType.Shot, p.Pos));
    }

    static void ApplyDamage(WorldState w, int actorIndex, int damage)
    {
        ActorState a = w.Actors[actorIndex];
        a.Health -= damage;

        if (a.Health <= 0)
        {
            a.Alive = false;
            a.Path = null;       // the dead make no plans
            a.Shots = null;
            w.Events.Add(new SimEvent(w.Tick, SimEventType.Death, a.Pos));
        }
        else
        {
            w.Events.Add(new SimEvent(w.Tick, SimEventType.Hit, a.Pos));
        }

        // Anything bad happening to the player pauses the game so they can react.
        if (a.Team == 0) w.Interrupt = true;

        w.Actors[actorIndex] = a;
    }

    // -------------------------------------------------------------------------
    // ENEMY AI
    // -------------------------------------------------------------------------
    // Deliberately simple, fully deterministic, and EXPLAINABLE (the player can
    // read the cone and the ghosts to know what the enemy will do):
    //   1. Look for a living enemy-team actor I can SEE (range, cone, line of sight).
    //   2. Seen for ReactionTicks in a row? -> I notice them (event + maybe interrupt).
    //   3. Once noticed: turn to face them and shoot whenever off cooldown, aiming
    //      at where they are RIGHT NOW. Bullets take time to arrive, so a target
    //      that keeps moving can dodge. That's the whole skill of the game.
    static void RunEnemyAI(WorldState w, ref ActorState a)
    {
        int target = -1;
        float bestSqr = float.MaxValue;

        for (int j = 0; j < w.Actors.Count; j++)
        {
            ActorState other = w.Actors[j];
            if (!other.Alive || other.Team == a.Team) continue;
            if (!CanSee(w, a, other)) continue;

            float sqr = (other.Pos - a.Pos).sqrMagnitude;
            if (sqr < bestSqr) { bestSqr = sqr; target = j; }
        }

        if (target < 0)
        {
            a.SeenTicks = 0;   // lost sight: forget (a smarter AI would remember/search)
            return;
        }

        ActorState t = w.Actors[target];
        a.SeenTicks++;

        // '==' not '>=' so this fires exactly ONCE, on the tick of noticing.
        if (a.SeenTicks == Mathf.Max(1, a.ReactionTicks))
        {
            w.Events.Add(new SimEvent(w.Tick, SimEventType.Noticed, a.Pos));
            if (t.Team == 0 && SimConfig.InterruptOnNotice) w.Interrupt = true;
        }

        if (a.SeenTicks >= a.ReactionTicks)
        {
            Vector2 dir = (t.Pos - a.Pos).normalized;
            a.Facing = dir;
            if (a.Cooldown == 0) SpawnProjectile(w, ref a, dir);
        }
    }

    /// <summary>Vision test: within range, inside the cone, and no wall in between.</summary>
    public static bool CanSee(WorldState w, ActorState viewer, ActorState target)
    {
        Vector2 to = target.Pos - viewer.Pos;
        float dist = to.magnitude;

        if (dist > viewer.VisionRange) return false;
        if (dist < 1e-4f) return true;

        Vector2 dir = to / dist;

        // Cone test using a dot product. dot(a, b) = cos(angle between them) for unit
        // vectors, so "angle <= halfAngle" is the same as "dot >= cos(halfAngle)".
        // (Comparing cosines avoids computing an actual angle.)
        float minDot = Mathf.Cos(viewer.VisionHalfAngle * Mathf.Deg2Rad);
        if (Vector2.Dot(viewer.Facing, dir) < minDot) return false;

        // Line of sight: cast a ray at the target; if a wall is hit first, it's blocked.
        return RaycastWalls(w.Walls, viewer.Pos, dir, dist) >= dist;
    }

    // -------------------------------------------------------------------------
    // MOVEMENT (unchanged except: it now updates Facing)
    // -------------------------------------------------------------------------
    static void MoveAlongPath(ref ActorState a, List<Wall> walls)
    {
        if (!a.HasPath) return;

        Vector2 before = a.Pos;
        float budget = a.Speed * SimConfig.Dt;

        while (budget > 0f && a.HasPath)
        {
            Vector2 toTarget = a.Path[a.PathIndex] - a.Pos;
            float dist = toTarget.magnitude;

            if (dist <= budget)
            {
                a.Pos = a.Path[a.PathIndex];
                budget -= dist;
                a.PathIndex++;
            }
            else
            {
                a.Pos += toTarget / dist * budget;
                budget = 0f;
            }
        }

        // Face the way we moved (only if we actually moved; avoids normalising a zero vector).
        Vector2 moved = a.Pos - before;
        if (moved.sqrMagnitude > 1e-10f) a.Facing = moved.normalized;

        a.Pos = PushOutOfWalls(a.Pos, a.Radius, walls);

        if (!a.HasPath)
        {
            a.Path = null;
            a.PathIndex = 0;
        }
    }

    // -------------------------------------------------------------------------
    // GEOMETRY HELPERS
    // -------------------------------------------------------------------------

    public static Vector2 PushOutOfWalls(Vector2 pos, float radius, List<Wall> walls)
    {
        for (int i = 0; i < walls.Count; i++)
        {
            Wall wall = walls[i];
            Vector2 closest = new Vector2(
                Mathf.Clamp(pos.x, wall.Min.x, wall.Max.x),
                Mathf.Clamp(pos.y, wall.Min.y, wall.Max.y));

            Vector2 delta = pos - closest;
            float sqrDist = delta.sqrMagnitude;
            if (sqrDist >= radius * radius) continue;

            if (sqrDist > 1e-8f)
            {
                float d = Mathf.Sqrt(sqrDist);
                pos += delta / d * (radius - d);
            }
            else
            {
                float left = pos.x - wall.Min.x, right = wall.Max.x - pos.x;
                float down = pos.y - wall.Min.y, up = wall.Max.y - pos.y;
                float m = Mathf.Min(Mathf.Min(left, right), Mathf.Min(down, up));

                if      (m == left)  pos.x = wall.Min.x - radius;
                else if (m == right) pos.x = wall.Max.x + radius;
                else if (m == down)  pos.y = wall.Min.y - radius;
                else                 pos.y = wall.Max.y + radius;
            }
        }
        return pos;
    }

    public static bool OverlapsWall(WorldState w, Vector2 pos, float radius)
    {
        for (int i = 0; i < w.Walls.Count; i++)
        {
            Wall wall = w.Walls[i];
            Vector2 closest = new Vector2(
                Mathf.Clamp(pos.x, wall.Min.x, wall.Max.x),
                Mathf.Clamp(pos.y, wall.Min.y, wall.Max.y));
            if ((pos - closest).sqrMagnitude < radius * radius) return true;
        }
        return false;
    }

    /// <summary>
    /// Shoot a ray from 'origin' along unit vector 'dir'. Returns the distance to the
    /// first wall hit, or 'maxDist' if nothing is hit within that distance.
    /// Used for: line of sight, bullets, and clipping the vision-cone drawing.
    /// </summary>
    public static float RaycastWalls(List<Wall> walls, Vector2 origin, Vector2 dir, float maxDist)
    {
        float best = maxDist;
        for (int i = 0; i < walls.Count; i++)
        {
            if (RayVsBox(origin, dir, walls[i], best, out float t))
                best = t;
        }
        return best;
    }

    // "Slab method": a box is the overlap of two slabs (an x-range and a y-range).
    // For each slab we compute when the ray ENTERS and EXITS it. The ray is inside
    // the box only while it is inside BOTH slabs: after the latest entry and
    // before the earliest exit. If that window is empty, the ray misses.
    static bool RayVsBox(Vector2 o, Vector2 d, Wall box, float maxT, out float tHit)
    {
        float tMin = 0f;
        float tMax = maxT;
        tHit = 0f;

        // --- x slab ---
        if (Mathf.Abs(d.x) < 1e-8f)
        {
            // Ray runs parallel to the slab: it's either always inside or never.
            if (o.x < box.Min.x || o.x > box.Max.x) return false;
        }
        else
        {
            float inv = 1f / d.x;
            float t1 = (box.Min.x - o.x) * inv;
            float t2 = (box.Max.x - o.x) * inv;
            if (t1 > t2) { float tmp = t1; t1 = t2; t2 = tmp; }
            tMin = Mathf.Max(tMin, t1);
            tMax = Mathf.Min(tMax, t2);
            if (tMin > tMax) return false;
        }

        // --- y slab ---
        if (Mathf.Abs(d.y) < 1e-8f)
        {
            if (o.y < box.Min.y || o.y > box.Max.y) return false;
        }
        else
        {
            float inv = 1f / d.y;
            float t1 = (box.Min.y - o.y) * inv;
            float t2 = (box.Max.y - o.y) * inv;
            if (t1 > t2) { float tmp = t1; t1 = t2; t2 = tmp; }
            tMin = Mathf.Max(tMin, t1);
            tMax = Mathf.Min(tMax, t2);
            if (tMin > tMax) return false;
        }

        tHit = tMin;
        return true;
    }

    // Ray vs circle: solve |o + t*d - c|^2 = r^2 for t (a quadratic). 'd' must be a
    // unit vector. A negative discriminant means the ray misses entirely.
    static bool RayVsCircle(Vector2 o, Vector2 d, Vector2 c, float r, float maxT, out float t)
    {
        t = 0f;
        Vector2 m = o - c;
        float b = Vector2.Dot(m, d);
        float cc = m.sqrMagnitude - r * r;

        if (cc > 0f && b > 0f) return false;          // origin outside the circle and pointing away

        float disc = b * b - cc;
        if (disc < 0f) return false;                  // ray misses

        t = -b - Mathf.Sqrt(disc);                    // nearer of the two intersection points
        if (t < 0f) t = 0f;                           // origin was already inside the circle
        return t <= maxT;
    }
}
