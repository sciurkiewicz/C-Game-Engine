using System.Numerics;
using System.Runtime.CompilerServices;

enum CharacterView { FrontQuarter, Back, RearQuarter, Front }

readonly record struct CharacterMotion(float Phase, float Move, float Run, float Breath, bool Left,
    CharacterView View = CharacterView.FrontQuarter)
{
    public bool Back => View == CharacterView.Back;
    public bool Straight => View is CharacterView.Front or CharacterView.Back;
    // Keep a foot off the ground in the flight phase, showing the toe on approach and the heel going away.
    public float Lift(bool near) => Math.Max(0, (near ? -1 : 1) * MathF.Sin(Phase +
        (Straight ? (Back ? -.72f : .72f) * Run : 0))) * Move;
}

// Only the visual update advances these tracks. Water, masks and the main view all
// sample the same pose. Removed actors and old maps can be collected with their tracks.
sealed class CharacterAnimations
{
    sealed class Track(Vector3 start)
    {
        public Vector3 Previous = start;
        public readonly float BreathOffset = start.X * 1.7f + start.Z * 2.3f;
        public CharacterMotion Motion;
    }

    readonly ConditionalWeakTable<object, Track> tracks = new();
    public CharacterMotion For(object actor) => actor is PlayerStart or NpcData or MonsterData &&
        tracks.TryGetValue(actor, out var track) ? track.Motion : default;

    public void Update(PlaySession play, float dt, float time)
    {
        var right = play.Camera.Right;
        void Advance(object actor, Vector3 position, float walkSpeed)
        {
            if (!tracks.TryGetValue(actor, out var track))
                tracks.Add(actor, track = new(position));
            Vector3 delta = position - track.Previous;
            delta.Y = 0;
            track.Previous = position;
            float distance = delta.Length();
            if (dt <= 0 || distance > 2) distance = 0; // spawn or teleport
            float speed = distance > 0 ? distance / dt : 0;
            float lateral = Vector3.Dot(delta, right);
            var old = track.Motion;
            // The straight views cover 22.5 degrees either side of the camera axis.
            float away = -Vector3.Dot(delta, play.Camera.Backward);
            var view = distance == 0 ? old.View :
                away >= distance * .92388f ? CharacterView.Back :
                away >= distance * .38268f ? CharacterView.RearQuarter :
                away <= -distance * .92388f ? CharacterView.Front : CharacterView.FrontQuarter;
            float blend = 1 - MathF.Exp(-18 * dt);
            float move = Math.Clamp(speed / 1.5f, 0, 1);
            float run = Math.Clamp((speed / walkSpeed - 1) * 1.5f, 0, 1);
            float phase = (old.Phase + Math.Min(distance / (2 + .4f * run), dt * 3) * MathF.Tau) % MathF.Tau;
            track.Motion = new(phase, float.Lerp(old.Move, move, blend), float.Lerp(old.Run, run, blend),
                MathF.Sin(time * 2.4f + track.BreathOffset),
                distance > 0 && MathF.Abs(lateral) > distance * .1f ? lateral < 0 : old.Left, view);
        }

        Advance(play.Map.Player, play.Player, play.Character.WalkSpeed);
        foreach (var actor in play.Map.Npcs)
            if (actor.Asset.Length > 0) Advance(actor, actor.Position, 3.6f);
        foreach (var actor in play.Map.Monsters)
            if (actor.Asset.Length > 0) Advance(actor, actor.Position, 3.6f);
    }
}
