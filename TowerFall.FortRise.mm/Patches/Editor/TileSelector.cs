using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Monocle;
using MonoMod;

namespace TowerFall.Editor;

public class patch_TileSelector : TileSelector
{
    private const int MaxHeight = 120;
    private const int MaxWidth = 620;
    private const int ChunkGap = 10;

    private Subtexture bgTileset;
    private int tilesPerRow;
    private int totalTiles;
    private bool selecting;
    private Point selectionStart;
    private Point lastSelectionEnd;

    private int scale;
    private int rows;
    private int rowsPerChunk;
    private int chunkCount;

    public patch_TileSelector(Vector2 position) : base(position) {}

    private int ChunkWidth => bgTileset.Width * scale;
    private int TotalWidth => chunkCount * ChunkWidth + (chunkCount - 1) * ChunkGap;
    private int TotalHeight => Math.Min(rows, rowsPerChunk) * 10 * scale;
    private Vector2 TopLeft => Position - new Vector2(TotalWidth / 2, TotalHeight / 2);

    [MonoModReplace]
    public void RefreshTileset()
    {
        bgTileset = ((patch_EditorScene)Editor).GetDetailTileset().Texture;
        tilesPerRow = bgTileset.Width / 10;
        rows = bgTileset.Height / 10;
        totalTiles = tilesPerRow * rows;

        for (scale = 3; scale >= 1; scale -= 1)
        {
            rowsPerChunk = Math.Max(1, MaxHeight / (10 * scale));
            chunkCount = (rows + rowsPerChunk - 1) / rowsPerChunk;
            if (TotalWidth <= MaxWidth)
            {
                break;
            }
        }
        scale = Math.Max(scale, 1);

        Hitbox hitbox = Collider as Hitbox;
        hitbox.Width = TotalWidth;
        hitbox.Height = TotalHeight;
        hitbox.Position.X = -TotalWidth / 2;
        hitbox.Position.Y = -TotalHeight / 2;
    }

    [MonoModReplace]
    public override void Render()
    {
        Vector2 topLeft = TopLeft;
        for (int c = 0; c < chunkCount; c += 1)
        {
            int firstRow = c * rowsPerChunk;
            int rowCount = Math.Min(rowsPerChunk, rows - firstRow);
            var clip = bgTileset.GetAbsoluteClipRect(new Rectangle(0, firstRow * 10, bgTileset.Width, rowCount * 10));
            Draw.SpriteBatch.Draw(
                bgTileset.Texture2D, ChunkOrigin(c, topLeft), clip, Color.White,
                0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        var brush = Editor.TilesBrush;
        if (!brush.HasTiles || !brush.Contiguous || brush.Empty)
        {
            return;
        }

        Point start = brush.GetTopLeft(tilesPerRow);
        int cell = 10 * scale;
        for (int c = 0; c < chunkCount; c += 1)
        {
            int top = Math.Max(start.Y, c * rowsPerChunk);
            int bottom = Math.Min(start.Y + brush.Height, (c + 1) * rowsPerChunk);
            if (top >= bottom)
            {
                continue;
            }

            Vector2 at = ChunkOrigin(c, topLeft) + new Vector2(start.X * cell, (top - c * rowsPerChunk) * cell);
            DrawRect(at.X, at.Y, brush.Width * cell, (bottom - top) * cell);
        }
    }

    [MonoModReplace]
    public override void OnMouseClick(Vector2 localPosition)
    {
        Point tileAt = LocalToTile(localPosition);
        selecting = true;
        lastSelectionEnd = selectionStart = tileAt;
        Editor.TilesBrush = new TilesBrush(tileAt, tilesPerRow);
        Sounds.ed_buttonClick.Play(160f, 1f);
    }

    [MonoModReplace]
    public override void OnMouseOver(Vector2 localPosition)
    {
        if (!selecting)
        {
            return;
        }

        Point point = LocalToTile(localPosition);
        if (point != lastSelectionEnd)
        {
            EditorBase.SFXTick();
            lastSelectionEnd = point;
            Editor.TilesBrush = new TilesBrush(selectionStart, point, tilesPerRow);
        }
    }

    private Vector2 ChunkOrigin(int chunk, Vector2 topLeft)
    {
        return topLeft + new Vector2(chunk * (ChunkWidth + ChunkGap), 0f);
    }

    private Point LocalToTile(Vector2 localPosition)
    {
        Vector2 pos = localPosition + new Vector2(TotalWidth / 2, TotalHeight / 2);
        int cell = 10 * scale;
        int chunk = Math.Clamp((int)(pos.X / (ChunkWidth + ChunkGap)), 0, chunkCount - 1);
        int x = (int)(pos.X - chunk * (ChunkWidth + ChunkGap)) / cell;
        int y = chunk * rowsPerChunk + (int)pos.Y / cell;
        return new Point(Math.Clamp(x, 0, tilesPerRow - 1), Math.Clamp(y, 0, rows - 1));
    }
}
