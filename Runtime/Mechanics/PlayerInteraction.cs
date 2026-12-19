using System.Numerics;

sealed partial class PlaySession
{
    readonly HashSet<string> npcsInGreetingRange = [];
    Dictionary<string, HashSet<string>> seenDialogues = [];
    public InventoryGrid Inventory => Map.Player.Inventory;
    public bool InventoryOpen { get; private set; }
    public ChestData? OpenedChest { get; private set; }
    public NpcData? NearbyNpc => Map.Npcs.Where(n => Vector3.Distance(Map.GroundPosition(n), Player) <= Character.InteractionRange)
        .OrderBy(n => Vector3.DistanceSquared(Map.GroundPosition(n), Player)).FirstOrDefault();
    public SceneObject? InteractionTarget => Map.Npcs.Where(npc => AvailableDialogue(npc) != null).Cast<SceneObject>().Concat(Map.Chests)
        .Where(item => Vector3.Distance(Map.GroundPosition(item), Player) <= Character.InteractionRange)
        .OrderBy(item => Vector3.DistanceSquared(Map.GroundPosition(item), Player)).FirstOrDefault();

    DialogueTree? AvailableDialogue(NpcData npc)
    {
        var seen = seenDialogues.GetValueOrDefault(npc.Id);
        return npc.Dialogues.FirstOrDefault(tree => (!tree.Once || seen?.Contains(tree.StartId) != true) &&
            (tree.Condition == null || MatchesFlag(tree.Condition)));
    }

    public bool TryStartDialogue(NpcData npc)
    {
        if (!PlayerAlive || Dialogue.Active || InventoryOpen || AvailableDialogue(npc) is not { } tree) return false;
        StartDialogue(npc, tree);
        return true;
    }

    void StartDialogue(NpcData npc, DialogueTree tree)
    {
        Dialogue.Begin(npc, tree);
        if (!tree.Once) return;
        if (!seenDialogues.TryGetValue(npc.Id, out var seen)) seenDialogues[npc.Id] = seen = [];
        seen.Add(tree.StartId);
    }

    public bool Interact()
    {
        if (!PlayerAlive || Dialogue.Active || InventoryOpen) return false;
        switch (InteractionTarget)
        {
            case NpcData npc:
                if (!TryStartDialogue(npc)) return false;
                UpdateNpcGreetingRange(allowGreeting: false);
                return true;
            case ChestData chest:
                return OpenChest(chest);
            default:
                return false;
        }
    }

    void UpdateNpcGreetingRange(bool allowGreeting)
    {
        float rangeSquared = Character.InteractionRange * Character.InteractionRange;
        float closest = float.PositiveInfinity;
        NpcData? speaker = null;
        DialogueTree? greeting = null;
        foreach (var npc in Map.Npcs)
        {
            if (!npc.StartsDialogueOnApproach) continue;
            float distance = Vector3.DistanceSquared(Map.GroundPosition(npc), Player);
            if (distance > rangeSquared)
            {
                npcsInGreetingRange.Remove(npc.Id);
                continue;
            }
            // Record overlapping ranges together so closing one greeting leaves the player free to move.
            if (npcsInGreetingRange.Add(npc.Id) && allowGreeting && distance < closest && AvailableDialogue(npc) is { } tree)
            {
                closest = distance;
                speaker = npc;
                greeting = tree;
            }
        }
        if (speaker != null && greeting != null) StartDialogue(speaker, greeting);
    }

    public bool OpenChest(ChestData chest)
    {
        if (!PlayerAlive || Dialogue.Active || !Map.Chests.Contains(chest) || Vector3.Distance(Map.GroundPosition(chest), Player) > Character.InteractionRange) return false;
        chest.Opened = true; OpenedChest = chest; InventoryOpen = true; return true;
    }
    public void ToggleInventory()
    {
        if (!PlayerAlive || Dialogue.Active) return;
        if (InventoryOpen) CloseInventory();
        else { OpenedChest = null; InventoryOpen = true; }
    }
    public void CloseInventory() { InventoryOpen = false; OpenedChest = null; }
}
