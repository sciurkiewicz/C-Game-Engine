sealed partial class EditorApp
{
    string? triggerEditorId;
    int triggerStepIndex, triggerConditionIndex;
    bool editingTriggerCondition;

    void DrawTriggerSequence(TriggerData trigger, int x, int y)
    {
        if (triggerEditorId != trigger.Id)
        {
            triggerEditorId = trigger.Id;
            triggerStepIndex = 0;
            triggerConditionIndex = 0;
            editingTriggerCondition = false;
        }
        if (editingTriggerCondition)
        {
            DrawTriggerConditions(trigger, x, y);
            return;
        }

        var steps = trigger.Steps.ToArray();
        triggerStepIndex = Math.Clamp(triggerStepIndex, 0, steps.Length - 1);
        var step = steps[triggerStepIndex];
        bool last = triggerStepIndex == steps.Length - 1;
        if (WorldButton("Action: " + step.Action, x, y + 312, 518))
        {
            var actions = Enum.GetValues<TriggerAction>();
            var next = actions[(Array.IndexOf(actions, step.Action) + 1) % actions.Length];
            while (!last && next is (TriggerAction.Dialogue or TriggerAction.ChangeMap))
                next = actions[(Array.IndexOf(actions, next) + 1) % actions.Length];
            document.Checkpoint();
            step.Action = next;
            step.FlagChange = null;
            step.DestinationX = trigger.X;
            step.DestinationZ = trigger.Z;
            step.TargetId = next switch
            {
                TriggerAction.Dialogue => document.Map.Npcs.FirstOrDefault()?.Id ?? "",
                TriggerAction.ToggleDoor => document.Map.SceneEntities.FirstOrDefault(entity => entity.IsDoor)?.Id ?? "",
                _ => ""
            };
        }
        DrawTriggerStepFields(step, x, y);

        if (WorldButton("<", x, y + 465, 42, false, triggerStepIndex > 0)) { triggerStepIndex--; return; }
        if (WorldButton(">", x + 153, y + 465, 42, false, !last)) { triggerStepIndex++; return; }
        Label($"Akcja {triggerStepIndex + 1} / {steps.Length}", x + 52, y + 474, 14, Text, 99);
        if (WorldButton("+ Akcja", x + 370, y + 465, 148, false, steps.Length < TriggerData.MaxActions))
        {
            var updated = EditableSteps(trigger);
            triggerStepIndex = updated[^1].EndsSequence ? updated.Count - 1 : updated.Count;
            updated.Insert(triggerStepIndex, new TriggerStep { DestinationX = trigger.X, DestinationZ = trigger.Z });
            document.Checkpoint();
            trigger.ReplaceSteps(updated);
            return;
        }
        if (WorldButton("W górę", x, y + 507, 78, false, triggerStepIndex > 0 && !step.EndsSequence))
        { MoveTriggerStep(trigger, -1); return; }
        if (WorldButton("W dół", x + 86, y + 507, 78, false, !last && !steps[triggerStepIndex + 1].EndsSequence))
        { MoveTriggerStep(trigger, 1); return; }
        if (WorldButton("Usuń akcję", x + 172, y + 507, 110, false, steps.Length > 1))
        {
            var updated = EditableSteps(trigger);
            updated.RemoveAt(triggerStepIndex);
            document.Checkpoint();
            trigger.ReplaceSteps(updated);
            triggerStepIndex = Math.Min(triggerStepIndex, updated.Count - 1);
            return;
        }
        int conditionCount = trigger.Conditions?.Count ?? 0;
        if (WorldButton(conditionCount == 0 ? "Warunki: zawsze" : $"Warunki ({conditionCount})", x + 298, y + 507, 220,
            conditionCount > 0)) editingTriggerCondition = true;
    }

    void DrawTriggerConditions(TriggerData trigger, int x, int y)
    {
        if (WorldButton("Wróć do akcji", x, y + 312, 518)) { editingTriggerCondition = false; return; }
        int count = trigger.Conditions?.Count ?? 0;
        var newFlag = document.Map.Flags.Keys.Order(StringComparer.Ordinal)
            .FirstOrDefault(name => trigger.Conditions?.Any(condition => condition.Flag == name) != true);
        if (WorldButton("+ Warunek", x + 368, y + 465, 150, false, count < TriggerData.MaxConditions && newFlag != null) && newFlag != null)
        {
            document.Checkpoint();
            (trigger.Conditions ??= []).Add(new() { Flag = newFlag, Value = document.Map.Flags[newFlag] });
            triggerConditionIndex = count;
            return;
        }
        if (trigger.Conditions is not { Count: > 0 } conditions)
        {
            Label(document.Map.Flags.Count == 0 ? "Dodaj zmienną w zakładce Flagi." : "Trigger uruchamia się przy każdym dozwolonym wejściu.",
                x, y + 372, 14, Muted);
            return;
        }
        triggerConditionIndex = Math.Clamp(triggerConditionIndex, 0, count - 1);
        if (WorldButton("<", x, y + 465, 42, false, triggerConditionIndex > 0)) { triggerConditionIndex--; return; }
        if (WorldButton(">", x + 153, y + 465, 42, false, triggerConditionIndex + 1 < count)) { triggerConditionIndex++; return; }
        Label($"Warunek {triggerConditionIndex + 1} / {count}", x + 51, y + 474, 14, Text, 100);
        DrawFlagSetting(conditions[triggerConditionIndex], "Wybierz flagę", "Wymagana wartość", x, y + 366, 518,
            WorldControlsEnabled, value => conditions[triggerConditionIndex] = value!, allowClear: false);
        if (WorldButton("Usuń warunek", x + 368, y + 507, 150))
        {
            document.Checkpoint();
            conditions.RemoveAt(triggerConditionIndex);
            if (conditions.Count == 0) trigger.Conditions = null;
        }
        Label("Wszystkie warunki muszą być spełnione.", x, y + 516, 14, Muted);
    }

    static List<TriggerStep> EditableSteps(TriggerData trigger) =>
        (trigger.AdditionalActions ?? []).Prepend(trigger.CopyFirstStep()).ToList();

    void MoveTriggerStep(TriggerData trigger, int direction)
    {
        var steps = EditableSteps(trigger);
        int next = triggerStepIndex + direction;
        (steps[triggerStepIndex], steps[next]) = (steps[next], steps[triggerStepIndex]);
        document.Checkpoint();
        trigger.ReplaceSteps(steps);
        triggerStepIndex = next;
    }

    void DrawTriggerStepFields(TriggerStep step, int x, int y)
    {
        switch (step.Action)
        {
            case TriggerAction.Message:
                WorldName("Message", step.Text, x, y + 366, 518, value => step.Text = value, 2000);
                break;
            case TriggerAction.SetFlag:
                DrawFlagSetting(step.FlagChange, "Wybierz flagę", "Ustaw wartość", x, y + 366, 518, WorldControlsEnabled,
                    value => step.FlagChange = value);
                break;
            case TriggerAction.Dialogue:
            case TriggerAction.ToggleDoor:
                var targets = (step.Action == TriggerAction.Dialogue ? document.Map.Npcs.Cast<SceneObject>() :
                    document.Map.SceneEntities.Where(entity => entity.IsDoor)).ToArray();
                int targetIndex = Array.FindIndex(targets, entity => entity.Id == step.TargetId);
                string targetName = targetIndex >= 0 ? EntityName(targets[targetIndex]) : "Choose a target";
                if (WorldButton("Target: " + targetName, x, y + 366, 518, false, targets.Length > 0))
                { document.Checkpoint(); step.TargetId = targets[(targetIndex + 1) % targets.Length].Id; }
                if (targets.Length == 0) Label("Create an NPC / mark an object as a door first.", x, y + 420, 14, Muted);
                break;
            case TriggerAction.SpawnMonster:
                if (WorldButton("Template: " + step.MonsterTemplate.Name, x, y + 366, 518, false, document.Map.Monsters.Count > 0))
                {
                    document.Checkpoint();
                    int index = document.Map.Monsters.FindIndex(monster => monster.Id == step.MonsterTemplate.Id);
                    step.MonsterTemplate = ScenePrefab.Clone(document.Map.Monsters[(index + 1) % document.Map.Monsters.Count]);
                }
                break;
            case TriggerAction.ChangeMap:
                WorldName("Map in Runtime/Maps", step.MapFile, x, y + 366, 518, value =>
                {
                    if (ProjectPaths.ValidAssetId(value) && value.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) step.MapFile = value;
                    else status = "Choose a relative JSON file inside Runtime/Maps.";
                }, 256);
                break;
            case TriggerAction.PlaySound:
                string clip = step.SoundClip ?? "fire";
                if (WorldButton("Klip: " + clip, x, y + 366, 394))
                {
                    var ids = WorldAudio.ClipIds();
                    document.Checkpoint();
                    step.SoundClip = ids[(Array.IndexOf(ids, clip) + 1) % ids.Length];
                }
                if (WorldButton("Odsłuchaj", x + 406, y + 366, 112) && !audio.Preview(clip, .7f)) status = "Dźwięk jest niedostępny.";
                break;
        }
        if (!step.HasLocalDestination && step.Action != TriggerAction.ChangeMap) return;
        float halfWidth = step.Action == TriggerAction.ChangeMap ? 1024 : document.Map.Width / 2f;
        float halfDepth = step.Action == TriggerAction.ChangeMap ? 1024 : document.Map.Depth / 2f;
        WorldNumber("Target X", step.DestinationX, x, y + 420, .5f, -halfWidth, halfWidth - .01f, value => step.DestinationX = value);
        WorldNumber("Target Z", step.DestinationZ, x + 270, y + 420, .5f, -halfDepth, halfDepth - .01f, value => step.DestinationZ = value);
    }
}
