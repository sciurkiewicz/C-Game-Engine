using System.Numerics;
using Raylib_cs;
using static Raylib_cs.Raylib;

sealed partial class EditorApp
{
    public void RunDialogueSequenceInteractionChecks()
    {
        SetWindowSize(1440, 900); play = null; document.New(20, 12); tool = EditTool.Select; selectedId = null;
        focus = Vector3.Zero; camera.Snap(focus); TestFrame();
        var npc = document.PlaceNpc(null, new(1, 0, 0));
        OpenDialogue(npc); TestFrame();
        int x = GetScreenWidth() - 324, by = GetScreenHeight() - 244;
        Click(x + 210, 231);
        Verify(DialogueNpc!.StartsDialogueOnApproach, "the Start node can enable NPC greetings");
        DialogueUndo();
        Verify(!DialogueNpc!.StartsDialogueOnApproach, "undo restores player-initiated dialogue");
        DialogueUndo(true);
        Verify(DialogueNpc!.StartsDialogueOnApproach, "redo restores NPC greetings");
        var tree = DialogueNpc.Dialogue;
        var first = tree.Node(tree.Node(tree.StartId).Next.Single()); string firstId = first.Id;
        string[] oldChoices = first.Next.ToArray(); string answerId = tree.Node(oldChoices[0]).Next.Single();
        dialogueNodeId = firstId; TestFrame();
        Click(x + 210, by + 15); string secondId = dialogueNodeId!;
        Verify(DialogueNode?.Kind == DialogueKind.Npc && first.Next.Single() == secondId && DialogueNode.Next.SequenceEqual(oldChoices),
            "NPC Reply inserts a line while preserving existing player options");
        Click(x + 210, by + 15); string thirdId = dialogueNodeId!;
        Verify(DialogueNode?.Kind == DialogueKind.Npc && tree.Node(secondId).Next.Single() == thirdId && DialogueNode.Next.SequenceEqual(oldChoices),
            "NPC Reply creates another consecutive NPC line");
        Click(x + 65, by + 15); string extraReplyId = dialogueNodeId!;
        Verify(DialogueNode?.Kind == DialogueKind.Player && tree.Node(thirdId).Next.SequenceEqual(oldChoices.Append(extraReplyId)),
            "Player Reply adds an option after the NPC sequence");
        Click(x + 210, by + 15); string endId = dialogueNodeId!;
        Verify(DialogueNode?.Kind == DialogueKind.Npc && tree.Node(extraReplyId).Next.Single() == endId, "NPC Reply follows a player option");
        DialogueUndo(); tree = DialogueNpc!.Dialogue;
        Verify(tree.Node(extraReplyId).Next.Count == 0, "undo removes an added NPC Reply");
        DialogueUndo(true); tree = DialogueNpc!.Dialogue;
        Verify(tree.Node(extraReplyId).Next.Single() == endId, "redo restores the NPC Reply");
        dialogueNodeId = answerId; FocusDialogueNode(); TestFrame();
        Click(x + 210, by + 15); string answer2Id = dialogueNodeId!;
        Click(x + 210, by + 15); string answer3Id = dialogueNodeId!;
        Click(x + 65, by + 15); string backId = dialogueNodeId!;
        Click(x + 120, by - 77); Click(GetScreenWidth() - 80, 47); ClickDialogueNode(firstId);
        Verify(tree.Node(backId).Next.Single() == firstId, "NPC sequence can finish with a player option returning to the introduction");
        ClickDialogueNode(firstId); string before = document.Map.Serialize(); Click(x + 65, by + 15);
        Verify(document.Map.Serialize() == before, "Player Reply is disabled before an unfinished NPC sequence");
        tree.Validate(); TestFrame(); TestFrame();
        WorldRenderer.Screenshot(Path.Combine(ProjectPaths.Root, "Editor", "obj", "dialogue-sequence-editor.png"));
        Click(GetScreenWidth() - 280, 47); string saved = document.Map.Serialize();
        var loaded = MapData.Load(mapPath);
        Verify(!document.Dirty && loaded.Serialize() == saved && loaded.Npcs.Single().StartsDialogueOnApproach,
            "save/load preserves sequences, original options and the NPC greeting setting");
        document.Map.Save(Path.Combine(ProjectPaths.Root, "Editor", "obj", "dialogue-sequence-runtime.json"));
        Press(KeyboardKey.Escape); Press(KeyboardKey.F5);
        Verify(play?.Dialogue.Current?.Id == firstId && play.Dialogue.Choices.Count == 0, "an NPC in range opens the first line without player input");
        Press(KeyboardKey.One); Verify(play!.Dialogue.Current?.Id == firstId, "numbered keys cannot skip NPC lines");
        Press(KeyboardKey.Enter); Verify(play.Dialogue.Current?.Id == secondId, "Enter continues by one NPC line");
        Click((int)(viewport.X + viewport.Width / 2), (int)(viewport.Y + viewport.Height - 65));
        Verify(play.Dialogue.Current?.Id == thirdId && play.Dialogue.Choices.Count == 3, "clicking continue displays the next line and its player choices");
        Press(KeyboardKey.One); Verify(play.Dialogue.Current?.Id == answerId, "player option begins a new NPC sequence");
        Press(KeyboardKey.Enter); Verify(play.Dialogue.Current?.Id == answer2Id, "NPC continues after a player option");
        TestFrame(); TestFrame();
        WorldRenderer.Screenshot(Path.Combine(ProjectPaths.Root, "Editor", "obj", "dialogue-sequence-playtest.png"));
        Press(KeyboardKey.Enter); Verify(play.Dialogue.Current?.Id == answer3Id && play.Dialogue.Choices.Single().Id == backId, "last NPC line offers the return reply");
        Press(KeyboardKey.One); Verify(play.Dialogue.Current?.Id == firstId, "return restarts the earlier NPC sequence");
        Press(KeyboardKey.Enter); Press(KeyboardKey.Enter); Press(KeyboardKey.Three);
        Verify(play.Dialogue.Current?.Id == endId && play.Dialogue.Continuation == null && play.Dialogue.Choices.Count == 0, "extra Player Reply leads to its terminal NPC line");
        Press(KeyboardKey.Enter); Verify(play != null && !play.Dialogue.Active, "Enter ends a terminal NPC line without exiting playtest");
        Press(KeyboardKey.E); Verify(play!.Dialogue.Current?.Id == firstId, "E can reopen a conversation after an automatic greeting");
        Press(KeyboardKey.Escape); Verify(play != null && !play.Dialogue.Active, "Escape closes during an NPC sequence");
        Press(KeyboardKey.F5); Verify(document.Map.Serialize() == saved && !document.Dirty, "playtest leaves the editor's dialogue unchanged");
        RunDialogueFlagInteractionChecks();
        Console.WriteLine("Dialogue sequence interaction checks passed: Player Reply/NPC Reply, preserved options, undo/redo, save/load, Enter/click continuation, redirects, endings and playtest isolation.");
    }

