using System.Numerics;
using Raylib_cs;
using static Raylib_cs.Raylib;

sealed partial class EditorApp
{
    string? npcRoutineId;
    int npcRoutineIndex, npcRoutinePointIndex;
    List<NpcRoutinePoint>? npcRouteDraft;
    Rectangle NpcRoutineBounds => new(GetScreenWidth() / 2 - 360, GetScreenHeight() / 2 - 256, 720, 512);

    void OpenNpcRoutineEditor(NpcData npc)
    {
        EndEditorGesture();
        assetSearch.Focused = false;
        npcRoutineId = npc.Id;
        npcRoutineIndex = npcRoutinePointIndex = 0;
    }

    void UpdateNpcRoutineEditor()
    {
        if (IsKeyPressed(KeyboardKey.Escape)) { npcRoutineId = null; return; }
        bool ctrl = IsKeyDown(KeyboardKey.LeftControl) || IsKeyDown(KeyboardKey.RightControl);
        if (ctrl && IsKeyPressed(KeyboardKey.Z)) Undo();
        if (ctrl && IsKeyPressed(KeyboardKey.Y)) Redo();
        if (ctrl && IsKeyPressed(KeyboardKey.S)) Save();
        if (!document.Map.Npcs.Any(npc => npc.Id == npcRoutineId)) npcRoutineId = null;
    }

    void DrawNpcRoutineEditor()
    {
        if (document.Map.Npcs.FirstOrDefault(npc => npc.Id == npcRoutineId) is not { } npc) return;
        var box = NpcRoutineBounds;
        int x = (int)box.X + 24, y = (int)box.Y, b = x + 346;
        DrawRectangle(0, 0, GetScreenWidth(), GetScreenHeight(), new(0, 0, 0, 180));
        DrawRectangleRec(box, Panel);
        DrawRectangleLinesEx(box, 1, Accent);
        Label("Rutyny NPC  /  " + npc.Name, x, y + 23, 23, Accent, 670);
        DrawLine(x, y + 454, x + 672, y + 454, Border);
        if (WorldButton("Zamknij / Esc", x + 512, y + 467, 160, true)) { npcRoutineId = null; return; }

        var routines = npc.Routines;
        npcRoutineIndex = Math.Clamp(npcRoutineIndex, 0, Math.Max(0, routines.Count - 1));
        if (WorldButton("+ Dodaj rutynę", x + 352, y + 71, 154, true, routines.Count < NpcRoutine.Limit))
        {
            document.Checkpoint();
            routines.Add(new());
            npcRoutineIndex = routines.Count - 1;
            npcRoutinePointIndex = 0;
            return;
        }
        if (routines.Count == 0)
        {
            Label("Dodaj rutynę, aby wyznaczyć trasę postaci.", x, y + 120, 16, Muted);
            return;
        }
        if (WorldButton("<", x, y + 71, 43, false, npcRoutineIndex > 0))
        { npcRoutineIndex--; npcRoutinePointIndex = 0; return; }
        if (WorldButton(">", x + 168, y + 71, 43, false, npcRoutineIndex + 1 < routines.Count))
        { npcRoutineIndex++; npcRoutinePointIndex = 0; return; }
        Label($"Rutyna {npcRoutineIndex + 1} / {routines.Count}", x + 57, y + 80, 14, Text);
        if (WorldButton("Usuń rutynę", x + 518, y + 71, 154))
        { document.Checkpoint(); routines.RemoveAt(npcRoutineIndex); npcRoutinePointIndex = 0; return; }

        var routine = routines[npcRoutineIndex];
        if (WorldButton("Wyższy priorytet", x, y + 113, 160, false, npcRoutineIndex > 0))
        { MoveNpcRoutine(routines, -1); return; }
        if (WorldButton("Niższy priorytet", x + 170, y + 113, 160, false, npcRoutineIndex + 1 < routines.Count))
        { MoveNpcRoutine(routines, 1); return; }
        if (WorldButton(routine.Loop ? "Tryb: pętla" : "Tryb: zostań na końcu", b, y + 113, 326, routine.Loop))
        { document.Checkpoint(); routine.Loop = !routine.Loop; }

        WorldNumber("Od godziny", routine.StartHour, x, y + 158, .5f, 0, 23.5f, v => routine.StartHour = v);
        WorldNumber("Do godziny", routine.EndHour, b, y + 158, .5f, 0, 23.5f, v => routine.EndHour = v);
        WorldNumber("Prędkość (m/s)", routine.Speed, x, y + 200, .25f, .25f, 6, v => routine.Speed = v);
        Label(routine.StartHour == routine.EndHour ? "Aktywna przez całą dobę" : routine.StartHour > routine.EndHour
            ? "Aktywna również po północy" : "Aktywna w podanym przedziale", b, y + 210, 14, Muted);

        DrawLine(x, y + 248, x + 672, y + 248, Border);
        if (WorldButton("Edytuj trasę na mapie", x, y + 260, 250, true))
        {
            npcRouteDraft = ScenePrefab.Clone(routine.Points);
            status = "Klikaj punkty trasy. Backspace usuwa ostatni punkt, Enter zapisuje, Esc anuluje.";
            return;
        }
        Label("Aktywna jest pierwsza rutyna z pasującą godziną.", b, y + 268, 13, Muted, 326);
        DrawNpcRoutinePoints(npc, routine, x, b, y);
    }

