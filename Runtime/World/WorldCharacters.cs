using System.Numerics;
using Raylib_cs;

sealed partial class WorldRenderer
{
    readonly record struct CharacterVertex(Vector3 Position, float U, float V, byte Tint);

    static void DrawCharacter(SpriteQuad quad, Vector3 feet, Texture2D sheet, CharacterRig rig,
        CharacterMotion motion, byte alpha, bool silhouette)
    {
        Span<Matrix3x2> pose = stackalloc Matrix3x2[CharacterRig.Count];
        rig.Pose(motion, pose);
        Vector3 right = (quad.BottomRight - quad.BottomLeft) / rig.Width;
        Vector3 down = (quad.BottomLeft - quad.TopLeft) / rig.Height;
        if (motion.Left) right = -right;
        Span<CharacterVertex> vertices = stackalloc CharacterVertex[4 * CharacterRig.Count];
        int index = 0;
        foreach (var joint in CharacterRig.Layers)
        {
            var bone = rig.Bones[(int)joint];
            var transform = pose[(int)joint];
            bool far = joint is Joint.FarArm or Joint.FarForearm or Joint.FarHand or Joint.FarThigh or Joint.FarShin or Joint.FarFoot;
            byte tint = silhouette ? (byte)0 : far ? (byte)205 : (byte)255;
            CharacterVertex Corner(float u, float v)
            {
                if (motion.Left) u = 1 - u; // preserve triangle winding
                Vector2 p = Vector2.Transform(bone.Corner(u, v), transform);
                return new(feet + right * p.X + down * p.Y,
                    (bone.Rect[0] + u * bone.Rect[2]) / sheet.Width,
                    (bone.Rect[1] + v * bone.Rect[3]) / sheet.Height, tint);
            }
            vertices[index++] = Corner(0, 1);
            vertices[index++] = Corner(1, 1);
            vertices[index++] = Corner(1, 0);
            vertices[index++] = Corner(0, 0);
        }

        // Test every layer against the scene, never against earlier parts of this pose.
        // Tiny offsets between bones are smaller than a depth-buffer step at gameplay zoom.
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableDepthMask();
        try { DrawLayers(vertices); }
        finally { Rlgl.EnableDepthMask(); }

        // Keep the alpha-tested silhouette in scene depth for water, other actors and focus.
        if (alpha < 255) return;
        Rlgl.ColorMask(false, false, false, false);
        try { DrawLayers(vertices); }
        finally { Rlgl.ColorMask(true, true, true, true); }

        void DrawLayers(ReadOnlySpan<CharacterVertex> layers)
        {
            Rlgl.SetTexture(sheet.Id);
            Rlgl.Begin((int)DrawMode.Quads);
            Rlgl.Normal3f(0, feet.X, feet.Z);
            foreach (ref readonly var vertex in layers)
            {
                byte tint = vertex.Tint;
                Rlgl.Color4ub(tint, tint, tint, alpha);
                Vertex(vertex.Position, vertex.U, vertex.V);
            }
            Rlgl.End();
            Rlgl.SetTexture(0);
            Rlgl.DrawRenderBatchActive();
        }
    }
}
