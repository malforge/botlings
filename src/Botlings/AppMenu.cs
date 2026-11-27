namespace Botlings;

/// <summary>Labels shared by the tray menu and the remote's menu, so the two always read the same.</summary>
static class AppMenu
{
    public const string Hide = "Hide Botlings";
    public const string Show = "Show Botlings";
    public const string Vertical = "Vertical layout";
    public const string Horizontal = "Horizontal layout";
    public const string Skin = "Skin";
    public const string Classic = "Classic botlings";
    public const string OpenSkins = "Open skins folder";
    public const string Forget = "Forget offline botlings";
    public const string OpenConfig = "Open config";
    public const string Quit = "Quit";

    /// <summary>The layout switch names the layout it switches to.</summary>
    public static string SwitchTo(Model.BotlingLayout current) =>
        current == Model.BotlingLayout.Vertical ? Horizontal : Vertical;
}
