// =============================================================================
// GameController.cs  --  THE CONDUCTOR  (v2)
// =============================================================================
// New in v2:
//   * a PLAN CURSOR (the time scrubber) and shot commands in the plan
//   * the Interrupt rule: the real run pauses when the sim raises the flag
//   * win / lose detection and restart
//   * Ensure<T>(): adds any helper component that's missing, so an existing
//     scene keeps working when new scripts are introduced
//
//   PathDrawInput / PlanInput --> GameController --> WorldState
//                                       |
//                       PreviewSim.Run (on a clone)
//                                       |
//                                 GhostRenderer
//   ActorView, ProjectileViews <--read-- GameController.World
// =============================================================================

using System.Collections.Generic;
using UnityEngine;

public enum Phase { Planning, Resolving }

public class GameController : MonoBehaviour
{
    public const int PlayerIndex = 0;

    [SerializeField] float maxPlanSeconds = 4f;

    public WorldState World { get; private set; }
    public Phase Phase { get; private set; }
    public PreviewResult CurrentPreview { get; private set; }

    /// <summary>The scrubber: how many ticks into the future we're inspecting (0 = now).</summary>
    public int PlanCursor { get; private set; }

    public bool PlayerAlive => World.Actors[PlayerIndex].Alive;

    public int EnemiesAlive
    {
        get
        {
            int n = 0;
            for (int i = 0; i < World.Actors.Count; i++)
                if (World.Actors[i].Team != 0 && World.Actors[i].Alive) n++;
            return n;
        }
    }

    public float MaxPathLength => World.Actors[PlayerIndex].Speed * maxPlanSeconds;
    public float Alpha => Phase == Phase.Resolving ? accumulator / SimConfig.Dt : 1f;

    int MaxPlanTicks => Mathf.RoundToInt(maxPlanSeconds * SimConfig.TickRate) + 5;

    GhostRenderer ghost;
    readonly List<GameObject> actorViews = new List<GameObject>();
    float accumulator;

    // -------------------------------------------------------------------------
    // SETUP
    // -------------------------------------------------------------------------
    void Awake()
    {
        ghost = Ensure<GhostRenderer>();
        Ensure<PathDrawInput>();
        Ensure<PlanInput>();
        Ensure<ProjectileViews>();

        World = DemoLevel.Build(transform);
    }

    // Returns the component if it's already on this GameObject, otherwise adds it.
    // (We compare with == null instead of using '??' because Unity overrides == for
    // its objects: a destroyed object compares equal to null, but '??' wouldn't notice.)
    T Ensure<T>() where T : Component
    {
        T c = GetComponent<T>();
        if (c == null) c = gameObject.AddComponent<T>();
        return c;
    }

    void Start()
    {
        CreateActorViews();
        EnterPlanning();
    }

    void CreateActorViews()
    {
        for (int i = 0; i < World.Actors.Count; i++)
        {
            bool isPlayer = World.Actors[i].Team == 0;

            var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = isPlayer ? "Player" : "Enemy " + i;
            go.transform.localScale = new Vector3(0.8f, 0.9f, 0.8f);
            go.GetComponent<Renderer>().material.color = isPlayer ? new Color(0.1f, 0.5f, 1f) : new Color(0.9f, 0.2f, 0.2f);
            Destroy(go.GetComponent<Collider>());

            // A small "nose" cube so you can see which way they face.
            var nose = GameObject.CreatePrimitive(PrimitiveType.Cube);
            nose.name = "Nose";
            nose.transform.SetParent(go.transform, false);
            nose.transform.localPosition = new Vector3(0f, 0.25f, 0.55f);
            nose.transform.localScale = new Vector3(0.3f, 0.3f, 0.5f);
            nose.GetComponent<Renderer>().material.color = new Color(0.1f, 0.1f, 0.1f);
            Destroy(nose.GetComponent<Collider>());

            go.AddComponent<ActorView>().Init(this, i);
            actorViews.Add(go);
        }
    }

    public void Restart()
    {
        foreach (GameObject go in actorViews) Destroy(go);
        actorViews.Clear();

        Transform oldLevel = transform.Find("Level");
        if (oldLevel != null) Destroy(oldLevel.gameObject);

        World = DemoLevel.Build(transform);   // a brand-new WorldState: ProjectileViews notices and resets itself
        Phase = Phase.Planning;
        accumulator = 0f;

        CreateActorViews();
        EnterPlanning();
    }

    // -------------------------------------------------------------------------
    // MAIN LOOP
    // -------------------------------------------------------------------------
    void Update()
    {
        if (Phase == Phase.Planning)
        {
            bool playerHasPlan = PlayerAlive && World.Actors[PlayerIndex].HasPlan;
            if (Input.GetKeyDown(KeyCode.Space) && playerHasPlan)
                BeginResolving();
        }
        else
        {
            RunSimulation();
        }
    }

