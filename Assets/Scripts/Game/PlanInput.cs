// =============================================================================
// PlanInput.cs  --  THE TIMELINE CONTROLS  (new in v2)
// =============================================================================
//   Mouse wheel / Left & Right arrows : scrub the time cursor
//   Right-click on the floor          : add a SHOT at the cursor's time, aimed at the mouse
//   Z                                 : remove the latest shot
//   Backspace                         : clear the whole plan (path and shots)
//   R                                 : restart the level
//
// Like PathDrawInput, this only PROPOSES changes by calling GameController.
// It never touches the sim directly.
// =============================================================================

using UnityEngine;

public class PlanInput : MonoBehaviour
{
    const int WheelStepTicks = 5;           // one wheel notch = 5 ticks = 0.1 s
    const float ArrowTicksPerSecond = 100f; // holding an arrow scrubs at 100 ticks/s

    GameController game;
    Camera cam;
    float scrubAccumulator;   // fractional ticks carried between frames (see below)

    void Awake() { game = GetComponent<GameController>(); }
    void Start() { cam = Camera.main; }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.R)) { game.Restart(); return; }

        if (game.Phase != Phase.Planning) return;

        // ---- Scrub with the wheel ----
        float wheel = Input.mouseScrollDelta.y;
        if (wheel != 0f)
            game.MovePlanCursor((int)Mathf.Sign(wheel) * WheelStepTicks);

        // ---- Scrub with arrow keys ----
        // At 60 fps, 100 ticks/s is 1.67 ticks per frame, but we can only move
        // whole ticks. So we ACCUMULATE the fraction and spend whole ticks as they
        // become available. (Same trick as the sim's time accumulator.)
        float dir = 0f;
        if (Input.GetKey(KeyCode.RightArrow)) dir += 1f;
        if (Input.GetKey(KeyCode.LeftArrow))  dir -= 1f;

        if (dir != 0f)
        {
            scrubAccumulator += dir * ArrowTicksPerSecond * Time.deltaTime;
            int whole = (int)scrubAccumulator;       // truncates toward zero
            if (whole != 0)
            {
                game.MovePlanCursor(whole);
                scrubAccumulator -= whole;
            }
        }
        else scrubAccumulator = 0f;

        // ---- Shots and clearing ----
        if (Input.GetMouseButtonDown(1) && FloorPicker.TryGetMouseOnFloor(cam, out Vector2 aim))
            game.AddPlayerShot(aim);

        if (Input.GetKeyDown(KeyCode.Z))         game.UndoLastShot();
        if (Input.GetKeyDown(KeyCode.Backspace)) game.ClearPlan();
    }
}
