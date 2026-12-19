using System.Numerics;
using Raylib_cs;
using static Raylib_cs.Raylib;

enum EditTool { Select, Place, Ground, Player, NPC, Sculpt, Water, Chest, Monster, Walls, Flags }

sealed partial class EditorApp : IDisposable
{
    const int Left = 252, Right = 260, Top = 88, Bottom = 32;
    readonly WorldAssets assets = new();
    readonly WorldRenderer renderer;
    readonly MapDocument document;
    readonly string mapPath;
    readonly EditorCamera camera = new(Vector3.Zero);
    readonly DialogueOverlay dialogueUi = new();
    readonly InventoryOverlay inventoryUi = new();
    readonly CombatOverlay combatUi = new();
    readonly WorldVisualEffects visualEffects = new();
    readonly WorldHeatHaze editorHeatHaze = new();
    readonly WorldAudio audio = new();
    RenderTexture2D canvas;
    Vector3 focus;
    EditTool tool = EditTool.Select;
    bool selectCursor;
    string? selectedId;
    string chosenAsset = "", chosenTerrain = "grass";
    string? chosenCharacter;
    string? chosenNpcCharacter;
    string? chosenMonsterCharacter;
    CharacterLook? chosenNpcLook, chosenMonsterLook;
    float placeHeight = 2;
    bool placeSolid = true, snap = true, grid = true, exit, closeRequested;
    int category = 1, scroll, brushRadius, groundScroll, characterScroll;
    SculptMode sculptMode;
    float sculptRadius = 3, sculptStrength = 3, flattenHeight;
    bool eraseWater;
    bool gesture, dragging, dragArmed;
    Vector3 dragOffset, dragOrigin;
    Vector3 lastPaint;
    string status = "Ready. Choose an asset, then click the map.";
    string? pendingAction;
    PlaySession? play;
    int playFps = 60;
    Rectangle viewport;
    readonly string[] categories = ["all", "vegetation", "rocks", "props", "effects"];
    static readonly Color Background = new(17, 23, 31, 255), Panel = new(24, 32, 43, 255),
        Card = new(33, 44, 57, 255), Border = new(49, 64, 79, 255), Text = new(222, 233, 239, 255),
        Muted = new(140, 160, 176, 255), Accent = new(104, 217, 175, 255);
    SceneObject? Selection => document.Map.SceneEntities.FirstOrDefault(o => o.Id == selectedId);
    bool UsingSelectionCursor => tool == EditTool.Select || selectCursor;
    bool ModalOpen => pendingAction != null || creatingMap || dialogueNpcId != null || npcRoutineId != null || textEdit != null || ItemEditorOpen || monsterSettingsId != null || launchOptions != null || worldPage != null || waterSettingsOpen || launchMenuOpen || menuDismissedThisFrame || sceneSearchOpen || brushSettingsOpen || editorSettingsOpen || recoveryPrompt || recoveryListOpen || roadListOpen || fragmentLibraryOpen || fragmentOptionsOpen;

