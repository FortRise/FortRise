using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Monocle;

namespace TowerFall.Editor;

public class OverlayAttributeScene : patch_OverlayScene
{
    private const int RowsPerColumn = 7;
    private const int ColumnsPerPage = 2;
    private const int ItemsPerPage = RowsPerColumn * ColumnsPerPage;

    private readonly patch_Actor actor;
    private readonly List<string> keys;
    private int page;

    private int PageCount => Math.Max(1, (keys.Count + ItemsPerPage - 1) / ItemsPerPage);

    public OverlayAttributeScene(EditorScene editor, patch_Actor actor) : base(editor, false)
    {
        this.actor = actor;
        keys = actor.Attributes.Keys.ToList();
        ModeName = "ENTITY DATA";

        Add(new OverlayActorPreview(new Vector2(120f, 250f), actor));
        Add(new OverlayTextButton(new Vector2(430f, 680f), "PREV", () => SetPage(page - 1), () => page > 0));
        Add(new OverlayTextButton(new Vector2(600f, 680f), "RESET", ResetToDefaults, HasChanges));
        Add(new OverlayTextButton(new Vector2(770f, 680f), "NEXT", () => SetPage(page + 1), () => page < PageCount - 1));

        BuildFields();
    }

    private void SetPage(int newPage)
    {
        page = Math.Clamp(newPage, 0, PageCount - 1);
        BuildFields();
    }

    private bool HasChanges()
    {
        var defaults = actor.Data.Attributes;
        if (defaults is null)
        {
            return false;
        }

        foreach (var (key, value) in defaults)
        {
            if (!actor.Attributes.TryGetValue(key, out var current) || current != value)
            {
                return true;
            }
        }
        return false;
    }

    private void ResetToDefaults()
    {
        foreach (var (key, value) in actor.Data.Attributes)
        {
            actor.Attributes[key] = value;
        }
        BuildFields();
    }

    private void BuildFields()
    {
        Remove(ModeUI);
        ModeUI.Clear();

        int start = page * ItemsPerPage;
        int count = Math.Min(ItemsPerPage, keys.Count - start);
        int columns = (count + RowsPerColumn - 1) / RowsPerColumn;

        for (int i = 0; i < count; i += 1)
        {
            string key = keys[start + i];
            float x = columns > 1 ? (i / RowsPerColumn == 0 ? 430f : 770f) : 600f;
            float y = 150f + (i % RowsPerColumn) * 75f;
            var position = new Vector2(x, y);

            string value = actor.Attributes[key];
            string defaultValue = null;
            actor.Data.Attributes?.TryGetValue(key, out defaultValue);

            if (actor.Data.AttributeSchemas is { } schemas && schemas.TryGetValue(key, out var items))
            {
                ModeUI.Add(new OverlayComboBoxButton(position, key, value, defaultValue, items, s => actor.Attributes[key] = s));
            }
            else
            {
                ModeUI.Add(new OverlayTextBox(position, key.ToUpperInvariant() + ":", value.ToUpperInvariant(), 100, s => actor.Attributes[key] = s));
            }
        }

        Add(ModeUI);
    }
}

public class OverlayActorPreview : Entity
{
    private const float PreviewSize = 150f;

    private readonly patch_Actor actor;
    private readonly float scale;

    public OverlayActorPreview(Vector2 position, patch_Actor actor) : base(position)
    {
        this.actor = actor;
        var subtexture = actor.Data.Subtexture;
        float largest = Math.Max(subtexture.Width, subtexture.Height);
        scale = largest > 0 ? Math.Clamp(MathF.Floor(PreviewSize / largest), 1f, 8f) : 1f;
    }

    public override void Render()
    {
        float half = PreviewSize / 2f + 10f;
        Draw.Rect(X - half, Y - half, half * 2f, half * 2f, Color.Black * 0.6f);
        Draw.HollowRect(X - half, Y - half, half * 2f, half * 2f, Color.White * 0.5f);
        Draw.TextureCentered(actor.Data.Subtexture, Position, Color.White, scale, 0f);

        Draw.TextCentered(TFGame.Font, actor.Data.Title, Position + new Vector2(0f, half + 20f), Color.White, 2f);
        Draw.TextCentered(
            TFGame.Font,
            $"X:{(int)actor.ExportPosition.X} Y:{(int)actor.ExportPosition.Y}",
            Position + new Vector2(0f, half + 45f),
            Color.Gray,
            1.5f);
    }
}

public class OverlayComboBoxButton : EditorUI
{
    private const int BoxWidth = 310;
    private const int BoxHeight = 40;

    private Wiggler rotateWiggler;
    private Wiggler scaleWiggler;
    private string[] items;
    private string[] displayItems;
    private int selectedItem;
    private string key;
    private string defaultValue;

    public Action<string> onItemSelect;

    public OverlayComboBoxButton(
        Vector2 position, string key, string value, string defaultValue, string[] items, Action<string> onItemSelect)
        : base(position, BoxWidth, BoxHeight, -BoxWidth / 2, -BoxHeight / 2)
    {
        this.onItemSelect = onItemSelect;
        this.key = key.ToUpperInvariant();
        this.items = items;
        this.defaultValue = defaultValue;
        var idx = Array.IndexOf(items, value);
        if (idx != -1)
        {
            selectedItem = idx;
        }

        displayItems = new string[items.Length];
        for (int i = 0; i < items.Length; i += 1)
        {
            displayItems[i] = items[i].ToUpperInvariant();
        }

        rotateWiggler = Wiggler.Create(20, 4f, null, null, false, false);
        Add(rotateWiggler);

        scaleWiggler = Wiggler.Create(20, 4f, null, null, false, false);
        Add(scaleWiggler);
    }

    public override void Render()
    {
        Color frame = Hovered ? EditorScene.SelectedColor : Color.White;
        Draw.HollowRect(X - BoxWidth / 2, Y - BoxHeight / 2, BoxWidth, BoxHeight, frame);
        Draw.TextCentered(TFGame.Font, key + ":", Position + new Vector2(0f, -30f), Color.White, 2f);

        Color arrow = Hovered ? EditorScene.SelectedColor : Color.Gray;
        Draw.TextCentered(TFGame.Font, "<", Position + new Vector2(-BoxWidth / 2 + 15, 0f), arrow, 2f);
        Draw.TextCentered(TFGame.Font, ">", Position + new Vector2(BoxWidth / 2 - 15, 0f), arrow, 2f);

        bool modified = defaultValue is not null && items[selectedItem] != defaultValue;
        Draw.TextCentered(
            TFGame.Font,
            displayItems[selectedItem],
            Position,
            modified ? Color.Yellow : Color.White,
            Vector2.One * (3f - 0.2f * scaleWiggler.Value),
            0.06981317f * rotateWiggler.Value
        );
    }

    public override void OnMouseEnter()
    {
        base.OnMouseEnter();
        Sounds.ed_buttonMouse.Play(160f, 1f);
        rotateWiggler.Start();
    }

    public override void OnMouseClick(Vector2 localPosition)
    {
        base.OnMouseClick(localPosition);
        Cycle(localPosition.X < -BoxWidth / 4 ? -1 : 1);
    }

    public override void OnMouseRightClick(Vector2 localPosition)
    {
        base.OnMouseRightClick(localPosition);
        Cycle(-1);
    }

    private void Cycle(int direction)
    {
        selectedItem = (selectedItem + direction + items.Length) % items.Length;
        onItemSelect(items[selectedItem]);

        Sounds.ed_buttonClick.Play(160f, 1f);
        scaleWiggler.Start();
    }
}
