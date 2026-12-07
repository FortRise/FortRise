using Microsoft.Xna.Framework;

namespace TowerFall.Editor;

public class NodeExtendedRemoveActorAgent : Agent
{
    private patch_Actor actor;
    private Vector2 node;
    private int nodeIndex;

    public NodeExtendedRemoveActorAgent(patch_Actor actor) 
    {
        this.actor = actor;
    }

    public override void Do()
    {
        nodeIndex = actor.Nodes.Count - 1;
        node = actor.Nodes[nodeIndex];
        actor.Nodes.RemoveAt(nodeIndex);
    }

    public override void Undo()
    {
        actor.Nodes.Insert(nodeIndex, node);
    }
}
