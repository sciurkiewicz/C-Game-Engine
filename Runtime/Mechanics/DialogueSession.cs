// Pure dialogue state shared by the runtime and editor playtest.
sealed class DialogueSession
{
    DialogueTree? tree;
    public NpcData? Speaker { get; private set; }
    public DialogueNode? Current { get; private set; }
    public bool Active => Speaker != null;
    public IReadOnlyList<DialogueNode> Choices => tree == null || Current == null ? [] :
        Current.Next.Select(tree.Node).Where(n => n.Kind == DialogueKind.Player).ToArray();
    public DialogueNode? Continuation => tree == null || Current == null ? null :
        Current.Next.Select(tree.Node).FirstOrDefault(n => n.Kind == DialogueKind.Npc);
    public void Begin(NpcData npc, DialogueTree? conversation = null)
    {
        conversation ??= npc.Dialogue;
        conversation.Validate();
        Speaker = npc;
        tree = conversation;
        Current = tree.Node(tree.Node(tree.StartId).Next.Single());
    }
    public void Choose(int index)
    {
        var choices = Choices;
        if (index < 0 || index >= choices.Count) return;
        var reply = choices[index];
        if (reply.Next.Count == 0) Close();
        else Current = tree!.Node(reply.Next.Single());
    }
    public void Advance()
    {
        if (!Active) return;
        if (Continuation is { } next) Current = next;
        else if (Choices.Count == 0) Close();
    }
    public void Close() { Speaker = null; Current = null; tree = null; }
}
