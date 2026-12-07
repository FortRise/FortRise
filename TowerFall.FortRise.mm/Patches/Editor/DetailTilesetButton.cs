using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Monocle;

namespace TowerFall.Editor;

public class DetailTilesetButton : EditorUI
{
    private const int Width = 300;
    private const int Height = 20;

    private Wiggler scaleWiggler;

    public DetailTilesetButton(Vector2 position) : base(position, Width, Height, -Width / 2, -Height / 2)
    {
        scaleWiggler = Wiggler.Create(20, 4f);
        Add(scaleWiggler);
    }

    private patch_EditorScene EditorScene => (patch_EditorScene)Editor;

    public override void Update()
    {
        base.Update();
        Visible = Collidable = Editor.TileSelector.Visible;
    }

    public override void Render()
    {
        bool solid = EditorScene.EditingSolidTiles;
        Color color = Hovered ? TowerFall.Editor.EditorScene.SelectedColor : Color.White;
        string text = solid ? "< SOLID TILES >" : "< BG TILES >";
        Draw.TextCentered(TFGame.Font, text, Position, color, Vector2.One * (2f + 0.3f * scaleWiggler.Value), 0f);
        Draw.TextCentered(TFGame.Font, "TAB", Position + new Vector2(Width / 2 - 10, 0f), Color.Gray, 1f);
    }

    public override void OnMouseEnter()
    {
        base.OnMouseEnter();
        Sounds.ed_buttonMouse.Play(160f, 1f);
    }

    public override void OnMouseClick(Vector2 localPosition)
    {
        base.OnMouseClick(localPosition);
        Toggle();
    }

    public override void OnHotkey(Keys key, bool repeating)
    {
        if (Collidable)
        {
            Toggle();
        }
    }

    private void Toggle()
    {
        EditorScene.SetEditingSolidTiles(!EditorScene.EditingSolidTiles);
        Sounds.ed_buttonClick.Play(160f, 1f);
        scaleWiggler.Start();
    }
}
