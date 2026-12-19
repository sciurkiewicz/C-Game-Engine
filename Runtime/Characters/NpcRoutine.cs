sealed class NpcRoutine
{
    public const int Limit = 8, MaxPoints = 32;
    public const float MaxWaitSeconds = 120;
    public float StartHour { get; set; }
    public float EndHour { get; set; }
    public float Speed { get; set; } = 1.6f;
    public bool Loop { get; set; } = true;
    public List<NpcRoutinePoint> Points { get; set; } = [];

    public bool IsActiveAt(float hour)
    {
        hour %= 24;
        if (StartHour == EndHour) return true;
        return StartHour < EndHour ? hour >= StartHour && hour < EndHour : hour >= StartHour || hour < EndHour;
    }

    public bool IsValid() => MapData.FiniteRange(StartHour, 0, 23.99f) && MapData.FiniteRange(EndHour, 0, 23.99f) &&
        MapData.FiniteRange(Speed, .25f, 6) && Points != null && Points.Count <= MaxPoints && Points.All(point =>
            point != null && MapData.FiniteRange(point.X, -MapData.MaxSize, MapData.MaxSize) &&
            MapData.FiniteRange(point.Z, -MapData.MaxSize, MapData.MaxSize) && MapData.FiniteRange(point.WaitSeconds, 0, MaxWaitSeconds));
}

sealed class NpcRoutinePoint
{
    public float X { get; set; }
    public float Z { get; set; }
    public float WaitSeconds { get; set; }
}
