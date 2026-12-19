using System.Numerics;
using Raylib_cs;
using static Raylib_cs.Raylib;

sealed partial class WorldRenderer
{
    public void RunCharacterGpuChecks()
    {
        const int size = 360, height = 640;
        var map = MapData.CreateEmpty(16, 16);
        if (!assets.Sprites.TryGetValue(map.Player.Sprite, out var sprite) || sprite.Rig == null)
            throw new InvalidDataException("Missing Courier rig: " + string.Join(", ", assets.Warnings));
        CharacterMotion[] poses = [default, new(.7f, 1, 0, .5f, false), new(3.9f, 1, 1, 0, false),
            new(.15f, 1, 1, 0, true), new(1.57f, 1, 1, 0, false, CharacterView.Back),
            new(4.71f, 1, 1, 0, false, CharacterView.Back), new(3.9f, 1, 1, 0, true, CharacterView.RearQuarter),
            new(.15f, 1, 1, 0, false, CharacterView.RearQuarter),
            new(0, 0, 0, 0, false, CharacterView.Front), new(.9f, 1, 1, 0, true, CharacterView.Front)];
        CharacterLook?[] looks = [null, new("Blond.png", "Leather.png"), new(Helmet: "Leather.png"),
            new("Blond.png", "Leather.png", "Leather.png"), null, new("Blond.png", "Leather.png", "Leather.png"),
            null, new("Blond.png", "Leather.png", "Leather.png"),
            null, new("Blond.png", "Leather.png", "Leather.png")];
        CheckCharacterLayers(map, sprite, poses, looks);
        var view = new Camera3D
        {
            Position = new(0, 0, 5), Target = Vector3.Zero, Up = Vector3.UnitY,
            Projection = CameraProjection.Orthographic, FovY = height / 250f
        };
        var target = LoadRenderTexture(size * poses.Length, height);
        try
        {
            BeginTextureMode(target);
            ClearBackground(new(243, 236, 214, 255));
            for (int i = 0; i < poses.Length; i++)
                DrawEllipse(size * i + size / 2, height - 31, 119, 11, new Color(65, 53, 38, 40));
            BeginMode3D(view);
            WorldLighting.Apply(assets.SpriteShader, map, 12, Vector3.Zero);
            WorldVisualFrame.Apply(assets.SpriteShader, map, view, null, VisualSurface.Sprite);
            BeginShaderMode(assets.SpriteShader);
            for (int i = 0; i < poses.Length; i++)
            {
                var feet = new Vector3((i - (poses.Length - 1) * .5f) * size / 250, -1.16f, 0);
                DrawSpriteGeometry(view, sprite.Id, feet, 2, Color.Magenta, motion: poses[i], look: looks[i]);
            }
            EndShaderMode();
            EndMode3D();
            EndTextureMode();
            var image = LoadImageFromTexture(target.Texture);
            try
            {
                ImageFlipVertical(ref image);
                var path = Path.Combine(ProjectPaths.Root, "Runtime", "obj", "Courier-preview.png");
                if (!ExportImage(image, path)) throw new IOException("Cannot save " + path);
                for (int i = 0; i < poses.Length; i++)
                {
                    int pixels = 0;
                    for (int y = 0; y < height; y += 4)
                    for (int x = i * size; x < (i + 1) * size; x += 4)
                        if (GetImageColor(image, x, y).G < 180) pixels++;
                    if (pixels is < 2900 or > 7500) throw new InvalidDataException($"Invalid pose {i}, sampled {pixels} pixels.");
                }
                Console.WriteLine("Character GPU checks passed. Preview: " + path);
            }
            finally { UnloadImage(image); }
        }
        finally { UnloadRenderTexture(target); }
    }

    unsafe void CheckCharacterLayers(MapData map, SpriteAsset sprite, CharacterMotion[] poses, CharacterLook?[] looks)
    {
        const int size = 768;
        var target = SceneRenderTarget.Create(size, size);
        var feet = new Vector3(769, 0, 533.5f); // Exercise precision far from the map origin.
        try
        {
            foreach (var projection in Enum.GetValues<ViewProjection>())
            foreach (float distance in new[] { FollowCamera.MinDistance, FollowCamera.DefaultDistance, FollowCamera.MaxDistance })
            {
                var camera = new FollowCamera(feet, new() { Projection = projection, InitialDistance = distance });
                var view = camera.View;
                var towardCamera = Vector3.Normalize(view.Position - view.Target);
                Vector3 Position(int i) => feet + camera.Right * ((i - (poses.Length - 1) * .5f) * 1.8f);
                void Foreground() => DrawSpriteGeometry(view, "", Position(1) + towardCamera, .85f, Color.Magenta);
                Image Capture(bool reference)
                {
                    BeginTextureMode(target);
                    ClearBackground(Color.White);
                    BeginMode3D(view);
                    WorldLighting.Apply(assets.SpriteShader, map, 12, feet);
                    WorldVisualFrame.Apply(assets.SpriteShader, map, view, null, VisualSurface.Sprite);
                    BeginShaderMode(assets.SpriteShader);
                    // Reference draws back to front. The normal pass must respect a foreground
                    // obstacle drawn first and keep a late white panel behind the first actor.
                    if (reference) Rlgl.DisableDepthTest();
                    else Foreground();
                    for (int i = 0; i < poses.Length; i++)
                        DrawSpriteGeometry(view, sprite.Id, Position(i), map.Player.Height, Color.Magenta, motion: poses[i], look: looks[i]);
                    if (reference) Foreground();
                    else DrawSpriteGeometry(view, "", Position(0) - towardCamera, 2, Color.White);
                    EndShaderMode();
                    if (reference) Rlgl.EnableDepthTest();
                    EndMode3D();
                    EndTextureMode();
                    return LoadImageFromTexture(target.Texture);
                }
                var expected = Capture(true);
                var actual = Capture(false);
                try
                {
                    var a = new ReadOnlySpan<Color>(expected.Data, size * size);
                    var b = new ReadOnlySpan<Color>(actual.Data, size * size);
                    int changed = 0, visible = 0;
                    for (int i = 0; i < a.Length; i++)
                    {
                        if (a[i].R < 200) visible++;
                        if (a[i].R != b[i].R || a[i].G != b[i].G || a[i].B != b[i].B) changed++;
                    }
                    if (visible < 300 || changed > 0)
                        throw new InvalidDataException($"Character layers at {projection} {distance} m: {visible} visible pixels, {changed} differences.");
                }
                finally { UnloadImage(expected); UnloadImage(actual); }
            }
        }
        finally { UnloadRenderTexture(target); }
    }
}
