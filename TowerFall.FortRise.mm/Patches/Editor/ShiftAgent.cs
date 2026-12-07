using System.Collections.Generic;
using Microsoft.Xna.Framework;
using MonoMod;

namespace TowerFall.Editor;

public class patch_ShiftAgent : ShiftAgent
{
    private TilesLayer otherTilesLayer;
    private int[,] oldOtherTileData;
    private List<(patch_Actor Actor, Vector2[] Nodes)> oldNodes;

    public patch_ShiftAgent(Point amount) : base(amount) {}

    [Postfix("System.Void .ctor(Microsoft.Xna.Framework.Point)")]
    private void ctor_Postfix()
    {
        if (Level is not patch_Level level)
        {
            return;
        }

        otherTilesLayer = level.EditingSolidTiles ? level.BGTilesLayer : level.SolidTilesLayer;
        oldOtherTileData = (int[,])otherTilesLayer.TileData.Clone();

        oldNodes = [];
        foreach (patch_Actor actor in level.ActorsLayer.Actors)
        {
            if (actor.Data.HasNode && actor.Nodes is { Count: > 0 })
            {
                oldNodes.Add((actor, actor.CopyNodes()));
            }
        }
    }

    [Postfix(nameof(Do))]
    private void Do_Postfix()
    {
        if (otherTilesLayer is not null)
        {
            for (int i = 0; i < 32; i += 1)
            {
                for (int j = 0; j < 24; j += 1)
                {
                    int x = (i - Amount.X + 32) % 32;
                    int y = (j - Amount.Y + 24) % 24;
                    otherTilesLayer.TileData[i, j] = oldOtherTileData[x, y];
                }
            }
            Editor.BGLayerUI.HandleGraphicsReset();
        }

        if (oldNodes is not null)
        {
            var offset = new Vector2(Amount.X * 10, Amount.Y * 10);
            foreach (var (actor, nodes) in oldNodes)
            {
                actor.SetNodesWithOffset(nodes, offset);
            }
        }
    }

    [Postfix(nameof(Undo))]
    private void Undo_Postfix()
    {
        if (otherTilesLayer is not null)
        {
            otherTilesLayer.TileData = (int[,])oldOtherTileData.Clone();
            Editor.BGLayerUI.HandleGraphicsReset();
        }

        if (oldNodes is not null)
        {
            foreach (var (actor, nodes) in oldNodes)
            {
                actor.SetNodesWithOffset(nodes, Vector2.Zero);
            }
        }
    }
}
