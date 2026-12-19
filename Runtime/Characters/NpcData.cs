using System.Text.Json.Serialization;

sealed class NpcData : SceneObject, ICharacter
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CharacterLook? Look { get; set; }
    public const int MaxAlternateDialogues = 16;
    public string Name { get; set; } = "NPC";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool StartsDialogueOnApproach { get; set; }
    public DialogueTree Dialogue { get; set; } = DialogueTree.CreateDefault();
    public List<DialogueTree> AlternateDialogues { get; set; } = [];
    public List<NpcRoutine> Routines { get; set; } = [];
    [JsonIgnore]
    public IEnumerable<DialogueTree> Dialogues => AlternateDialogues.Append(Dialogue);

    public void ValidateDialogues()
    {
        if (Dialogue == null || AlternateDialogues == null || AlternateDialogues.Count > MaxAlternateDialogues ||
            AlternateDialogues.Any(tree => tree == null) || Dialogues.Select(tree => tree.StartId).Distinct().Count() != AlternateDialogues.Count + 1)
            throw new InvalidDataException("Invalid conversations for " + Name);
        foreach (var tree in Dialogues) tree.Validate();
    }
    public NpcData() { Height = 1.6f; }
}
