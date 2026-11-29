using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Monocle;
using TowerFall;

namespace FortRise;

/// <summary>
/// A modal with a scrollable list of entries in one panel and its options in a separate panel below.
/// </summary>
internal sealed class UIListModal : Entity
{
    private const int VisibleRows = 7;
    private const float RowHeight = 11f;
    private const float OptionHeight = 12f;
    private const float PanelWidth = 220f;
    private const float Padding = 6f;
    private const float PanelGap = 6f;

    private static readonly Color SelectionColor = Calc.HexToColor("F87858");
    private static readonly Color NormalColor = Calc.HexToColor("F8F8F8");
    private static readonly Color HeaderColor = Calc.HexToColor("F7BB59");

    private readonly string title;
    private readonly string header;
    private readonly List<string> entries = [];
    private readonly List<string> optionNames = [];
    private readonly List<Action> optionActions = [];
    private readonly Wiggler selectionWiggler;
    private readonly Counter confirmCounter;
    private int cursor;
    private int scroll;

    public Action OnBack;

    public UIListModal(string title, string header, IEnumerable<string> entries) : base(new Vector2(160f, 120f), 0)
    {
        this.title = title.ToUpperInvariant();
        this.header = header.ToUpperInvariant();
        Depth = -10000;

        foreach (var entry in entries)
        {
            this.entries.Add(Truncate(entry.ToUpperInvariant(), PanelWidth - Padding * 2 - 8f));
        }

        confirmCounter = new Counter();
        confirmCounter.Set(10);
        selectionWiggler = Wiggler.Create(20, 4f);
        Add(selectionWiggler);
    }

    public UIListModal AddOption(string name, Action action)
    {
        optionNames.Add(name.ToUpperInvariant());
        optionActions.Add(action);
        return this;
    }

    private int ItemCount => entries.Count + optionNames.Count;
    private int ListRows => Math.Min(entries.Count, VisibleRows);
    private float ListPanelHeight => Padding * 2 + RowHeight + ListRows * RowHeight;
    private float OptionsPanelHeight => Padding * 2 + optionNames.Count * OptionHeight;
    private float TotalHeight => ListPanelHeight + PanelGap + OptionsPanelHeight;

    public override void Added()
    {
        base.Added();
        cursor = entries.Count;
        Sounds.ui_pause.Play(160f);
    }

    public override void Removed()
    {
        base.Removed();
        Sounds.ui_unpause.Play(160f);
        MenuInput.Clear();
    }

    public override void Update()
    {
        base.Update();
        MenuInput.Update();

        if (MenuInput.Down && cursor < ItemCount - 1)
        {
            Move(1);
            return;
        }

        if (MenuInput.Up && cursor > 0)
        {
            Move(-1);
            return;
        }

        if (confirmCounter)
        {
            confirmCounter.Update();
            return;
        }

        if (MenuInput.Confirm && cursor >= entries.Count)
        {
            RemoveSelf();
            optionActions[cursor - entries.Count]();
            return;
        }

        if (MenuInput.Back)
        {
            RemoveSelf();
            OnBack?.Invoke();
        }
    }

    private void Move(int direction)
    {
        cursor += direction;
        Sounds.ui_move1.Play(160f, 1f);
        selectionWiggler.Start();

        if (cursor < entries.Count)
        {
            if (cursor < scroll)
            {
                scroll = cursor;
            }
            else if (cursor >= scroll + VisibleRows)
            {
                scroll = cursor - VisibleRows + 1;
            }
        }
    }

    public override void Render()
    {
        Draw.Rect(0, 0, 320, 240, Color.Black * 0.7f);

        float top = Y - TotalHeight / 2f;
        float left = X - PanelWidth / 2f;

        Draw.OutlineTextCentered(TFGame.Font, title, new Vector2(X, top - 10f), Color.White, 2f);

        MenuPanel.DrawPanel(left, top, PanelWidth, ListPanelHeight);
        float y = top + Padding + RowHeight / 2f;
        Draw.TextCentered(TFGame.Font, header, new Vector2(X, y), HeaderColor);
        y += RowHeight;

        for (int i = scroll; i < scroll + ListRows; i++)
        {
            DrawItem(entries[i], i, new Vector2(X, y));
            y += RowHeight;
        }

        if (entries.Count > VisibleRows)
        {
            DrawScrollbar(left + PanelWidth - Padding - 3f, top + Padding + RowHeight, ListRows * RowHeight);
        }

        float optionsTop = top + ListPanelHeight + PanelGap;
        MenuPanel.DrawPanel(left, optionsTop, PanelWidth, OptionsPanelHeight);
        y = optionsTop + Padding + OptionHeight / 2f;
        for (int i = 0; i < optionNames.Count; i++)
        {
            DrawItem(optionNames[i], entries.Count + i, new Vector2(X, y));
            y += OptionHeight;
        }
    }

    private void DrawItem(string text, int index, Vector2 position)
    {
        bool selected = index == cursor;
        if (selected)
        {
            position.X += selectionWiggler.Value * 3f;
            text = "> " + text;
        }
        Draw.TextCentered(TFGame.Font, text, position, selected ? SelectionColor : NormalColor);
    }

    private void DrawScrollbar(float x, float y, float height)
    {
        Draw.Rect(x, y, 2f, height, Color.Gray * 0.5f);
        float thumbHeight = Math.Max(4f, height * VisibleRows / entries.Count);
        float maxScroll = entries.Count - VisibleRows;
        float thumbY = y + (height - thumbHeight) * (scroll / maxScroll);
        Draw.Rect(x, thumbY, 2f, thumbHeight, Color.White);
    }

    private static string Truncate(string text, float maxWidth)
    {
        if (TFGame.Font.MeasureString(text).X <= maxWidth)
        {
            return text;
        }

        while (text.Length > 1 && TFGame.Font.MeasureString(text + "...").X > maxWidth)
        {
            text = text[..^1];
        }
        return text + "...";
    }
}
