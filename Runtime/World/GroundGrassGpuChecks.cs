using System.Numerics;
using Raylib_cs;
using static Raylib_cs.Raylib;

static class GroundGrassGpuChecks
{
    public static void Run(WorldAssets assets)
    {
        const int size = 512;
        const string playerId = "characters/checks/hidden.png";
        const string grassId = "objects/vegetation/grass/grass_1.png";
        var image = GenImageColor(1, 1, Color.Blank);
        var invisible = LoadTextureFromImage(image);
        UnloadImage(image);
        var target = LoadRenderTexture(size, size);
        var grassGround = assets.Terrain["grass"];
        // Match the material on both sides so image differences come from the grass pass.
        assets.Terrain["grass"] = assets.Terrain["dirt"];
        assets.Sprites.Add(playerId, new(playerId, invisible));
        try
        {
            var map = MapData.CreateEmpty(24, 24);
            map.Environment.Lighting = map.Environment.Shadows = false;
            map.Player.Asset = playerId;
            var renderer = new WorldRenderer(assets);
            var view = new Camera3D();
            var outside = new Vector3(-100, 0, -100);
            const int patchSize = 44;

            Image Capture(Vector3 feet)
            {
                var frame = new WorldVisualFrame(new GraphicsSettings { Enabled = false }, 0, view, 12, true);
                BeginTextureMode(target);
                ClearBackground(Color.Black);
                BeginMode3D(view);
                renderer.Draw(map, view, false, feet, size, size, 12, visuals: frame);
                EndMode3D();
                EndTextureMode();
                var pixels = LoadImageFromTexture(target.Texture);
                ImageFlipVertical(ref pixels);
                return pixels;
            }

            int Difference(Image before, Image after, Vector3 point)
            {
                var p = GetWorldToScreenEx(point, view, size, size);
                int changed = 0;
                for (int y = Math.Max(0, (int)p.Y - patchSize); y < Math.Min(size, (int)p.Y + patchSize); y++)
                for (int x = Math.Max(0, (int)p.X - patchSize); x < Math.Min(size, (int)p.X + patchSize); x++)
                {
                    var a = GetImageColor(before, x, y);
                    var b = GetImageColor(after, x, y);
                    if (Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B))) > 5) changed++;
                }
                return changed;
            }

            foreach (var projection in Enum.GetValues<ViewProjection>())
            {
                view = new FollowCamera(Vector3.Zero, new() { Projection = projection, InitialDistance = 15 }).View;
                Array.Fill(map.Tiles, "dirt");
                var bare = Capture(outside);
                Array.Fill(map.Tiles, "grass");
                var standing = Capture(outside);
                var parted = Capture(Vector3.Zero);
                var restored = Capture(outside);
                try
                {
                    Check(Difference(bare, standing, Vector3.Zero) > 300, "grass texture appears on grass terrain in " + projection);
                    Check(Difference(standing, parted, Vector3.Zero) > 70, "grass bends by the player in " + projection);
                    Check(Difference(standing, parted, new(0, 0, -4)) == 0, "distant grass stays rooted in " + projection);
                    Check(Difference(standing, restored, Vector3.Zero) == 0, "grass returns after the player leaves in " + projection);
                }
                finally { UnloadImage(bare); UnloadImage(standing); UnloadImage(parted); UnloadImage(restored); }
            }

            var road = new RoadData { Width = 6, Points = [new(-10, 0), new(10, 0)] };
            map.Roads.Add(road);
            var cleared = Capture(outside);
            road.ClearVegetation = false;
            var uncleared = Capture(outside);
            try { Check(Difference(cleared, uncleared, Vector3.Zero) > 300, "editing the road's vegetation option updates the grass"); }
            finally { UnloadImage(cleared); UnloadImage(uncleared); }
            map.Roads.Clear();

            map.WaterLevel = .75f;
            map.WaterCells = Enumerable.Repeat((byte)3, map.Tiles.Length).ToArray();
            var flooded = Capture(outside);
            Array.Fill(map.Tiles, "dirt");
            var floodedDirt = Capture(outside);
            try { Check(Difference(flooded, floodedDirt, Vector3.Zero) == 0, "submerged terrain grows no grass"); }
            finally { UnloadImage(flooded); UnloadImage(floodedDirt); }
            map.WaterCells = [];

            var empty = Capture(outside);
            map.Objects.Add(new() { Asset = grassId, Height = .6f, Solid = true });
            map = MapData.Parse(map.Serialize());
            var legacy = Capture(outside);
            try
            {
                Check(Difference(empty, legacy, Vector3.Zero) > 20, "an authored tuft on a saved map still draws");
                Check(!map.SceneEntities.Any() && WorldRenderer.CanWalk(map, Vector3.Zero), "old tufts are outside selection and collision");
            }
            finally { UnloadImage(empty); UnloadImage(legacy); }
            Console.WriteLine("Ground grass GPU checks passed: both views, local bending and recovery, road edits, flooded terrain and old maps.");
        }
        finally
        {
            assets.Terrain["grass"] = grassGround;
            assets.Sprites.Remove(playerId);
            UnloadTexture(invisible);
            UnloadRenderTexture(target);
        }
    }

    static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Ground grass GPU check failed: " + message);
    }
}
