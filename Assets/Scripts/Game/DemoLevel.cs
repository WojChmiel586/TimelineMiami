// =============================================================================
// DemoLevel.cs  --  A TEST ROOM WITH TWO GUARDS  (v2)
// =============================================================================
// Same room as before plus two enemies. Layout (sim space, top-down, +y up):
//
//        y=6  +--------------------------------------+
//             |                                      |
//             |                           E1 <--     |   E1 at (5, 3) looks west
//             |        [pillar]                      |
//             |                                      |
//             |                     |                |
//             |  P                  | (divider)      |
//             |                     |   ^ E2         |   E2 at (6,-3) looks north,
//       y=-6  +--------------------------------------+     hidden behind the divider
//           x=-8                                    x=8
//
// Try: can you reach E2 without crossing E1's cone? Can you trade shots safely
// by scrubbing time to see where E1's bullet will be when yours leaves the gun?
// =============================================================================

using UnityEngine;

public static class DemoLevel
{
    const float WallHeight = 0.8f;

    public static WorldState Build(Transform parent)
    {
        var world = new WorldState();

        var levelRoot = new GameObject("Level").transform;
        levelRoot.SetParent(parent);

        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.name = "Floor";
        floor.transform.SetParent(levelRoot);
        floor.transform.position = new Vector3(0f, -0.05f, 0f);
        floor.transform.localScale = new Vector3(16f, 0.1f, 12f);
        floor.GetComponent<Renderer>().material.color = new Color(0.75f, 0.75f, 0.78f);
        Object.Destroy(floor.GetComponent<Collider>());

        Color wallColor = new Color(0.35f, 0.35f, 0.4f);
        AddWall(world, levelRoot, new Vector2(-9f, -7f), new Vector2( 9f, -6f), wallColor);
        AddWall(world, levelRoot, new Vector2(-9f,  6f), new Vector2( 9f,  7f), wallColor);
        AddWall(world, levelRoot, new Vector2(-9f, -6f), new Vector2(-8f,  6f), wallColor);
        AddWall(world, levelRoot, new Vector2( 8f, -6f), new Vector2( 9f,  6f), wallColor);

        AddWall(world, levelRoot, new Vector2(-1f, -2f), new Vector2(1f, 2f), wallColor);
        AddWall(world, levelRoot, new Vector2( 3f, -6f), new Vector2(3.5f, 0f), wallColor);

        // ---- Player (index 0 by convention) ----
        world.Actors.Add(new ActorState
        {
            Id = 0,
            Team = 0,
            IsAI = false,
            Pos = new Vector2(-6f, -4f),
            Facing = new Vector2(1f, 0f),
            Radius = 0.4f,
            Speed = 5f,
            Health = 1,                // Hotline Miami rules: one hit kills
            Alive = true,
            FireCooldownTicks = 25     // 0.5 s between shots
        });

        // ---- Enemies ----
        AddEnemy(world, 1, new Vector2(5f,  3f), new Vector2(-1f, -0.2f));
        AddEnemy(world, 2, new Vector2(6f, -3f), new Vector2( 0f,  1f));

        return world;
    }

    static void AddEnemy(WorldState world, int id, Vector2 pos, Vector2 facing)
    {
        world.Actors.Add(new ActorState
        {
            Id = id,
            Team = 1,
            IsAI = true,
            Pos = pos,
            Facing = facing.normalized,
            Radius = 0.4f,
            Speed = 0f,                 // stationary guards for now (patrols are a good next exercise)
            Health = 1,
            Alive = true,
            FireCooldownTicks = 50,     // 1 shot per second
            VisionRange = 9f,
            VisionHalfAngle = 45f,      // a 90-degree cone in total
            ReactionTicks = 20          // 0.4 s of seeing you before it reacts
        });
    }

    static void AddWall(WorldState world, Transform parent, Vector2 min, Vector2 max, Color color)
    {
        world.Walls.Add(new Wall(min, max));

        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = "Wall";
        go.transform.SetParent(parent);

        Vector2 centre = (min + max) * 0.5f;
        Vector2 size = max - min;
        go.transform.position = new Vector3(centre.x, WallHeight * 0.5f, centre.y);
        go.transform.localScale = new Vector3(size.x, WallHeight, size.y);

        go.GetComponent<Renderer>().material.color = color;
        Object.Destroy(go.GetComponent<Collider>());
    }
}
