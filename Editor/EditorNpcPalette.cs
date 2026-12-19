using Raylib_cs;
using static Raylib_cs.Raylib;

sealed partial class EditorApp
{
    const int NpcListTop = 136, NpcRowHeight = 42;
    int npcListScroll;
    int NpcListBottom => Top + (GetScreenHeight() - Top - Bottom) / 2;
    NpcData? NpcSpriteTarget => selectCursor && tool == EditTool.NPC ? Selection as NpcData : null;

    void DrawNpcPalette()
    {
        Label("NPCS ON MAP", 16, 108, 15, Text);
        int bottom = NpcListBottom;
        var npcs = document.Map.Npcs;
        int contentHeight = npcs.Count * NpcRowHeight;
        ScrollPalette(ref npcListScroll, NpcListTop, contentHeight, bottom);
        var area = new Rectangle(16, NpcListTop, 218, bottom - NpcListTop);
        bool overList = play == null && !ModalOpen && !WorldPlacementActive && CheckCollisionPointRec(GetMousePosition(), area);
        if (npcs.Count == 0) Label("No NPCs on this map.", 16, NpcListTop + 8, 13, Muted);
        BeginScissorMode((int)area.X, (int)area.Y, (int)area.Width, (int)area.Height);
        for (int i = npcListScroll / NpcRowHeight; i < npcs.Count; i++)
        {
            int y = NpcListTop + i * NpcRowHeight - npcListScroll;
            if (y >= bottom) break;
            var npc = npcs[i];
            var row = new Rectangle(16, y, 212, NpcRowHeight - 4);
            bool hover = overList && CheckCollisionPointRec(GetMousePosition(), row);
            bool selected = npc.Id == selectedId;
            DrawRectangleRec(row, selected || hover ? Border : Card);
            DrawRectangleLinesEx(row, 1, selected ? Accent : Border);
            Label(npc.Name, 25, y + 5, 14, selected ? Accent : Text, 193);
            Label($"X {npc.X:0.##}   Z {npc.Z:0.##}", 25, y + 22, 11, Muted, 193);
            if (hover && IsMouseButtonPressed(MouseButton.Left))
            {
                SetSelectionCursor(true);
                selectedIds.Clear();
                selectedId = npc.Id;
                FocusCamera(document.Map.GroundPosition(npc));
            }
        }
        if (contentHeight > area.Height)
        {
            float thumb = Math.Max(20, area.Height * area.Height / contentHeight);
            float y = area.Y + (area.Height - thumb) * npcListScroll / (contentHeight - area.Height);
            DrawRectangleRec(new(area.X + area.Width - 3, y, 3, thumb), Muted);
        }
        EndScissorMode();

        DrawLine(16, bottom + 7, 234, bottom + 7, Border);
        var actor = NpcSpriteTarget;
        string? sprite = actor == null ? chosenNpcCharacter : string.IsNullOrEmpty(actor.Asset) ? null : actor.Asset;
        Label(actor == null ? "SPRITE FOR NEW NPC" : "SELECTED NPC SPRITE", 16, bottom + 16, 13, Text);
        if (Button("Gold placeholder", 16, bottom + 36, 218, sprite == null, play == null))
            ChangeActorCharacter(null, tool);
        DrawCharacterGraphics(sprite, bottom + 108);
    }

    void DrawCharacterGraphics(string? character, int top)
    {
        DrawSearchField(assetSearch, AssetSearchBounds, "Search graphics...");
        var characters = assets.Sprites.Values.Where(s => s.Id.StartsWith("characters/") &&
            SearchInput.Matches(assetSearch.Value, s.Name, s.Id)).ToArray();
        int bottom = GetScreenHeight() - Bottom;
        var rig = characters.FirstOrDefault(s => s.Id == character)?.Rig;
        int rows = (rig?.Heads is { Length: > 1 } ? 1 : 0) + (rig?.Outfits is { Length: > 1 } ? 1 : 0) +
            (rig?.Helmet != null ? 1 : 0);
        ScrollPalette(ref characterScroll, top, (characters.Length + rows) * 36 + 4);
        BeginScissorMode(0, top, Left, bottom - top);
        if (tool == EditTool.NPC && characters.Length == 0 && assetSearch.Value.Length == 0)
            Label("Add PNG files to Editor/characters", 16, top + 8, 12, Muted, 218);
        int y = top + 4 - characterScroll;
        bool enabled = play == null && GetMouseY() >= top && GetMouseY() < bottom;
        foreach (var sprite in characters)
        {
            if (Button(sprite.Name, 16, y, 218, character == sprite.Id, enabled)) ChangeActorCharacter(sprite.Id, tool);
            y += 36;
            if (sprite.Id == character && rig != null && rows > 0) DrawCharacterParts(rig, y, enabled);
            if (sprite.Id == character) y += rows * 36;
        }
        EndScissorMode();
    }

    void DrawCharacterParts(CharacterRig rig, int y, bool enabled)
    {
        ICharacter? actor = tool switch
        {
            EditTool.Player => document.Map.Player,
            EditTool.Monster => Selection as MonsterData,
            _ => NpcSpriteTarget
        };
        var look = (actor != null ? actor.Look : tool == EditTool.Monster ? chosenMonsterLook : chosenNpcLook)
            ?? new CharacterLook();
        void Change(CharacterLook value)
        {
            CharacterLook? next = value == new CharacterLook() ? null : value;
            if (actor != null) { document.Checkpoint(); actor.Look = next; }
            if (tool == EditTool.Monster)
            {
                if (actor is MonsterData monster) chosenMonsterCharacter = monster.Asset;
                chosenMonsterLook = next;
            }
            if (tool == EditTool.NPC && actor == null) chosenNpcLook = next;
        }
        void Row(string title, string[] sheets, string? current, bool optional, Action<string?> select)
        {
            int count = sheets.Length + (optional ? 1 : 0);
            int index = Math.Max(0, Array.IndexOf(sheets, current) + (optional ? 1 : 0));
            string? Option(int i) => i == 0 ? null : sheets[i - (optional ? 1 : 0)];
            string name = Option(index) ?? (optional ? "None" : sheets[0]);
            Label(title, 20, y + 9, 13, Muted);
            Label(Path.GetFileNameWithoutExtension(name).Replace('_', ' '), 117, y + 9, 13, Text, 80);
            if (Button("<", 79, y, 30, false, enabled)) select(Option((index + count - 1) % count));
            if (Button(">", 204, y, 30, false, enabled)) select(Option((index + 1) % count));
            y += 36;
        }
        if (rig.Heads is { Length: > 1 } heads)
            Row("Head", heads, look.Head, false, file => Change(look with { Head = file }));
        if (rig.Outfits is { Length: > 1 } outfits)
            Row("Outfit", outfits, look.Outfit, false, file => Change(look with { Outfit = file }));
        if (rig.Helmet?.Sheets is { } helmets)
            Row("Helmet", helmets, look.Helmet, true, file => Change(look with { Helmet = file }));
    }
}
