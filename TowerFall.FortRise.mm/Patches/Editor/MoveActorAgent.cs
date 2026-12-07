using Microsoft.Xna.Framework;
using MonoMod;

namespace TowerFall.Editor;

public class patch_MoveActorAgent : MoveActorAgent
{
    private Actor actor;
    private Vector2 oldPosition;
    private Vector2 newPosition;
    private Vector2[] oldNodes;

    public patch_MoveActorAgent(Actor actor, Vector2 moveTo) : base(actor, moveTo)
    {
    }

    [Postfix("System.Void .ctor(TowerFall.Editor.Actor,Microsoft.Xna.Framework.Vector2)")]
    private void ctor_Postfix()
    {
        oldNodes = ((patch_Actor)actor).CopyNodes();
    }

    [Postfix(nameof(UpdateChange))]
    private void UpdateChange_Postfix()
    {
        ((patch_Actor)actor).SetNodesWithOffset(oldNodes, newPosition - oldPosition);
    }

    [Postfix(nameof(Do))]
    private void Do_Postfix()
    {
        ((patch_Actor)actor).SetNodesWithOffset(oldNodes, newPosition - oldPosition);
    }

    [Postfix(nameof(Undo))]
    private void Undo_Postfix()
    {
        ((patch_Actor)actor).SetNodesWithOffset(oldNodes, Vector2.Zero);
    }
}
