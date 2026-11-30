using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Botlings.Model;
using Botlings.Platform;

namespace Botlings.Views;

/// <summary>Asks for a name and starts a further instance of Botlings under it, now and at every login.</summary>
public sealed class NewInstanceWindow : Window
{
    readonly TextBox _name = new() { PlaceholderText = "home", MinWidth = 220 };
    readonly TextBlock _problem = new() { Foreground = Brushes.IndianRed, TextWrapping = TextWrapping.Wrap };

    public NewInstanceWindow()
    {
        Title = "New Botlings instance";
        Width = 420;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var create = new Button { Content = "Create", MinWidth = 80, Classes = { "accent" } };
        var cancel = new Button { Content = "Cancel", MinWidth = 80 };
        create.Click += (_, _) => Create();
        cancel.Click += (_, _) => Close();
        _name.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) Create(); };
        Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 10,
            Children =
            {
                new TextBlock { Text = "A second strip with its own botlings, settings and network, for example one that shows the agents on a machine at home through a relay. It starts now and at every login.", TextWrapping = TextWrapping.Wrap },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { new TextBlock { Text = "Name", VerticalAlignment = VerticalAlignment.Center }, _name } },
                _problem,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, create } },
            },
        };
        Opened += (_, _) => _name.Focus();
    }

    void Create()
    {
        var name = _name.Text?.Trim() ?? "";
        if (!Instances.IsValidName(name))
        {
            _problem.Text = "Use letters, digits, - and _ only, at most 32.";
            return;
        }
        if (Instances.Exists(BotlingsConfig.Root, name))
        {
            _problem.Text = $"There is already an instance named {name}.";
            return;
        }
        try
        {
            Instances.Create(BotlingsConfig.Root, name);
            StartAtLogin.AddAndStart(name);
            Close();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.COMException)
        {
            _problem.Text = $"Could not create it: {e.Message}";
        }
    }
}
