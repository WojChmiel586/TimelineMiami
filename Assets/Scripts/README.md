# Timeline Game: Slice 2 (enemies, bullets, time scrubber)

Slice 1 plus: guards with vision cones, bullets, shot commands, a time scrubber,
auto-pause on danger, and win/lose.

## Upgrading from Slice 1
Copy everything over your existing Scripts folder, replacing files when asked.
Your scene needs no changes: GameController adds the new helper components itself.

New files: `Sim/` (none new, but SimTypes/Sim/PreviewSim are rewritten),
`Game/FloorPicker.cs`, `Game/PlanInput.cs`, `Game/ProjectileViews.cs`.
Rewritten: GameController, GhostRenderer, ActorView, DemoLevel, PathDrawInput.

## Controls
| Input | Action |
|---|---|
| Click-hold the blue capsule, drag | Draw a path |
| Mouse wheel / Left & Right arrows | Scrub the time cursor |
| Right-click on the floor | Shoot at the cursor's time, aimed at the mouse |
| Z | Remove the latest shot (latest in time) |
| Backspace | Clear the whole plan |
| Space | Run the plan |
| R | Restart |

Suggested first plan: draw a path to the pillar's left side, scrub to where the
blue ghost is at the end, and right-click on the red guard at (5, 3).
Watch the yellow marker and the bullet line appear. Then scrub forward and
see whether the enemy's bullet or yours arrives first.

## How the new pieces work

**1. Tick phases.** `Sim.Step` runs in a fixed order: Decide -> Move -> Bullets -> Bookkeeping.
Each phase loops over everything before the next starts, so all actors decide from
the same snapshot of the world.

**2. Enemy AI** (`Sim.RunEnemyAI`): see target (range + cone + wall line-of-sight) ->
count consecutive ticks seen -> after `ReactionTicks`, fire at the target's CURRENT
position. Moving targets dodge because bullets take time to arrive.

**3. Bullets** sweep a segment each tick (a raycast against walls and circles), so they
never tunnel through thin geometry. Shots by the same team are ignored.

**4. Events** (`SimEvent`) are a write-only log: the sim appends, views read. The sim
never reads them back, so they cannot change outcomes.

**5. Interrupts.** The sim raises `World.Interrupt` when the player is hit or an enemy
notices them. The REAL loop stops there. The PREVIEW clears the flag and keeps going, so
you see your whole plan with purple "pause here" markers. Because the sim is deterministic,
resuming after a pause continues exactly as the preview showed.

**6. One definition of "turn over".** `Sim.IsActionOver` is called by both
`GameController` and `PreviewSim`. They cannot drift apart.

**7. Time scrubber.** `PreviewResult` stores a FRAME per tick (every actor's position,
facing, alive flag; every bullet's position). Moving the cursor only re-reads that recording.
It doesn't re-simulate.

## Reading order for the new material
1. `Sim/SimTypes.cs`: new fields, `SimEvent`, what `Clone()` copies vs shares
2. `Sim/Sim.cs`: `Step` phases, `RunEnemyAI`, `CanSee`, bullet sweep, `RayVsBox`, `RayVsCircle`
3. `Sim/PreviewSim.cs`: frames, bullet tracks, ignoring interrupts
4. `Game/GameController.cs`: cursor, shot editing, interrupt handling
5. `Game/GhostRenderer.cs`: pooling, cones, markers
6. `Game/ProjectileViews.cs`: ID-matched views

## Experiments
1. Set `InterruptOnNotice` to false in SimConfig. Notice the run no longer pauses when spotted.
2. Change `ReactionTicks` to 5, then to 60. How does it change which plans work?
3. Make `BulletSpeed` 40. Can you still dodge? Slow it to 8 for a very different game.
4. Give the player `Health = 3`. Interrupts still fire on every hit.
5. Move an enemy so its cone covers a doorway. Use the scrubber to find a moment to slip through.
6. Give an enemy a patrol: set `Speed` and `Path` in `AddEnemy`. The ghosts, cone, and preview
   already support it. Note `AnyActorBusy` will then keep the turn alive while the patrol walks.
   You'll want to separate "player plan" from "AI routine" (a good design exercise).

## Known simplifications
- Enemies are stationary and have perfect aim. There's no RNG yet (add a seeded RNG
  inside WorldState when you want spread/inaccuracy, so the preview stays exact).
- With no player plan there is no forecast, so enemy threats are only visible once you
  plan something. A "wait" action would fix this.
- Vision cones are clipped by walls but not blocked by other actors.
- Walls are low (see slice 1 notes); doors, cut-away, and room prefabs come later.
