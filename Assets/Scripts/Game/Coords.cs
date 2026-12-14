// =============================================================================
// Coords.cs  --  THE BRIDGE BETWEEN SIM SPACE AND UNITY SPACE
// =============================================================================
// The sim lives on a 2D plane (Vector2). Unity's world is 3D. Every place the
// view layer needs a Unity position goes through this one function, so if you
// ever change the convention you only change it here.
// =============================================================================

using UnityEngine;

public static class Coords
{
    public const float ActorHalfHeight = 0.9f;   // our capsules are 1.8 tall, so centre = 0.9 up

    /// <summary>Sim (x, y) -> Unity world (x, height, y). Note sim-y becomes world-z.</summary>
    public static Vector3 ToWorld(Vector2 sim, float height = 0f)
    {
        return new Vector3(sim.x, height, sim.y);
    }
}
