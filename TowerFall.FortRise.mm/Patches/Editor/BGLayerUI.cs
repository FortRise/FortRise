using MonoMod;

namespace TowerFall.Editor;

public class patch_BGLayerUI : BGLayerUI
{
    private TilesLayer swappedTilesLayer;

    [Prefix(nameof(HandleGraphicsReset))]
    private void HandleGraphicsReset_Prefix()
    {
        UseBGTiles();
    }

    [Postfix(nameof(HandleGraphicsReset))]
    private void HandleGraphicsReset_Postfix()
    {
        RestoreTiles();
        Editor?.SolidsLayerUI?.HandleGraphicsReset();
    }

    [Prefix(nameof(Render))]
    private void Render_Prefix()
    {
        UseBGTiles();
    }

    [Postfix(nameof(Render))]
    private void Render_Postfix()
    {
        RestoreTiles();
    }

    private void UseBGTiles()
    {
        if (Level is patch_Level level)
        {
            swappedTilesLayer = level.TilesLayer;
            level.SetActiveTilesLayer(level.BGTilesLayer);
        }
    }

    private void RestoreTiles()
    {
        if (Level is patch_Level level && swappedTilesLayer is not null)
        {
            level.SetActiveTilesLayer(swappedTilesLayer);
            swappedTilesLayer = null;
        }
    }
}