    void RunSimulation()
    {
        accumulator += Time.deltaTime;
        accumulator = Mathf.Min(accumulator, 0.25f);

        while (accumulator >= SimConfig.Dt)
        {
            Sim.Step(World);
            accumulator -= SimConfig.Dt;

            // The SAME function the preview uses to decide when to stop. One definition
            // of "the action is over" means the preview and the real run can't disagree.
            if (Sim.IsActionOver(World))
            {
                World.Interrupt = false;   // acknowledge the pause so the next run starts clean
                EnterPlanning();
                return;
            }
        }
    }

    void EnterPlanning()
    {
        Phase = Phase.Planning;
        accumulator = 0f;
        PlanCursor = 0;
        World.Events.Clear();   // later: views will consume these for effects (muzzle flash, blood...)

        // Fresh time budget for whatever the player plans next. Setting it here (not when
        // the plan changes) is enough because the world doesn't tick while planning.
        World.PlanEndTick = World.Tick + MaxPlanTicks;

        RefreshPreview();
    }

    void BeginResolving()
    {
        Phase = Phase.Resolving;
        accumulator = 0f;
        ghost.Hide();
    }

    // -------------------------------------------------------------------------
    // EDITING THE PLAN (called by the input scripts)
    // -------------------------------------------------------------------------
    // PATTERN for every edit: copy the struct out, replace its arrays with NEW
    // arrays, write it back, then re-run the preview. We never edit an array in place.

    public void SetPlayerPath(Vector2[] path)
    {
        if (Phase != Phase.Planning) return;

        ActorState player = World.Actors[PlayerIndex];
        player.Path = path;
        player.PathIndex = 0;
        World.Actors[PlayerIndex] = player;

        RefreshPreview();
    }

    public void ClearPlayerPath() { SetPlayerPath(null); }

    public void AddPlayerShot(Vector2 aim)
    {
        if (Phase != Phase.Planning || !PlayerAlive) return;

        ActorState player = World.Actors[PlayerIndex];
        List<ShotCommand> shots = RemainingShots(player);

        int tick = World.Tick + PlanCursor;   // absolute tick = now + how far the scrubber is

        // Insert in time order so the sim can just walk the array front to back.
        int insertAt = shots.Count;
        for (int i = 0; i < shots.Count; i++)
            if (shots[i].Tick > tick) { insertAt = i; break; }
        shots.Insert(insertAt, new ShotCommand(tick, aim));

        player.Shots = shots.ToArray();
        player.ShotIndex = 0;
        World.Actors[PlayerIndex] = player;

        RefreshPreview();
    }

    /// <summary>Removes the LATEST shot in time (not the most recently clicked one).</summary>
    public void UndoLastShot()
    {
        if (Phase != Phase.Planning) return;

        ActorState player = World.Actors[PlayerIndex];
        List<ShotCommand> shots = RemainingShots(player);
        if (shots.Count == 0) return;

        shots.RemoveAt(shots.Count - 1);
        player.Shots = shots.Count > 0 ? shots.ToArray() : null;
        player.ShotIndex = 0;
        World.Actors[PlayerIndex] = player;

        RefreshPreview();
    }

    public void ClearPlan()
    {
        if (Phase != Phase.Planning) return;

        ActorState player = World.Actors[PlayerIndex];
        player.Path = null;
        player.PathIndex = 0;
        player.Shots = null;
        player.ShotIndex = 0;
        World.Actors[PlayerIndex] = player;

        RefreshPreview();
    }

    // After an interrupt, some shots may already have been fired (ShotIndex > 0).
    // Only the unfired ones are still "the plan".
    static List<ShotCommand> RemainingShots(ActorState a)
    {
        var list = new List<ShotCommand>();
        if (a.Shots != null)
            for (int i = a.ShotIndex; i < a.Shots.Length; i++) list.Add(a.Shots[i]);
        return list;
    }

    public void MovePlanCursor(int deltaTicks)
    {
        if (Phase != Phase.Planning) return;

        PlanCursor = Mathf.Clamp(PlanCursor + deltaTicks, 0, MaxPlanTicks - 1);
        ghost.Show(CurrentPreview, PlanCursor, World);   // only redraw; no need to re-simulate
    }

    void RefreshPreview()
    {
        CurrentPreview = PreviewSim.Run(World);
        ghost.Show(CurrentPreview, PlanCursor, World);
    }

    // -------------------------------------------------------------------------
    // TEMPORARY HUD (IMGUI: ugly but zero setup)
    // -------------------------------------------------------------------------
    void OnGUI()
    {
        string status;
        if (!PlayerAlive)            status = "YOU DIED.  Press R to restart.";
        else if (EnemiesAlive == 0)  status = "ROOM CLEARED!  Press R to restart.";
        else if (Phase == Phase.Resolving) status = "RESOLVING...";
        else
        {
            float seconds = PlanCursor * SimConfig.Dt;
            status = "PLANNING   time cursor: +" + seconds.ToString("0.00") + "s   enemies left: " + EnemiesAlive;
        }

        GUI.Label(new Rect(10, 10, 1000, 24), status);
        GUI.Label(new Rect(10, 30, 1000, 24), "Drag from player = path | Wheel / arrows = scrub time | Right-click = shoot at cursor time | Z = undo shot | Backspace = clear | Space = GO | R = restart");
    }
}
