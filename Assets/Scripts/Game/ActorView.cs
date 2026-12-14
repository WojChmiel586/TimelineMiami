// =============================================================================
// ActorView.cs  --  DRAWS ONE ACTOR  (v2: facing + death)
// =============================================================================
// Still owns no game data. New in v2:
//   * hides itself when the sim says the actor is dead
//   * turns to face the sim's Facing vector
//
// NOTE the turning uses Time.deltaTime and RotateTowards. That's fine HERE,
// because this is the view: it is allowed to be frame-rate dependent and
// "smooth", since nothing in the sim ever reads it back. The rule is that
// information flows one way: sim -> view.
// =============================================================================

using UnityEngine;

public class ActorView : MonoBehaviour
{
    GameController game;
    int actorIndex;
    Renderer[] renderers;   // body + nose, cached so we don't search every frame

    Vector2 prevPos;
    Vector2 currPos;
    int lastSeenTick;

    public void Init(GameController gameController, int index)
    {
        game = gameController;
        actorIndex = index;
        renderers = GetComponentsInChildren<Renderer>();
        prevPos = currPos = game.World.Actors[index].Pos;
        lastSeenTick = game.World.Tick;
    }

    void LateUpdate()
    {
        WorldState world = game.World;
        ActorState actor = world.Actors[actorIndex];

        if (world.Tick != lastSeenTick)
        {
            prevPos = currPos;
            currPos = actor.Pos;
            lastSeenTick = world.Tick;
        }

        // Dead actors disappear (later: swap to a corpse sprite or play an animation).
        foreach (Renderer r in renderers) r.enabled = actor.Alive;

        Vector2 drawPos = Vector2.Lerp(prevPos, currPos, game.Alpha);
        transform.position = Coords.ToWorld(drawPos, Coords.ActorHalfHeight);

        Vector3 facing = new Vector3(actor.Facing.x, 0f, actor.Facing.y);
        if (facing.sqrMagnitude > 0.0001f)
        {
            transform.rotation = Quaternion.RotateTowards(
                transform.rotation, Quaternion.LookRotation(facing), 900f * Time.deltaTime);
        }
    }
}
