using System.Numerics;
using Raylib_cs;
using static Raylib_cs.Raylib;

sealed class GroundGrass : IDisposable
{
    const float DrawRadius = 36;
    static readonly string[] TextureIds =
        ["objects/vegetation/grass/grass_1.png", "objects/vegetation/grass/grass_2.png", "objects/vegetation/grass/grass_3.png"];

    readonly record struct Tuft(Vector3 Root, float Angle, float Height, byte Shade);
    sealed record Variant(SpriteAsset Art)
    {
        public List<Tuft> Tufts { get; } = [];
    }

    readonly Variant[] variants;
    readonly Shader shader;
    readonly int playerLocation, outlineLocation;

    public static bool IsTexture(string id) => Array.IndexOf(TextureIds, id) >= 0;
    public static bool IsLegacyPatch(SceneObject item) => item.GetType() == typeof(SceneObject) && IsTexture(item.Asset);

    public GroundGrass(IReadOnlyDictionary<string, SpriteAsset> sprites)
    {
        variants = TextureIds.Where(sprites.ContainsKey).Select(id => new Variant(sprites[id])).ToArray();
        if (variants.Length == 0) return;
        shader = LoadShaderFromMemory(GrassVertexShader, WorldLighting.FragmentPrelude + GraphicsShaders.SpriteFragment);
        if (!IsShaderValid(shader) || shader.Id == Rlgl.GetShaderIdDefault())
            throw new InvalidOperationException("Cannot load ground grass shader.");
        playerLocation = GetShaderLocation(shader, "grassPlayer");
        outlineLocation = GetShaderLocation(shader, "outlineParameters");
    }

    public void Draw(MapData map, TerrainBounds bounds, RoadMaterialMask roads, Camera3D camera,
        Vector3? player, float hour, WorldVisualFrame? visuals)
    {
        if (variants.Length == 0 || map.Type != MapType.OpenWorld || bounds.TileCount == 0 ||
            visuals is { WaterCapture: true, ClipDirection: < 0 }) return;

        // Limit detail around the part of the ground the camera is looking toward, including in free view.
        var detailView = visuals?.BillboardCamera ?? camera;
        var direction = Vector3.Normalize(detailView.Target - detailView.Position);
        float ground = map.HeightAt(detailView.Target.X, detailView.Target.Z);
        float distance = Math.Clamp((detailView.Position.Y - ground) / Math.Max(.05f, -direction.Y), 0, 55);
        var focus = detailView.Position + direction * distance;
        float mapX = map.Width / 2f, mapZ = map.Depth / 2f;
        int minX = Math.Max(bounds.MinX, (int)MathF.Floor(focus.X + mapX - DrawRadius));
        int maxX = Math.Min(bounds.MaxX, (int)MathF.Ceiling(focus.X + mapX + DrawRadius));
        int minZ = Math.Max(bounds.MinZ, (int)MathF.Floor(focus.Z + mapZ - DrawRadius));
        int maxZ = Math.Min(bounds.MaxZ, (int)MathF.Ceiling(focus.Z + mapZ + DrawRadius));
        foreach (var variant in variants) variant.Tufts.Clear();

        var gridWalls = map.GridWalls;
        for (int z = minZ; z < maxZ; z++)
        for (int x = minX; x < maxX; x++)
        {
            int count = Density(map.Tiles[z * map.Width + x]);
            if (count == 0 || gridWalls.At(x, z) != null) continue;
            for (int slot = 0; slot < count; slot++)
            {
                uint seed = Hash(x, z, slot);
                float tileX = x + .035f + (slot & 1) * .5f + Unit(seed) * .43f;
                float tileZ = z + .035f + (slot >> 1) * .5f + Unit(seed >> 8) * .43f;
                int index = (int)(seed % (uint)variants.Length);
                float height = .24f + Unit(seed >> 16) * .23f;
                Add(variants[index], tileX, tileZ, height, seed, DrawRadius - slot * 5);
            }
        }

        // Older maps stored authored tufts with their scenery. Keep their placement in the grass pass.
        foreach (var item in map.Objects)
        {
            if (!IsLegacyPatch(item)) continue;
            float x = item.X + mapX, z = item.Z + mapZ;
            if (x < minX || x >= maxX || z < minZ || z >= maxZ || gridWalls.At((int)x, (int)z) != null) continue;
            var variant = variants.FirstOrDefault(v => v.Art.Id == item.Asset) ?? variants[0];
            Add(variant, x, z, Math.Min(item.Height, .9f), Hash((int)(x * 32), (int)(z * 32), 0), DrawRadius);
        }

        if (variants.All(v => v.Tufts.Count == 0)) return;
        WorldLighting.Apply(shader, map, hour, camera.Target, visuals);
        WorldVisualFrame.Apply(shader, map, camera, visuals, VisualSurface.Sprite);
        var feet = player ?? Vector3.Zero;
        float radius = player.HasValue ? Math.Clamp(.68f + map.Player.Height * .32f, .8f, 1.45f) : 0;
        SetShaderValue(shader, playerLocation, new Vector4(feet, radius), ShaderUniformDataType.Vec4);
        SetShaderValue(shader, outlineLocation, Vector2.Zero, ShaderUniformDataType.Vec2);
        BeginShaderMode(shader);
        bool reflection = visuals?.WaterCapture == true;
        if (!reflection) Rlgl.DisableBackfaceCulling();
        try
        {
            foreach (var variant in variants)
            {
                Rlgl.SetTexture(variant.Art.Texture.Id);
                float aspect = variant.Art.SourceWidth / (float)variant.Art.SourceHeight;
                foreach (var tuft in variant.Tufts) DrawTuft(map, tuft, aspect);
            }
        }
        finally
        {
            Rlgl.SetTexture(0);
            EndShaderMode();
            if (!reflection) Rlgl.EnableBackfaceCulling();
        }

        void Add(Variant variant, float tileX, float tileZ, float height, uint seed, float range)
        {
            float x = tileX - mapX, z = tileZ - mapZ;
            float horizontalDistance = Vector2.Distance(new(x, z), new(focus.X, focus.Z));
            if (horizontalDistance >= range || roads.ClearsVegetationAt(tileX, tileZ)) return;
            if (map.WaterMask((int)tileZ * map.Width + (int)tileX) != 0 && map.WaterDepthAt(x, z) > 0) return;
            if (map.Heights.Length > 0 && TerrainGeometry.NormalAt(map, x, z).Y < .64f) return;
            float fade = Math.Clamp((range - horizontalDistance) / 7, 0, 1);
            height *= fade * fade * (3 - 2 * fade);
            byte shade = (byte)(224 + Unit(seed >> 19) * 31);
            variant.Tufts.Add(new(new(x, map.HeightAt(x, z) - .015f, z), Unit(seed >> 24) * MathF.Tau, height, shade));
        }
    }

