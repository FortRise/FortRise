using Microsoft.Xna.Framework;
using Monocle;
using MonoMod;

namespace TowerFall.Editor;

public class patch_TilesLayerUI : TilesLayerUI
{
    private TilesetData bgTileset;

    [Postfix(nameof(Added))]
    private void Added_Postfix()
    {
        bgTileset = ((patch_EditorScene)Editor).GetDetailTileset();
    }

    [Postfix(nameof(RefreshTileset))]
    private void RefreshTileset_Postfix()
    {
        bgTileset = ((patch_EditorScene)Editor).GetDetailTileset();
    }

    [Postfix(nameof(Render))]
    private void Render_Postfix()
    {
        if (!Collidable || Level is null || bgTileset is null)
        {
            return;
        }

        var texture = bgTileset.Texture;
        int tileCount = (texture.Width / 10) * (texture.Height / 10);
        var data = Level.TilesLayer.TileData;
        for (int i = 0; i < 32; i += 1)
        {
            for (int j = 0; j < 24; j += 1)
            {
                if (data[i, j] >= tileCount)
                {
                    Draw.Rect(i * 10, j * 10, 10f, 10f, EditorScene.DeleteColor * 0.6f);
                }
            }
        }
    }
}
