using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

[JsonConverter(typeof(JsonStringEnumConverter<Joint>))]
enum Joint
{
    Torso, Neck, Head,
    NearArm, NearForearm, NearHand, FarArm, FarForearm, FarHand,
    NearThigh, NearShin, NearFoot, FarThigh, FarShin, FarFoot
}

// Rect and Pivot refer to the untrimmed sheet. Offset is measured from the parent's
// joint in assembled character units, independent of the scale of its artwork.
sealed record RigBone(Joint Name, Joint? Parent, int[] Rect, int[] Pivot, float[] Offset, float Scale)
{
    public Vector2 Attachment => new(Offset[0], Offset[1]);
    public Vector2 Corner(float u, float v) =>
        new((u * Rect[2] - Pivot[0]) * Scale, (v * Rect[3] - Pivot[1]) * Scale);
}

sealed record CharacterRig(int Width, int Height, RigBone[] Bones)
{
    public const int Count = (int)Joint.FarFoot + 1;
    public static ReadOnlySpan<Joint> Layers =>
    [
        Joint.FarArm, Joint.FarForearm, Joint.FarHand,
        Joint.FarThigh, Joint.FarShin, Joint.FarFoot,
        Joint.NearThigh, Joint.NearShin, Joint.NearFoot,
        Joint.Torso, Joint.Neck, Joint.NearArm, Joint.NearForearm, Joint.NearHand, Joint.Head
    ];

    public static CharacterRig Load(string path, int sheetWidth, int sheetHeight)
    {
        var rig = JsonSerializer.Deserialize<CharacterRig>(File.ReadAllText(path));
        if (rig is not { Width: > 0, Height: > 0, Bones.Length: Count })
            throw new InvalidDataException("Invalid rig size or bone count.");
        var ordered = new RigBone[Count];
        foreach (var bone in rig.Bones)
        {
            if (bone == null || !Enum.IsDefined(bone.Name) || ordered[(int)bone.Name] != null ||
                (bone.Name == Joint.Torso ? bone.Parent != null :
                    bone.Parent is not { } parent || !Enum.IsDefined(parent) || parent >= bone.Name) ||
                bone.Rect is not [>= 0, >= 0, > 0, > 0] ||
                bone.Rect[0] > sheetWidth - bone.Rect[2] || bone.Rect[1] > sheetHeight - bone.Rect[3] ||
                bone.Pivot is not [>= 0, >= 0] || bone.Pivot[0] >= bone.Rect[2] || bone.Pivot[1] >= bone.Rect[3] ||
                bone.Offset is not [_, _] || !bone.Offset.All(float.IsFinite) || !(bone.Scale > 0 && float.IsFinite(bone.Scale)))
                throw new InvalidDataException($"Invalid rig bone: {bone?.Name}.");
            ordered[(int)bone.Name] = bone;
        }
        return rig with { Bones = ordered };
    }

    // Work in sheet coordinates (+Y down). Compose local rotations before applying the
    // parent transform, so rotating a shoulder also carries the forearm and glove.
    public void Pose(CharacterMotion motion, Span<Matrix3x2> transforms)
    {
        Span<float> degrees = stackalloc float[Count];
        float lean = motion.Move * (4 + 8 * motion.Run);
        degrees[(int)Joint.Torso] = lean + motion.Breath * 1.3f;
        degrees[(int)Joint.Neck] = -lean * .2f + motion.Breath * .5f;
        degrees[(int)Joint.Head] = -lean * .45f + motion.Breath;
        Limb(degrees, motion, true);
        Limb(degrees, motion, false);

        for (int i = 0; i < Count; i++)
        {
            var bone = Bones[i];
            var local = Matrix3x2.CreateRotation(degrees[i] * (MathF.PI / 180));
            local.Translation = bone.Attachment;
            if (bone.Name == Joint.Head) local.M32 += motion.Breath * Height * .006f;
            transforms[i] = bone.Parent is { } parent ? local * transforms[(int)parent] : local;
        }
        // Keep the supporting foot planted. Only a run has a short flight phase.
        float ground = Math.Max(Sole(Joint.NearFoot, transforms), Sole(Joint.FarFoot, transforms));
        float flight = Math.Max(0, MathF.Abs(MathF.Cos(motion.Phase)) - .72f) / .28f;
        ground += flight * motion.Run * motion.Move * Height * .078f;
        for (int i = 0; i < Count; i++) transforms[i].M32 -= ground;
    }

    float Sole(Joint foot, ReadOnlySpan<Matrix3x2> transforms)
    {
        var bone = Bones[(int)foot];
        return Vector2.Transform(bone.Corner(.45f, .95f), transforms[(int)foot]).Y;
    }

    static void Limb(Span<float> angle, CharacterMotion motion, bool near)
    {
        float side = near ? 1 : -1;
        float swing = side * MathF.Cos(motion.Phase) * motion.Move;
        float lift = Math.Max(0, -side * MathF.Sin(motion.Phase)) * motion.Move;
        float run = motion.Run;
        float torso = angle[(int)Joint.Torso];
        int arm = (int)(near ? Joint.NearArm : Joint.FarArm);
        int thigh = (int)(near ? Joint.NearThigh : Joint.FarThigh);

        angle[arm] = 4 + side * (7 + 2 * motion.Breath) + swing * (27 + 17 * run);
        angle[arm + 1] = -14 - motion.Move * (12 + 30 * run) + 10 * swing;
        angle[arm + 2] = 5 * swing;
        // In three-quarter view the rear elbow folds behind the waist on the backswing.
        if (!near)
        {
            float back = Math.Clamp(swing * 1.6f, 0, 1);
            back *= back * (3 - 2 * back);
            angle[arm] += 66 * back;
            angle[arm + 1] -= 42 * back;
        }

        float knee = 5 + lift * (45 + 32 * run);
        float stride = -swing * (24 + 12 * run) - knee * .5f + side * 4 * (1 - motion.Move);
        angle[thigh] = stride - torso;
        angle[thigh + 1] = knee;
        angle[thigh + 2] = -stride - knee + lift * (12 + 10 * run);
    }
}
