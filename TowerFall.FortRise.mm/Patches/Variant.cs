#pragma warning disable IDE0051
using System;
using Monocle;
using MonoMod;

namespace TowerFall.Patching;

[MonoModPatch("TowerFall.Variant")]
public class Variant(Subtexture icon, string title, string description, Pickups[] itemExclusions, bool perPlayer, string header, UnlockData.Unlocks? unlocker, bool scrollEffect, bool hidden, bool canRandom, bool tournamentRule1v1, bool tournamentRule2v2, bool unlisted, bool darkWorldDLC, int coOpValue) : TowerFall.Variant(icon, title, description, itemExclusions, perPlayer, header, unlocker, scrollEffect, hidden, canRandom, tournamentRule1v1, tournamentRule2v2, unlisted, darkWorldDLC, coOpValue)
{
    internal bool IsCustom;

    public Func<bool> Condition;

    [Prefix("get_Value")]
    [Prefix("get_Item")]
    private bool IsConditionMet()
    {
        if (Condition is { } v)
        {
            return v();
        }

        return true;
    }
}
