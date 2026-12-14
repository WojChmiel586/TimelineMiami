// =============================================================================
// PreviewSim.cs  --  "WHAT WILL HAPPEN IF I PRESS GO?"  (v2)
// =============================================================================
// Same idea as before (clone the world, run the REAL Sim.Step, record), but it
// now records full "frames" so the UI can show the world at ANY moment along the
// timeline (the scrubber), not just the final position.
//
// ONE DELIBERATE DIFFERENCE FROM THE REAL GAME LOOP:
//   The real loop stops at the first Interrupt (enemy notices you, you get hit).
//   The preview clears the flag and keeps going. So the preview shows your WHOLE
//   plan with the pause points marked, while the real run stops at the first one.
//   This is safe because the sim is deterministic: if you resume without changing
//   anything, the world continues exactly as the preview showed.
// =============================================================================

using System.Collections.Generic;
using UnityEngine;

/// <summary>One actor at one moment.</summary>
public struct ActorFrame
{
    public Vector2 Pos;
    public Vector2 Facing;
    public bool Alive;
}

/// <summary>The flight of one bullet: its position on each frame from StartFrame.</summary>
public class ProjectileTrack
{
    public int StartFrame;
    public List<Vector2> Positions = new List<Vector2>();
}

public class PreviewResult
{
    public int StartTick;        // the world's tick when the preview began (frame 0)
    public int FrameCount;       // frames recorded; frame f is the world after f ticks
    public List<ActorFrame>[] ActorFrames;        // [actorIndex][frame]
    public List<ProjectileTrack> Projectiles;     // one per bullet seen
    public List<SimEvent> Events;                 // everything that happened (Tick is absolute)
}

public static class PreviewSim
{
    public static PreviewResult Run(WorldState live, int hardCapTicks = 2000)
    {
        WorldState sim = live.Clone();   // the safe sandbox

        var result = new PreviewResult
        {
            StartTick = live.Tick,
            ActorFrames = new List<ActorFrame>[sim.Actors.Count],
            Projectiles = new List<ProjectileTrack>()
        };
        for (int i = 0; i < sim.Actors.Count; i++)
            result.ActorFrames[i] = new List<ActorFrame>();

        // Bullets are identified by Id; this finds the track for a bullet we've already seen.
        var trackById = new Dictionary<int, ProjectileTrack>();

        int frame = 0;
        Record(sim, result, trackById, frame);   // frame 0 = "right now"

        // Exactly the same stop condition the real game uses: Sim.IsActionOver.
        while (!Sim.IsActionOver(sim) && frame < hardCapTicks)
        {
            Sim.Step(sim);
            sim.Interrupt = false;   // <-- the one difference: ignore pauses and keep forecasting
            frame++;
            Record(sim, result, trackById, frame);
        }

        result.FrameCount = frame + 1;
        result.Events = sim.Events;   // the clone's log: only events from this forecast
        return result;
    }

    static void Record(WorldState sim, PreviewResult result, Dictionary<int, ProjectileTrack> trackById, int frame)
    {
        for (int i = 0; i < sim.Actors.Count; i++)
        {
            ActorState a = sim.Actors[i];
            result.ActorFrames[i].Add(new ActorFrame { Pos = a.Pos, Facing = a.Facing, Alive = a.Alive });
        }

        for (int i = 0; i < sim.Projectiles.Count; i++)
        {
            ProjectileState p = sim.Projectiles[i];
            if (!trackById.TryGetValue(p.Id, out ProjectileTrack track))
            {
                track = new ProjectileTrack { StartFrame = frame };
                trackById[p.Id] = track;
                result.Projectiles.Add(track);
            }
            track.Positions.Add(p.Pos);
        }
    }
}
