using System;
using HarmonyLib;
using ImGuiNET;
using Microsoft.Extensions.Logging;
using Microsoft.Xna.Framework;
using Monocle;
using TowerFall;

namespace FortRise.ImGuiLib;

public static class ErrorScene
{
    private const string DiscordInvite = "https://discord.gg/bsvsURxhRu";

    private static Exception? error;
    private static bool mouseVisible;

    public static bool Active => error != null;

    public static void Patch(IHarmony harmony)
    {
        harmony.Patch(
            AccessTools.DeclaredMethod(typeof(TFGame), "Update"),
            prefix: new HarmonyMethod(Update_Prefix),
            finalizer: new HarmonyMethod(HandleException)
        );

        harmony.Patch(
            AccessTools.DeclaredMethod(typeof(TFGame), "Draw"),
            prefix: new HarmonyMethod(Draw_Prefix),
            finalizer: new HarmonyMethod(Draw_Finalizer)
        );
    }

    private static bool Update_Prefix() => !Active;

    private static bool Draw_Prefix(GameTime gameTime)
    {
        if (!Active)
        {
            return true;
        }

        var renderer = ImGuiModule.Instance.Renderer!;
        var engine = Engine.Instance;
        engine.GraphicsDevice.SetRenderTarget(null);
        engine.GraphicsDevice.Clear(Color.Black);
        engine.Screen.Render();
        engine.IsMouseVisible = true;

        renderer.BeforeLayout(gameTime);

        var viewport = ImGui.GetMainViewport();
        ImGui.SetNextWindowPos(viewport.WorkPos);
        ImGui.SetNextWindowSize(viewport.WorkSize);
        ImGui.Begin("Error", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings);

        ImGui.TextColored(new System.Numerics.Vector4(1f, 0.4f, 0.4f, 1f), "The game has encountered an error.");
        ImGui.TextWrapped(error!.Message);
        ImGui.Separator();

        float buttonsHeight = ImGui.GetFrameHeightWithSpacing() + ImGui.GetStyle().ItemSpacing.Y;
        ImGui.BeginChild("StackTrace", new System.Numerics.Vector2(0, -buttonsHeight), ImGuiChildFlags.Borders);
        ImGui.TextUnformatted(error.ToString());
        ImGui.EndChild();

        if (ImGui.Button("Continue"))
        {
            error = null;
            engine.IsMouseVisible = mouseVisible;
        }
        ImGui.SameLine();
        if (ImGui.Button("Restart"))
        {
            RiseCore.WillRestart = true;
            engine.Exit();
        }
        ImGui.SameLine();
        if (ImGui.Button("Exit"))
        {
            engine.Exit();
        }
        ImGui.SameLine();
        if (ImGui.Button("Copy"))
        {
            ImGui.SetClipboardText(error?.ToString() ?? "");
        }
        ImGui.SameLine();
        if (ImGui.Button("Open Log"))
        {
            TFGame.OpenLog();
        }
        ImGui.SameLine();
        if (ImGui.Button("Join the TowerFall Discord for Support"))
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(DiscordInvite) { UseShellExecute = true });
            }
            catch (Exception e)
            {
                ImGuiModule.Instance.Logger.LogError("Failed to open Discord invite: {error}", e);
            }
        }

        ImGui.End();
        renderer.AfterLayout();
        return false;
    }

    private static Exception? HandleException(Exception? __exception)
    {
        if (__exception == null || Active || ImGuiModule.Instance.Renderer == null || !ImGuiModule.Instance.Settings.ErrorScreenEnabled)
        {
            return __exception;
        }

        TFGame.Log(__exception, false);
        ImGuiModule.Instance.Logger.LogError("Caught Exception: {ex}", __exception);
        mouseVisible = Engine.Instance.IsMouseVisible;
        error = __exception;
        return null;
    }

    private static Exception? Draw_Finalizer(Exception? __exception)
    {
        bool wasActive = Active;
        var result = HandleException(__exception);
        if (!wasActive && Active)
        {
            ImGuiModule.Instance.Renderer!.AbortFrame();
            try
            {
                Monocle.Draw.SpriteBatch.End();
            }
            catch (InvalidOperationException)
            {
            }
        }
        return result;
    }
}
