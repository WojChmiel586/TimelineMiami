// =============================================================================
// GhostRenderer.cs  --  DRAWS THE PREDICTED FUTURE  (v2)
// =============================================================================
// Given a PreviewResult and a time cursor, draws:
//   * every actor's ghost body AT the cursor time (blue = you, red = enemies)
//   * each moving actor's full path line
//   * every bullet's flight line, plus a ghost bullet at the cursor time
//   * every enemy's VISION CONE at the cursor time, clipped by walls
//   * event markers: shot (yellow), wall hit (grey), hit (orange), death (red),
//     "noticed" (purple = the game will pause here). Markers that happen AFTER
//     the cursor are drawn faint; ones that have already happened are solid.
//
// POOLING: Show() runs every time the plan or cursor changes (many times per
// second). Creating and destroying GameObjects that often is wasteful, so we
// keep lists ("pools") of objects, reuse the first N, and disable the rest.
// =============================================================================

using System.Collections.Generic;
using UnityEngine;

public class GhostRenderer : MonoBehaviour
{
    [SerializeField] Color playerColor = new Color(0.3f, 0.85f, 1f, 0.55f);
    [SerializeField] Color enemyColor  = new Color(1f, 0.35f, 0.3f, 0.55f);
    [SerializeField] Color bulletColor = new Color(1f, 0.9f, 0.2f, 0.85f);
    [SerializeField] Color coneColor   = new Color(1f, 0.3f, 0.3f, 0.6f);

    Material baseMaterial;

    // One entry per actor (indexed by actor index)
    readonly List<GameObject> actorGhosts = new List<GameObject>();
    readonly List<LineRenderer> actorLines = new List<LineRenderer>();
    readonly List<LineRenderer> coneLines = new List<LineRenderer>();

    // Pools that grow as needed
    readonly List<LineRenderer> bulletLines = new List<LineRenderer>();
    readonly List<GameObject> bulletGhosts = new List<GameObject>();
    readonly List<GameObject> markers = new List<GameObject>();

    void Awake()
    {
        baseMaterial = new Material(Shader.Find("Sprites/Default"));   // simple unlit + transparency
    }

    // -------------------------------------------------------------------------
    public void Show(PreviewResult pr, int cursor, WorldState live)
    {
        // The scrubber can be further ahead than the forecast actually runs
        // (e.g. nothing happens after 1.5 s). Beyond the end, show the final frame.
        int frame = Mathf.Min(cursor, pr.FrameCount - 1);

        DrawActors(pr, frame, live);
        DrawBullets(pr, frame);
        DrawMarkers(pr, frame);
    }

    public void Hide()
    {
        foreach (var g in actorGhosts) g.SetActive(false);
        foreach (var l in actorLines) l.enabled = false;
        foreach (var l in coneLines) l.enabled = false;
        foreach (var l in bulletLines) l.enabled = false;
        foreach (var g in bulletGhosts) g.SetActive(false);
        foreach (var m in markers) m.SetActive(false);
    }

    // -------------------------------------------------------------------------
    void DrawActors(PreviewResult pr, int frame, WorldState live)
    {
        for (int i = 0; i < pr.ActorFrames.Length; i++)
        {
            bool isPlayer = live.Actors[i].Team == 0;
            Color c = isPlayer ? playerColor : enemyColor;

            // Grow the per-actor lists the first time we see this actor.
            while (actorGhosts.Count <= i)
            {
                GameObject g = MakePrimitive(PrimitiveType.Capsule, "ActorGhost", c);
                g.transform.localScale = new Vector3(0.8f, 0.9f, 0.8f);
                actorGhosts.Add(g);
                actorLines.Add(MakeLine("ActorPath", c, 0.12f));
                coneLines.Add(MakeLine("VisionCone", coneColor, 0.05f));
            }

            ActorFrame f = pr.ActorFrames[i][frame];

            // The ghost body: where this actor is at the cursor time (hidden once dead).
            actorGhosts[i].SetActive(f.Alive);
            actorGhosts[i].transform.position = Coords.ToWorld(f.Pos, Coords.ActorHalfHeight);

            // The whole path line (only for actors that actually move).
            DrawTrack(actorLines[i], pr.ActorFrames[i]);

            // The vision cone, for living AI actors only.
            if (live.Actors[i].IsAI && f.Alive) DrawCone(coneLines[i], f, live.Actors[i], live.Walls);
            else coneLines[i].enabled = false;
        }
    }

    // Polyline through every frame while the actor was alive. Skipped if it barely moves.
    void DrawTrack(LineRenderer line, List<ActorFrame> frames)
    {
        var pts = new List<Vector3>(frames.Count);
        float length = 0f;
        Vector2 previous = default;

        for (int k = 0; k < frames.Count; k++)
        {
            if (!frames[k].Alive) break;
            if (k > 0) length += (frames[k].Pos - previous).magnitude;
            previous = frames[k].Pos;
            pts.Add(Coords.ToWorld(frames[k].Pos, 0.05f));
        }

        if (pts.Count < 2 || length < 0.05f) { line.enabled = false; return; }

        line.positionCount = pts.Count;
        line.SetPositions(pts.ToArray());
        line.enabled = true;
    }

