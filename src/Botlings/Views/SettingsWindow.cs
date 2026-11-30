using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Botlings.Model;

namespace Botlings.Views;

/// <summary>
/// This instance's settings: how the botlings look, and which networks it joins. Nothing is applied until Save; the
/// server restarts only when the network settings changed, and listens beyond this machine only for the local network.
/// </summary>
public sealed class SettingsWindow : Window
{
    readonly MainWindow _main;
    readonly BotlingsConfig _config;
    readonly SettingsDraft _draft;
    readonly TextBlock _size = new() { VerticalAlignment = VerticalAlignment.Center, Width = 48, TextAlignment = TextAlignment.Center };
    readonly StackPanel _peers = new() { Spacing = 4 };
    readonly TextBox _newPeer = new() { PlaceholderText = "http://other-machine:7777", MinWidth = 240 };
    readonly TextBox _server = new() { MinWidth = 260 };
    readonly TextBox _topic = new() { MinWidth = 200 };
    readonly TextBox _accessToken = new() { MinWidth = 200, PasswordChar = '•', PlaceholderText = "optional" };
    readonly TextBlock _key = new() { VerticalAlignment = VerticalAlignment.Center, FontFamily = new FontFamily("Consolas,Menlo,monospace") };
    readonly TextBlock _problems = new() { Foreground = Brushes.IndianRed, TextWrapping = TextWrapping.Wrap };
    readonly StackPanel _localPanel = new() { Spacing = 8, Margin = new Thickness(0, 4, 0, 0) };
    readonly StackPanel _relayPanel = new() { Spacing = 8, Margin = new Thickness(0, 4, 0, 0) };

    public SettingsWindow(MainWindow main, BotlingsConfig config)
    {
        _main = main;
        _config = config;
        _draft = SettingsDraft.From(config);
        Title = BotlingsConfig.Profile is { } profile ? $"Botlings settings ({profile})" : "Botlings settings";
        Width = 500;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Content = new ScrollViewer { Content = Build(), MaxHeight = 820 };
        Refresh();
    }

