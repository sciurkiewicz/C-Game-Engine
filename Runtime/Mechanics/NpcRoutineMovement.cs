using System.Numerics;

sealed record NpcRoutineProgress
{
    public int RoutineIndex { get; set; } = -1;
    public int PointIndex { get; set; }
    public float WaitRemaining { get; set; } = -1;

    public bool IsValid(NpcData npc)
    {
        if (RoutineIndex == -1) return PointIndex == 0 && WaitRemaining == -1 && npc.Routines.Count > 0;
        if (RoutineIndex < 0 || RoutineIndex >= npc.Routines.Count) return false;
        var routine = npc.Routines[RoutineIndex];
        if (PointIndex == routine.Points.Count) return !routine.Loop && PointIndex > 0 && WaitRemaining == -1;
        return PointIndex >= 0 && PointIndex < routine.Points.Count &&
            (WaitRemaining == -1 || MapData.FiniteRange(WaitRemaining, 0, routine.Points[PointIndex].WaitSeconds));
    }
}

sealed partial class PlaySession
{
    sealed class NpcRoutineState(NpcData actor, Vector2 home, NpcRoutineProgress progress)
    {
        public NpcData Actor { get; } = actor;
        public Vector2 Home { get; } = home;
        public NpcRoutineProgress Progress { get; set; } = progress;
        public List<Vector3> Route { get; set; } = [];
        public float RouteCooldown { get; set; }
    }

    readonly List<NpcRoutineState> npcRoutines = [];

    void InitializeNpcRoutines(MapData original, Dictionary<string, NpcRoutineProgress>? saved = null)
    {
        npcRoutines.Clear();
        var homes = original.Npcs.Where(npc => npc.Routines.Count > 0).ToDictionary(npc => npc.Id);
        foreach (var actor in Map.Npcs.Where(npc => npc.Routines.Count > 0))
        {
            var home = homes.GetValueOrDefault(actor.Id) ?? actor;
            var progress = saved?.GetValueOrDefault(actor.Id);
            npcRoutines.Add(new(actor, new(home.X, home.Z), progress == null ? new() : progress with { }));
        }
    }

    Dictionary<string, NpcRoutineProgress> CaptureNpcRoutines() =>
        npcRoutines.ToDictionary(state => state.Actor.Id, state => state.Progress with { });

    void UpdateNpcRoutines(float dt)
    {
        dt = Math.Min(dt, .1f);
        foreach (var state in npcRoutines)
        {
            var actor = state.Actor;
            int index = actor.Routines.FindIndex(routine => routine.Points.Count > 0 && routine.IsActiveAt(TimeOfDay));
            if (index != state.Progress.RoutineIndex)
            {
                state.Progress = new() { RoutineIndex = index };
                state.Route.Clear();
                state.RouteCooldown = 0;
            }
            if (index < 0)
            {
                MoveNpcOnRoutine(state, Map.GroundPosition(state.Home.X, state.Home.Y), actor.Routines[0].Speed, dt);
                continue;
            }
            var progress = state.Progress;
            var routine = actor.Routines[index];
            if (progress.PointIndex >= routine.Points.Count) continue;
            if (progress.WaitRemaining >= 0)
            {
                progress.WaitRemaining -= dt;
                if (progress.WaitRemaining > 0) continue;
                progress.WaitRemaining = -1;
                progress.PointIndex++;
                if (routine.Loop) progress.PointIndex %= routine.Points.Count;
                state.Route.Clear();
                state.RouteCooldown = 0;
                continue;
            }
            var point = routine.Points[progress.PointIndex];
            var target = Map.Contains(state.Home.X + point.X, state.Home.Y + point.Z)
                ? Map.GroundPosition(state.Home.X + point.X, state.Home.Y + point.Z)
                : Map.Clamp(new(state.Home.X + point.X, 0, state.Home.Y + point.Z));
            if (MoveNpcOnRoutine(state, target, routine.Speed, dt)) progress.WaitRemaining = point.WaitSeconds;
        }
    }

    bool MoveNpcOnRoutine(NpcRoutineState state, Vector3 target, float speed, float dt)
    {
        var actor = state.Actor;
        var position = Map.GroundPosition(actor);
        if (HorizontalDistance(position, target) < .02f) return true;
        state.RouteCooldown = Math.Max(0, state.RouteCooldown - dt);
        if (state.Route.Count > 0 && HorizontalDistance(position, state.Route[0]) < .02f) state.Route.RemoveAt(0);
        var destination = state.Route.Count > 0 ? state.Route[0] : target;
        var delta = new Vector2(destination.X - position.X, destination.Z - position.Z);
        float distance = delta.Length();
        if (distance < .001f) return false;
        delta *= Math.Min(distance, speed * dt) / distance;
        var next = Map.GroundPosition(position.X + delta.X, position.Z + delta.Y);
        float playerSpacing = WorldRenderer.CollisionRadius(actor) + .25f;
        if (actor.Solid && HorizontalDistance(next, Player) < playerSpacing &&
            HorizontalDistance(next, Player) < HorizontalDistance(position, Player)) return false;
        if (ActorNavigation.CanTraverse(Map, actor, position, next))
        {
            actor.X = next.X;
            actor.Z = next.Z;
            return HorizontalDistance(next, target) < .02f;
        }
        if (state.RouteCooldown == 0)
        {
            state.Route = ActorNavigation.FindRoute(Map, actor, position, target);
            state.RouteCooldown = .6f;
        }
        return false;
    }
}
