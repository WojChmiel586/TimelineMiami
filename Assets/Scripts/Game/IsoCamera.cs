// =============================================================================
// IsoCamera.cs  --  THE ISOMETRIC-STYLE CAMERA
// =============================================================================
// Attach this to your Main Camera.
//
// Two things make the look:
//   1. ORTHOGRAPHIC projection: no perspective, so parallel lines stay parallel
//      and things don't shrink with distance.
//   2. A fixed rotation: 45 degrees around the vertical axis (yaw), tilted
//      down by 'pitch'. (True isometric is ~35.264 degrees pitch; 30 is the
//      common "game isometric", also called dimetric. Try both!)
//
// Because the camera is orthographic, its DISTANCE doesn't change the picture
// size (orthoSize does). Distance only needs to be big enough that nothing
// is behind the camera's near plane.
// =============================================================================

using UnityEngine;

[RequireComponent(typeof(Camera))]
public class IsoCamera : MonoBehaviour
{
    [SerializeField] Vector3 focusPoint = Vector3.zero;  // the world point we look at
    [SerializeField] float orthoSize = 8f;               // half the visible height in world units (smaller = zoom in)
    [SerializeField] float pitch = 30f;                  // look-down angle
    [SerializeField] float yaw = 45f;                    // rotation around the vertical axis
    [SerializeField] float distance = 40f;               // how far back from the focus point

    void Awake()
    {
        var cam = GetComponent<Camera>();
        cam.orthographic = true;
        cam.orthographicSize = orthoSize;

        transform.rotation = Quaternion.Euler(pitch, yaw, 0f);

        // transform.forward is the direction the camera looks. Standing
        // 'distance' units BEHIND the focus point along it frames the focus point.
        transform.position = focusPoint - transform.forward * distance;
    }
}
