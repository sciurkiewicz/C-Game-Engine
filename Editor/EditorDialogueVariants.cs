sealed partial class EditorApp
{
    string? dialogueTreeId;

    DialogueTree? EditedDialogue
    {
        get
        {
            if (DialogueNpc is not { } npc) return null;
            return npc.Dialogues.FirstOrDefault(tree => tree.StartId == dialogueTreeId) ?? npc.Dialogue;
        }
    }

    void SelectDialogue(DialogueTree tree)
    {
        dialogueTreeId = dialogueNodeId = tree.StartId;
        replyLinkId = null;
        treePan = new(20, 20);
    }

    void DrawDialogueVariants(NpcData npc, bool enabled)
    {
        var choices = npc.Dialogues.ToArray();
        var current = EditedDialogue!;
        int index = Array.IndexOf(choices, current);
        bool alternate = index < npc.AlternateDialogues.Count;
        const int y = 72;
        if (Button("<", 32, y, 32, false, enabled && index > 0, true))
        { SelectDialogue(choices[index - 1]); return; }
        Label($"{index + 1}/{choices.Length}  " + (current.Title ?? (alternate ? "Dialogue " + (index + 1) : "Default dialogue")),
            74, y + 8, 15, Text, 225);
        if (Button(">", 307, y, 32, false, enabled && index < choices.Length - 1, true))
        { SelectDialogue(choices[index + 1]); return; }
        if (Button("+ Dialogue", 351, y, 104, false, enabled && npc.AlternateDialogues.Count < NpcData.MaxAlternateDialogues, true))
        {
            document.Checkpoint();
            var tree = DialogueTree.CreateDefault();
            tree.Title = "Dialogue " + choices.Length;
            npc.AlternateDialogues.Add(tree);
            SelectDialogue(tree);
            return;
        }
        if (Button("Rename", 467, y, 86, false, enabled, true))
            BeginTextEdit("Dialogue title", current.Title ?? "Default dialogue", 80, false, title =>
            { document.Checkpoint(); current.Title = title.Trim(); });
        if (Button("Priority up", 565, y, 94, false, enabled && alternate && index > 0, true)) Move(-1);
        if (Button("Priority down", 671, y, 106, false, enabled && index < npc.AlternateDialogues.Count - 1, true)) Move(1);
        if (Button("Remove", 789, y, 80, false, enabled && alternate, true))
        {
            document.Checkpoint();
            npc.AlternateDialogues.RemoveAt(index);
            SelectDialogue(npc.Dialogue);
        }

        void Move(int direction)
        {
            document.Checkpoint();
            int next = index + direction;
            (npc.AlternateDialogues[index], npc.AlternateDialogues[next]) = (npc.AlternateDialogues[next], npc.AlternateDialogues[index]);
        }
    }
}