    static int Density(string material) => material switch
    {
        "grass" or "terrain/grass.png" or "terrain/grass_calm.png" => 3,
        "terrain/grass_meadow.png" or "terrain/grass_flowers.png" => 4,
        "terrain/grass_forest.png" or "terrain/grass_dry.png" => 2,
        "terrain/grass_sparse.png" or "terrain/grass_withered.png" => 1,
        _ => 0
    };

    static uint Hash(int x, int z, int slot)
    {
        uint seed = unchecked((uint)x * 0x9E3779B9u ^ (uint)z * 0x85EBCA6Bu ^ (uint)slot * 0xC2B2AE35u);
        seed = unchecked((seed ^ (seed >> 16)) * 0x7FEB352Du);
        seed = unchecked((seed ^ (seed >> 15)) * 0x846CA68Bu);
        return seed ^ (seed >> 16);
    }

    static float Unit(uint seed) => (seed & 255) / 255f;

    static void DrawTuft(MapData map, Tuft tuft, float aspect)
    {
        var (sine, cosine) = MathF.SinCos(tuft.Angle);
        var side = new Vector3(cosine, 0, sine) * Math.Min(tuft.Height * aspect * .5f, .7f);
        var rise = new Vector3(-sine * .4f, 1, cosine * .4f) * tuft.Height;
        var left = tuft.Root - side;
        var right = tuft.Root + side;
        if (map.Heights.Length > 0)
        {
            left.Y = map.HeightAt(left.X, left.Z) - .015f;
            right.Y = map.HeightAt(right.X, right.Z) - .015f;
        }

        Rlgl.CheckRenderBatchLimit(8);
        Rlgl.Begin((int)DrawMode.Quads);
        Rlgl.Color4ub(tuft.Shade, tuft.Shade, tuft.Shade, 255);
        Rlgl.Normal3f(tuft.Root.X, tuft.Root.Z, tuft.Height);
        // The middle vertices let the shader bend the top more than the lower half.
        Put(left, 0, 1); Put(right, 1, 1);
        Put(right + rise * .5f, 1, .5f); Put(left + rise * .5f, 0, .5f);
        Put(left + rise * .5f, 0, .5f); Put(right + rise * .5f, 1, .5f);
        Put(right + rise, 1, 0); Put(left + rise, 0, 0);
        Rlgl.End();

        static void Put(Vector3 point, float u, float v)
        {
            Rlgl.TexCoord2f(u, v);
            Rlgl.Vertex3f(point.X, point.Y, point.Z);
        }
    }

    public void Dispose()
    {
        if (shader.Id != 0) UnloadShader(shader);
    }

    const string GrassVertexShader = """
        #version 330
        in vec3 vertexPosition;
        in vec2 vertexTexCoord;
        in vec4 vertexColor;
        in vec3 vertexNormal; // root XZ and tuft height
        uniform mat4 mvp;
        uniform vec4 grassPlayer; // player XYZ and bend radius
        uniform vec4 windParameters;
        out vec2 fragTexCoord;
        out vec4 fragColor;
        out vec3 fragPosition;
        out vec3 fragNormal;
        void main()
        {
            vec3 p = vertexPosition;
            vec2 root = vertexNormal.xy;
            float height = vertexNormal.z;
            float t = 1.0 - vertexTexCoord.y;
            float flex = t * t;
            if (grassPlayer.w > 0.0)
            {
                vec2 away = root - grassPlayer.xz;
                float distanceToPlayer = length(away);
                float level = abs(p.y - t * height - grassPlayer.y);
                float bend = (1.0 - smoothstep(grassPlayer.w * 0.20, grassPlayer.w, distanceToPlayer))
                    * (1.0 - smoothstep(0.45, 1.05, level));
                p.xz += away / max(distanceToPlayer, 0.16) * bend * (height * 1.45 + 0.12) * flex;
                p.y -= height * 0.78 * bend * flex;
            }
            float phase = dot(root, vec2(0.83, 0.61)) * 1.37 + windParameters.z * windParameters.y;
            p.xz += vec2(0.83, 0.61) * sin(phase) * windParameters.x * height * 0.4 * flex;
            fragTexCoord = vertexTexCoord;
            fragColor = vertexColor;
            fragPosition = p;
            fragNormal = vec3(0.0, 1.0, 0.0);
            gl_Position = mvp * vec4(p, 1.0);
        }
        """;
}
