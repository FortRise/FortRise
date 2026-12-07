using Microsoft.Xna.Framework.Graphics;
using Monocle;
using MonoMod;

namespace TowerFall.Editor;

public class patch_SolidsLayerUI : SolidsLayerUI
{
    private Tilemap tilemap;
    private bool[,] bitCache;
    private TilesetData tileset;

    public TilesetData Tileset => tileset;

    [MonoModReplace]
    public override void HandleGraphicsReset()
    {
        if (tileset is null || Level is null)
        {
            return;
        }

        bitCache = (bool[,])Level.SolidsLayer.BitData.Clone();
        Calc.PushRandom(Level.LoadSeed);
        tilemap.SetTileset(tileset.Texture, 10, 10);
        tilemap.BeginTiling(BlendState.Opaque);
        Tiler.Tile(bitCache, tileset.AutotileData, tilemap, 10, 10, Tiler.EdgeBehavior.Wrap);

        if (Level is patch_Level { SolidTilesLayer: { } solidTiles })
        {
            for (int i = 0; i < 32; i += 1)
            {
                for (int j = 0; j < 24; j += 1)
                {
                    int tile = solidTiles.TileData[i, j];
                    if (tile != -1)
                    {
                        tilemap.DrawTile(tile, i * 10, j * 10);
                    }
                }
            }
        }

        tilemap.EndTiling();
        Calc.PopRandom();
    }

    [Postfix(nameof(RefreshTileset))]
    private void RefreshTileset_Postfix()
    {
        if (Editor is not patch_EditorScene { EditingSolidTiles: true } editor || editor.TileSelector?.Scene is null)
        {
            return;
        }

        editor.TilesLayerUI.RefreshTileset();
        editor.TileSelector.RefreshTileset();
        editor.TilesBrush = default;
    }
}
