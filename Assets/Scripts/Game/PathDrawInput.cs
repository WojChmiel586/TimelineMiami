// =============================================================================
// PathDrawInput.cs  --  CLICK, HOLD, AND DRAW A PATH  (v2: small changes)
// =============================================================================
// Changes from v1: uses FloorPicker, and refuses to start if the player is dead.
// Starting a new line now clears only the old PATH; shots you already placed stay.
// =============================================================================

using System.Collections.Generic;
using UnityEngine;

public class PathDrawInput : MonoBehaviour
{
    [SerializeField] float pickRadius = 1.0f;
    [SerializeField] float pointSpacing = 0.25f;
    [SerializeField] int smoothingPasses = 1;

    GameController game;
    Camera cam;

    readonly List<Vector2> points = new List<Vector2>();
    bool drawing;
    float drawnLength;

    void Awake() { game = GetComponent<GameController>(); }
    void Start() { cam = Camera.main; }

    void Update()
    {
        if (game.Phase != Phase.Planning)
        {
            drawing = false;
            return;
        }

        if (Input.GetMouseButtonDown(0))               TryBeginDrawing();
        else if (drawing && Input.GetMouseButton(0))   ContinueDrawing();
        else if (drawing && Input.GetMouseButtonUp(0)) FinishDrawing();
    }

    void TryBeginDrawing()
    {
        if (!game.PlayerAlive) return;
        if (!FloorPicker.TryGetMouseOnFloor(cam, out Vector2 mouse)) return;

        Vector2 playerPos = game.World.Actors[GameController.PlayerIndex].Pos;
        if ((mouse - playerPos).sqrMagnitude > pickRadius * pickRadius) return;

        drawing = true;
        points.Clear();
        points.Add(playerPos);
        drawnLength = 0f;

        game.ClearPlayerPath();   // replaces the old path; keeps any shots
    }

    void ContinueDrawing()
    {
        if (!FloorPicker.TryGetMouseOnFloor(cam, out Vector2 mouse)) return;

        float radius = game.World.Actors[GameController.PlayerIndex].Radius;
        bool addedAny = false;

        while (true)
        {
            Vector2 last = points[points.Count - 1];
            Vector2 toMouse = mouse - last;

            if (toMouse.magnitude < pointSpacing) break;
            if (drawnLength + pointSpacing > game.MaxPathLength) break;

            Vector2 candidate = last + toMouse.normalized * pointSpacing;
            if (Sim.OverlapsWall(game.World, candidate, radius)) break;

            points.Add(candidate);
            drawnLength += pointSpacing;
            addedAny = true;
        }

        if (addedAny)
            game.SetPlayerPath(points.ToArray());
    }

    void FinishDrawing()
    {
        drawing = false;
        if (points.Count < 3) return;

        List<Vector2> smooth = Chaikin(points, smoothingPasses);
        game.SetPlayerPath(smooth.ToArray());
    }

    // Chaikin corner cutting: replace each segment A-B with points 25% and 75% along it.
    static List<Vector2> Chaikin(List<Vector2> input, int passes)
    {
        List<Vector2> current = input;
        for (int pass = 0; pass < passes; pass++)
        {
            var next = new List<Vector2>(current.Count * 2);
            next.Add(current[0]);
            for (int i = 0; i < current.Count - 1; i++)
            {
                next.Add(Vector2.Lerp(current[i], current[i + 1], 0.25f));
                next.Add(Vector2.Lerp(current[i], current[i + 1], 0.75f));
            }
            next.Add(current[current.Count - 1]);
            current = next;
        }
        return current;
    }
}
