using Microsoft.Xna.Framework;
using MonoMod;

namespace TowerFall.Editor;

public class patch_ResizeActorAgent : ResizeActorAgent
{
    private Actor actor;
    private Vector2 oldPosition;
    private Vector2[] oldNodes;

    public patch_ResizeActorAgent(Actor actor, int width = -1, int height = -1) : base(actor, width, height)
    {
    }

    [Postfix("System.Void .ctor(TowerFall.Editor.Actor,System.Int32,System.Int32)")]
    private void ctor_Postfix()
    {
        oldNodes = ((patch_Actor)actor).CopyNodes();
    }

    [Postfix(nameof(UpdateChange))]
    private void UpdateChange_Postfix()
    {
        ((patch_Actor)actor).SetNodesWithOffset(oldNodes, actor.Position - oldPosition);
    }

    [Postfix(nameof(Do))]
    private void Do_Postfix()
    {
        ((patch_Actor)actor).SetNodesWithOffset(oldNodes, actor.Position - oldPosition);
    }

    [Postfix(nameof(Undo))]
    private void Undo_Postfix()
    {
        ((patch_Actor)actor).SetNodesWithOffset(oldNodes, Vector2.Zero);
    }
}
