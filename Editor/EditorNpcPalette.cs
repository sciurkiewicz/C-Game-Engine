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
        ScrollPalette(ref characterScroll, top, characters.Length * 36 + 4);
        BeginScissorMode(0, top, Left, bottom - top);
        if (tool == EditTool.NPC && characters.Length == 0 && assetSearch.Value.Length == 0)
            Label("Add PNG files to Editor/characters", 16, top + 8, 12, Muted, 218);
        int y = top + 4 - characterScroll;
        foreach (var sprite in characters)
        {
            if (Button(sprite.Name, 16, y, 218, character == sprite.Id,
                play == null && GetMouseY() >= top && GetMouseY() < bottom)) ChangeActorCharacter(sprite.Id, tool);
            y += 36;
        }
        EndScissorMode();
    }
}
