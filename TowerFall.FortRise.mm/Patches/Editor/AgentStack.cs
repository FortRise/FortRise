using System.Collections.Generic;
using System.Runtime.CompilerServices;
using MonoMod;

namespace TowerFall.Editor;

public class patch_AgentStack : AgentStack
{
    private static readonly ConditionalWeakTable<Agent, TilesLayer> agentTilesLayers = new();

    private List<Agent> undo;
    private Stack<Agent> redo;
    private patch_Level swappedLevel;
    private TilesLayer swappedFrom;

    public patch_AgentStack(Level level) : base(level) {}

    [Postfix(nameof(Do))]
    private void Do_Postfix(Agent agent)
    {
        if (agent.Level is patch_Level level)
        {
            agentTilesLayers.AddOrUpdate(agent, level.TilesLayer);
        }
    }

    [Prefix(nameof(Undo))]
    private void Undo_Prefix()
    {
        if (undo.Count > 0)
        {
            UseAgentTilesLayer(undo[^1]);
        }
    }

    [Postfix(nameof(Undo))]
    private void Undo_Postfix()
    {
        RestoreTilesLayer();
    }

    [Prefix(nameof(Redo))]
    private void Redo_Prefix()
    {
        if (redo.Count > 0)
        {
            UseAgentTilesLayer(redo.Peek());
        }
    }

    [Postfix(nameof(Redo))]
    private void Redo_Postfix()
    {
        RestoreTilesLayer();
    }

    private void UseAgentTilesLayer(Agent agent)
    {
        if (agent.Level is patch_Level level &&
            agentTilesLayers.TryGetValue(agent, out var layer) &&
            level.TilesLayer != layer)
        {
            swappedLevel = level;
            swappedFrom = level.TilesLayer;
            level.SetActiveTilesLayer(layer);
        }
    }

    private void RestoreTilesLayer()
    {
        if (swappedLevel is null)
        {
            return;
        }

        swappedLevel.SetActiveTilesLayer(swappedFrom);
        swappedLevel = null;
        swappedFrom = null;
    }
}