    void RunDialogueFlagInteractionChecks()
    {
        document.New(20, 12);
        var npc = document.PlaceNpc(null, new(1, 0, 0));
        npc.Solid = false;
        var boss = document.PlaceMonster(null, new(-1.2f, 0, 0));
        boss.MaxHealth = 1;
        TestFrame();
        ClickHeader("Flags");
        Verify(worldPage == FlagsPage, "the toolbar opens the flags tab");
        var box = WorldToolsBounds;
        Click((int)box.X + 136, (int)box.Y + 489);
        AppendEdit("isBossDead");
        Press(KeyboardKey.Enter);
        Verify(document.Map.Flags.TryGetValue("isBossDead", out var initial) && !initial.GetBoolean(), "a new Boolean flag defaults to false");
        Press(KeyboardKey.Escape);

        monsterSettingsId = boss.Id;
        TestFrame();
        box = MonsterSettingsBounds;
        Click((int)box.X + 290, (int)box.Y + 325);
        Verify(boss.DefeatFlag == "isBossDead", "the monster can set the flag upon defeat");
        Press(KeyboardKey.Escape);

        OpenDialogue(npc);
        TestFrame();
        Click(400, 87);
        var alternate = npc.AlternateDialogues.Single();
        Verify(EditedDialogue == alternate, "adding a dialogue opens an independent tree");
        int x = GetScreenWidth() - 324;
        Click(x + 140, 298);
        Click(x + 140, 340);
        Click(x + 140, 382);
        Verify(alternate.Once && alternate.Condition?.Flag == "isBossDead" && alternate.Condition.Value.GetBoolean(),
            "a dialogue can require a flag and be one-time");
        var firstLine = alternate.Node(alternate.Node(alternate.StartId).Next.Single());
        var position = LayoutTree(alternate)[firstLine.Id];
        Click((int)position.X + 40, (int)position.Y + 30);
        Click(x + 140, 201);
        AppendEdit("Boss defeated.");
        Input(2, (int)KeyboardKey.LeftControl); Press(KeyboardKey.Enter); Input(1, (int)KeyboardKey.LeftControl); TestFrame();
        Verify(firstLine.Text == "Boss defeated.", "the alternate has its own greeting");
        Click(GetScreenWidth() - 280, 47);
        var loaded = MapData.Load(mapPath);
        Verify(loaded.Npcs.Single().AlternateDialogues.Single().Condition?.Value.GetBoolean() == true &&
            loaded.Monsters.Single().DefeatFlag == "isBossDead", "the map saves the conditional dialogue and monster binding");
        Press(KeyboardKey.Escape);
        Press(KeyboardKey.F5);
        Press(KeyboardKey.E);
        Verify(play?.Dialogue.Current?.Id == npc.Dialogue.Node(npc.Dialogue.StartId).Next.Single(), "before the boss fight the NPC uses the default greeting");
        Press(KeyboardKey.Escape);
        Press(KeyboardKey.Space);
        Verify(play!.Flags["isBossDead"].GetBoolean(), "defeating the boss in Play sets the flag");
        Press(KeyboardKey.E);
        Verify(play.Dialogue.Current?.Text == "Boss defeated.", "the NPC uses the alternate greeting once the boss is defeated");
        Press(KeyboardKey.Escape);
        Press(KeyboardKey.E);
        Verify(play.Dialogue.Current?.Id == npc.Dialogue.Node(npc.Dialogue.StartId).Next.Single(), "the one-time greeting falls back to the default");
        Press(KeyboardKey.F5);
        Console.WriteLine("Dialogue flag interaction checks passed: flag creation, monster defeat binding, conditional greeting, one-time fallback and map save.");
    }
}
