// =============================================================================
// SimTypes.cs  --  THE DATA OF THE SIMULATION  (v2: enemies + projectiles)
// =============================================================================
// Everything in Sim/ is "pure C#": no GameObjects, no Transforms, no
// Time.deltaTime, no Unity physics. That is what lets us clone the world and
// run it into the future for the ghost preview, and trust the result.
//
// COORDINATES: sim (x, y) -> Unity world (x, 0, y). See Coords.ToWorld().
//
// WHAT'S NEW IN V2
//   * ActorState gained: team, health, facing, weapon cooldown, shot commands,
//     and enemy "perception" settings.
//   * ProjectileState: a bullet.
//   * SimEvent: a log of things that happened (shots, hits, deaths...). The
//     sim WRITES it; the preview and views READ it. Nothing in the sim ever
//     reads its own event log, so events can't change the outcome.
//   * WorldState gained a projectile list, an event log, and an Interrupt flag.
// =============================================================================

using System.Collections.Generic;
using UnityEngine;

public static class SimConfig
{
    public const int TickRate = 50;
    public const float Dt = 1f / TickRate;

    // --- Bullets ---
    public const float BulletSpeed = 18f;          // units per second
    public const int BulletLifetimeTicks = 60;     // 1.2 s of flight = 21.6 units of range
    public const int BulletDamage = 1;

    // --- Turn rules ---
    // After the plan time cap, we allow this many extra ticks for bullets that
    // are already in the air to finish. It's also a seatbelt: without a hard
    // stop, an enemy that keeps shooting could keep the turn alive forever.
    public const int SettleTicks = 50;

    // Should an enemy noticing the player pause the game (an "interrupt")?
    // 'static readonly' (not const) so you can flip it while experimenting.
    public static readonly bool InterruptOnNotice = true;
}

/// <summary>Axis-aligned wall rectangle. Immutable, so clones can share the list. (See earlier discussion.)</summary>
public readonly struct Wall
{
    public readonly Vector2 Min;
    public readonly Vector2 Max;
    public Wall(Vector2 min, Vector2 max) { Min = min; Max = max; }
}

/// <summary>
/// "Fire a bullet at tick X toward point P." Part of the player's plan.
/// Immutable for the same reason paths are: ActorState copies share the array
/// that holds these, so we only ever REPLACE the array, never edit it.
/// Tick is ABSOLUTE (compared against WorldState.Tick), not relative to now.
/// </summary>
public readonly struct ShotCommand
{
    public readonly int Tick;
    public readonly Vector2 Aim;
    public ShotCommand(int tick, Vector2 aim) { Tick = tick; Aim = aim; }
}

public struct ActorState
{
    // ---- Identity ----
    public int Id;
    public int Team;          // 0 = player side, 1 = enemy side. Bullets never hurt their own team.
    public bool IsAI;         // true = Sim runs enemy AI for this actor; false = it follows its declared plan

    // ---- Body ----
    public Vector2 Pos;
    public Vector2 Facing;    // unit vector: where the actor is looking / last moved / last aimed
    public float Radius;
    public float Speed;
    public int Health;
    public bool Alive;        // dead actors STAY in the list (indices must remain stable); they're just skipped

    // ---- Movement plan (immutable array, replaced not edited) ----
    public Vector2[] Path;
    public int PathIndex;

    // ---- Weapon ----
    public int Cooldown;            // ticks until we may fire again (counts down to 0)
    public int FireCooldownTicks;   // how long Cooldown is set to after firing
    public ShotCommand[] Shots;     // the player's declared shots, sorted by Tick
    public int ShotIndex;           // next unfired shot

    // ---- Enemy perception ----
    public float VisionRange;       // how far it can see
    public float VisionHalfAngle;   // degrees either side of Facing
    public int ReactionTicks;       // how long it must keep seeing a target before it reacts (>= 1)
    public int SeenTicks;           // consecutive ticks it has seen a target

    public bool HasPath  => Path != null && PathIndex < Path.Length;
    public bool HasShots => Shots != null && ShotIndex < Shots.Length;
    public bool HasPlan  => HasPath || HasShots;   // "still has something it was told to do"
}

public struct ProjectileState
{
    public int Id;          // unique per bullet; lets views and the preview follow one bullet across ticks
    public int OwnerId;
    public int OwnerTeam;
    public Vector2 Pos;
    public Vector2 Dir;     // unit vector
    public float Speed;
    public int TicksLeft;   // lifetime; the bullet disappears at 0
}

public enum SimEventType { Shot, WallImpact, Hit, Death, Noticed }

/// <summary>Something that happened, and when/where. Used for markers and effects.</summary>
public readonly struct SimEvent
{
    public readonly int Tick;
    public readonly SimEventType Type;
    public readonly Vector2 Pos;
    public SimEvent(int tick, SimEventType type, Vector2 pos) { Tick = tick; Type = type; Pos = pos; }
}

public class WorldState
{
    public int Tick;
    public int PlanEndTick;       // unfinished plans are cancelled at this tick
    public bool Interrupt;        // set by Sim when something dramatic happens; the game loop reads it
    public int NextProjectileId;

    public List<ActorState> Actors = new List<ActorState>();
    public List<ProjectileState> Projectiles = new List<ProjectileState>();
    public List<Wall> Walls = new List<Wall>();                // shared between clones (immutable)
    public List<SimEvent> Events = new List<SimEvent>();       // output log: NOT copied by Clone

    public WorldState Clone()
    {
        return new WorldState
        {
            Tick = Tick,
            PlanEndTick = PlanEndTick,
            Interrupt = Interrupt,
            NextProjectileId = NextProjectileId,   // IMPORTANT: clones must keep numbering from the same place,
                                                   // or the preview's bullet IDs wouldn't match the real run's.
            Walls = Walls,                                          // shared
            Actors = new List<ActorState>(Actors),                  // copied (structs)
            Projectiles = new List<ProjectileState>(Projectiles),   // copied (structs)
            Events = new List<SimEvent>()                           // fresh and empty: the clone logs only what's NEW
        };
    }
}
