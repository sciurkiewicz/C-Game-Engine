using System.Globalization;
using System.Text.Json;

sealed partial class EditorApp
{
    const string FlagsPage = "Flagi";

    IEnumerable<FlagSetting> FlagSettings() => document.Map.Npcs.SelectMany(npc => npc.Dialogues)
        .Select(tree => tree.Condition).Concat(document.Map.Triggers.SelectMany(trigger => trigger.Conditions ?? []))
        .Concat(document.Map.Triggers.SelectMany(trigger => trigger.Steps).Select(step => step.FlagChange)).OfType<FlagSetting>();

    IEnumerable<MonsterData> FlagMonsters() => document.Map.Monsters.Concat(document.Map.Triggers
        .SelectMany(trigger => trigger.Steps).Select(step => step.MonsterTemplate));

    void DrawFlagTools(int x, int y)
    {
        var flags = document.Map.Flags;
        var entries = flags.Keys.Order(StringComparer.Ordinal).Select(flag => (flag, flag)).ToArray();
        WorldList(entries, x + 24, y + 136);
        if (WorldButton("+ Dodaj flagę", x + 24, y + 474, 224, true, flags.Count < WorldFlags.MapLimit))
            EditFlagName(null);

        int a = x + 298;
        if (worldSelectedId is not { } name || !flags.TryGetValue(name, out var value))
        {
            Label("Dodaj flagę i ustaw jej wartość początkową.", a, y + 146, 15, Muted);
            return;
        }
        bool used = FlagSettings().Any(setting => setting.Flag == name) || FlagMonsters().Any(monster => monster.DefeatFlag == name);
        Label(name, a, y + 140, 19, Accent, 514);
        if (WorldButton("Zmień nazwę", a, y + 178, 160)) EditFlagName(name);
        if (WorldButton("Usuń flagę", a + 172, y + 178, 160, false, !used))
        {
            document.Checkpoint();
            flags.Remove(name);
            return;
        }
        Label("Typ", a, y + 227, 14, Muted);
        foreach (var kind in Enum.GetValues<FlagKind>())
        {
            bool selected = kind == WorldFlags.Kind(value);
            if (WorldButton(FlagTypeName(kind), a + (int)kind * 172, y + 251, 160, selected, !used && !selected))
            {
                document.Checkpoint();
                flags[name] = DefaultFlagValue(kind);
            }
        }
        DrawFlagValue(value, "Wartość początkowa", a, y + 315, 504, WorldControlsEnabled, next => flags[name] = next);
        if (used) Label("Flaga jest używana przez dialog, trigger lub potwora.", a, y + 372, 13, Muted);
    }

    void EditFlagName(string? oldName)
    {
        BeginTextEdit(oldName == null ? "Nazwa nowej flagi" : "Nazwa flagi", oldName ?? "", WorldFlags.NameLimit, false, value =>
        {
            var name = value.Trim();
            var flags = document.Map.Flags;
            if (name == oldName) return;
            if (!WorldFlags.ValidName(name) || flags.ContainsKey(name))
            {
                status = "Użyj unikalnej nazwy zaczynającej się od litery lub _.";
                return;
            }
            document.Checkpoint();
            if (oldName == null) flags.Add(name, DefaultFlagValue(FlagKind.Boolean));
            else
            {
                var previous = flags[oldName];
                flags.Remove(oldName);
                flags.Add(name, previous);
                foreach (var setting in FlagSettings().Where(setting => setting.Flag == oldName)) setting.Flag = name;
                foreach (var monster in FlagMonsters().Where(monster => monster.DefeatFlag == oldName)) monster.DefeatFlag = name;
            }
            worldSelectedId = name;
        });
    }

    static string FlagTypeName(FlagKind kind) => kind switch
    {
        FlagKind.Boolean => "Logiczna",
        FlagKind.Number => "Liczbowa",
        _ => "Tekstowa"
    };

    static JsonElement DefaultFlagValue(FlagKind kind) => kind switch
    {
        FlagKind.Boolean => JsonSerializer.SerializeToElement(false),
        FlagKind.Number => JsonSerializer.SerializeToElement(0),
        _ => JsonSerializer.SerializeToElement("")
    };

    string? NextFlagName(string? selected, FlagKind? kind = null)
    {
        var names = document.Map.Flags.Where(pair => kind == null || WorldFlags.Kind(pair.Value) == kind)
            .Select(pair => pair.Key).Order(StringComparer.Ordinal).ToArray();
        return names.ElementAtOrDefault(Array.IndexOf(names, selected) + 1);
    }

    static string ShortFlagText(string text, int limit) => text.Length <= limit ? text : text[..(limit - 3)] + "...";

    void DrawFlagSetting(FlagSetting? setting, string emptyLabel, string valueLabel, int x, int y, int width, bool enabled,
        Action<FlagSetting?> apply, bool allowClear = true)
    {
        string title = setting == null ? emptyLabel : "Flaga: " + ShortFlagText(setting.Flag, 26);
        if (Button(title, x, y, width, setting != null, enabled && (setting != null || document.Map.Flags.Count > 0), true))
        {
            string? next = NextFlagName(setting?.Flag);
            if (!allowClear && next == null) next = NextFlagName(null);
            if (next == setting?.Flag || !allowClear && next == null) return;
            document.Checkpoint();
            apply(next == null ? null : new() { Flag = next, Value = document.Map.Flags[next] });
            return;
        }
        if (setting != null) DrawFlagValue(setting.Value, valueLabel, x, y + 42, width, enabled, value => setting.Value = value);
        else if (document.Map.Flags.Count == 0) Label("Dodaj zmienną w zakładce Flagi.", x, y + 39, 13, Muted, width);
    }

    void DrawFlagValue(JsonElement value, string label, int x, int y, int width, bool enabled, Action<JsonElement> apply)
    {
        var kind = WorldFlags.Kind(value);
        string current = kind switch
        {
            FlagKind.Number => value.GetDecimal().ToString(CultureInfo.InvariantCulture),
            FlagKind.Text => value.GetString()!,
            _ => value.GetBoolean() ? "true" : "false"
        };
        if (!Button(label + "  " + (current == "" ? "(pusty tekst)" : ShortFlagText(current, 22)), x, y, width, false, enabled, true)) return;
        if (kind == FlagKind.Boolean) SaveValue(JsonSerializer.SerializeToElement(!value.GetBoolean()));
        else BeginTextEdit(label, current, WorldFlags.TextLimit, false, text =>
        {
            if (kind == FlagKind.Text) SaveValue(JsonSerializer.SerializeToElement(text));
            else if (decimal.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
                SaveValue(JsonSerializer.SerializeToElement(number));
            else status = "Wpisz poprawną liczbę.";
        }, allowEmpty: kind == FlagKind.Text);

        void SaveValue(JsonElement next)
        {
            if (WorldFlags.Matches(value, next)) return;
            document.Checkpoint();
            apply(next);
        }
    }
}
