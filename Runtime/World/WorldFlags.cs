using System.Text.Json;

enum FlagKind { Boolean, Number, Text }

static class WorldFlags
{
    public const int MapLimit = 256, NameLimit = 64, TextLimit = 256;

    public static bool ValidName(string? name) => name is { Length: > 0 and <= NameLimit } &&
        (char.IsAsciiLetter(name[0]) || name[0] == '_') &&
        name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    public static FlagKind? Kind(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.True or JsonValueKind.False => FlagKind.Boolean,
        JsonValueKind.Number when value.TryGetDecimal(out _) => FlagKind.Number,
        JsonValueKind.String when value.GetString()!.Length <= TextLimit => FlagKind.Text,
        _ => null
    };

    public static bool ValidValues(Dictionary<string, JsonElement>? flags, int limit) =>
        flags != null && flags.Count <= limit && flags.All(pair => ValidName(pair.Key) && Kind(pair.Value) != null);

    public static bool Matches(JsonElement actual, JsonElement expected) => Kind(actual) switch
    {
        FlagKind.Boolean => Kind(expected) == FlagKind.Boolean && actual.GetBoolean() == expected.GetBoolean(),
        FlagKind.Number => Kind(expected) == FlagKind.Number && actual.GetDecimal() == expected.GetDecimal(),
        FlagKind.Text => Kind(expected) == FlagKind.Text && actual.GetString() == expected.GetString(),
        _ => false
    };
}

sealed class FlagSetting
{
    public string Flag { get; set; } = "";
    public JsonElement Value { get; set; } = JsonSerializer.SerializeToElement(false);
    public bool IsValid() => WorldFlags.ValidName(Flag) && WorldFlags.Kind(Value) != null;
}

sealed partial class MapData
{
    public Dictionary<string, JsonElement> Flags { get; set; } = [];
}

sealed partial class PlaySession
{
    Dictionary<string, JsonElement> flags = [];
    public IReadOnlyDictionary<string, JsonElement> Flags => flags;

    public bool SetFlag(string flag, JsonElement value)
    {
        if (!flags.TryGetValue(flag, out var current) || WorldFlags.Kind(value) != WorldFlags.Kind(current)) return false;
        flags[flag] = value.Clone();
        return true;
    }

    bool MatchesFlag(FlagSetting condition) => flags.TryGetValue(condition.Flag, out var value) && WorldFlags.Matches(value, condition.Value);

    void RegisterFlags(MapData map)
    {
        foreach (var (flag, value) in map.Flags) flags.TryAdd(flag, value);
    }
}
