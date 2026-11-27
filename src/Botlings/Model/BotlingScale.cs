namespace Botlings.Model;

/// <summary>The sizes the remote's + and - buttons step through.</summary>
public static class BotlingScale
{
    public static readonly double[] Steps = [0.6, 0.7, 0.8, 0.9, 1.0, 1.15, 1.3, 1.5];

    public static double Smallest => Steps[0];
    public static double Largest => Steps[^1];

    /// <summary>The step nearest a saved size, so a hand-edited or damaged config still gives a usable size.</summary>
    public static double Snap(double scale) =>
        double.IsFinite(scale) ? Steps.MinBy(s => Math.Abs(s - scale)) : 1.0;

    public static double Bigger(double scale) => Steps.FirstOrDefault(s => s > Snap(scale) + 0.001, Largest);

    public static double Smaller(double scale) => Steps.LastOrDefault(s => s < Snap(scale) - 0.001, Smallest);
}
