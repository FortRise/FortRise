using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using Monocle;
using TowerFall;

namespace FortRise;

internal sealed class UIUpdatePrompt : Entity
{
    private PressStartText pressStart;
    private bool dialogOpen;
    private bool needsReactivate;
    private bool fortRiseHandled;
    private bool modsHandled;

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "pressed")]
    private static extern ref bool Pressed(PressStartText target);

    public UIUpdatePrompt() : base(0)
    {
    }

    public override void Update()
    {
        base.Update();

        if (dialogOpen || (fortRiseHandled && modsHandled && !needsReactivate))
        {
            return;
        }

        if (TryOpenNext())
        {
            return;
        }

        // re-enabled on a later frame so the confirm that closed the dialog doesn't also press start
        if (needsReactivate && pressStart is not null)
        {
            pressStart.Active = true;
            needsReactivate = false;
        }
    }

    private bool TryOpenNext()
    {
        if (Scene is not MainMenu { State: MainMenu.MenuState.PressStart })
        {
            return false;
        }

        pressStart ??= Scene.Layers.Values.SelectMany(x => x.Entities).OfType<PressStartText>().FirstOrDefault();
        if (pressStart is null || Pressed(pressStart))
        {
            return false;
        }

        if (!fortRiseHandled && RiseCore.UpdateChecks.FortRiseCheckFinished)
        {
            fortRiseHandled = true;
            if (RiseCore.UpdateChecks.FortRiseUpdateAvailable && !RiseCore.UpdateChecks.FortRiseUpdatePending
                && FortRiseModule.Settings.AskForUpdates)
            {
                Open(ShowFortRisePrompt);
                return true;
            }
        }

        if (!modsHandled && RiseCore.UpdateChecks.ModChecksFinished)
        {
            modsHandled = true;
            if (RiseCore.UpdateChecks.HasUpdates.Count > 0 && FortRiseModule.Settings.AskForModUpdates)
            {
                Open(ShowModPrompt);
                return true;
            }
        }

        return false;
    }

    private void Open(Action show)
    {
        dialogOpen = true;
        pressStart.Active = false;
        show();
    }

    private void Close()
    {
        dialogOpen = false;
        needsReactivate = true;
    }

    private void ShowFortRisePrompt()
    {
        var modal = new UIModal(0);
        modal.SetTitle("FortRise Update");
        modal.AddFiller($"{RiseCore.FortRiseVersion} -> {RiseCore.UpdateChecks.LatestFortRiseVersion}");
        modal.AddItem("Update", () => Scene.Add(new UIDownloadProgress(
            "Downloading Update",
            (progress, token) => RiseCore.UpdateChecks.DownloadFortRise(progress.Report, token),
            (task, cancelled) =>
            {
                if (cancelled)
                {
                    Close();
                }
                else if (task.IsFaulted)
                {
                    RiseCore.logger.LogError("Failed to download the FortRise update: {error}", task.Exception);
                    ShowResult("Update Failed", ["Download failed!"], canRestart: false);
                }
                else
                {
                    ShowResult("Update Downloaded", ["Restart to install the update."], canRestart: true);
                }
            })));
        modal.AddItem("Cancel", Close);
        modal.AddItem("Don't Ask Again", () =>
        {
            FortRiseModule.Settings.AskForUpdates = false;
            FortRiseModule.Instance.SaveSettings();
            Close();
        });
        modal.SetOnBackCallBack(Close);
        modal.SetPanelWidth(160);
        Scene.Add(modal);
    }

    private void ShowModPrompt()
    {
        List<ModuleMetadata> mods = [.. RiseCore.UpdateChecks.HasUpdates];

        var modal = new UIListModal(
            "Mod Updates",
            mods.Count == 1 ? "1 mod can be updated" : $"{mods.Count} mods can be updated",
            mods.Select(x => $"{x.Name} {x.Version}"))
        {
            OnBack = Close
        };

        modal.AddOption("Update All", () => DownloadMods(mods));
        modal.AddOption("Cancel", Close);
        modal.AddOption("Don't Ask Again", () =>
        {
            FortRiseModule.Settings.AskForModUpdates = false;
            FortRiseModule.Instance.SaveSettings();
            Close();
        });
        Scene.Add(modal);
    }

    private void DownloadMods(List<ModuleMetadata> mods)
    {
        List<ModuleMetadata> updated = [];
        List<string> failed = [];

        Scene.Add(new UIDownloadProgress("Updating Mods", async (progress, token) =>
        {
            for (int i = 0; i < mods.Count; i++)
            {
                var mod = mods[i];
                progress.Label = $"{i + 1}/{mods.Count} {mod.Name}";
                progress.Report(0, -1);

                var result = await RiseCore.UpdateChecks.DownloadUpdate(mod, progress.Report, token);
                if (result.Check(out _, out string error))
                {
                    updated.Add(mod);
                }
                else
                {
                    RiseCore.logger.LogError("Failed to update {modName}: {error}", mod.Name, error);
                    failed.Add(mod.Name);
                }
            }
        },
        (task, cancelled) =>
        {
            foreach (var mod in updated)
            {
                RiseCore.UpdateChecks.HasUpdates.Remove(mod);
            }

            if (task.IsFaulted && !cancelled)
            {
                RiseCore.logger.LogError("Failed to update mods: {error}", task.Exception);
            }

            if (updated.Count == 0 && cancelled)
            {
                Close();
                return;
            }

            List<string> lines = [$"{updated.Count} updated"];
            if (failed.Count > 0)
            {
                lines.Add($"{failed.Count} failed, check the logs");
            }
            if (cancelled)
            {
                lines.Add("the rest were cancelled");
            }
            if (updated.Count > 0)
            {
                lines.Add("Restart to install the updates.");
            }

            ShowResult("Mod Updates", lines, canRestart: updated.Count > 0);
        }));
    }

    private void ShowResult(string title, IEnumerable<string> lines, bool canRestart)
    {
        var modal = new UIModal(0);
        modal.SetTitle(title);
        foreach (var line in lines)
        {
            modal.AddFiller(line);
        }

        if (canRestart)
        {
            modal.AddItem("Restart Now", () => Engine.Instance.Scene.Add(new Saver(true, RiseCore.InternalRestart)));
            modal.AddItem("Later", Close);
        }
        else
        {
            modal.AddItem("Ok", Close);
        }
        modal.SetOnBackCallBack(Close);
        modal.SetPanelWidth(200);
        Scene.Add(modal);
    }
}
