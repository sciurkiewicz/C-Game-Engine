using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

sealed class WorldProgress
{
    public MapData Original { get; set; } = new();
    public MapData State { get; set; } = new();
    public float PlayerX { get; set; }
    public float PlayerZ { get; set; }
    public int Health { get; set; }
    public int MaxHealth { get; set; } = 100; // Progress written before character profiles used 100 HP.
    public float TimeOfDay { get; set; }
    public Dictionary<string, int> MonsterHealth { get; set; } = [];
    public Dictionary<string, GroundPoint2> MonsterSpawns { get; set; } = [];
    public HashSet<string> FiredTriggers { get; set; } = [];
    public Dictionary<string, HashSet<string>> SeenDialogues { get; set; } = [];
    public Dictionary<string, NpcRoutineProgress> NpcRoutines { get; set; } = [];
    public void Validate()
    {
        if (Original == null || State == null) throw new InvalidDataException("Missing saved world.");
        Original.Validate(); State.Validate();
        if (!State.Contains(PlayerX, PlayerZ) || MaxHealth is < 1 or > 10000 || Health < 0 || Health > MaxHealth ||
            !MapData.FiniteRange(TimeOfDay, 0, 24) || MonsterHealth == null || MonsterSpawns == null || FiredTriggers == null ||
            MonsterHealth.Count != State.Monsters.Count || State.Monsters.Any(m => !MonsterHealth.TryGetValue(m.Id, out int hp) || hp < 1 || hp > m.MaxHealth) ||
            FiredTriggers.Count > State.Triggers.Count || FiredTriggers.Any(id => !State.Triggers.Any(t => t.Id == id)))
            throw new InvalidDataException("Invalid saved player, monsters or trigger progress.");
        var npcs = State.Npcs.ToDictionary(npc => npc.Id);
        if (SeenDialogues == null || SeenDialogues.Count > npcs.Count || SeenDialogues.Any(pair =>
            !npcs.TryGetValue(pair.Key, out var npc) || pair.Value == null || pair.Value.Count is < 1 or > NpcData.MaxAlternateDialogues + 1 ||
            pair.Value.Any(id => !npc.Dialogues.Any(tree => tree.Once && tree.StartId == id))))
            throw new InvalidDataException("Invalid conversation progress.");
        if (NpcRoutines == null || NpcRoutines.Count > npcs.Count || NpcRoutines.Any(pair =>
            !npcs.TryGetValue(pair.Key, out var npc) || pair.Value == null || !pair.Value.IsValid(npc)))
            throw new InvalidDataException("Invalid NPC routine progress.");
        // Earlier progress files can infer authored spawns; new files also preserve trigger-spawned actors.
        if (MonsterSpawns.Count == 0)
            foreach (var monster in State.Monsters)
            {
                var original = Original.Monsters.FirstOrDefault(m => m.Id == monster.Id) ?? monster;
                MonsterSpawns.Add(monster.Id, new(original.X, original.Z));
            }
        if (MonsterSpawns.Count != State.Monsters.Count || State.Monsters.Any(m => !MonsterSpawns.TryGetValue(m.Id, out var point) ||
            point == null || !State.Contains(point.X, point.Z))) throw new InvalidDataException("Invalid saved monster spawn.");
    }
}

sealed class GameProgress
{
    public int Version { get; set; } = 1;
    public string EntryMap { get; set; } = "";
    public string CurrentMap { get; set; } = "";
    public Dictionary<string, WorldProgress> Worlds { get; set; } = [];
    public Dictionary<string, JsonElement> Flags { get; set; } = [];
    public void Validate(string entryMap)
    {
        if (Version != 1 || EntryMap != entryMap || string.IsNullOrWhiteSpace(CurrentMap) || Worlds == null || Worlds.Count is < 1 or > 32 ||
            !Worlds.ContainsKey(CurrentMap) || Worlds.Any(w => string.IsNullOrWhiteSpace(w.Key) || w.Key.Length > 2048 || w.Value == null) ||
            !WorldFlags.ValidValues(Flags, WorldFlags.MapLimit * 32))
            throw new InvalidDataException("This progress file belongs to another map or is invalid.");
        var known = new Dictionary<string, FlagKind?>();
        foreach (var world in Worlds.Values)
        {
            world.Validate();
            foreach (var (flag, value) in world.State.Flags)
                if (!known.TryAdd(flag, WorldFlags.Kind(value)) && known[flag] != WorldFlags.Kind(value))
                    throw new InvalidDataException("Conflicting types for flag " + flag);
        }
        if (Flags.Any(pair => !known.TryGetValue(pair.Key, out var type) || type != WorldFlags.Kind(pair.Value)))
            throw new InvalidDataException("Saved flags do not match world flag declarations.");
    }
    public static string SavePath(string mapPath, bool editor = false)
    {
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(mapPath))))[..12].ToLowerInvariant();
        string name = Path.GetFileNameWithoutExtension(mapPath) + "-" + hash + ".json";
        return editor ? Path.Combine(ProjectPaths.Root, "Editor", "obj", "progress", name) : Path.Combine(ProjectPaths.Root, "Runtime", "Saves", name);
    }
}

