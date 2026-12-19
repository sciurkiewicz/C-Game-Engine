using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;

static class CharacterChecks
{
    public static void Run()
    {
        CheckRig();
        string directory = Path.Combine(Path.GetTempPath(), "wildwood-character-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "player.json"), save = Path.Combine(directory, "progress.json");
            File.WriteAllText(path, """
                { "Name": "Łucja", "Description": "Strażniczka lasu", "MaxHealth": 250, "Damage": 17,
                  "WalkSpeed": 2, "RunSpeed": 4, "AttackRange": 2.4, "AttackCooldown": 0.6, "InteractionRange": 5 }
                """);
            var definition = PlayerDefinition.Load(path);
            Check(definition.Name == "Łucja" && definition.Description == "Strażniczka lasu", "loads character information from JSON");
            var source = MapData.CreateEmpty(32, 32); string original = source.Serialize();
            var walking = new PlaySession(source, character: definition);
            walking.MovePlayer(Vector2.UnitX, false, 1);
            Check(Math.Abs(walking.Player.Length() - 2) < .001f, "JSON controls walking speed");
            var running = new PlaySession(source, character: definition);
            running.MovePlayer(Vector2.UnitX, true, 1);
            Check(Math.Abs(running.Player.Length() - 4) < .001f, "JSON controls running speed");
            using var audio = new WorldAudio();
            var steps = new PlaySession(source, character: definition);
            bool Step(bool run, float dt)
            {
                steps.MovePlayer(Vector2.UnitX, run, dt);
                return audio.AdvanceFootsteps(steps);
            }
            Check(!Step(false, .3f) && !Step(true, .2f) && !Step(true, .2f), "running is silent even after a partial walking step");
            Check(!Step(false, .1f) && Step(false, .25f), "footsteps resume after a full walking stride");
            var diagonal = new PlaySession(source, character: definition);
            diagonal.MovePlayer(Vector2.One, false, 1);
            Check(Math.Abs(diagonal.Player.Length() - 2) < .001f, "diagonal movement keeps the configured speed");
            diagonal.ToggleInventory(); var position = diagonal.Player;
            diagonal.MovePlayer(Vector2.One, true, 1);
            Check(diagonal.Player == position, "inventory pauses movement");
            diagonal.CloseInventory(); diagonal.Dialogue.Begin(new()); diagonal.MovePlayer(Vector2.One, true, 1);
            Check(diagonal.Player == position, "dialogue pauses movement");
            diagonal.Dialogue.Close(); diagonal.MovePlayer(new(float.NaN, 0), false, 1); diagonal.MovePlayer(Vector2.One, false, float.NaN);
            Check(diagonal.Player == position, "invalid movement input leaves the player in place");

            var arena = MapData.CreateEmpty(32, 32);
            arena.Monsters.Add(new() { X = .8f, MaxHealth = 150, Damage = 7 });
            var fight = new PlaySession(arena, character: definition);
            fight.UpdateCombat(.1f, true);
            Check(fight.PlayerHealth == 243 && fight.Monsters.Single().Health == 133, "configured max HP and damage affect combat");
            for (int i = 0; i < 5; i++) fight.UpdateCombat(.1f, true);
            Check(fight.Monsters.Single().Health == 133, "configured cooldown blocks repeated hits");
            fight.UpdateCombat(.1f, true);
            Check(fight.Monsters.Single().Health == 116, "configured cooldown allows the next hit");
            var distant = MapData.CreateEmpty(32, 32); distant.Monsters.Add(new() { X = 2.2f });
            var reach = new PlaySession(distant, character: definition); reach.UpdateCombat(.1f, true);
            Check(reach.Monsters.Single().Health == 13, "configured attack range reaches beyond the default range");
            var interaction = MapData.CreateEmpty(32, 32); interaction.Npcs.Add(new() { X = 4 }); interaction.Chests.Add(new() { Z = 4 });
            var talking = new PlaySession(interaction, character: definition);
            Check(talking.NearbyNpc != null && talking.OpenChest(talking.Map.Chests.Single()), "configured interaction range applies to NPCs and chests");

            fight.SaveProgress(save); string saved = File.ReadAllText(save);
            var restored = new PlaySession(arena, character: definition); restored.LoadProgress(save);
            Check(restored.PlayerHealth == 243 && restored.Monsters.Single().Health == 116, "progress roundtrip supports HP above 100");
            var rebalanced = new PlaySession(arena); rebalanced.LoadProgress(save);
            Check(rebalanced.PlayerHealth == 100, "loading after a profile change clamps health to the current maximum");
            var legacy = JsonNode.Parse(saved)!; var world = legacy["Worlds"]![restored.CurrentMapPath]!.AsObject();
            world.Remove("MaxHealth"); world["Health"] = 80; File.WriteAllText(save, legacy.ToJsonString());
            rebalanced.LoadProgress(save);
            Check(rebalanced.PlayerHealth == 80, "legacy progress without a saved HP maximum remains compatible");
            world["Health"] = 101; File.WriteAllText(save, legacy.ToJsonString());
            ExpectInvalid(() => rebalanced.LoadProgress(save));
            Check(rebalanced.PlayerHealth == 80, "invalid saved HP cannot partially overwrite a session");
            fight.Restart();
            Check(fight.PlayerHealth == 250 && fight.Monsters.Single().Health == 150 && fight.Character == definition,
                "restart retains the character profile and restores full health");
            Check(source.Serialize() == original, "character mechanics preserve authored map data");

            File.WriteAllText(path, "{\"Name\":\"Nowy bohater\"}");
            var edited = PlayerDefinition.Load(path);
            Check(edited.MaxHealth == 100 && edited.WalkSpeed == 3.6f && fight.Character.Name == "Łucja",
                "partial profiles use defaults and editing a file preserves active sessions");
            foreach (string invalid in new[] { "null", "{ broken", "{\"MaxHelth\":200}", "{\"Name\":null}", "{\"Name\":\" \"}",
                "{\"Description\":null}", "{\"MaxHealth\":0}", "{\"Damage\":-1}", "{\"WalkSpeed\":0}", "{\"RunSpeed\":1}",
                "{\"AttackRange\":0}", "{\"AttackCooldown\":0}", "{\"InteractionRange\":1000}" })
            { File.WriteAllText(path, invalid); ExpectInvalid(() => PlayerDefinition.Load(path)); }
            ExpectInvalid(() => new PlaySession(source, character: definition with { WalkSpeed = float.NaN }));
            ExpectInvalid(() => new PlaySession(source, character: definition with { AttackRange = float.PositiveInfinity }));
            File.WriteAllText(path, JsonSerializer.Serialize(definition));
            Check(PlayerDefinition.Load(path) == definition, "profile information and stats roundtrip without loss");
        }
        finally { Directory.Delete(directory, true); }
        Console.WriteLine("Character checks passed: skeleton, gait, facing, JSON validation, movement, walking footsteps, silent running, combat, interaction, progress, restart and map isolation.");
    }
    static void CheckRig()
    {
        var map = MapData.CreateEmpty(32, 32);
        var sheet = Path.Combine(ProjectPaths.AssetRoot, map.Player.Sprite);
        var path = Path.ChangeExtension(sheet, ".rig.json");
        (int Width, int Height) Size(string file)
        {
            var image = Raylib_cs.Raylib.LoadImage(file);
            try { return (image.Width, image.Height); }
            finally { Raylib_cs.Raylib.UnloadImage(image); }
        }
        (int, int) PartSize(string file) => Size(Path.Combine(ProjectPaths.AssetRoot, "characters", "parts", file));
        var size = Size(sheet);
        var rig = CharacterRig.Load(path, size.Width, size.Height, PartSize);
        Check(size == (768, 432) && rig.HasBack && rig.HasFront &&
            CharacterRig.FrontLayers.ToArray().Distinct().Count() == CharacterRig.Count &&
            CharacterRig.BackLayers.ToArray().Distinct().Count() == CharacterRig.Count,
            "compact character sheet with front and rear views");
        Check(File.Exists(sheet) && CharacterRig.Layers.ToArray().Distinct().Count() == CharacterRig.Count, "complete character sheet");
        Check(rig.Bones[(int)Joint.Head].Parent == Joint.Neck && rig.Bones[(int)Joint.Neck].Parent == Joint.Torso,
            "neck connects head and torso");
        ExpectInvalid(() => CharacterRig.Load(path, 256, 256, PartSize));
        ExpectInvalid(() => CharacterRig.Load(path, size.Width, size.Height, _ => (16, 16)));
        var pose = new Matrix3x2[CharacterRig.Count];
        float Foot(Joint joint, CharacterMotion motion) =>
            Vector2.Transform(rig.Bones[(int)joint].Frame(motion).Corner(.45f, .95f), pose[(int)joint]).Y;
        Check(rig.HasRearQuarter && CharacterRig.RearQuarterLayers.ToArray().Distinct().Count() == CharacterRig.Count,
            "diagonal rear layer order covers the skeleton");
        foreach (var view in Enum.GetValues<CharacterView>())
        for (int i = 0; i < 60; i++)
        {
            var motion = new CharacterMotion(i * MathF.Tau / 60, 1, 0, 0, false, view);
            rig.Pose(motion, pose);
            Check(Math.Abs(Math.Max(Foot(Joint.NearFoot, motion), Foot(Joint.FarFoot, motion))) < .01f, "a walking foot touches ground");
            if (motion.Back && i == 15)
                Check(rig.Bones[(int)Joint.FarFoot].Frame(motion) == rig.Bones[(int)Joint.FarFoot].Raised &&
                    Foot(Joint.FarFoot, motion) < Foot(Joint.NearFoot, motion), "raised sole in rear view");
            if (view == CharacterView.Front && i == 15)
                Check(rig.Bones[(int)Joint.FarFoot].Frame(motion) == rig.Bones[(int)Joint.FarFoot].FrontRaised &&
                    rig.Bones[(int)Joint.NearFoot].Frame(motion) == rig.Bones[(int)Joint.NearFoot].Front &&
                    Foot(Joint.FarFoot, motion) < Foot(Joint.NearFoot, motion), "front view has a raised toe and planted boot");
            foreach (var bone in rig.Bones)
                if (bone.Parent is { } parent)
                    Check(Vector2.Distance(Vector2.Transform(bone.Attachment, pose[(int)parent]),
                        pose[(int)bone.Name].Translation) < .01f, "connected joint " + bone.Name);
        }
        map.Player.Look = new("Blond.png", "Leather.png", "Leather.png");
        map.Npcs.Add(new() { Asset = map.Player.Sprite, X = 5, Look = new(Outfit: "Leather.png") });
        map.Monsters.Add(new() { Asset = map.Player.Sprite, X = -5, Look = new(Helmet: "Leather.png") });
        var copy = MapData.Parse(map.Serialize());
        Check(copy.Player.Look == map.Player.Look && copy.Npcs.Single().Look == map.Npcs.Single().Look &&
            copy.Monsters.Single().Look == map.Monsters.Single().Look, "independent character parts survive a map roundtrip");
        var play = new PlaySession(map);
        var animator = new CharacterAnimations();
        animator.Update(play, 0, 0);
        var npc = play.Map.Npcs.Single();
        play.MovePlayer(-Vector2.UnitX, true, .1f);
        npc.Z -= .25f;
        animator.Update(play, .1f, .1f);
        var run = animator.For(play.Map.Player);
        Check(run.Left && run.Run > .8f && run.Phase > 0, "running left relative to camera");
        Check(animator.For(npc) is { Left: false, Run: 0, Move: > .8f }, "independent walking NPC");
        animator.Update(play, .5f, .6f);
        var idle = animator.For(play.Map.Player);
        Check(idle.Left && idle.Move < .01f && idle.Phase == run.Phase, "no foot cycling while stationary");
        play.MovePlayer(-Vector2.UnitY, true, .1f);
        animator.Update(play, .1f, .7f);
        Check(animator.For(play.Map.Player) is { Back: true, Run: > .8f }, "running away from camera");
        animator.Update(play, .5f, 1.2f);
        Check(animator.For(play.Map.Player).Back, "remember rear view when stopping");
        play.MovePlayer(Vector2.UnitY, false, .1f);
        animator.Update(play, .1f, 1.3f);
        Check(animator.For(play.Map.Player).View == CharacterView.Front, "walking toward camera");
        foreach (var projection in Enum.GetValues<ViewProjection>())
        foreach (int side in new[] { -1, 1 })
        {
            play.Camera.Projection = projection;
            play.MovePlayer(new(side, -1), true, .1f);
            animator.Update(play, .1f, 1.4f);
            var diagonal = animator.For(play.Map.Player);
            Check(diagonal.View == CharacterView.RearQuarter && diagonal.Left == (side < 0), "camera-relative diagonal");
            animator.Update(play, .5f, 1.9f);
            Check(animator.For(play.Map.Player).View == CharacterView.RearQuarter, "retain diagonal when idle");
            play.MovePlayer(new(side, 1), false, .1f);
            animator.Update(play, .1f, 2);
            Check(animator.For(play.Map.Player) is { View: CharacterView.FrontQuarter } angled &&
                angled.Left == (side < 0), "keep three-quarter view on approaching diagonals");
            play.MovePlayer(Vector2.UnitY, true, .1f);
            animator.Update(play, .1f, 2.1f);
            Check(animator.For(play.Map.Player) is { View: CharacterView.Front, Run: > .8f }, "run facing camera");
            animator.Update(play, .5f, 2.6f);
            Check(animator.For(play.Map.Player).View == CharacterView.Front, "stay facing camera when idle");
        }
        map.Player.Asset = "";
        Check(MapData.Parse(map.Serialize()).Player.Sprite == "", "explicit player placeholder survives a roundtrip");
    }
    static void ExpectInvalid(Action action)
    {
        try { action(); } catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Invalid character or saved HP accepted.");
    }
    static void Check(bool condition, string message)
    { if (!condition) throw new InvalidOperationException("Character check failed: " + message); }
}
