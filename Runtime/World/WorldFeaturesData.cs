using System.Numerics;
using System.Text.Json.Serialization;

sealed class WorldEnvironment
{
    public bool Lighting { get; set; } = true;
    public bool Shadows { get; set; } = true;
    public bool FadeOccluders { get; set; } = true;
    public float OccluderOpacity { get; set; } = .25f;
    public bool DayNightCycle { get; set; }
    public float TimeOfDay { get; set; } = 12;
    public float DayLengthSeconds { get; set; } = 300;
    public bool Audio { get; set; } = true;
    public float MasterVolume { get; set; } = .65f;
    public void Validate()
    {
        if (!MapData.FiniteRange(OccluderOpacity, .05f, .8f) || !MapData.FiniteRange(TimeOfDay, 0, 24) ||
            !MapData.FiniteRange(DayLengthSeconds, 10, 86400) || !MapData.FiniteRange(MasterVolume, 0, 1))
            throw new InvalidDataException("Invalid environment settings.");
    }
}

sealed class PointLightData
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Light";
    public float X { get; set; }
    public float Z { get; set; }
    public float Height { get; set; } = 2;
    public float Radius { get; set; } = 6;
    public float Intensity { get; set; } = 1;
    public byte R { get; set; } = 255;
    public byte G { get; set; } = 190;
    public byte B { get; set; } = 100;
    public bool Enabled { get; set; } = true;
}

sealed class SoundEmitterData
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Ambient sound";
    public string Clip { get; set; } = "fire";
    public float X { get; set; }
    public float Z { get; set; }
    public float Radius { get; set; } = 12;
    public float Volume { get; set; } = .7f;
    public bool Enabled { get; set; } = true;
}

[JsonConverter(typeof(JsonStringEnumConverter<TriggerAction>))]
enum TriggerAction { Message, Dialogue, ToggleDoor, SpawnMonster, Teleport, ChangeMap, SetFlag, PlaySound }

