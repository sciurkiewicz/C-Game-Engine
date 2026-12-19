using System.Numerics;
using Raylib_cs;
using static Raylib_cs.Raylib;

sealed record SpriteAsset(string Id, Texture2D Texture, int PixelWidth = 0, int PixelHeight = 0)
{
    public CharacterRig? Rig { get; init; }
    public const float PixelsPerUnit = 128;
    public int SourceWidth => PixelWidth > 0 ? PixelWidth : Texture.Width;
    public int SourceHeight => PixelHeight > 0 ? PixelHeight : Texture.Height;
    public string Name => WorldEffectCatalog.TryGet(Id, out var effect) ? effect.Name : Path.GetFileNameWithoutExtension(Id).Replace('_', ' ');
    public string Category => Id.StartsWith("objects/") ? Id.Split('/')[1] : "characters";
    public float DefaultHeight => WorldEffectCatalog.TryGet(Id, out var effect) ? effect.DefaultHeight : SourceHeight / PixelsPerUnit;
    public bool DefaultSolid => !Id.Contains("/grass/") && !Id.Contains("/effects/");
}

sealed class WorldAssets : IDisposable
{
    public Dictionary<string, SpriteAsset> Sprites { get; } = [];
    public Dictionary<string, Texture2D> CharacterParts { get; } = [];
    (int Width, int Height) CharacterPartSize(string name)
    {
        if (!CharacterParts.TryGetValue(name, out var texture))
        {
            texture = LoadTexture(Path.Combine(ProjectPaths.AssetRoot, "characters", "parts", name));
            if (!IsTextureValid(texture)) throw new InvalidDataException("Cannot load character part: " + name);
            GenTextureMipmaps(ref texture);
            SetTextureFilter(texture, TextureFilter.Trilinear);
            CharacterParts.Add(name, texture);
        }
        return (texture.Width, texture.Height);
    }
    public Dictionary<string, Texture2D> Terrain { get; } = [];
    public List<string> Warnings { get; } = [];
    public Shader SpriteShader { get; }
    public Shader ShadowShader { get; }
    public Shader WaterShader { get; }
    public Shader WallShader { get; }
    public GroundGrass Grass { get; }
    TerrainBlending? terrainBlending;
    public TerrainBlending TerrainBlending => terrainBlending ??= new();
    TerrainChunkCache? terrainMeshes;
    public TerrainChunkCache TerrainMeshes => terrainMeshes ??= new();
    GridWallChunkCache? wallMeshes;
    public GridWallChunkCache WallMeshes => wallMeshes ??= new();
    WorldEffectParticles? effectParticles;
    public WorldEffectParticles EffectParticles => effectParticles ??= new();
    readonly WaterSurfaceTargets waterSurfaces = new();
    public WaterSurfaceTargets WaterSurfaces => waterSurfaces;
    public void SynchronizeWallMeshes(MapData map, object renderer)
    { wallMeshes?.Synchronize(map); wallMeshes?.UseFadesFor(renderer); }
    public WorldAssets()
    {
        SpriteShader = LoadShaderFromMemory(GraphicsShaders.SpriteVertex, WorldLighting.FragmentPrelude + GraphicsShaders.SpriteFragment);
        if (!IsShaderValid(SpriteShader) || SpriteShader.Id == Rlgl.GetShaderIdDefault())
            throw new InvalidOperationException("Cannot load sprite transparency shader.");
        ShadowShader = LoadShaderFromMemory(WorldLighting.VertexShader, WorldShadows.FragmentShader);
        if (!IsShaderValid(ShadowShader) || ShadowShader.Id == Rlgl.GetShaderIdDefault())
            throw new InvalidOperationException("Cannot load contact shadow shader.");
        WaterShader = LoadShaderFromMemory(WorldLighting.VertexShader, WorldLighting.FragmentPrelude + GraphicsShaders.WaterFragment);
        if (!IsShaderValid(WaterShader) || WaterShader.Id == Rlgl.GetShaderIdDefault()) throw new InvalidOperationException("Cannot load water effects shader.");
        WallShader = LoadShaderFromMemory(WorldLighting.VertexShader, WorldLighting.FragmentPrelude + WallMaterial.FragmentShader);
        if (!IsShaderValid(WallShader) || WallShader.Id == Rlgl.GetShaderIdDefault()) throw new InvalidOperationException("Cannot load wall shader.");
        UiText.Load();
        // Keep existing map material IDs while loading their editable PNG files first.
        var defaultTerrain = new Dictionary<string, string>
        {
            ["terrain/grass.png"] = "grass", ["terrain/dirt.png"] = "dirt",
            ["terrain/sand.png"] = "sand", ["terrain/stone.png"] = "stone",
            ["terrain/water.png"] = "water"
        };
        foreach (var directory in new[] { "objects", "characters", "terrain" })
        {
            string root = Path.Combine(ProjectPaths.AssetRoot, directory);
            if (!Directory.Exists(root)) continue;
            IEnumerable<string> paths = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
                .Where(p => Path.GetExtension(p).Equals(".png", StringComparison.OrdinalIgnoreCase)).Order();
            if (directory == "terrain")
            {
                var defaults = defaultTerrain.Keys.Select(id => Path.Combine(ProjectPaths.AssetRoot, id.Replace('/', Path.DirectorySeparatorChar)));
                paths = defaults.Concat(paths.Except(defaults));
            }
            foreach (var path in paths)
            {
                if (directory == "characters" && Path.GetRelativePath(root, path).StartsWith(
                    "parts" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
                var img = LoadImage(path);
                if (img.Width <= 0 || img.Height <= 0) { Warnings.Add(Path.GetFileName(path)); continue; }
                var rigPath = Path.ChangeExtension(path, ".rig.json");
                CharacterRig? rig = null;
                if (directory == "characters" && File.Exists(rigPath))
                {
                    try { rig = CharacterRig.Load(rigPath, img.Width, img.Height, CharacterPartSize); }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
                    {
                        UnloadImage(img);
                        Warnings.Add(Path.GetFileName(rigPath) + ": " + ex.Message);
                        continue;
                    }
                }
                if (directory != "terrain" && rig == null) ImageAlphaCrop(ref img, .02f);
                // Cropping removes empty space; GPU downsampling must preserve the original pixel scale.
                int pixelWidth = rig?.Width ?? img.Width, pixelHeight = rig?.Height ?? img.Height;
                int maxTextureSize = directory == "terrain" ? 1536 : 768;
                if (rig == null && Math.Max(img.Width, img.Height) > maxTextureSize)
                {
                    float scale = (float)maxTextureSize / Math.Max(img.Width, img.Height);
                    ImageResize(ref img, Math.Max(1, (int)(img.Width * scale)), Math.Max(1, (int)(img.Height * scale)));
                }
                var texture = LoadTextureFromImage(img);
                UnloadImage(img);
                if (!IsTextureValid(texture)) { Warnings.Add(Path.GetFileName(path)); continue; }
                string id = Path.GetRelativePath(ProjectPaths.AssetRoot, path).Replace('\\', '/');
                bool mipmaps = GroundGrass.IsTexture(id) || rig != null;
                if (mipmaps) GenTextureMipmaps(ref texture);
                SetTextureFilter(texture, mipmaps ? TextureFilter.Trilinear : TextureFilter.Bilinear);
                if (directory == "terrain") Terrain.Add(defaultTerrain.GetValueOrDefault(id, id), texture);
                else Sprites.Add(id, new(id, texture, pixelWidth, pixelHeight) { Rig = rig });
            }
        }
        foreach (var (id, name) in defaultTerrain)
            if (!Terrain.ContainsKey(name))
                throw new InvalidDataException("Cannot load required terrain texture: " + id);
        WorldEffectCatalog.Register(this);
        Grass = new(Sprites);
    }
    public void Dispose()
    {
        UiText.Unload();
        terrainBlending?.Dispose();
        terrainMeshes?.Dispose();
        wallMeshes?.Dispose();
        effectParticles?.Dispose();
        waterSurfaces.Dispose();
        Grass.Dispose();
        UnloadShader(ShadowShader);
        UnloadShader(WaterShader);
        UnloadShader(WallShader);
        UnloadShader(SpriteShader);
        foreach (var sprite in Sprites.Values) UnloadTexture(sprite.Texture);
        foreach (var part in CharacterParts.Values) UnloadTexture(part);
        foreach (var texture in Terrain.Values) UnloadTexture(texture);
    }
}

sealed partial class WorldRenderer(WorldAssets assets)
{
    int waterRenderWidth=1,waterRenderHeight=1;
    public static void Screenshot(string path)
    {
        var image = LoadImageFromScreen();
        try { if (!ExportImage(image, path)) throw new IOException("Could not save screenshot: " + path); }
        finally { UnloadImage(image); }
    }
    public void Draw(MapData map, Camera3D camera, bool grid, Vector3? playerPosition = null, int viewWidth = 0, int viewHeight = 0, float? timeOfDay = null, float maximumDistance = 0,
        Camera3D? terrainTextureView = null, WorldVisualFrame? visuals = null)
    {
        float hour = timeOfDay ?? map.Environment.TimeOfDay;
        bool waterCapture=visuals?.WaterCapture==true;
        waterRenderWidth=viewWidth>0?viewWidth:GetScreenWidth();waterRenderHeight=viewHeight>0?viewHeight:GetScreenHeight();
        assets.SynchronizeWallMeshes(map, waterCapture ? waterCaptureOwner : this);
        var bounds = TerrainVisibility.GetBounds(map, camera, viewWidth > 0 ? viewWidth : GetScreenWidth(), viewHeight > 0 ? viewHeight : GetScreenHeight(), maximumDistance);
        DrawTerrain(map, bounds, camera, hour, terrainTextureView ?? camera, visuals);
        Vector3 player = playerPosition ?? map.GroundPosition(map.Player.X, map.Player.Z);
        if(!waterCapture)DrawShadows(map, camera, player, hour, bounds);
        wallFrustum.Configure(camera, viewWidth > 0 ? viewWidth : GetScreenWidth(), viewHeight > 0 ? viewHeight : GetScreenHeight());
        if(!waterCapture)UpdateWallOpacity(map, camera, playerPosition);
        DrawWalls(map, camera, hour, visuals, false);
        if (grid)
        {
            // Half-unit segments also follow the terrain's diagonal triangle edges on slopes.
            Vector3 GridPoint(int x, int z) => map.GroundPosition(x * .5f - map.Width / 2f, z * .5f - map.Depth / 2f) + new Vector3(0, .02f, 0);
            for (int x = bounds.MinX * 2; x <= bounds.MaxX * 2; x++)
            for (int z = bounds.MinZ * 2; z < bounds.MaxZ * 2; z++)
                DrawLine3D(GridPoint(x, z), GridPoint(x, z + 1), new Color(220, 230, 220, x % 10 == 0 ? 95 : 35));
            for (int z = bounds.MinZ * 2; z <= bounds.MaxZ * 2; z++)
            for (int x = bounds.MinX * 2; x < bounds.MaxX * 2; x++)
                DrawLine3D(GridPoint(x, z), GridPoint(x + 1, z), new Color(220, 230, 220, z % 10 == 0 ? 95 : 35));
        }
        assets.Grass.Draw(map, bounds, assets.TerrainBlending.RoadMask, camera, playerPosition, hour, visuals);
        var forward = Vector3.Normalize(camera.Target - camera.Position);
        var items = map.SceneEntities.Where(o => o.GetType() != typeof(SceneObject) || !WorldEffectCatalog.IsEffect(o.Asset))
            .Select(o => (Entity: (SceneObject?)o, o.Asset, Position: map.GroundPosition(o), o.Height,
                Fallback: o is NpcData ? new Color(244, 192, 96, 255) : o is MonsterData ? new Color(222, 75, 86, 255) : o is ChestData ? new Color(190, 140, 70, 255) : Color.Magenta))
            .Append((null, map.Player.Sprite, player, map.Player.Height, new Color(80, 183, 255, 255)))
            .OrderByDescending(o => Vector3.Dot(o.Item3 - camera.Position, forward));
        WorldLighting.Apply(assets.SpriteShader, map, hour, camera.Target, visuals);
        WorldVisualFrame.Apply(assets.SpriteShader, map, camera, visuals, VisualSurface.Sprite);
        BeginShaderMode(assets.SpriteShader);
        try
        {
            foreach (var item in items)
            {
                byte alpha = item.Entity == null || waterCapture ? (byte)255 : ObstacleAlpha(map, camera, item.Entity, playerPosition);
                if (alpha < 255) { Rlgl.DrawRenderBatchActive(); Rlgl.DisableDepthMask(); }
                DrawSpriteGeometry(visuals?.BillboardCamera ?? camera, item.Asset, item.Position, item.Height, item.Fallback, alpha,
                    visuals?.Wind > 0 && WorldVisualFrame.Vegetation(item.Entity), false,
                    visuals?.Enabled == true && visuals.Settings.Outlines ? visuals.Settings.OutlineStrength : 0,
                    visuals?.Characters?.For((object?)item.Entity ?? map.Player) ?? default,
                    item.Entity == null ? map.Player.Look : (item.Entity as ICharacter)?.Look);
                if (alpha < 255) { Rlgl.DrawRenderBatchActive(); Rlgl.EnableDepthMask(); }
            }
        }
        finally { EndShaderMode(); }
        if (obstacleOpacity.Count > map.Objects.Count + map.Chests.Count + map.Npcs.Count + map.Monsters.Count + 32)
        { var ids = map.SceneEntities.Select(o => o.Id).ToHashSet(); foreach (var id in obstacleOpacity.Keys.Where(id => !ids.Contains(id)).ToArray()) obstacleOpacity.Remove(id); }
        if(!waterCapture)DrawWater(map, camera, bounds, visuals?.Time ?? (float)GetTime(), hour, visuals);
        DrawWalls(map, camera, hour, visuals, true);
        if(!waterCapture)DrawEffectObjects(map, camera, visuals?.Time ?? (float)(GetTime()%3600), playerPosition);
    }
    public void DrawSprite(Camera3D camera, string id, Vector3 position, float height, Color fallback, byte alpha = 255, CharacterLook? look = null)
    {
        if (WorldEffectCatalog.IsEffect(id))
        { DrawEffectPreview(camera,id,position,height,(float)(GetTime()%3600),alpha); return; }
        BeginShaderMode(assets.SpriteShader);
        try { DrawSpriteGeometry(camera, id, position, height, fallback, alpha, look: look); }
        finally { EndShaderMode(); }
    }
    void DrawSpriteGeometry(Camera3D camera, string id, Vector3 position, float height, Color fallback, byte alpha = 255, bool vegetation = false, bool silhouette = false, float outline = 0, CharacterMotion motion = default, CharacterLook? look = null)
    {
        var quad = GetSpriteQuad(camera, id, position, height);
        if (assets.Sprites.TryGetValue(id, out var asset))
        {
            if (asset.Rig is { } rig)
            {
                DrawCharacter(quad, position, asset.Texture, rig, motion, alpha, silhouette, look);
                return;
            }
            Rlgl.SetTexture(asset.Texture.Id);
            Rlgl.Begin((int)DrawMode.Quads);
            byte tint = silhouette ? (byte)0 : (byte)255;
            Rlgl.Color4ub(tint, tint, tint, alpha);
            Rlgl.Normal3f(0, position.X, position.Z);
            Vertex(quad.BottomLeft, 0, 1);
            Vertex(quad.BottomRight, 1, 1);
            Rlgl.Normal3f(vegetation ? 1 : 0, position.X, position.Z);
            Vertex(quad.TopRight, 1, 0);
            Vertex(quad.TopLeft, 0, 0);
            Rlgl.End();
            Rlgl.SetTexture(0);
        }
        else
        {
            Rlgl.Normal3f(0, position.X, position.Z);
            if (silhouette) fallback = Color.Black;
            fallback.A = Math.Min(fallback.A, alpha);
            DrawTriangle3D(quad.BottomLeft, quad.BottomRight, quad.TopRight, fallback);
            DrawTriangle3D(quad.BottomLeft, quad.TopRight, quad.TopLeft, fallback);
            if (outline > 0 && !silhouette)
            {
                var offset = quad.Normal * .003f;
                var ink = new Color(14,11,9,(int)(alpha*outline));
                DrawLine3D(quad.BottomLeft+offset,quad.BottomRight+offset,ink);
                DrawLine3D(quad.BottomRight+offset,quad.TopRight+offset,ink);
                DrawLine3D(quad.TopRight+offset,quad.TopLeft+offset,ink);
                DrawLine3D(quad.TopLeft+offset,quad.BottomLeft+offset,ink);
            }
        }
    }
    static void Vertex(Vector3 point, float u, float v)
    {
        Rlgl.TexCoord2f(u, v);
        Rlgl.Vertex3f(point.X, point.Y, point.Z);
    }
    public SpriteQuad GetSpriteQuad(Camera3D camera, string id, Vector3 position, float height)
    {
        return BillboardGeometry.Create(camera, position, SpriteWidth(id, height), height);
    }
    float SpriteWidth(string id, float height) => assets.Sprites.TryGetValue(id, out var asset)
        ? height * asset.SourceWidth / asset.SourceHeight : height * .6f;
    public void DrawOutline(Camera3D camera, SceneObject item, Color color, MapData? map = null)
    {
        var quad = GetSpriteQuad(camera, item.Asset, map?.GroundPosition(item) ?? item.Position, item.Height);
        var offset = quad.Normal * .01f;
        DrawLine3D(quad.BottomLeft + offset, quad.BottomRight + offset, color);
        DrawLine3D(quad.BottomRight + offset, quad.TopRight + offset, color);
        DrawLine3D(quad.TopRight + offset, quad.TopLeft + offset, color);
        DrawLine3D(quad.TopLeft + offset, quad.BottomLeft + offset, color);
    }
    public SceneObject? Pick(MapData map, Camera3D camera, Ray ray)
    {
        SceneObject? result = null; float closest = float.MaxValue;
        foreach (var item in map.SceneEntities)
        {
            var quad = GetSpriteQuad(camera, item.Asset, map.GroundPosition(item), item.Height);
            var hit = GetRayCollisionQuad(ray, quad.BottomLeft, quad.BottomRight, quad.TopRight, quad.TopLeft);
            if (hit.Hit && hit.Distance < closest) { closest = hit.Distance; result = item; }
        }
        return result;
    }
    public static Vector3? GroundPoint(Ray ray)
    {
        if (Math.Abs(ray.Direction.Y) < .0001f) return null;
        float t = -ray.Position.Y / ray.Direction.Y;
        return t >= 0 ? ray.Position + ray.Direction * t : null;
    }
    public static float CollisionRadius(SceneObject item) => CollisionGeometry.Radius(item);
    public static bool CanWalk(MapData map, Vector3 p, Vector3? from = null, string? ignoreId = null, float radius = .25f)
    {
        if (!map.Contains(p.X, p.Z) || map.WaterDepthAt(p.X, p.Z) > .55f || TerrainGeometry.NormalAt(map, p.X, p.Z).Y < .64f) return false;
        if (from is { } previous && Math.Abs(map.HeightAt(p.X, p.Z) - previous.Y) > .3f + Vector2.Distance(new(p.X, p.Z), new(previous.X, previous.Z)) * 1.2f) return false;
        Vector2 origin = from is { } start ? new(start.X, start.Z) : new(p.X, p.Z), destination = new(p.X, p.Z);
        return !GridWallGeometry.Blocks(map, origin, destination, radius) && !map.Walls.Any(w => w.Blocks(origin, destination, radius)) &&
            !map.SceneEntities.Any(o => o.Id != ignoreId && CollisionGeometry.Blocks(o, origin, destination, radius));
    }
}