sealed partial class PlaySession
{
    readonly string entryMapPath;
    public string CurrentMapPath { get; private set; }
    public string ProgressPath { get; }
    Dictionary<string, WorldProgress> visitedWorlds = [];
    public HashSet<string> FiredTriggers { get; private set; } = [];
    readonly HashSet<string> insideTriggers = [];
    readonly Queue<string> triggerSounds = [];
    public bool TryTakeTriggerSound(out string? clip) => triggerSounds.TryDequeue(out clip);
    public float TimeOfDay { get; private set; }
    public string Notice { get; private set; } = "";
    float noticeSeconds;
    public void ShowNotice(string message) { Notice = message; noticeSeconds = 5; }
    void ResetWorldState()
    {
        TimeOfDay = Map.AlwaysDark ? 0 : Map.Environment.TimeOfDay;
        InitializeNpcRoutines(Map);
        FiredTriggers.Clear(); insideTriggers.Clear(); npcsInGreetingRange.Clear(); Notice = ""; noticeSeconds = 0;
    }
    public void AdvanceWorld(float dt)
    {
        if (!float.IsFinite(dt) || dt <= 0 || !PlayerAlive || Dialogue.Active || InventoryOpen) return;
        if (Map.AlwaysDark) TimeOfDay = 0;
        else if (Map.Environment.DayNightCycle) TimeOfDay = (TimeOfDay + dt * 24 / Map.Environment.DayLengthSeconds) % 24;
        UpdateNpcRoutines(dt);
        var entered = Map.Triggers.Where(t => t.Enabled && t.Contains(Player)).ToArray();
        var previous = insideTriggers.ToHashSet(); insideTriggers.Clear();
        foreach (var trigger in entered)
            if (previous.Contains(trigger.Id)) insideTriggers.Add(trigger.Id);
        foreach (var trigger in entered)
        {
            if (!insideTriggers.Add(trigger.Id) || trigger.Once && FiredTriggers.Contains(trigger.Id) ||
                trigger.Conditions?.Any(condition => !MatchesFlag(condition)) == true) continue;
            bool newlyFired = FiredTriggers.Add(trigger.Id);
            var oldMap = Map;
            var oldPosition = Player;
            if (!ExecuteTrigger(trigger) && newlyFired) FiredTriggers.Remove(trigger.Id);
            if (!ReferenceEquals(oldMap, Map) || oldPosition != Player || Dialogue.Active) break;
        }
        UpdateNpcGreetingRange(allowGreeting: !Dialogue.Active);
    }
    bool ExecuteTrigger(TriggerData trigger)
    {
        var position = Player;
        var undo = trigger.AdditionalActions is { Count: > 0 } ? new Stack<Action>() : null;
        var sounds = new List<string>();
        foreach (var step in trigger.Steps)
        {
            if (ExecuteTriggerStep(trigger, step, undo, sounds)) continue;
            if (undo != null)
                while (undo.TryPop(out var revert)) revert();
            if (Player != position) { Player = position; Camera.Snap(position); }
            return false;
        }
        foreach (var clip in sounds)
            if (triggerSounds.Count < 64) triggerSounds.Enqueue(clip);
        return true;
    }

