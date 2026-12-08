using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SE3D.Editor.Services;
using SE3D.Editor.Visual;

namespace SE3D.Editor.Views;

/// <summary>
/// Visual script editor.
///
/// Deliberately a *view* over nc, not a replacement: every edit regenerates the
/// nc text in the preview, and saving writes a normal .nc file. A hand written
/// script can be modelled here and the result stays valid nc.
/// </summary>
public partial class VisualScriptPanel : UserControl
{
    private readonly VisualScript _script = new();
    private VisualSection _active = new();

    public VisualScriptPanel()
    {
        InitializeComponent();

        _script.Sections.Add(_active);
        _active.Event = VisualEvent.OnStart;

        Rebuild();
    }

    /// <summary>Raised after a block is added, so the host can log it.</summary>
    public event Action<VisualScript>? Changed;

    private void Rebuild()
    {
        SectionList.Items.Clear();

        foreach (var section in _script.Sections)
        {
            SectionList.Items.Add(BuildSectionCard(section));
        }

        RefreshCode();
    }

    /// <summary>Called after a block is added so the card grows immediately.</summary>
    private void OnBlockAdded()
    {
        // The active section is the last one, which is the visual "current".
        Rebuild();
    }

    private UIElement BuildSectionCard(VisualSection section)
    {
        var card = new Border
        {
            Background = (Brush)Application.Current.Resources["Brush.PanelAlt"],
            BorderBrush = (Brush)Application.Current.Resources["Brush.Border"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            Margin = new Thickness(0, 0, 0, 8),
            Padding = new Thickness(8),
        };

        var stack = new StackPanel();

        // Header: event selector and delete.
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var selector = new ComboBox
        {
            ItemsSource = new[] { "On start", "Every frame", "Every tick", "On stop" },
            SelectedIndex = (int)section.Event,
            FontSize = 11.5,
        };
        selector.SelectionChanged += (_, _) =>
        {
            section.Event = (VisualEvent)Math.Clamp(selector.SelectedIndex, 0, 3);
            RefreshCode();
        };
        header.Children.Add(selector);

        var remove = new Button
        {
            Content = "x",
            Style = (Style)Application.Current.Resources["Button.Toolbar"],
            Margin = new Thickness(4, 0, 0, 0),
            ToolTip = "Remove section",
        };
        remove.SetValue(Grid.ColumnProperty, 1);
        remove.Click += (_, _) =>
        {
            if (_script.Sections.Count <= 1)
            {
                return;
            }
            _script.Sections.Remove(section);
            Rebuild();
        };
        header.Children.Add(remove);

        stack.Children.Add(header);

        // Blocks.
        foreach (var block in section.Blocks)
        {
            stack.Children.Add(BuildBlockRow(section, block));
        }

        if (section.Blocks.Count == 0)
        {
            stack.Children.Add(new TextBlock
            {
                Text = "No blocks yet. Add one from the toolbar above.",
                Style = (Style)Application.Current.Resources["Text.Faint"],
                Margin = new Thickness(2, 8, 0, 2),
            });
        }

        card.Child = stack;
        return card;
    }

    private UIElement BuildBlockRow(VisualSection section, VisualBlock block)
    {
        var row = new Border
        {
            Background = (Brush)Application.Current.Resources["Brush.Panel"],
            BorderBrush = (Brush)Application.Current.Resources["Brush.Border"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Margin = new Thickness(0, 4, 0, 0),
            Padding = new Thickness(7, 5, 7, 5),
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var text = new StackPanel();
        text.Children.Add(new TextBlock
        {
            Text = block.Title,
            Foreground = (Brush)Application.Current.Resources["Brush.Text"],
            FontSize = 11.5,
        });

        if (block.Subtitle is not null)
        {
            text.Children.Add(new TextBlock
            {
                Text = block.Subtitle,
                Style = (Style)Application.Current.Resources["Text.Faint"],
                Margin = new Thickness(0, 1, 0, 0),
            });
        }

        grid.Children.Add(text);

        var remove = new Button
        {
            Content = "x",
            Style = (Style)Application.Current.Resources["Button.Toolbar"],
            VerticalAlignment = VerticalAlignment.Top,
            ToolTip = "Remove block",
        };
        remove.SetValue(Grid.ColumnProperty, 1);
        remove.Click += (_, _) =>
        {
            section.Blocks.Remove(block);
            Rebuild();
        };
        grid.Children.Add(remove);

        row.Child = grid;
        return row;
    }

    private void RefreshCode()
    {
        CodePreview.Text = _script.ToNc();
        Changed?.Invoke(_script);
    }

    private VisualSection? CurrentSection()
        => _script.Sections.FirstOrDefault();

    // --- toolbar handlers -------------------------------------------------

    private void OnAddSection(object sender, RoutedEventArgs e)
    {
        var section = new VisualSection { Event = VisualEvent.OnUpdate };
        _script.Sections.Add(section);
        _active = section;
        Rebuild();
    }

    private void OnAddTransform(object sender, RoutedEventArgs e)
        => AddBlock(new TransformBlock());

    private void OnAddMotion(object sender, RoutedEventArgs e)
        => AddBlock(new MotionBlock());

    private void OnAddInput(object sender, RoutedEventArgs e)
        => AddBlock(new InputBlock { Key = "kb.Space", Kind = "click" });

    private void OnAddConsole(object sender, RoutedEventArgs e)
        => AddBlock(new ConsoleBlock { Message = "hello" });

    private void OnAddObject(object sender, RoutedEventArgs e)
        => AddBlock(new ObjectBlock());

    private void OnAddMessage(object sender, RoutedEventArgs e)
        => AddBlock(new MessageBlock());

    private void AddBlock(VisualBlock block)
    {
        // Add to the last section so newly added blocks always land somewhere
        // visible, matching where the user just was.
        var section = _script.Sections.Count > 0
            ? _script.Sections[^1]
            : _active;

        section.Blocks.Add(block);
        OnBlockAdded();
        LogService.Info($"Visual: added block '{block.Title}'");
    }

    private void OnSaveClicked(object sender, RoutedEventArgs e)
    {
        var root = EditorState.Current.ProjectPath;
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Save script as nc",
            Filter = "nc script (*.nc)|*.nc",
            FileName = "VisualScript.nc",
            InitialDirectory = string.IsNullOrWhiteSpace(root)
                ? Environment.CurrentDirectory
                : Path.Combine(root, "scripts"),
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(dialog.FileName) ?? ".");
            File.WriteAllText(dialog.FileName, _script.ToNc());
            LogService.Info($"Visual script saved: {dialog.FileName}");
        }
        catch (Exception ex)
        {
            LogService.Error($"Cannot save visual script: {ex.Message}");
        }
    }
}