class TriggerStep
{
    public TriggerAction Action { get; set; }
    public string Text { get; set; } = "You entered a trigger area.";
    public string TargetId { get; set; } = "";
    public string MapFile { get; set; } = "world.json";
    public float DestinationX { get; set; }
    public float DestinationZ { get; set; }
    public MonsterData MonsterTemplate { get; set; } = new();
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FlagSetting? FlagChange { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SoundClip { get; set; }
    [JsonIgnore] public bool HasLocalDestination => Action is TriggerAction.Teleport or TriggerAction.SpawnMonster;
    [JsonIgnore] public bool EndsSequence => Action is TriggerAction.ChangeMap or TriggerAction.Dialogue;
}

sealed class TriggerData : TriggerStep
{
    public const int MaxActions = 16, MaxConditions = 8;
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Trigger";
    public float X { get; set; }
    public float Z { get; set; }
    public float Width { get; set; } = 2;
    public float Depth { get; set; } = 2;
    public bool Enabled { get; set; } = true;
    public bool Once { get; set; } = true;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<FlagSetting>? Conditions { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<TriggerStep>? AdditionalActions { get; set; }
    [JsonIgnore] public IEnumerable<TriggerStep> Steps => (AdditionalActions ?? []).Prepend(this);
    public bool Contains(Vector3 point) => Math.Abs(point.X - X) <= Width / 2 && Math.Abs(point.Z - Z) <= Depth / 2;

    public void ReplaceSteps(IReadOnlyList<TriggerStep> steps)
    {
        var first = steps[0];
        AdditionalActions = steps.Count > 1 ? steps.Skip(1).ToList() : null;
        Action = first.Action; Text = first.Text; TargetId = first.TargetId; MapFile = first.MapFile;
        DestinationX = first.DestinationX; DestinationZ = first.DestinationZ; MonsterTemplate = first.MonsterTemplate;
        FlagChange = first.FlagChange; SoundClip = first.SoundClip;
    }

    // The trigger itself stores the first step for compatibility with existing maps and fragments.
    public TriggerStep CopyFirstStep() => new()
    {
        Action = Action, Text = Text, TargetId = TargetId, MapFile = MapFile, DestinationX = DestinationX,
        DestinationZ = DestinationZ, MonsterTemplate = MonsterTemplate, FlagChange = FlagChange, SoundClip = SoundClip
    };
}

sealed partial class MapData
{
    public WorldEnvironment Environment { get; set; } = new();
    public List<PointLightData> Lights { get; set; } = [];
    public List<SoundEmitterData> Sounds { get; set; } = [];
    public List<TriggerData> Triggers { get; set; } = [];
    public static bool FiniteRange(float value, float min, float max) => float.IsFinite(value) && value >= min && value <= max;
    void ValidateWorldFeatures()
    {
        if (Environment == null) throw new InvalidDataException("Missing environment settings.");
        Environment.Validate();
        if (!WorldFlags.ValidValues(Flags, WorldFlags.MapLimit)) throw new InvalidDataException("Invalid world flags.");
        foreach (var entity in StoredEntities) entity.Collider?.Validate();
        if (Lights == null || Lights.Count > 256 || Lights.Any(l => l == null || string.IsNullOrWhiteSpace(l.Id) ||
            string.IsNullOrWhiteSpace(l.Name) || l.Name.Length > 80 || !Contains(l.X, l.Z) ||
            !FiniteRange(l.Height, 0, 64) || !FiniteRange(l.Radius, .25f, 128) || !FiniteRange(l.Intensity, 0, 8)) ||
            Lights.Select(l => l.Id).Distinct().Count() != Lights.Count)
            throw new InvalidDataException("Invalid point lights.");
        if (Sounds == null || Sounds.Count > 256 || Sounds.Any(s => s == null || string.IsNullOrWhiteSpace(s.Id) ||
            string.IsNullOrWhiteSpace(s.Name) || s.Name.Length > 80 || !Contains(s.X, s.Z) || !ProjectPaths.ValidAssetId(s.Clip) ||
            !FiniteRange(s.Radius, .5f, 128) || !FiniteRange(s.Volume, 0, 1)) || Sounds.Select(s => s.Id).Distinct().Count() != Sounds.Count)
            throw new InvalidDataException("Invalid sound emitters.");
        if (Triggers == null || Triggers.Count > 1000 || Triggers.Any(t => t == null || string.IsNullOrWhiteSpace(t.Id) ||
            string.IsNullOrWhiteSpace(t.Name) || t.Name.Length > 80 || !Contains(t.X, t.Z) || !FiniteRange(t.Width, .5f, 256) ||
            !FiniteRange(t.Depth, .5f, 256) ||
            t.Conditions is { } conditions && (conditions.Count > TriggerData.MaxConditions ||
                conditions.Any(condition => condition == null || !condition.IsValid())) ||
            t.AdditionalActions?.Count >= TriggerData.MaxActions) ||
            Triggers.Select(t => t.Id).Distinct().Count() != Triggers.Count)
            throw new InvalidDataException("Invalid trigger areas.");
        foreach (var trigger in Triggers)
            ValidateTriggerSteps(trigger);
    }

    void ValidateTriggerSteps(TriggerData trigger)
    {
        bool ended = false;
        foreach (var step in trigger.Steps)
        {
            if (ended || step == null || !Enum.IsDefined(step.Action) || step.Text == null || step.Text.Length > 2000 ||
                step.TargetId == null || step.TargetId.Length > 128 || !ProjectPaths.ValidAssetId(step.MapFile) ||
                !step.MapFile.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || !float.IsFinite(step.DestinationX) ||
                !float.IsFinite(step.DestinationZ) || step.FlagChange is { } change && !change.IsValid() ||
                step.SoundClip != null && !ProjectPaths.ValidAssetId(step.SoundClip) ||
                step.HasLocalDestination && !Contains(step.DestinationX, step.DestinationZ) || step.MonsterTemplate == null)
                throw new InvalidDataException("Invalid trigger action sequence.");
            ended = step.EndsSequence;
            var m = step.MonsterTemplate;
            if (m.Asset != "" && !ProjectPaths.ValidAssetId(m.Asset) || !ValidHeight(m.Height) || string.IsNullOrWhiteSpace(m.Name) || m.Name.Length > 80 ||
                m.MaxHealth is < 1 or > 10000 || m.Damage is < 1 or > 1000 || !FiniteRange(m.MoveSpeed, .25f, 10) ||
                !FiniteRange(m.DetectionRange, 1, 64) || !FiniteRange(m.AttackRange, .5f, 5) || !FiniteRange(m.AttackCooldown, .2f, 10) ||
                m.DefeatFlag != null && !WorldFlags.ValidName(m.DefeatFlag))
                throw new InvalidDataException("Invalid trigger monster template.");
            m.Collider?.Validate();
        }
    }
}