    bool ExecuteTriggerStep(TriggerData trigger, TriggerStep step, Stack<Action>? undo, List<string> sounds)
    {
        switch (step.Action)
        {
            case TriggerAction.Message: ShowNotice(step.Text); return true;
            case TriggerAction.PlaySound:
                if (Map.Environment.Audio) sounds.Add(step.SoundClip ?? "fire");
                return true;
            case TriggerAction.Dialogue:
                if (Map.Npcs.FirstOrDefault(n => n.Id == step.TargetId) is { } npc && TryStartDialogue(npc)) return true;
                break;
            case TriggerAction.SetFlag:
                if (step.FlagChange is { } change && flags.TryGetValue(change.Flag, out var previous) && SetFlag(change.Flag, change.Value))
                {
                    undo?.Push(() => flags[change.Flag] = previous);
                    return true;
                }
                ShowNotice("Cannot set flag for trigger: " + trigger.Name); return false;
            case TriggerAction.ToggleDoor:
                if (Map.SceneEntities.FirstOrDefault(o => o.Id == step.TargetId && o.IsDoor) is { } door)
                {
                    bool wasOpen = door.DoorOpen;
                    undo?.Push(() => door.DoorOpen = wasOpen);
                    door.DoorOpen = !wasOpen;
                    ShowNotice(door.DoorOpen ? "Door opened." : "Door closed.");
                    return true;
                }
                break;
            case TriggerAction.SpawnMonster:
                if (Map.Monsters.Count >= 1000) { ShowNotice("Monster limit reached."); return false; }
                var monster = ScenePrefab.Clone(step.MonsterTemplate);
                monster.Id = Guid.NewGuid().ToString("N"); monster.X = step.DestinationX; monster.Z = step.DestinationZ;
                Map.Monsters.Add(monster);
                monsters.Add(monster.Id, new(monster, Map.GroundPosition(monster)));
                undo?.Push(() => { Map.Monsters.Remove(monster); monsters.Remove(monster.Id); });
                return true;
            case TriggerAction.Teleport:
                Player = Map.GroundPosition(step.DestinationX, step.DestinationZ); Camera.Snap(Player); return true;
            case TriggerAction.ChangeMap:
                return ChangeMap(step.MapFile, step.DestinationX, step.DestinationZ);
        }
        ShowNotice("Trigger target is missing: " + trigger.Name); return false;
    }
    WorldProgress CaptureProgress() => new()
    {
        Original = initialMap.Restore(), State = Map, PlayerX = Player.X, PlayerZ = Player.Z, Health = PlayerHealth, MaxHealth = Character.MaxHealth,
        TimeOfDay = TimeOfDay, FiredTriggers = FiredTriggers.ToHashSet(), MonsterHealth = monsters.ToDictionary(m => m.Key, m => m.Value.Health),
        SeenDialogues = seenDialogues.ToDictionary(pair => pair.Key, pair => pair.Value.ToHashSet()),
        NpcRoutines = CaptureNpcRoutines(),
        MonsterSpawns = monsters.ToDictionary(m => m.Key, m => new GroundPoint2(m.Value.Spawn.X, m.Value.Spawn.Z))
    };
    void RestoreProgress(WorldProgress world)
    {
        initialMap = MapSnapshot.Capture(world.Original); Map = world.State;
        InitializeNpcRoutines(world.Original, world.NpcRoutines);
        Player = Map.GroundPosition(world.PlayerX, world.PlayerZ);
        Dialogue.Close(); CloseInventory(); InitializeCombat();
        foreach (var actor in Map.Monsters)
        {
            var spawn = world.MonsterSpawns[actor.Id];
            monsters[actor.Id] = new(actor, Map.GroundPosition(spawn.X, spawn.Z)) { Health = world.MonsterHealth[actor.Id] };
        }
        PlayerHealth = Math.Min(world.Health, Character.MaxHealth); TimeOfDay = Map.AlwaysDark ? 0 : world.TimeOfDay;
        FiredTriggers = world.FiredTriggers.ToHashSet(); insideTriggers.Clear(); npcsInGreetingRange.Clear();
        seenDialogues = world.SeenDialogues.ToDictionary(pair => pair.Key, pair => pair.Value.ToHashSet());
        // Loading while standing in a repeatable trigger must not execute it a second time.
        foreach (var trigger in Map.Triggers.Where(t => t.Enabled && t.Contains(Player))) insideTriggers.Add(trigger.Id);
        Camera.ApplySettings(Map.Runtime); Camera.Snap(Player);
    }
    public bool ChangeMap(string mapFile, float x, float z)
    {
        try
        {
            if (!ProjectPaths.ValidAssetId(mapFile) || !mapFile.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Choose a JSON file inside Runtime/Maps.");
            string path = Path.GetFullPath(Path.Combine(ProjectPaths.Root, "Runtime", "Maps", mapFile));
            if (path == CurrentMapPath)
            {
                if (!Map.Contains(x, z)) throw new InvalidDataException("Map entrance is outside the destination map.");
                Player = Map.GroundPosition(x, z); Camera.Snap(Player); return true;
            }
            WorldProgress? destination = visitedWorlds.GetValueOrDefault(path);
            var target = destination?.State ?? MapData.Load(path);
            if (!target.Contains(x, z)) throw new InvalidDataException("Map entrance is outside the destination map.");
            if (destination == null && visitedWorlds.Keys.Append(CurrentMapPath).Distinct().Count() >= 32) throw new InvalidDataException("Visited map limit reached.");
            foreach (var (flag, value) in target.Flags)
                if (flags.TryGetValue(flag, out var current) && WorldFlags.Kind(current) != WorldFlags.Kind(value))
                    throw new InvalidDataException("Conflicting types for flag " + flag);
            var inventory = ScenePrefab.Clone(Inventory); int health = PlayerHealth;
            // Check carried items before changing either world; a malformed destination cannot partially load.
            var previousInventory = target.Player.Inventory;
            try { target.Player.Inventory = inventory; target.Validate(); }
            finally { target.Player.Inventory = previousInventory; }
            visitedWorlds[CurrentMapPath] = CaptureProgress();
            if (destination != null) RestoreProgress(destination);
            else
            {
                Map = target; Map.Player.Inventory = inventory;
                seenDialogues = [];
                initialMap = MapSnapshot.Capture(Map); InitializeCombat(); ResetWorldState();
            }
            RegisterFlags(Map);
            CurrentMapPath = path; Map.Player.Inventory = inventory; PlayerHealth = health;
            Player = Map.GroundPosition(x, z); insideTriggers.Clear(); Dialogue.Close(); CloseInventory();
            Camera.ApplySettings(Map.Runtime); Camera.Snap(Player); ShowNotice("Entered " + Path.GetFileNameWithoutExtension(path)); return true;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
        { ShowNotice("Cannot change map: " + ex.Message); return false; }
    }
    public void SaveProgress(string path)
    {
        var worlds = new Dictionary<string, WorldProgress>(visitedWorlds) { [CurrentMapPath] = CaptureProgress() };
        var progress = new GameProgress { EntryMap = entryMapPath, CurrentMap = CurrentMapPath, Worlds = worlds, Flags = flags };
        progress.Validate(entryMapPath);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temporary = path + ".tmp";
        try
        {
            using (var stream = File.Create(temporary)) JsonSerializer.Serialize(stream, progress);
            File.Move(temporary, path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
        ShowNotice("Progress saved. F9: load.");
    }
    public void LoadProgress(string path)
    {
        using var stream = File.OpenRead(path);
        var progress = JsonSerializer.Deserialize<GameProgress>(stream) ?? throw new InvalidDataException("Empty progress file.");
        progress.Validate(entryMapPath);
        triggerSounds.Clear();
        RestoreProgress(progress.Worlds[progress.CurrentMap]);
        CurrentMapPath = progress.CurrentMap; visitedWorlds = progress.Worlds;
        flags = new(progress.Flags);
        foreach (var world in visitedWorlds.Values) RegisterFlags(world.State);
        UpdateNpcGreetingRange(allowGreeting: false);
        ShowNotice("Progress loaded.");
    }
    void UpdateProgressInput(float dt)
    {
        noticeSeconds = Math.Max(0, noticeSeconds - dt); if (noticeSeconds == 0) Notice = "";
        try
        {
            if (Raylib_cs.Raylib.IsKeyPressed(Raylib_cs.KeyboardKey.F6)) SaveProgress(ProgressPath);
            if (Raylib_cs.Raylib.IsKeyPressed(Raylib_cs.KeyboardKey.F9)) LoadProgress(ProgressPath);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
        { ShowNotice("Progress: " + ex.Message); }
    }
}
