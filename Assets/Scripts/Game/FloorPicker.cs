// =============================================================================
// FloorPicker.cs  --  MOUSE -> FLOOR POSITION  (shared helper)
// =============================================================================
// Two scripts now need "where on the floor is the mouse?" (drawing paths and
// placing shots), so it lives in one place instead of being copy-pasted.
// =============================================================================

using UnityEngine;

public static class FloorPicker
{
    // A mathematical infinite plane: normal pointing up, passing through the origin (y = 0).
    static readonly Plane floor = new Plane(Vector3.up, Vector3.zero);

    public static bool TryGetMouseOnFloor(Camera cam, out Vector2 simPos)
    {
        // Screen pixel -> a ray into the scene -> where that ray crosses y = 0.
        Ray ray = cam.ScreenPointToRay(Input.mousePosition);

        if (floor.Raycast(ray, out float distanceAlongRay))
        {
            Vector3 hit = ray.GetPoint(distanceAlongRay);
            simPos = new Vector2(hit.x, hit.z);   // world (x, z) -> sim (x, y)
            return true;
        }

        simPos = default;
        return false;
    }
}