    void MoveNpcRoutine(List<NpcRoutine> routines, int offset)
    {
        int next = npcRoutineIndex + offset;
        document.Checkpoint();
        (routines[npcRoutineIndex], routines[next]) = (routines[next], routines[npcRoutineIndex]);
        npcRoutineIndex = next;
    }

    void DrawNpcRoutinePoints(NpcData npc, NpcRoutine routine, int x, int b, int y)
    {
        var points = routine.Points;
        if (points.Count == 0)
        {
            Label("Kliknij na mapie, aby dodać punkty trasy.", x, y + 322, 14, Muted);
            return;
        }
        npcRoutinePointIndex = Math.Clamp(npcRoutinePointIndex, 0, points.Count - 1);
        if (WorldButton("<", x, y + 310, 43, false, npcRoutinePointIndex > 0)) { npcRoutinePointIndex--; return; }
        if (WorldButton(">", x + 168, y + 310, 43, false, npcRoutinePointIndex + 1 < points.Count)) { npcRoutinePointIndex++; return; }
        Label($"Punkt {npcRoutinePointIndex + 1} / {points.Count}", x + 57, y + 319, 14, Text);
        if (WorldButton("Wcześniej", x + 225, y + 310, 106, false, npcRoutinePointIndex > 0))
        { MoveNpcRoutinePoint(points, -1); return; }
        if (WorldButton("Później", b, y + 310, 106, false, npcRoutinePointIndex + 1 < points.Count))
        { MoveNpcRoutinePoint(points, 1); return; }
        if (WorldButton("Usuń punkt", b + 172, y + 310, 154))
        { document.Checkpoint(); points.RemoveAt(npcRoutinePointIndex); return; }
        var point = points[npcRoutinePointIndex];
        float halfWidth = document.Map.Width / 2f, halfDepth = document.Map.Depth / 2f;
        WorldNumber("X punktu", npc.X + point.X, x, y + 354, .5f, -halfWidth, halfWidth - .01f, v => point.X = v - npc.X);
        WorldNumber("Z punktu", npc.Z + point.Z, b, y + 354, .5f, -halfDepth, halfDepth - .01f, v => point.Z = v - npc.Z);
        WorldNumber("Postój (s)", point.WaitSeconds, x, y + 397, .5f, 0, NpcRoutine.MaxWaitSeconds, v => point.WaitSeconds = v);
        if (WorldButton("Pokaż punkt na mapie", b, y + 397, 248))
        {
            FocusCamera(document.Map.GroundPosition(npc.X + point.X, npc.Z + point.Z));
            npcRoutineId = null;
        }
    }

    void MoveNpcRoutinePoint(List<NpcRoutinePoint> points, int offset)
    {
        int next = npcRoutinePointIndex + offset;
        document.Checkpoint();
        (points[npcRoutinePointIndex], points[next]) = (points[next], points[npcRoutinePointIndex]);
        npcRoutinePointIndex = next;
    }

    void UpdateNpcRoutinePlacement()
    {
        var npc = document.Map.Npcs.FirstOrDefault(actor => actor.Id == npcRoutineId);
        var route = npc?.Routines.ElementAtOrDefault(npcRoutineIndex);
        if (npc == null || route == null || npcRouteDraft is not { } draft) { npcRouteDraft = null; return; }
        if (IsKeyPressed(KeyboardKey.Backspace) && draft.Count > 0) draft.RemoveAt(draft.Count - 1);
        if (InViewport && IsMouseButtonPressed(MouseButton.Left) && MouseTerrainPoint is { } hit && draft.Count < NpcRoutine.MaxPoints)
        {
            var point = Snap(hit);
            draft.Add(new() { X = point.X - npc.X, Z = point.Z - npc.Z });
            status = $"Punkty trasy {draft.Count} / {NpcRoutine.MaxPoints}. Enter zapisuje, Backspace usuwa ostatni, Esc anuluje.";
        }
        if (!IsKeyPressed(KeyboardKey.Enter)) return;
        if (!draft.Select(p => (p.X, p.Z, p.WaitSeconds)).SequenceEqual(route.Points.Select(p => (p.X, p.Z, p.WaitSeconds))))
        {
            document.Checkpoint();
            route.Points = draft;
        }
        npcRouteDraft = null;
        EndCameraLook();
        status = "Trasa NPC zapisana.";
    }

    void DrawNpcRoutineGizmos()
    {
        if (Selection is not NpcData npc || npc.Routines.ElementAtOrDefault(npcRoutineIndex) is not { } routine) return;
        var draft = npcRouteDraft;
        var points = (draft ?? routine.Points).Select(p => new Vector2(npc.X + p.X, npc.Z + p.Z)).ToList();
        var path = points.Prepend(new Vector2(npc.X, npc.Z)).ToList();
        if (routine.Loop && points.Count > 1) path.Add(points[0]);
        DrawGroundLoop(document.Map, path, Accent, false);
        if (draft != null && draft.Count < NpcRoutine.MaxPoints && !cameraLooking && InViewport && MouseTerrainPoint is { } cursor)
        {
            var snapped = Snap(cursor);
            DrawGroundLoop(document.Map, [points.Count == 0 ? new(npc.X, npc.Z) : points[^1], new(snapped.X, snapped.Z)], Muted, false);
        }
        for (int i = 0; i < points.Count; i++)
        {
            var point = points[i];
            var ground = document.Map.GroundPosition(point.X, point.Y);
            DrawCube(ground + Vector3.UnitY * .14f, .25f, .28f, .25f, i == npcRoutinePointIndex ? Color.Gold : Accent);
        }
    }
}
