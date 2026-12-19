using System.Numerics;
using Raylib_cs;

sealed partial class WorldRenderer
{
    readonly record struct CharacterVertex(Vector3 Position, float U, float V, byte Tint, uint Texture);

    void DrawCharacter(SpriteQuad quad, Vector3 feet, Texture2D sheet, CharacterRig rig,
        CharacterMotion motion, byte alpha, bool silhouette, CharacterLook? look)
    {
        if (motion.View == CharacterView.RearQuarter && !rig.HasRearQuarter)
            motion = motion with { View = CharacterView.Back };
        if (motion.Back && !rig.HasBack || motion.View == CharacterView.Front && !rig.HasFront)
            motion = motion with { View = CharacterView.FrontQuarter };
        Span<Matrix3x2> pose = stackalloc Matrix3x2[CharacterRig.Count];
        rig.Pose(motion, pose);
        Vector3 right = (quad.BottomRight - quad.BottomLeft) / rig.Width;
        Vector3 down = (quad.BottomLeft - quad.TopLeft) / rig.Height;
        bool mirror = motion.Left && !motion.Straight;
        if (mirror) right = -right;
        Span<CharacterVertex> vertices = stackalloc CharacterVertex[4 * (CharacterRig.Count + 1)];
        int index = 0;
        bool diagonal = motion.View == CharacterView.RearQuarter;
        var layers = motion.View switch
        {
            CharacterView.Front => CharacterRig.FrontLayers,
            CharacterView.Back => CharacterRig.BackLayers,
            CharacterView.RearQuarter => CharacterRig.RearQuarterLayers,
            _ => CharacterRig.Layers
        };
        bool helmet = look?.Helmet != null && rig.Helmet?.Sheets?.Contains(look.Helmet) == true;
        for (int i = 0; i < layers.Length + (helmet ? 1 : 0); i++)
        {
            bool overlay = i == layers.Length;
            var joint = overlay ? Joint.Head : layers[i];
            var bone = rig.Bones[(int)joint];
            var layer = overlay ? rig.Helmet! : bone;
            var choice = overlay ? look!.Helmet : joint == Joint.Head ? look?.Head : joint == Joint.Torso ? look?.Outfit : null;
            var texture = layer.Sheet(choice) is { } file ? assets.CharacterParts[file] : sheet;
            var frame = layer.Frame(motion);
            var transform = pose[(int)joint];
            bool fartherLimb = diagonal
                ? joint is >= Joint.NearArm and <= Joint.NearHand or >= Joint.NearThigh and <= Joint.NearFoot
                : joint is >= Joint.FarArm and <= Joint.FarHand or >= Joint.FarThigh and <= Joint.FarFoot;
            byte tint = silhouette ? (byte)0 : fartherLimb && !motion.Straight ? (byte)205 : (byte)255;
            CharacterVertex Corner(float u, float v)
            {
                if (mirror) u = 1 - u; // preserve triangle winding
                Vector2 p = Vector2.Transform(frame.Corner(u, v), transform);
                return new(feet + right * p.X + down * p.Y,
                    (frame.Rect[0] + u * frame.Rect[2]) / texture.Width,
                    (frame.Rect[1] + v * frame.Rect[3]) / texture.Height, tint, texture.Id);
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
        try { DrawLayers(vertices[..index]); }
        finally { Rlgl.EnableDepthMask(); }

        // Keep the alpha-tested silhouette in scene depth for water, other actors and focus.
        if (alpha < 255) return;
        Rlgl.ColorMask(false, false, false, false);
        try { DrawLayers(vertices[..index]); }
        finally { Rlgl.ColorMask(true, true, true, true); }

        void DrawLayers(ReadOnlySpan<CharacterVertex> layers)
        {
            uint texture = layers[0].Texture;
            Rlgl.SetTexture(texture);
            Rlgl.Begin((int)DrawMode.Quads);
            Rlgl.Normal3f(0, feet.X, feet.Z);
            foreach (ref readonly var vertex in layers)
            {
                if (vertex.Texture != texture)
                {
                    Rlgl.End();
                    texture = vertex.Texture;
                    Rlgl.SetTexture(texture);
                    Rlgl.Begin((int)DrawMode.Quads);
                }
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