    public EditorApp(string mapPath, bool testing = false)
    {
        this.mapPath = mapPath;
        renderer = new(assets);
        MapData map;
        bool loaded = false;
        try
        {
            loaded = File.Exists(mapPath);
            map = loaded ? MapData.Load(mapPath) : MapData.CreateDemo(assets.Sprites.Keys);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            map = MapData.CreateDemo(assets.Sprites.Keys); loaded = false;
            status = "Map could not be loaded: " + ex.Message;
        }
        document = new(map, loaded);
        var first = assets.Sprites.Values.FirstOrDefault(a => a.Id.Contains("/trees/")) ??
            assets.Sprites.Values.FirstOrDefault(a => !GroundGrass.IsTexture(a.Id));
        if (first != null) Choose(first);
        tool = EditTool.Select;
        chosenCharacter = map.Player.Asset;
        focus = map.GroundPosition(map.Player.X, map.Player.Z);
        ApplyRuntimeSettings();
        int missing = map.Objects.Count(o => !assets.Sprites.ContainsKey(o.Asset)) + map.Chests.Count(c => !assets.Sprites.ContainsKey(c.Asset)) + map.Tiles.Distinct().Count(t => !assets.Terrain.ContainsKey(t)) + map.Roads.Count(r => !assets.Terrain.ContainsKey(r.Material)) +
            map.Npcs.Count(n => n.Asset != "" && !assets.Sprites.ContainsKey(n.Asset)) +
            map.Monsters.Count(m => m.Asset != "" && !assets.Sprites.ContainsKey(m.Asset)) +
            (map.Player.Sprite != "" && !assets.Sprites.ContainsKey(map.Player.Sprite) ? 1 : 0);
        if (missing > 0) status = $"Missing assets: {missing}. Placeholders are shown; original references are preserved.";
        if (assets.Warnings.Count > 0) status = $"Could not load {assets.Warnings.Count} images. Other assets are available.";
        InitializeEditorPreferences(testing);
    }
    public void Run(bool smoke)
    {
        int frames = 0;
        while (!exit)
        {
            if (WindowShouldClose() && !closeRequested)
            {
                closeRequested = true;
                Request("exit");
            }
            ResizeCanvas();
            float dt = Math.Min(GetFrameTime(), .05f);
            if (pendingAction == null) Update(dt);
            UpdateAutosave();
            Render();
            if (smoke && ++frames == 12) WorldRenderer.Screenshot(Path.Combine(ProjectPaths.Root, "Editor", "editor-smoke.png"));
            if (smoke && frames >= 15) break;
        }
    }
    void ResizeCanvas()
    {
        viewport = new(Left, Top, GetScreenWidth() - Left - Right, GetScreenHeight() - Top - Bottom);
        if (canvas.Texture.Width == (int)viewport.Width && canvas.Texture.Height == (int)viewport.Height) return;
        if (canvas.Id != 0) UnloadRenderTexture(canvas);
        canvas = SceneRenderTarget.Create((int)viewport.Width, (int)viewport.Height);
        SetTextureFilter(canvas.Texture, TextureFilter.Bilinear);
    }
    bool InViewport => CheckCollisionPointRec(GetMousePosition(), viewport) && !OverMinimap;
    Ray MouseRay => GetScreenToWorldRayEx(GetMousePosition() - new Vector2(viewport.X, viewport.Y), camera.View, (int)viewport.Width, (int)viewport.Height);
    Vector3? MouseTerrainPoint => TerrainGeometry.Raycast(document.Map, MouseRay);
    Vector3 Snap(Vector3 p)
    {
        if (snap) { p.X = MathF.Round(p.X * 2) / 2; p.Z = MathF.Round(p.Z * 2) / 2; }
        return document.Map.Clamp(p);
    }
    void Update(float dt)
    {
        menuDismissedThisFrame = false;
        if(waterFlowStrokeActive && (tool!=EditTool.Water||!waterFlowBrush||ModalOpen||!InViewport||!IsMouseButtonDown(MouseButton.Left)))EndWaterFlowStroke();
        if(riverStrokeActive && (tool!=EditTool.Water||!riverBrush||ModalOpen||!InViewport||!IsMouseButtonDown(MouseButton.Left)))EndRiverStroke();
        if (launchMenuOpen) { UpdateLaunchMenu(); return; }
        if (textEdit != null) { UpdateTextEdit(); return; }
        if (fragmentLibraryOpen) { if (IsKeyPressed(KeyboardKey.Escape)) fragmentLibraryOpen = false; return; }
        if (fragmentOptionsOpen) { if (IsKeyPressed(KeyboardKey.Escape)) fragmentOptionsOpen = false; return; }
        if (roadListOpen)
        {
            if (IsKeyPressed(KeyboardKey.Escape)) roadListOpen = false;
            bool control = IsKeyDown(KeyboardKey.LeftControl) || IsKeyDown(KeyboardKey.RightControl);
            if (control && IsKeyPressed(KeyboardKey.Z)) Undo();
            if (control && IsKeyPressed(KeyboardKey.Y)) Redo();
            return;
        }
        if (recoveryPrompt || recoveryListOpen)
        { if (IsKeyPressed(KeyboardKey.Escape)) recoveryPrompt = recoveryListOpen = false; return; }
        if (sceneSearchOpen) { UpdateSceneSearch(); return; }
        if (brushSettingsOpen) { if (IsKeyPressed(KeyboardKey.Escape)) brushSettingsOpen = false; return; }
        if (editorSettingsOpen) { if (IsKeyPressed(KeyboardKey.Escape)) editorSettingsOpen = false; return; }
        if (waterSettingsOpen) { UpdateWaterSettings(); return; }
        if (worldPage != null) { UpdateWorldTools(); return; }
        if (launchOptions != null) { UpdateLaunchOptions(); return; }
        if (creatingMap) { UpdateNewMap(); return; }
        if (ItemEditorOpen) { UpdateItemEditor(); return; }
        if (monsterSettingsId != null) { UpdateMonsterSettings(); return; }
        if (dialogueNpcId != null) { UpdateDialogueEditor(); return; }
        if (npcRoutineId != null && npcRouteDraft == null) { UpdateNpcRoutineEditor(); return; }
        if (play == null && WorldPlacementActive) { UpdateWorldPlacement(dt); return; }
        if (play == null && UpdateAssetSearch()) return;
        if (IsKeyPressed(KeyboardKey.F5)) TogglePlay();
        if (play != null)
        {
            if (IsKeyPressed(KeyboardKey.Escape) && !play.Dialogue.Active && !play.InventoryOpen) { TogglePlay(); return; }
            play.Update(dt, InViewport ? GetMouseWheelMove() : 0);
            visualEffects.Update(play,dt);
            if (playFps != play.Map.Runtime.TargetFps) { playFps = play.Map.Runtime.TargetFps; SetTargetFPS(playFps); }
            audio.Update(play, dt);
            return;
        }
        bool ctrl = IsKeyDown(KeyboardKey.LeftControl) || IsKeyDown(KeyboardKey.RightControl);
        if (FragmentShortcuts(ctrl)) return;
        if (ctrl && IsKeyPressed(KeyboardKey.F)) { OpenSceneSearch(); return; }
        if (ctrl && IsKeyPressed(KeyboardKey.S)) Save();
        if (ctrl && IsKeyPressed(KeyboardKey.O)) Request("load");
        if (ctrl && IsKeyPressed(KeyboardKey.N)) Request("new");
        if (ModalOpen) return;
        if (ctrl && IsKeyPressed(KeyboardKey.Z)) Undo();
        if (ctrl && IsKeyPressed(KeyboardKey.Y)) Redo();
        if (!selectCursor && WallShortcuts(ctrl)) return;
        if (ctrl && IsKeyPressed(KeyboardKey.D)) Duplicate();
        if (IsKeyPressed(KeyboardKey.Delete)) Delete();
        if (IsKeyPressed(KeyboardKey.One)) SwitchTool(EditTool.Select);
        if (IsKeyPressed(KeyboardKey.Two)) SwitchTool(EditTool.Place);
        if (IsKeyPressed(KeyboardKey.Three)) SwitchTool(EditTool.Ground);
        if (IsKeyPressed(KeyboardKey.Four)) SwitchTool(EditTool.Player);
        if (IsKeyPressed(KeyboardKey.Five)) SwitchTool(EditTool.NPC);
        if (IsKeyPressed(KeyboardKey.Six)) SwitchTool(EditTool.Sculpt);
        if (IsKeyPressed(KeyboardKey.Seven)) SwitchTool(EditTool.Water);
        if (IsKeyPressed(KeyboardKey.Eight)) SwitchTool(EditTool.Chest);
        if (IsKeyPressed(KeyboardKey.Nine)) SwitchTool(EditTool.Monster);
        if (IsKeyPressed(KeyboardKey.Zero)) OpenWallTool();
        if (IsKeyPressed(KeyboardKey.G)) grid = !grid;
        if (IsKeyPressed(KeyboardKey.M)) ToggleMinimap();
        if (IsKeyPressed(KeyboardKey.V)) CycleEditorView();
        if (IsKeyPressed(KeyboardKey.F)) { focus = Selection is { } item ? document.Map.GroundPosition(item) : document.Map.GroundPosition(document.Map.Player.X, document.Map.Player.Z); camera.Snap(focus); }
        if (!selectCursor && RoadShortcuts()) return;
        if (IsKeyPressed(KeyboardKey.Escape)) { SwitchTool(EditTool.Select); selectedId = null; selectedIds.Clear(); activePrefab = null; }
        if (UpdateMinimapInput()) return;
        if (UpdateEditorCamera(dt, ctrl))
        { EndWaterFlowStroke(); EndRiverStroke(); document.EndSculptStroke(); EndGridWallStroke(); gesture = dragging = dragArmed = false; marqueeStart = null; fragmentDragStart = null; return; }
        if (UpdateFragmentTool()) return;
        if (!selectCursor && UpdateWallTool()) return;
        if (UpdateMarquee()) return;
        if (!IsMouseButtonDown(MouseButton.Left))
        {
            if (gesture) document.EndSculptStroke();
            gesture = false; dragging = false; dragArmed = false; roadDraggedPoint = -1;
        }
        if (!InViewport) return;
        if (UsingSelectionCursor) { UpdateSelectionCursor(ctrl); return; }
        if(tool==EditTool.Water&&waterFlowBrush) { UpdateWaterFlowBrush();return; }
        if(tool==EditTool.Water&&riverBrush) { UpdateRiverBrush();return; }
        var ground = MouseTerrainPoint;
        if (!ground.HasValue || !document.Map.Contains(ground.Value.X, ground.Value.Z)) return;
        if (UpdateLandscapeTools(ground.Value)) return;
        Vector3 point = Snap(ground.Value);
        if (PlaceActivePrefab(point)) return;
        if (UpdateObjectBrush(ground.Value)) return;
        if (tool == EditTool.Place && IsMouseButtonPressed(MouseButton.Left) && chosenAsset.Length > 0)
        {
            if (document.Map.Objects.Count >= 10000) { status = "Object limit reached (10000)."; return; }
            selectedId = document.Place(chosenAsset, point, placeHeight, placeSolid).Id;
            status = "Object placed. Switch to Select (1) to move it.";
        }
        if (tool == EditTool.Player && IsMouseButtonPressed(MouseButton.Left))
        {
            document.Checkpoint();
            document.Map.Player.X = point.X; document.Map.Player.Z = point.Z;
            document.Map.Player.Asset = chosenCharacter;
            status = "Player start updated.";
        }
        if (tool == EditTool.NPC && IsMouseButtonPressed(MouseButton.Left))
        {
            var npc = document.PlaceNpc(chosenNpcCharacter, point);
            npc.Look = chosenNpcLook;
            selectedId = npc.Id;
            selectedIds.Clear();
            status = "NPC placed. Select / Move switches to editing.";
        }
        if (tool == EditTool.Chest && IsMouseButtonPressed(MouseButton.Left))
        {
            selectedId = document.PlaceChest(point, ChestHeight).Id;
            status = "Chest placed. Click to place another; Items assigns its contents.";
        }
        if (tool == EditTool.Monster && IsMouseButtonPressed(MouseButton.Left))
        {
            var monster = document.PlaceMonster(chosenMonsterCharacter, point);
            monster.Look = chosenMonsterLook;
            selectedId = monster.Id;
            status = "Monster placed. Click to place another; Stats configures combat.";
        }
        if (tool == EditTool.Water && IsMouseButtonPressed(MouseButton.Left))
        {
            status = document.FillWater(ground.Value, eraseWater) switch
            {
                WaterEditResult.Filled => "Basin filled to the selected water level.",
                WaterEditResult.Drained => "Basin drained.",
                WaterEditResult.Unchanged => "This basin is already filled.",
                _ => eraseWater ? "Click inside a filled basin." : "Click below the water level. Dig a basin with Sculpt first."
            };
        }
        if (tool == EditTool.Ground && IsMouseButtonDown(MouseButton.Left) && (gesture || IsMouseButtonPressed(MouseButton.Left)))
        {
            if (!gesture) { document.Checkpoint(); gesture = true; lastPaint = ground.Value; }
            int steps = Math.Max(1, (int)MathF.Ceiling(Vector3.Distance(lastPaint, ground.Value) * 2));
            for (int step = 1; step <= steps; step++)
            {
                var sample = Vector3.Lerp(lastPaint, ground.Value, step / (float)steps);
                document.Paint(sample, brushRadius, chosenTerrain);
            }
            lastPaint = ground.Value;
        }
        if (tool == EditTool.Sculpt && IsMouseButtonDown(MouseButton.Left) && (gesture || IsMouseButtonPressed(MouseButton.Left)))
        {
            if (terrainStamp)
            {
                if (!IsMouseButtonPressed(MouseButton.Left)) return;
                bool inverted = IsKeyDown(KeyboardKey.LeftShift) || IsKeyDown(KeyboardKey.RightShift);
                document.Checkpoint();
                document.StampTerrain(ground.Value, stampRadius, inverted ? -stampHeight : stampHeight, stampShape, stampSeed++, stampRoughness);
                status = $"{stampShape} stamp applied. Click again to build up terrain; Shift inverts it.";
                return;
            }
            if (!gesture) { document.Checkpoint(); gesture = true; }
            bool reverse = IsKeyDown(KeyboardKey.LeftShift) || IsKeyDown(KeyboardKey.RightShift);
            var mode = reverse && sculptMode == SculptMode.Raise ? SculptMode.Lower : reverse && sculptMode == SculptMode.Lower ? SculptMode.Raise : sculptMode;
            document.Sculpt(ground.Value, sculptRadius, sculptStrength * dt, mode, flattenHeight);
        }
    }
    void Render()
    {
        var view = play?.Camera.View ?? camera.View;
        if(play==null)renderer.PrepareWater(document.Map,view,(int)viewport.Width,(int)viewport.Height,
            document.Map.Environment.TimeOfDay,terrainTextureView:camera.TerrainTextureView);
        if (play != null) visualEffects.Render(renderer,play.Map,visualEffects.View(view),play.Player,(int)viewport.Width,(int)viewport.Height,play.TimeOfDay);
        BeginTextureMode(canvas);
        ClearBackground(new Color(38, 47, 54, 255));
        if (play != null) visualEffects.Draw(new(0,0,viewport.Width,viewport.Height));
        else
        {
        BeginMode3D(view);
        renderer.Draw(play?.Map ?? document.Map, view, play == null && grid, play?.Player, (int)viewport.Width, (int)viewport.Height, play?.TimeOfDay,
            play == null && camera.IsFree ? 128 : 0, play == null ? camera.TerrainTextureView : null);
        if (play == null)
        {
            DrawWorldGizmos(view);
            foreach (var emitter in document.Map.Objects.Where(o => o.Asset == WorldEffectCatalog.HeatHazeId))
                renderer.DrawEffectPreview(view,emitter.Asset,document.Map.GroundPosition(emitter),emitter.Height,(float)(GetTime()%3600),60);
            if (!UsingSelectionCursor) { DrawRoadPreview(); DrawWallDraft(view); }
            DrawFragmentPreview(view);
            DrawWaterFlowOverlay();
            foreach (var selected in SelectionGroup)
                renderer.DrawOutline(view, selected, Accent, document.Map);
            DrawCubeWires(document.Map.GroundPosition(document.Map.Player.X, document.Map.Player.Z) + new Vector3(0, .05f, 0), .8f, .1f, .8f, new Color(80, 183, 255, 255));
            if (!UsingSelectionCursor && InViewport && !ModalOpen && MouseTerrainPoint is { } ground && document.Map.Contains(ground.X, ground.Z))
            {
                var point = Snap(ground);
                if (tool == EditTool.Place && objectBrush && activePrefab == null) renderer.DrawBrush(document.Map, ground, scatterRadius, Accent, false);
                if (tool == EditTool.Place && !objectBrush && activePrefab == null && chosenAsset.Length > 0)
                    renderer.DrawSprite(view, chosenAsset, point, placeHeight, Accent, 130);
                if (tool == EditTool.Player)
                    renderer.DrawSprite(view, chosenCharacter ?? PlayerStart.DefaultAsset, point, document.Map.Player.Height, new Color(80, 183, 255, 130), 130, document.Map.Player.Look);
                if (tool == EditTool.NPC)
                    renderer.DrawSprite(view, chosenNpcCharacter ?? "", point, 1.6f, new Color(244, 192, 96, 130), 130, chosenNpcLook);
                if (tool == EditTool.Chest)
                    renderer.DrawSprite(view, ChestData.DefaultAsset, point, ChestHeight, new Color(190, 140, 70, 130), 130);
                if (tool == EditTool.Monster)
                    renderer.DrawSprite(view, chosenMonsterCharacter ?? "", point, 1.6f, new Color(222, 75, 86, 130), 130, chosenMonsterLook);
                if (tool == EditTool.Ground && groundMode == GroundMode.Biomes)
                    renderer.DrawBrush(document.Map, ground, CurrentBiomeSettings.Radius, Accent, false);
                if (tool == EditTool.Ground && groundMode == GroundMode.Paint)
                {
                    float x = MathF.Floor(ground.X + document.Map.Width / 2f) - document.Map.Width / 2f + .5f;
                    float z = MathF.Floor(ground.Z + document.Map.Depth / 2f) - document.Map.Depth / 2f + .5f;
                    renderer.DrawBrush(document.Map, new(x, 0, z), brushRadius + .5f, Accent, true);
                }
                if (tool == EditTool.Water)
                {
                    if(waterFlowBrush)DrawWaterFlowPreview();
                    else if(riverBrush)DrawRiverBrushPreview();
                    else
                    {
                    var color = ground.Y < document.Map.WaterLevel ? new Color(80, 183, 255, 255) : new Color(255, 177, 100, 255);
                    renderer.DrawBrush(document.Map, ground, .4f, color, false, document.Map.WaterLevel);
                    DrawLine3D(ground, new(ground.X, Math.Max(ground.Y, document.Map.WaterLevel) + .06f, ground.Z), color);
                    }
                }
                if (tool == EditTool.Sculpt) renderer.DrawBrush(document.Map, ground, terrainErosion ? erosionRadius : terrainStamp ? stampRadius : sculptRadius, Accent, false);
            }
        }
        EndMode3D();
        }
        EndTextureMode();
        var canvasTexture = play == null ? editorHeatHaze.Apply(canvas.Texture,canvas.Depth,document.Map,view,
            (float)(GetTime()%3600),(int)viewport.Width,(int)viewport.Height) : canvas.Texture;
        if (preferences.ShowMinimap && play == null) overview.Update(document.Map, assets);
        BeginDrawing();
        ClearBackground(Background);
        DrawTexturePro(canvasTexture, new(0, 0, canvasTexture.Width, -canvasTexture.Height), viewport, Vector2.Zero, 0, Color.White);
        DrawMarquee();
        DrawHeader();
        DrawPalette();
        DrawInspector();
        DrawMinimap();
        DrawRectangle(0, GetScreenHeight() - Bottom, GetScreenWidth(), Bottom, Panel);
        Label(status, 16, GetScreenHeight() - 22, 13, Muted, GetScreenWidth() - 440);
        Label($"{document.Map.Objects.Count(o => !GroundGrass.IsLegacyPatch(o))} obj / {document.Map.Npcs.Count} NPC / {document.Map.Chests.Count} chest / {document.Map.Monsters.Count} monster | {document.Map.Width} x {document.Map.Depth}", GetScreenWidth() - 422, GetScreenHeight() - 22, 12, Accent);
        DrawRectangle(Left + 12, Top + 12, 154, 25, new Color(17, 23, 31, 220));
        Label(play != null ? "PLAYTEST  /  F5 to stop" : camera.IsFree ? "FREE CAMERA / V" : camera.Projection == ViewProjection.Isometric ? "ISOMETRIC  /  2.5D" : "PERSPECTIVE  /  2.5D", Left + 20, Top + 19, 12, play != null ? Accent : Text);
        if (play != null && pendingAction == null) { combatUi.Draw(play, viewport); dialogueUi.Draw(play, viewport); inventoryUi.Draw(play, viewport); }
        if (monsterSettingsId != null) DrawMonsterSettings();
        if (ItemEditorOpen) DrawItemEditor();
        if (dialogueNpcId != null) DrawDialogueEditor();
        if (npcRoutineId != null && npcRouteDraft == null) DrawNpcRoutineEditor();
        if (creatingMap) DrawNewMap();
        if (worldPage != null) DrawWorldTools();
        if (waterSettingsOpen) DrawWaterSettings();
        if (roadListOpen) DrawRoadList();
        if (fragmentLibraryOpen) DrawFragmentLibrary();
        if (fragmentOptionsOpen) DrawFragmentOptions();
        if (textEdit != null) DrawTextEdit();
        if (launchOptions != null) DrawLaunchOptions();
        if (sceneSearchOpen) DrawSceneSearch();
        if (brushSettingsOpen) DrawBrushSettings();
        if (editorSettingsOpen) DrawEditorSettings();
        if (recoveryPrompt || recoveryListOpen) DrawRecovery();
        if (launchMenuOpen) DrawLaunchMenu();
        if (pendingAction != null) DrawConfirmation();
        if (ModalOpen && npcRouteDraft == null) EndCameraLook();
        EndDrawing();
    }
    void DrawHeader()
    {
        DrawRectangle(0, 0, GetScreenWidth(), Top, Panel);
        Label("WILDWOOD", 18, 15, 19, Accent);
        Label("MAP EDITOR", 152, 18, 12, Muted);
        if (Button("+ New map", Left + 14, 8, 112, true, play == null)) Request("new");
        Label(Path.GetFileName(mapPath) + (document.Dirty ? "  /  unsaved" : "  /  saved"), Left + 138, 17, 14, Text, GetScreenWidth() - Left - 712);
        DrawCursorToolbar();
        if (Button("World", GetScreenWidth() - 330, 8, 84, false, play == null)) OpenWorldTools();
        if (Button(camera.IsFree ? "View: Free camera" : camera.Projection == ViewProjection.Isometric ? "View: Isometric" : "View: Perspective",
            GetScreenWidth() - 236, 8, 172, false, play == null))
            CycleEditorView();
        DrawLaunchMenuButton();
        int x = 16, width = ToolbarToolWidth;
        foreach (var t in Enum.GetValues<EditTool>())
        {
            string title = t switch { EditTool.Walls => "0 Ściany", EditTool.Flags => FlagsPage, _ => $"{(int)t + 1}  {t}" };
            if (Button(title, x, 46, width, t == EditTool.Flags ? worldPage == FlagsPage : tool == t, play == null))
            {
                if (t == EditTool.Flags) OpenWorldTools(FlagsPage);
                else if (t == EditTool.Walls) OpenWallTool();
                else { SwitchTool(t); activePrefab = null; }
            }
            x += width + 2;
        }
        if (Button("Undo", x + 8, 46, 65, false, play == null && document.CanUndo)) Undo();
        if (Button("Redo", x + 79, 46, 65, false, play == null && document.CanRedo)) Redo();
        if (Button("Save", x + 164, 46, 70, false, play == null)) Save();
        if (Button("Load", x + 240, 46, 70, false, play == null)) Request("load");
        if (Button(play == null ? "Play  F5" : "Stop  F5", GetScreenWidth() - 128, 46, 110, true)) TogglePlay();
        DrawLine(0, Top - 1, GetScreenWidth(), Top - 1, Border);
    }
    int ToolbarToolWidth => Math.Min(80, (GetScreenWidth() - 477) / Enum.GetValues<EditTool>().Length - 2);
    void DrawPalette()
    {
        DrawRectangle(0, Top, Left, GetScreenHeight() - Top - Bottom, Panel);
        if (DrawFragmentPalette()) return;
        if (tool == EditTool.Walls) { DrawWallPalette(); return; }
        if (tool == EditTool.NPC) { DrawNpcPalette(); return; }
        Label(tool == EditTool.Ground ? "GROUND MATERIALS" : tool == EditTool.Player ? "PLAYER" : tool == EditTool.Monster ? "MONSTER" : tool == EditTool.Chest ? "CHESTS" : tool == EditTool.Sculpt ? "TERRAFORM" : tool == EditTool.Water ? "3D WATER" : "ASSET LIBRARY", 16, 108, 15, Text);
        if (tool == EditTool.Chest)
        {
            if (assets.Sprites.TryGetValue(ChestData.DefaultAsset, out var chest)) AssetCard(chest.Texture, "Chest", 16, 146, true, false);
            Label("Click the map to place a chest.", 16, 280, 13, Muted);
            Label("Items on the right edits its loot.", 16, 304, 13, Muted);
            Label("5 coloured item placeholders", 16, 338, 13, Accent);
            int cy = 366;
            foreach (var item in ItemCatalog.All)
            {
                DrawRectangle(16, cy, 14, 14, item.Color);
                Label($"{item.Name}  {item.Width} x {item.Height}", 40, cy, 13, Text); cy += 30;
            }
            return;
        }
        if (tool == EditTool.Sculpt)
        {
            DrawSculptPalette();
            return;
        }
        if (tool == EditTool.Water)
        {
            DrawWaterPalette();
            return;
        }
        if (tool is EditTool.Player or EditTool.Monster)
        {
            bool monster = tool == EditTool.Monster;
            string? character = monster ? (Selection as MonsterData)?.Asset ?? chosenMonsterCharacter : chosenCharacter ?? PlayerStart.DefaultAsset;
            if (Button(monster ? "Red placeholder" : "Blue placeholder", 16, 142, 218, string.IsNullOrEmpty(character), play == null))
                ChangeActorCharacter(monster ? null : "", tool);
            Label(monster ? "Click the map to place a monster." : "Click the map to set the spawn.", 16, 187, 13, Muted);
            Label("Add PNG files to", 16, 212, 13, Muted);
            Label("Editor/characters", 16, 231, 13, Accent);
            DrawCharacterGraphics(character, 304);
            return;
        }
        if (tool == EditTool.Ground)
        {
            if (DrawGroundModes()) return;
            DrawSearchField(assetSearch, AssetSearchBounds, "Search materials...");
            var materials = assets.Terrain.Where(t => t.Key != "water" && SearchInput.Matches(assetSearch.Value, Path.GetFileNameWithoutExtension(t.Key), t.Key)).ToArray();
            ScrollPalette(ref groundScroll, 204, (materials.Length + 1) / 2 * 120);
            BeginScissorMode(0, 204, Left, GetScreenHeight() - Bottom - 204);
            int index = 0;
            foreach (var (id, texture) in materials)
            {
                int x = 16 + index % 2 * 116, y = 208 + index / 2 * 120 - groundScroll;
                if (AssetCard(texture, Path.GetFileNameWithoutExtension(id), x, y, GroundMaterial == id,
                    play == null && GetMouseY() >= 204 && GetMouseY() < GetScreenHeight() - Bottom))
                { if (groundMode == GroundMode.Roads) roadMaterial = id; else chosenTerrain = id; }
                index++;
            }
            EndScissorMode();
            return;
        }
        if (Button("<", 16, 136, 28, false, play == null)) { category = (category + categories.Length - 1) % categories.Length; scroll = 0; }
        Label(categories[category].ToUpperInvariant(), 60, 145, 14, Accent);
        if (Button(">", 206, 136, 28, false, play == null)) { category = (category + 1) % categories.Length; scroll = 0; }
        DrawSearchField(assetSearch, AssetSearchBounds, "Search graphics...");
        var items = assets.Sprites.Values.Where(s => s.Id.StartsWith("objects/") && !GroundGrass.IsTexture(s.Id) &&
                (category == 0 || s.Category == categories[category]) && SearchInput.Matches(assetSearch.Value, s.Name, s.Id))
            .OrderBy(s => s.Id.Contains("/trees/") ? 0 : 1).ThenBy(s => s.Id).ToArray();
        int available = GetScreenHeight() - Bottom - 216;
        if (GetMouseX() < Left && GetMouseY() > 216 && !ModalOpen)
            scroll = Math.Clamp(scroll - (int)(GetMouseWheelMove() * 45), 0, Math.Max(0, (items.Length + 1) / 2 * 120 - available));
        scroll = Math.Clamp(scroll, 0, Math.Max(0, (items.Length + 1) / 2 * 120 - available));
        BeginScissorMode(0, 216, Left, available);
        for (int i = 0; i < items.Length; i++)
        {
            int x = 16 + i % 2 * 116, y = 224 + i / 2 * 120 - scroll;
            if (y + 112 < 216 || y > GetScreenHeight() - Bottom) continue;
            if (AssetCard(items[i].Texture, items[i].Name, x, y, objectBrush && scatterAssets.Count > 0 ? scatterAssets.Contains(items[i].Id) : chosenAsset == items[i].Id,
                play == null && GetMouseY() >= 216 && GetMouseY() < GetScreenHeight() - Bottom)) ChoosePaletteAsset(items[i]);
        }
        if (items.Length == 0) Label("No matching graphics.", 16, 236, 13, Muted);
        EndScissorMode();
        DrawLine(Left - 1, Top, Left - 1, GetScreenHeight() - Bottom, Border);
    }
    void DrawInspector()
    {
        int x = GetScreenWidth() - Right + 18;
        DrawRectangle(GetScreenWidth() - Right, Top, Right, GetScreenHeight() - Top - Bottom, Panel);
        Label(play != null ? "PLAYTEST" : "PROPERTIES", x, 108, 15, Text);
        if (play != null)
        {
            Label("WASD / arrows: move", x, 150, 14, Text);
            Label("Shift: run", x, 178, 14, Text);
            Label("Wheel: zoom", x, 206, 14, Text);
            Label("E: NPC / open chest", x, 234, 14, Text);
            Label("I: inventory / Esc: close panel", x, 260, 13, Text);
            Label("Space: attack nearby monster", x, 290, 13, Text);
            Label("Enter after death: restart", x, 316, 13, Text);
            Label("F5: back to editor", x, 346, 13, Accent);
            Label("Testing a copy of this map.", x, 374, 13, Muted);
            return;
        }
        EditTool inspectorTool = UsingSelectionCursor ? EditTool.Select : tool;
        if (FragmentToolActive) DrawFragmentInspector(x);
        else if (inspectorTool == EditTool.Walls) { DrawWallInspector(x); return; }
        else if (inspectorTool == EditTool.Ground && groundMode == GroundMode.Roads) DrawRoadInspector(x);
        else if (inspectorTool == EditTool.Ground && groundMode == GroundMode.Biomes) DrawBiomeInspector(x);
        else if (inspectorTool == EditTool.Ground)
        {
            Label("Material: " + Path.GetFileNameWithoutExtension(chosenTerrain), x, 147, 14, Accent, 225);
            Label("Brush size", x, 185, 13, Muted);
            if (Button("-", x, 210, 34)) brushRadius = Math.Max(0, brushRadius - 1);
            Label($"{brushRadius * 2 + 1} x {brushRadius * 2 + 1} tiles", x + 47, 220, 14, Text);
            if (Button("+", x + 184, 210, 34)) brushRadius = Math.Min(3, brushRadius + 1);
        }
        else if (inspectorTool == EditTool.Player)
        {
            Label("Player start", x, 147, 15, Accent);
            Label($"X  {document.Map.Player.X:0.0}     Z  {document.Map.Player.Z:0.0}", x, 180, 14, Text);
            Stepper("Height", document.Map.Player.Height, x, 216, v => { document.Checkpoint(); document.Map.Player.Height = Math.Clamp(v, .25f, 12); }, .25f);
            if (!WorldRenderer.CanWalk(document.Map, document.Map.GroundPosition(document.Map.Player.X, document.Map.Player.Z))) Label("Spawn blocked: object / terrain / water", x, 272, 12, new Color(255, 177, 100, 255));
            if (Button("Starting inventory", x, 304, 218)) OpenItemEditor(null);
        }
        else if (inspectorTool == EditTool.Sculpt && terrainErosion) DrawErosionInspector(x);
        else if (inspectorTool == EditTool.Sculpt)
        {
            Label(terrainStamp ? "Stamp: " + stampShape : "Mode: " + sculptMode, x, 147, 16, Accent);
            if (terrainStamp)
            {
                Stepper("Radius (metres)", stampRadius, x, 184, v => stampRadius = Math.Clamp(v, 1, 64), 1);
                Stepper("Height per click (m)", stampHeight, x, 244, v => stampHeight = Math.Clamp(v, .25f, 32), .25f);
                Stepper("Shape variation", stampRoughness, x, 304, v => stampRoughness = Math.Clamp(v, 0, 1), .05f);
            }
            else
            {
                Stepper("Radius (metres)", sculptRadius, x, 184, v => sculptRadius = Math.Clamp(v, 1, 16), 1);
                Stepper("Strength", sculptStrength, x, 244, v => sculptStrength = Math.Clamp(v, .25f, 12), .25f);
            }
            if (!terrainStamp && sculptMode == SculptMode.Flatten)
                Stepper("Target elevation", flattenHeight, x, 304, v => flattenHeight = MapData.SnapElevation(Math.Clamp(v, MapData.MinElevation, MapData.MaxElevation)), .25f);
            if (MouseTerrainPoint is { } ground) Label($"Elevation: {MapData.SnapElevation(ground.Y):0.00} m", x, 382, 14, Text);
            Label(terrainStamp ? "One click = one undo step." : "Step: 0.25 m / one stroke = undo.", x, 414, 13, Muted);
        }
        else if (inspectorTool == EditTool.Water)
        {
            if(waterFlowBrush)DrawWaterFlowInspector(x);
            else if(riverBrush)DrawRiverInspector(x);
            else
            {
            Label(eraseWater ? "Drain basin" : "Fill basin", x, 147, 16, Accent);
            Stepper("Water level", document.Map.WaterLevel, x, 184, document.SetWaterLevel, .25f);
            if (MouseTerrainPoint is { } waterPoint)
                Label($"Depth at cursor: {Math.Max(0, document.Map.WaterLevel - waterPoint.Y):0.00} m", x, 266, 14, Text);
            if (Button(document.Map.WaveHeight > 0 ? "Waves: ON" : "Waves: OFF", x, 304, 218, document.Map.WaveHeight > 0))
            { document.Checkpoint(); document.Map.WaveHeight = document.Map.WaveHeight > 0 ? 0 : .08f; }
            if (Button("Wygląd wody...", x, 348, 218)) OpenWaterSettings();
            Label("Fill / drain with one click.", x, 402, 13, Muted);
            Label("Depth comes from the terrain.", x, 428, 13, Muted);
            }
        }
        else if (inspectorTool == EditTool.Place)
        {
            bool placingEffect = activePrefab == null && WorldEffectCatalog.IsEffect(chosenAsset);
            Label(activePrefab?.Name ?? (assets.Sprites.TryGetValue(chosenAsset,out var chosen) ? chosen.Name : Path.GetFileNameWithoutExtension(chosenAsset)), x, 148, 16, Accent, 220);
            Stepper(placingEffect ? "Rozmiar efektu" : "Height", placeHeight, x, 190, v => placeHeight = Math.Clamp(v, SceneObject.MinHeight, SceneObject.MaxHeight), .25f);
            if (placingEffect) Label("Efekt nie blokuje ruchu.",x,258,13,Muted);
            else if (Button(placeSolid ? "Collision: ON" : "Collision: OFF", x, 248, 218, placeSolid)) placeSolid = !placeSolid;
            if (Button(objectBrush ? "Object brush: ON" : "Object brush: OFF", x, 294, 218, objectBrush, activePrefab == null))
            { EndEditorGesture(); objectBrush = !objectBrush; }
            if (objectBrush && activePrefab == null)
            {
                if (Button("Brush settings...", x, 334, 218)) OpenBrushSettings();
                Label($"Radius: {scatterRadius:0.#} m / {scatterCount} per dab", x, 382, 13, Muted);
                Label("Ctrl+click graphics to mix them.", x, 408, 12, Accent);
            }
            else Label("Click to place. Repeat freely.", x, 350, 13, Muted);
        }
        else if (inspectorTool == EditTool.NPC)
        {
            Label("Place an NPC", x, 148, 16, Accent);
            Label("Click the map to add an NPC.", x, 183, 13, Muted);
            if (Selection is NpcData npc)
            {
                if (Button("Edit selected NPC dialogue", x, 245, 218)) OpenDialogue(npc);
                if (Button($"Rutyny NPC ({npc.Routines.Count})", x, 281, 218)) OpenNpcRoutineEditor(npc);
            }
        }
        else if (inspectorTool == EditTool.Chest)
        {
            Label("Place a chest", x, 148, 16, Accent);
            Label("Click the map, then choose Items.", x, 184, 13, Muted);
            Label("Open it with E in Runtime.", x, 211, 13, Text);
            if (Selection is ChestData chest && Button($"Items ({chest.Contents.Items.Count})", x, 245, 218)) OpenItemEditor(chest);
        }
        else if (inspectorTool == EditTool.Monster)
        {
            Label("Place a monster", x, 148, 16, Accent);
            Label("Choose a character on the left.", x, 183, 13, Muted);
            Label("Click the map, then edit Stats.", x, 205, 13, Muted);
            Label("Chases and attacks the player.", x, 235, 13, Text);
            if (Selection is MonsterData monster && Button("Edit selected monster stats", x, 273, 218)) monsterSettingsId = monster.Id;
        }
        else if (SelectionGroup is { Length: > 1 } group) DrawGroupInspector(x, group);
        else if (Selection is { } selected)
        {
            bool selectedEffect = selected.GetType() == typeof(SceneObject) && WorldEffectCatalog.IsEffect(selected.Asset);
            Label(selected is NpcData actor ? actor.Name : selected is MonsterData namedMonster ? namedMonster.Name : selected is ChestData namedChest ? namedChest.Name : assets.Sprites.TryGetValue(selected.Asset,out var selectedAsset) ? selectedAsset.Name : Path.GetFileNameWithoutExtension(selected.Asset), x, 148, 16, Accent, 220);
            Stepper("X", selected.X, x, 184, v => ChangePosition(selected, v, selected.Z), .5f);
            Stepper("Z", selected.Z, x, 234, v => ChangePosition(selected, selected.X, v), .5f);
            Stepper(selectedEffect ? "Rozmiar efektu" : "Height", selected.Height, x, 284, v => { document.Checkpoint(); selected.Height = Math.Clamp(v, SceneObject.MinHeight, SceneObject.MaxHeight); }, .25f);
            if (selectedEffect) Label("Efekt nie blokuje ruchu.",x,350,13,Muted);
            else
            {
                if (Button(selected.Solid ? "Collision: ON" : "Collision: OFF", x, 340, 132, selected.Solid)) { document.Checkpoint(); selected.Solid = !selected.Solid; }
                if (Button("Edit shape", x + 140, 340, 78)) OpenWorldTools("Collision");
            }
            if (Button("Duplicate", x, 385, 105)) Duplicate();
            if (Button("Delete", x + 113, 385, 105)) Delete();
            if (selected is NpcData npc)
            {
                if (Button("Name", x, 423, 66)) BeginTextEdit("NPC name", npc.Name, 80, false, value =>
                { if (string.IsNullOrWhiteSpace(value)) return; document.Checkpoint(); npc.Name = value.Trim(); });
                bool npcTab = tool == EditTool.NPC;
                if (!npcTab && Button("Sprite", x + 74, 423, 66)) { SwitchTool(EditTool.NPC); selectCursor = true; }
                if (Button("Dialogue", x + (npcTab ? 74 : 148), 423, npcTab ? 144 : 70, true)) OpenDialogue(npc);
                if (Button($"Rutyny NPC ({npc.Routines.Count})", x, 459, 218)) OpenNpcRoutineEditor(npc);
            }
            else if (selected is ChestData chest)
            {
                if (Button("Name", x, 423, 66)) BeginTextEdit("Chest name", chest.Name, 80, false, value =>
                { if (string.IsNullOrWhiteSpace(value)) return; document.Checkpoint(); chest.Name = value.Trim(); });
                if (Button($"Items ({chest.Contents.Items.Count})", x + 74, 423, 144, true)) OpenItemEditor(chest);
            }
            else if (selected is MonsterData monster)
            {
                if (Button("Name", x, 423, 66)) BeginTextEdit("Monster name", monster.Name, 80, false, value =>
                { if (string.IsNullOrWhiteSpace(value)) return; document.Checkpoint(); monster.Name = value.Trim(); });
                if (Button("Sprite", x + 74, 423, 66))
                {
                    chosenMonsterCharacter = monster.Asset == "" ? null : monster.Asset;
                    chosenMonsterLook = monster.Look;
                    SwitchTool(EditTool.Monster);
                }
                if (Button("Stats", x + 148, 423, 70, true)) monsterSettingsId = monster.Id;
            }
            else if (selected.Asset == ChestData.DefaultAsset && Button("Enable chest contents", x, 423, 218))
            { var converted = document.ConvertToChest(selected); selectedId = converted.Id; OpenItemEditor(converted); }
        }
        else
        {
            Label("Nothing selected", x, 150, 16, Muted);
            Label("Click an object to select it.", x, 183, 13, Muted);
            Label("Drag to change its position.", x, 205, 13, Muted);
            if (Button("Copy map area...", x, 245, 218)) BeginFragmentSelection();
            if (Button("Fragment library...", x, 287, 218)) OpenFragmentLibrary();
        }
        int y = Math.Max(Selection is NpcData ? 497 : 454, GetScreenHeight() - 252);
        DrawLine(x, y, x + 220, y, Border);
        if (Button(grid ? "Grid: ON" : "Grid: OFF", x, y + 16, 104, grid)) grid = !grid;
        if (Button(snap ? "Snap: 0.5" : "Snap: OFF", x + 112, y + 16, 106, snap)) snap = !snap;
        if (Button("Find objects", x, y + 58, 104)) OpenSceneSearch();
        if (Button("Minimap / M", x + 112, y + 58, 106, preferences.ShowMinimap)) ToggleMinimap();
        Label(camera.IsFree ? "RMB: look / WASD / Q E: fly" : "WASD / RMB drag: pan", x, y + 96, 12, Muted);
        Label(camera.IsFree ? $"Wheel: move / RMB+wheel: speed {camera.Speed:0.#}" : "Wheel: zoom   F: focus", x, y + 116, 12, Muted);
        Label("Ctrl+S: save   Ctrl+O: load", x, y + 136, 13, Muted);
        Label("Ctrl+Z / Ctrl+Y: undo / redo", x, y + 158, 13, Muted);
        Label("Delete: remove   G: grid", x, y + 180, 13, Muted);
    }
    void ChangePosition(SceneObject item, float x, float z)
    {
        document.Checkpoint(); var p = document.Map.Clamp(new(x, 0, z)); item.X = p.X; item.Z = p.Z;
    }
    void ScrollPalette(ref int offset, int top, int contentHeight, int? bottom = null)
    {
        int end = bottom ?? GetScreenHeight() - Bottom;
        int maximum = Math.Max(0, contentHeight - (end - top));
        if (GetMouseX() < Left && GetMouseY() >= top && GetMouseY() < end && !ModalOpen && play == null)
            offset -= (int)(GetMouseWheelMove() * 45);
        offset = Math.Clamp(offset, 0, maximum);
    }
    void ChangeCharacter(string? id)
    {
        document.Checkpoint();
        if (document.Map.Player.Sprite != id) document.Map.Player.Look = null;
        chosenCharacter = id; document.Map.Player.Asset = id;
    }
    void ChangeActorCharacter(string? id, EditTool actorTool)
    {
        if (actorTool == EditTool.Monster)
        {
            if (chosenMonsterCharacter != id) chosenMonsterLook = null;
            chosenMonsterCharacter = id;
            if (Selection is MonsterData monster)
            {
                document.Checkpoint();
                if (monster.Asset != id) monster.Look = null;
                monster.Asset = id ?? "";
                chosenMonsterLook = monster.Look;
            }
            return;
        }
        if (actorTool == EditTool.Player) { ChangeCharacter(id); return; }
        if (NpcSpriteTarget is { } actor)
        {
            if (actor.Asset == (id ?? "")) return;
            document.Checkpoint();
            actor.Asset = id ?? "";
            actor.Look = null;
        }
        else if (chosenNpcCharacter != id) { chosenNpcCharacter = id; chosenNpcLook = null; }
    }
    void Stepper(string label, float value, int x, int y, Action<float> change, float step)
    {
        Label(label, x, y, 12, Muted);
        if (Button("-", x, y + 17, 34)) change(value - step);
        Label(value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), x + 70, y + 26, 14, Text);
        if (Button("+", x + 184, y + 17, 34)) change(value + step);
    }
    void Choose(SpriteAsset asset)
    {
        activePrefab = null;
        chosenAsset = asset.Id; placeHeight = asset.DefaultHeight; placeSolid = asset.DefaultSolid;
        SwitchTool(asset.Id == ChestData.DefaultAsset ? EditTool.Chest : EditTool.Place);
    }
    void Delete()
    {
        var selection = SelectionGroup; if (selection.Length == 0) return;
        document.Checkpoint();
        foreach (var selected in selection)
        {
            if (selected is NpcData npc) document.Map.Npcs.Remove(npc);
            else if (selected is ChestData chest) document.Map.Chests.Remove(chest);
            else if (selected is MonsterData monster) document.Map.Monsters.Remove(monster);
            else document.Map.Objects.Remove(selected);
        }
        selectedId = null; selectedIds.Clear();
    }
    void Duplicate()
    {
        var selection = SelectionGroup; if (selection.Length == 0) return;
        try
        {
            var prefab = ScenePrefab.Capture("Selection", selection);
            var placed = document.PlacePrefab(prefab, document.Map.Clamp(selection[0].Position + new Vector3(1, 0, 1)));
            selectedIds.Clear(); foreach (var item in placed) selectedIds.Add(item.Id); selectedId = placed[0].Id;
        }
        catch (InvalidDataException ex) { status = ex.Message; }
    }
    bool Save()
    {
        EndWaterFlowStroke();
        EndRiverStroke();
        try { document.Save(mapPath); status = "Saved: " + Path.GetRelativePath(ProjectPaths.Root, mapPath); return true; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException) { status = "Save failed: " + ex.Message; return false; }
    }
    void Request(string action)
    {
        EndEditorGesture(); assetSearch.Focused = false;
        if (action == "new") { OpenNewMap(); return; }
        if (document.Dirty) pendingAction = action;
        else Complete(action);
    }
    void Complete(string action)
    {
        if (action == "exit") { exit = true; return; }
        if (action == "recover")
        {
            try { ApplyRecovery(); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
            { status = "Recovery failed: " + ex.Message; }
            return;
        }
        if (action == "new")
        {
            document.New(newWidth, newDepth, newMapType); selectedId = null; chosenCharacter = null; focus = Vector3.Zero;
            selectedIds.Clear(); activePrefab = null;
            drawingTrigger = false; drawingColliderId = null; triggerStart = triggerEnd = null; colliderPoints.Clear();
            chosenTerrain = document.Map.Tiles[0]; SwitchTool(EditTool.Select); groundScroll = npcListScroll = 0;
            EndEditorGesture(); ResetRoadDraft(); ResetWallDraft(); StopFragmentTool(true); autosaveSnapshot = null;
            ApplyRuntimeSettings(); status = $"Nowa mapa: {MapTypeName(newMapType)}, {newWidth} x {newDepth}.";
            return;
        }
        try
        {
            document.Load(mapPath); EndEditorGesture(); ResetRoadDraft(); ResetWallDraft(); StopFragmentTool(true); autosaveSnapshot = null; selectedId = null; npcListScroll = 0; chosenCharacter = document.Map.Player.Asset;
            selectedIds.Clear(); activePrefab = null;
            focus = document.Map.GroundPosition(document.Map.Player.X, document.Map.Player.Z); ApplyRuntimeSettings(); status = "Map loaded.";
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException) { status = "Load failed: " + ex.Message; }
    }
    void Undo()
    {
        EndEditorGesture();
        ResetWallDraft();
        var settings = document.Map.Runtime;
        document.Undo(); chosenCharacter = document.Map.Player.Asset; gesture = dragging = dragArmed = false;
        if (settings != document.Map.Runtime) ApplyRuntimeSettings();
    }
    void Redo()
    {
        EndEditorGesture();
        ResetWallDraft();
        var settings = document.Map.Runtime;
        document.Redo(); chosenCharacter = document.Map.Player.Asset; gesture = dragging = dragArmed = false;
        if (settings != document.Map.Runtime) ApplyRuntimeSettings();
    }
    void TogglePlay()
    {
        EndEditorGesture(); assetSearch.Focused = false;
        StopFragmentTool();
        if (play != null) { play = null; audio.Stop(); SetTargetFPS(60); status = "Returned to editing."; }
        else
        {
            try
            {
                var character = PlayerDefinition.Load(ProjectPaths.PlayerDefinitionFile);
                var graphics = GraphicsSettings.Load(GraphicsSettings.FilePath);
                play = new(document.Map, mapPath, GameProgress.SavePath(mapPath, true), character); playFps = play.Map.Runtime.TargetFps; SetTargetFPS(playFps);
                visualEffects.Configure(graphics,play);
                status = "Playtest: WASD to move, Space to attack, F5 or Escape to return.";
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            { status = "Cannot start Play: " + ex.Message; }
        }
    }
    void DrawConfirmation()
    {
        DrawRectangle(0, 0, GetScreenWidth(), GetScreenHeight(), new Color(0, 0, 0, 170));
        int x = GetScreenWidth() / 2 - 230, y = GetScreenHeight() / 2 - 90;
        DrawRectangle(x, y, 460, 180, Panel);
        DrawRectangleLines(x, y, 460, 180, Border);
        Label("Unsaved changes", x + 24, y + 24, 23, Text);
        Label("Save this map before continuing?", x + 24, y + 66, 16, Muted);
        if (Button("Save", x + 24, y + 118, 122, true, true, true) && Save())
        { var action = pendingAction!; pendingAction = null; Complete(action); }
        if (pendingAction != null && Button("Discard", x + 168, y + 118, 122, false, true, true))
        { var action = pendingAction; pendingAction = null; Complete(action); }
        if (pendingAction != null && Button("Cancel", x + 312, y + 118, 122, false, true, true))
        { pendingAction = null; closeRequested = false; }
    }
    bool Button(string text, int x, int y, int width, bool active = false, bool enabled = true, bool modal = false)
    {
        var rect = new Rectangle(x, y, width, 30);
        bool hover = enabled && CheckCollisionPointRec(GetMousePosition(), rect) && (!ModalOpen || modal);
        DrawRectangleRec(rect, active ? new Color(41, 78, 70, 255) : hover ? new Color(48, 63, 77, 255) : Card);
        DrawRectangleLinesEx(rect, 1, active ? Accent : Border);
        int size = UiText.Measure(text, 13) <= width - 8 ? 13 : 11;
        Label(text, x + (width - UiText.Measure(text, size)) / 2, y + 9, size, enabled ? active ? Accent : Text : Muted);
        return hover && IsMouseButtonPressed(MouseButton.Left);
    }
    bool AssetCard(Texture2D texture, string name, int x, int y, bool active, bool enabled)
    {
        var rect = new Rectangle(x, y, 102, 110);
        bool hover = enabled && !ModalOpen && CheckCollisionPointRec(GetMousePosition(), rect);
        DrawRectangleRec(rect, hover ? new Color(47, 60, 72, 255) : Card);
        DrawRectangleLinesEx(rect, 1, active ? Accent : Border);
        float scale = Math.Min(84f / texture.Width, 78f / texture.Height);
        DrawTexturePro(texture, new(0, 0, texture.Width, texture.Height),
            new(x + 51 - texture.Width * scale / 2, y + 6 + (78 - texture.Height * scale) / 2, texture.Width * scale, texture.Height * scale), Vector2.Zero, 0, Color.White);
        Label(name, x + 7, y + 91, 12, active ? Accent : Text, 90);
        return hover && IsMouseButtonPressed(MouseButton.Left);
    }
    static void Label(string text, int x, int y, int size, Color color, int maxWidth = 0)
    {
        if (maxWidth > 0 && UiText.Measure(text, size) > maxWidth)
        {
            while (text.Length > 0 && UiText.Measure(text + "...", size) > maxWidth) text = text[..^1];
            text += "...";
        }
        UiText.Draw(text, x, y, size, color);
    }
    public void Dispose()
    {
        EndCameraLook();
        if (autosaveTask != null)
            try { autosaveTask.GetAwaiter().GetResult(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { Console.Error.WriteLine("Automatic save failed: " + ex.Message); }
        overview.Dispose();
        visualEffects.Dispose();
        editorHeatHaze.Dispose();
        audio.Dispose();
        if (canvas.Id != 0) UnloadRenderTexture(canvas);
        assets.Dispose();
    }
}
