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

// A map stores filenames, so changing the order in the palette preserves existing looks.
sealed record CharacterLook(string? Head = null, string? Outfit = null, string? Helmet = null);

interface ICharacter
{
    CharacterLook? Look { get; set; }
}

record RigFrame(int[] Rect, int[] Pivot, float Scale)
{
    public Vector2 Corner(float u, float v) =>
        new((u * Rect[2] - Pivot[0]) * Scale, (v * Rect[3] - Pivot[1]) * Scale);

    public bool Fits(int width, int height) =>
        Rect is [>= 0, >= 0, > 0, > 0] && Rect[0] <= width - Rect[2] && Rect[1] <= height - Rect[3] &&
        Pivot is [>= 0, >= 0] && Pivot[0] < Rect[2] && Pivot[1] < Rect[3] && Scale > 0 && float.IsFinite(Scale);
}

// All alternative sheets for a layer share the same frame layout. Without Sheets
// the layer reads the main PNG, as in single-sheet rigs.
record RigLayer(int[] Rect, int[] Pivot, float Scale, string[]? Sheets = null, RigFrame? RearQuarter = null)
    : RigFrame(Rect, Pivot, Scale)
{
    public string? Sheet(string? choice) =>
        Sheets == null ? null : choice != null && Sheets.Contains(choice) ? choice : Sheets[0];

    public RigFrame Frame(CharacterMotion motion) =>
        motion.View == CharacterView.RearQuarter ? RearQuarter ?? this : this;
}

sealed record RigBone(Joint Name, Joint? Parent, int[] Rect, int[] Pivot, float[] Offset, float Scale,
    string[]? Sheets = null, RigFrame? RearQuarter = null)
    : RigLayer(Rect, Pivot, Scale, Sheets, RearQuarter)
{
    public Vector2 Attachment => new(Offset[0], Offset[1]);
}

sealed record CharacterRig(int Width, int Height, RigBone[] Bones, RigLayer? Helmet = null)
{
    public const int Count = (int)Joint.FarFoot + 1;
    public static ReadOnlySpan<Joint> Layers =>
    [
        Joint.FarArm, Joint.FarForearm, Joint.FarHand,
        Joint.FarThigh, Joint.FarShin, Joint.FarFoot,
        Joint.NearThigh, Joint.NearShin, Joint.NearFoot,
        Joint.Torso, Joint.Neck, Joint.NearArm, Joint.NearForearm, Joint.NearHand, Joint.Head
    ];

    // The right shoulder is now nearest the viewer, so the two sides trade depth.
    public static ReadOnlySpan<Joint> RearQuarterLayers =>
    [
        Joint.NearArm, Joint.NearForearm, Joint.NearHand,
        Joint.NearThigh, Joint.NearShin, Joint.NearFoot,
        Joint.FarThigh, Joint.FarShin, Joint.FarFoot,
        Joint.Neck, Joint.Torso, Joint.FarArm, Joint.FarForearm, Joint.FarHand, Joint.Head
    ];

    public bool HasRearQuarter => Bones[(int)Joint.Head].RearQuarter != null;
    public string[]? Heads => Bones[(int)Joint.Head].Sheets;
    public string[]? Outfits => Bones[(int)Joint.Torso].Sheets;

    public static CharacterRig Load(string path, int sheetWidth, int sheetHeight,
        Func<string, (int Width, int Height)> partSize)
    {
        var rig = JsonSerializer.Deserialize<CharacterRig>(File.ReadAllText(path));
        if (rig is not { Width: > 0, Height: > 0, Bones.Length: Count })
            throw new InvalidDataException("Invalid rig size or bone count.");
        void ValidateLayer(RigLayer layer, string name)
        {
            void CheckSize(int width, int height)
            {
                if (!layer.Fits(width, height) || layer.RearQuarter?.Fits(width, height) == false)
                    throw new InvalidDataException($"Invalid frame for {name}.");
            }
            if (layer.Sheets == null) { CheckSize(sheetWidth, sheetHeight); return; }
            if (layer.Sheets.Length == 0 || layer.Sheets.Distinct().Count() != layer.Sheets.Length)
                throw new InvalidDataException($"Invalid sheets for {name}.");
            foreach (var file in layer.Sheets)
            {
                if (!ProjectPaths.ValidAssetId(file) || !file.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"Invalid sheet for {name}.");
                var size = partSize(file);
                CheckSize(size.Width, size.Height);
            }
        }
        if (rig.Helmet != null)
        {
            if (rig.Helmet.Sheets == null) throw new InvalidDataException("Missing helmet sheets.");
            ValidateLayer(rig.Helmet, "Helmet");
        }
        var ordered = new RigBone[Count];
        foreach (var bone in rig.Bones)
        {
            if (bone == null || !Enum.IsDefined(bone.Name) || ordered[(int)bone.Name] != null ||
                (bone.Name == Joint.Torso ? bone.Parent != null :
                    bone.Parent is not { } parent || !Enum.IsDefined(parent) || parent >= bone.Name) ||
                bone.Offset is not [_, _] || !bone.Offset.All(float.IsFinite))
                throw new InvalidDataException($"Invalid rig bone: {bone?.Name}.");
            ValidateLayer(bone, bone.Name.ToString());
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
        if (motion.View == CharacterView.RearQuarter) lean *= .78f;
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
        float ground = Math.Max(Sole(Joint.NearFoot, motion, transforms), Sole(Joint.FarFoot, motion, transforms));
        float flight = Math.Max(0, MathF.Abs(MathF.Cos(motion.Phase)) - .72f) / .28f;
        ground += flight * motion.Run * motion.Move * Height * .078f;
        for (int i = 0; i < Count; i++) transforms[i].M32 -= ground;
    }

    float Sole(Joint foot, CharacterMotion motion, ReadOnlySpan<Matrix3x2> transforms)
    {
        var bone = Bones[(int)foot];
        return Vector2.Transform(bone.Frame(motion).Corner(.45f, .95f), transforms[(int)foot]).Y;
    }

    static void Limb(Span<float> angle, CharacterMotion motion, bool near)
    {
        float side = near ? 1 : -1;
        float swing = side * MathF.Cos(motion.Phase) * motion.Move;
        float lift = motion.Lift(near);
        float run = motion.Run;
        float torso = angle[(int)Joint.Torso];
        int arm = (int)(near ? Joint.NearArm : Joint.FarArm);
        int thigh = (int)(near ? Joint.NearThigh : Joint.FarThigh);

        bool diagonal = motion.View == CharacterView.RearQuarter;
        if (diagonal) swing *= .78f;
        angle[arm] = 4 + side * (7 + 2 * motion.Breath) + swing * (27 + 17 * run);
        angle[arm + 1] = -14 - motion.Move * (12 + 30 * run) + 10 * swing;
        angle[arm + 2] = 5 * swing;
        // Only the front three-quarter view needs the far elbow folded behind the waist.
        if (!near && !diagonal)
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
