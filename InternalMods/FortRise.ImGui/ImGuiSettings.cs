#pragma warning disable CS0649
namespace FortRise.ImGuiLib;

internal sealed class ImGuiSettings : ModuleSettings
{
    public bool IsEnabled { get; set; }
    public bool EditorMode { get; set; }
    public bool ErrorScreenEnabled { get; set; } = true;

    public override void Create(ISettingsCreate settings)
    {
        settings.CreateOnOff("Debug Window Enabled", IsEnabled, (x) => IsEnabled = x);
        settings.CreateOnOff("Editor Mode", EditorMode, (x) => EditorMode = x);
        settings.CreateOnOff("Error Screen Enabled", ErrorScreenEnabled, (x) => ErrorScreenEnabled = x);
    }
}