    Control Build()
    {
        var root = new StackPanel { Margin = new Thickness(20), Spacing = 10 };

        root.Children.Add(Heading("General"));
        var row = new RadioButton { Content = "Row", GroupName = "layout", IsChecked = _draft.Layout == BotlingLayout.Horizontal };
        var column = new RadioButton { Content = "Column", GroupName = "layout", IsChecked = _draft.Layout == BotlingLayout.Vertical };
        row.IsCheckedChanged += (_, _) => { if (row.IsChecked == true) _draft.Layout = BotlingLayout.Horizontal; };
        column.IsCheckedChanged += (_, _) => { if (column.IsChecked == true) _draft.Layout = BotlingLayout.Vertical; };
        root.Children.Add(Field("Layout", Row(row, column)));
        var smaller = new Button { Content = "−", Width = 32 };
        var bigger = new Button { Content = "+", Width = 32 };
        smaller.Click += (_, _) => { _draft.Scale = BotlingScale.Smaller(_draft.Scale); Refresh(); };
        bigger.Click += (_, _) => { _draft.Scale = BotlingScale.Bigger(_draft.Scale); Refresh(); };
        root.Children.Add(Field("Size", Row(smaller, _size, bigger)));
        var outfits = MainWindow.Outfits();
        var outfit = new ComboBox { MinWidth = 200, ItemsSource = new[] { AppMenu.NoOutfit }.Concat(outfits.Select(o => o.Name)).ToList() };
        outfit.SelectedIndex = outfits.ToList().FindIndex(o => o.Id.Equals(_draft.Outfit, StringComparison.OrdinalIgnoreCase)) + 1;
        outfit.SelectionChanged += (_, _) => _draft.Outfit = outfit.SelectedIndex > 0 ? outfits[outfit.SelectedIndex - 1].Id : null;
        root.Children.Add(Field("Outfit", outfit));

        root.Children.Add(Separator());
        var local = new ToggleSwitch { IsChecked = _draft.LocalNetwork, OnContent = "On", OffContent = "Off" };
        local.IsCheckedChanged += (_, _) => { _draft.LocalNetwork = local.IsChecked == true; _draft.EnsureReady(); Refresh(); };
        root.Children.Add(Row(Heading("Local network"), local));
        root.Children.Add(Note("Syncs with other Botlings on this network. Only this listens beyond this machine, so the firewall may ask once."));
        var add = new Button { Content = "Add" };
        add.Click += (_, _) => AddPeer();
        _newPeer.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) AddPeer(); };
        _localPanel.Children.Add(Field("Peers", _peers));
        _localPanel.Children.Add(Field("", Row(_newPeer, add)));
        _localPanel.Children.Add(Field("This machine", new SelectableTextBlock { Text = $"http://{Environment.MachineName}:{_config.Port}", VerticalAlignment = VerticalAlignment.Center }));
        root.Children.Add(_localPanel);

        root.Children.Add(Separator());
        var relay = new ToggleSwitch { IsChecked = _draft.Relay, OnContent = "On", OffContent = "Off" };
        relay.IsCheckedChanged += (_, _) => { _draft.Relay = relay.IsChecked == true; _draft.EnsureReady(); Refresh(); };
        root.Children.Add(Row(Heading("Relay"), relay));
        root.Children.Add(Note("Syncs with machines elsewhere through an ntfy server: the public one, a paid account or your own. Everything sent is encrypted with the pairing key."));
        _server.Text = _draft.Server;
        _server.TextChanged += (_, _) => _draft.Server = _server.Text ?? "";
        _topic.Text = _draft.Topic;
        _topic.TextChanged += (_, _) => _draft.Topic = _topic.Text ?? "";
        _accessToken.Text = _draft.AccessToken;
        _accessToken.TextChanged += (_, _) => _draft.AccessToken = _accessToken.Text;
        var newTopic = new Button { Content = "New" };
        newTopic.Click += (_, _) => { _topic.Text = RelaySettings.NewTopic(); };
        _relayPanel.Children.Add(Field("Server", _server));
        _relayPanel.Children.Add(Field("Topic", Row(_topic, newTopic)));
        _relayPanel.Children.Add(Field("Access token", _accessToken));
        root.Children.Add(_relayPanel);

        root.Children.Add(Separator());
        root.Children.Add(Heading("Pairing key"));
        var copy = new Button { Content = "Copy" };
        var paste = new Button { Content = "Paste" };
        copy.Click += async (_, _) =>
        {
            if (_draft.Key.Length > 0 && Clipboard is { } clipboard)
                await clipboard.SetTextAsync(_draft.Key);
        };
        paste.Click += async (_, _) =>
        {
            if (Clipboard is { } clipboard && await clipboard.TryGetTextAsync() is { } text && text.Trim().Length > 0)
            {
                _draft.Key = text.Trim();
                Refresh();
            }
        };
        root.Children.Add(Row(_key, copy, paste));
        root.Children.Add(Note("Every machine that pairs holds the same key. Copy it here and paste it on the other machine."));

        root.Children.Add(_problems);
        var cancel = new Button { Content = "Cancel", MinWidth = 80 };
        var save = new Button { Content = "Save", MinWidth = 80, Classes = { "accent" } };
        cancel.Click += (_, _) => Close();
        save.Click += async (_, _) => await SaveAsync();
        root.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, save } });
        return root;
    }

    void AddPeer()
    {
        var text = _newPeer.Text?.Trim();
        if (string.IsNullOrEmpty(text))
            return;
        _draft.Peers.Add(text);
        _newPeer.Text = "";
        Refresh();
    }

    void Refresh()
    {
        _size.Text = $"{Math.Round(_draft.Scale * 100)}%";
        _localPanel.IsEnabled = _draft.LocalNetwork;
        _relayPanel.IsEnabled = _draft.Relay;
        if (_topic.Text != _draft.Topic)
            _topic.Text = _draft.Topic;
        _key.Text = _draft.Key.Length == 0 ? "none yet" : new string('•', 12) + _draft.Key[^4..];
        _peers.Children.Clear();
        foreach (var peer in _draft.Peers.ToList())
        {
            var remove = new Button { Content = "×", Padding = new Thickness(8, 0) };
            remove.Click += (_, _) => { _draft.Peers.Remove(peer); Refresh(); };
            _peers.Children.Add(Row(new TextBlock { Text = peer, VerticalAlignment = VerticalAlignment.Center, MinWidth = 240 }, remove));
        }
        if (_draft.Peers.Count == 0)
            _peers.Children.Add(Note("None yet. A peer that connects here is remembered while it runs."));
        _problems.Text = "";
    }

    async Task SaveAsync()
    {
        _draft.EnsureReady();
        if (_draft.Problems() is { Count: > 0 } problems)
        {
            _problems.Text = string.Join("\n", problems);
            return;
        }
        var networkChanged = _draft.ApplyTo(_config);
        _config.Save();
        if (_draft.Layout != _main.Layout)
            _main.SetLayout(_draft.Layout);
        _main.Resize(_draft.Scale);
        if (!string.Equals(_draft.Outfit, _main.OutfitId, StringComparison.OrdinalIgnoreCase))
            _main.SetOutfit(_draft.Outfit);
        Close();
        if (networkChanged)
            await App.RestartServerAsync();
    }

    static TextBlock Heading(string text) => new() { Text = text, FontSize = 15, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, MinWidth = 120 };

    static TextBlock Note(string text) => new() { Text = text, Opacity = 0.7, FontSize = 12, TextWrapping = TextWrapping.Wrap };

    static Separator Separator() => new() { Margin = new Thickness(0, 6) };

    static StackPanel Row(params Control[] children)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        row.Children.AddRange(children);
        return row;
    }

    static Grid Field(string label, Control content)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("110,*") };
        grid.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        Grid.SetColumn(content, 1);
        grid.Children.Add(content);
        return grid;
    }
}
