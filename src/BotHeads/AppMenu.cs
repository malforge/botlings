namespace BotHeads;

/// <summary>Labels shared by the tray menu and the remote's menu, so the two always read the same.</summary>
static class AppMenu
{
    public const string Hide = "Hide BotHeads";
    public const string Show = "Show BotHeads";
    public const string Vertical = "Vertical layout";
    public const string Horizontal = "Horizontal layout";
    public const string Forget = "Forget offline heads";
    public const string OpenConfig = "Open config";
    public const string Quit = "Quit";

    /// <summary>The layout switch names the layout it switches to.</summary>
    public static string SwitchTo(Model.HeadLayout current) =>
        current == Model.HeadLayout.Vertical ? Horizontal : Vertical;
}
