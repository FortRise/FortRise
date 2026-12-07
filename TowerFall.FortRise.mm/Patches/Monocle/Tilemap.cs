using Microsoft.Xna.Framework;
using MonoMod;

namespace Monocle;

public class patch_Tilemap : Tilemap
{
    private Rectangle[] tileRects;

    public patch_Tilemap(int width, int height) : base(width, height) {}

    [Prefix(nameof(DrawTile))]
    private bool DrawTile_Prefix(int tileID)
    {
        return tileRects is not null && tileID >= 0 && tileID < tileRects.Length;
    }
}
