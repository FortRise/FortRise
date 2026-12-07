using System;
using SDL3;

namespace FortRise;

internal static class SteamInputNotice
{
    private const ushort SteamVendorID = 0x28DE;
    private const ushort SteamVirtualGamepadID = 0x11FF;

    private static bool notified;

    public static void Check(IntPtr gamepad)
    {
        if (notified)
        {
            return;
        }

        // SDL reports the physical controller's IDs for Steam virtual gamepads when Steam provides their info
        bool isSteamVirtual = SDL.SDL_GetGamepadSteamHandle(gamepad) != 0
            || (SDL.SDL_GetGamepadVendor(gamepad) == SteamVendorID && SDL.SDL_GetGamepadProduct(gamepad) == SteamVirtualGamepadID);

        if (!isSteamVirtual)
        {
            return;
        }

        notified = true;
        Logger.Warning("A Steam Input virtual gamepad is being used. If the controller does not respond, disable Steam Input for TowerFall.");
        NotificationManager.Instance.Send(
            "Controller is using Steam Input. If it does not respond, disable Steam Input for TowerFall in Steam.",
            NotificationType.Warning, null, 10f);
    }
}