    // The cone is drawn by firing a fan of rays across the vision angle and stopping each
    // one at the first wall (Sim.RaycastWalls: the same function the AI's line-of-sight
    // test uses). So what you SEE is what the sim uses to decide visibility.
    // (Small catch: the cone shows wall occlusion but doesn't consider other actors.)
    void DrawCone(LineRenderer line, ActorFrame f, ActorState a, List<Wall> walls)
    {
        const int Segments = 16;
        var pts = new Vector3[Segments + 3];

        pts[0] = Coords.ToWorld(f.Pos, 0.06f);
        float baseAngle = Mathf.Atan2(f.Facing.y, f.Facing.x) * Mathf.Rad2Deg;

        for (int s = 0; s <= Segments; s++)
        {
            float angle = (baseAngle - a.VisionHalfAngle + 2f * a.VisionHalfAngle * s / Segments) * Mathf.Deg2Rad;
            Vector2 dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            float dist = Sim.RaycastWalls(walls, f.Pos, dir, a.VisionRange);
            pts[s + 1] = Coords.ToWorld(f.Pos + dir * dist, 0.06f);
        }
        pts[Segments + 2] = pts[0];   // close the wedge back to the origin

        line.positionCount = pts.Length;
        line.SetPositions(pts);
        line.enabled = true;
    }

    // -------------------------------------------------------------------------
    void DrawBullets(PreviewResult pr, int frame)
    {
        int n = pr.Projectiles.Count;

        while (bulletLines.Count < n)
        {
            bulletLines.Add(MakeLine("BulletTrack", bulletColor, 0.06f));
            GameObject g = MakePrimitive(PrimitiveType.Sphere, "BulletGhost", bulletColor);
            g.transform.localScale = Vector3.one * 0.25f;
            bulletGhosts.Add(g);
        }

        for (int b = 0; b < bulletLines.Count; b++)
        {
            if (b >= n)
            {
                bulletLines[b].enabled = false;
                bulletGhosts[b].SetActive(false);
                continue;
            }

            ProjectileTrack track = pr.Projectiles[b];

            // The bullet's entire flight path...
            if (track.Positions.Count >= 2)
            {
                bulletLines[b].positionCount = track.Positions.Count;
                for (int k = 0; k < track.Positions.Count; k++)
                    bulletLines[b].SetPosition(k, Coords.ToWorld(track.Positions[k], 0.07f));
                bulletLines[b].enabled = true;
            }
            else bulletLines[b].enabled = false;

            // ...and a ghost bullet showing where it is at the cursor time (if it exists then).
            int idx = frame - track.StartFrame;
            bool inFlight = idx >= 0 && idx < track.Positions.Count;
            bulletGhosts[b].SetActive(inFlight);
            if (inFlight)
                bulletGhosts[b].transform.position = Coords.ToWorld(track.Positions[idx], 1f);
        }
    }

    // -------------------------------------------------------------------------
    void DrawMarkers(PreviewResult pr, int frame)
    {
        int n = pr.Events.Count;
        while (markers.Count < n)
            markers.Add(MakePrimitive(PrimitiveType.Sphere, "Marker", Color.white));

        for (int i = 0; i < markers.Count; i++)
        {
            if (i >= n) { markers[i].SetActive(false); continue; }

            SimEvent e = pr.Events[i];
            GetMarkerStyle(e.Type, out Color color, out float size);

            // Event ticks are absolute; convert to "frames after now". The effect is visible
            // in the state AFTER that tick's step, hence the +1.
            int eventFrame = e.Tick - pr.StartTick + 1;
            if (eventFrame > frame) color.a *= 0.35f;   // in the future relative to the cursor: faint

            markers[i].SetActive(true);
            markers[i].transform.position = Coords.ToWorld(e.Pos, 0.15f);
            markers[i].transform.localScale = Vector3.one * size;
            markers[i].GetComponent<Renderer>().material.color = color;
        }
    }

    static void GetMarkerStyle(SimEventType type, out Color color, out float size)
    {
        switch (type)
        {
            case SimEventType.Shot:       color = new Color(1f, 0.9f, 0.2f, 0.95f);  size = 0.22f; break;
            case SimEventType.WallImpact: color = new Color(0.6f, 0.6f, 0.6f, 0.95f); size = 0.2f;  break;
            case SimEventType.Hit:        color = new Color(1f, 0.55f, 0.1f, 0.95f); size = 0.45f; break;
            case SimEventType.Death:      color = new Color(0.9f, 0.1f, 0.1f, 0.95f); size = 0.7f;  break;
            default:                      color = new Color(0.8f, 0.3f, 1f, 0.95f);  size = 0.5f;  break; // Noticed = pause point
        }
    }

    // -------------------------------------------------------------------------
    // Small factory helpers
    // -------------------------------------------------------------------------
    GameObject MakePrimitive(PrimitiveType type, string name, Color c)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(transform);
        Destroy(go.GetComponent<Collider>());

        var m = new Material(baseMaterial);
        m.color = c;
        go.GetComponent<Renderer>().material = m;
        return go;
    }

    LineRenderer MakeLine(string name, Color c, float width)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform);

        // Lie flat on the floor: face the line's "Z" axis (rotated to point straight up/down)
        // instead of the camera, so it looks painted on the ground.
        go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

        var line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = baseMaterial;
        line.alignment = LineAlignment.TransformZ;
        line.useWorldSpace = true;
        line.widthMultiplier = width;
        line.startColor = line.endColor = c;
        line.numCornerVertices = 3;
        line.numCapVertices = 3;
        line.enabled = false;
        return line;
    }
}
