using System;
using Microsoft.Xna.Framework;
using Monocle;
using MonoMod;
using TowerFall;

namespace FortRise;

internal class UIModPanel : MenuItem
{
    private Vector2 tweenFrom;
    private Vector2 tweenTo;
    private ModItem modItem;

    public Action<ModItem> OnConfirmed;
    public bool HasUpdate;

    public UIModPanel(ModItem modItem, Vector2 position, Vector2 tweenFrom) : base(position)
    {
        this.modItem = modItem;

        this.tweenFrom = tweenFrom;
        tweenTo = Position;
        HasUpdate = RiseCore.UpdateChecks.HasUpdates.Contains(modItem.Metadata);
    }

    [MonoModLinkTo("Monocle.Entity", "Update")]
    public void base_Update() {}
    [MonoModIgnore]

    private const float PanelWidth = 276f;

    private bool CanToggle =>!modItem.Metadata.Name.StartsWith("FortRise");

    public override void Update()
    {
        bool wasSelected = Selected;
        base.Update();

        if (!wasSelected || !CanToggle || MainMenu is null || !MainMenu.CanAct)
        {
            return;
        }

        if (MenuInput.Alt || MenuInput.Left || MenuInput.Right)
        {
            ToggleActive();
        }
    }

    private void ToggleActive()
    {
        var manager = RiseCore.ModuleManager;
        var metadata = modItem.Metadata;

        if (manager.IsModLoaded(metadata))
        {
            manager.UnloadMod(metadata);
        }
        else
        {
            manager.EnableMod(metadata);
        }

        if (manager.IsModLoaded(metadata))
        {
            Sounds.ui_subclickOn.Play(160f, 1f);
        }
        else
        {
            Sounds.ui_subclickOff.Play(160f, 1f);
        }
    }

    public override void TweenIn()
    {
        Position = tweenFrom;
        Tween tween = Tween.Create(Tween.TweenMode.Oneshot, Ease.CubeOut, 20, true);
        tween.OnUpdate = t =>
        {
            Position = Vector2.Lerp(tweenFrom, tweenTo, t.Eased);
        };
        Add(tween);
    }

    public override void TweenOut()
    {
        Vector2 start = Position;
        Tween tween = Tween.Create(Tween.TweenMode.Oneshot, Ease.CubeIn, 12, true);
        tween.OnUpdate = t =>
        {
            Position = Vector2.Lerp(start, tweenFrom, t.Eased);
        };
        Add(tween);
    }

    protected override void OnConfirm()
    {
        OnConfirmed?.Invoke(modItem);
    }

    protected override void OnDeselect() {}

    protected override void OnSelect()
    {
        if (MainMenu is not null)
        {
            MainMenu.TweenUICameraToY(Math.Max(0f, Y - 120f), 10);
        }
    }

    public override void Render()
    {
        if (Selected)
        {
            Draw.HollowRect(Position.X - 4, Position.Y - 4, PanelWidth, 24, Color.Yellow);
        }


        Draw.OutlineTextureJustify(modItem.Icon, new Vector2(Position.X, Position.Y), Vector2.Zero);
        if (HasUpdate)
        {
            TextUtils.DrawOutlinedIconText(TFGame.Font, modItem.Name + " <t=variants/newVariantsTagSmall>", Position + Vector2.UnitX * 20, Color.White, Vector2.Zero);
        }
        else
        {
            TextUtils.DrawOutlinedIconText(TFGame.Font, modItem.Name, Position + Vector2.UnitX * 20, Color.White, Vector2.Zero);
        }
        Draw.TextJustify(TFGame.Font, modItem.Version, Position + new Vector2(20, 10), Color.DarkGray, Vector2.Zero);

        if (CanToggle)
        {
            bool active = RiseCore.ModuleManager.IsModLoaded(modItem.Metadata);
            string state = active ? "ON" : "OFF";
            if (Selected)
            {
                state = $"< {state} >";
            }

            Draw.TextJustify(
                TFGame.Font,
                state,
                Position + new Vector2(PanelWidth - 12, 0),
                active ? Color.White : Color.DarkGray,
                Vector2.UnitX
            );
        }
    }

    public class ModItem
    {
        private readonly Subtexture icon;
        private readonly string nameUpper;
        private readonly string versionUpper;

        public string Name => nameUpper;
        public string Version => versionUpper;
        public Subtexture Icon => icon;
        public ModuleMetadata Metadata { get; private set; }

        public ModItem(ModuleMetadata metadata)
        {
            Metadata = metadata;
            if (!string.IsNullOrEmpty(metadata.DisplayName))
            {
                nameUpper = metadata.DisplayName.ToUpperInvariant();
            }
            else
            {
                nameUpper = metadata.Name.ToUpperInvariant();
            }

            versionUpper = metadata.Version.ToString().ToUpperInvariant();

            if (RiseCore.ModuleManager.NameToIcon.TryGetValue(metadata.Name, out var icon))
            {
                this.icon = icon;
            }
            else
            {
                this.icon = TFGame.MenuAtlas["icon/placeholdericon"];
            }
        }
    }
}
