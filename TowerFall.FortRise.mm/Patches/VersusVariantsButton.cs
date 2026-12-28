using System;
using Microsoft.Xna.Framework;
using Monocle;
using MonoMod;

namespace TowerFall;

public class patch_VersusVariantsButton : VersusVariantsButton
{
    private Subtexture[] images;
    private bool marquee;
    private float marqueeScroll;
    private Tween marqueeTween;

    public patch_VersusVariantsButton(Vector2 position, Vector2 tweenFrom) : base(position, tweenFrom)
    {
    }

    [MonoModLinkTo("TowerFall.MenuItem", "System.Void Added()")]
    [MonoModIgnore]
    private extern void base_Added();

    [MonoModReplace]
    public override void Added()
    {
        base_Added();
        patch_VersusModeButton.ModeSwitch += RefreshIcons;
        RefreshIcons();
    }

    public override void Removed()
    {
        base.Removed();
        patch_VersusModeButton.ModeSwitch -= RefreshIcons;
    }

    private void RefreshIcons()
    {
        if (marqueeTween != null)
        {
            Remove(marqueeTween);
            marqueeTween = null;
        }

        images = MainMenu.VersusMatchSettings.Variants.GetIcons();
        marquee = images.Length > 10;
        marqueeScroll = 0f;

        if (marquee)
        {
            float maxMarquee = (images.Length - 10) * 16;
            marqueeTween = Tween.Create(Tween.TweenMode.YoyoLooping, Ease.CubeInOut, 50 + (images.Length - 10) * 10, start: true);
            marqueeTween.OnUpdate = t =>
            {
                marqueeScroll = (float)Math.Round(t.Eased * maxMarquee);
            };
            Add(marqueeTween);
        }
    }
}
