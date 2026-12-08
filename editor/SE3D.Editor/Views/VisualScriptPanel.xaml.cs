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
        var outer = new Border
        {
            Background = (Brush)Application.Current.Resources["Brush.Panel"],
            BorderBrush = (Brush)Application.Current.Resources["Brush.Border"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Margin = new Thickness(0, 4, 0, 0),
        };

        var stack = new StackPanel();

        // Header row: title, subtitle, expand and remove.
        var header = new Grid { Margin = new Thickness(7, 5, 7, 5) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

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

        header.Children.Add(text);

        // Fields panel, hidden until the block is expanded.
        var fieldsPanel = BuildFields(block);
        fieldsPanel.Visibility = Visibility.Collapsed;

        var expand = new Button
        {
            Content = "edit",
            Style = (Style)Application.Current.Resources["Button.Toolbar"],
            FontSize = 10.5,
            VerticalAlignment = VerticalAlignment.Top,
        };
        expand.SetValue(Grid.ColumnProperty, 1);
        expand.Click += (_, _) =>
        {
            var show = fieldsPanel.Visibility != Visibility.Visible;
            fieldsPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            expand.Content = show ? "done" : "edit";

            if (show)
            {
                // Bring the freshly opened fields into view, otherwise they can
                // open below the visible area of the dock.
                Dispatcher.BeginInvoke(() => fieldsPanel.BringIntoView());
            }
        };
        header.Children.Add(expand);

        var remove = new Button
        {
            Content = "x",
            Style = (Style)Application.Current.Resources["Button.Toolbar"],
            VerticalAlignment = VerticalAlignment.Top,
            ToolTip = "Remove block",
        };
        remove.SetValue(Grid.ColumnProperty, 2);
        remove.Click += (_, _) =>
        {
            section.Blocks.Remove(block);
            Rebuild();
        };
        header.Children.Add(remove);

        // Up / down reorder, so blocks can be rearranged without rewriting.
        var movePanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(4, 0, 0, 0),
        };

        var up = new Button
        {
            Content = "^",
            Style = (Style)Application.Current.Resources["Button.Toolbar"],
            ToolTip = "Move up",
        };
        up.Click += (_, _) => MoveBlock(section, block, -1);
        movePanel.Children.Add(up);

        var down = new Button
        {
            Content = "v",
            Style = (Style)Application.Current.Resources["Button.Toolbar"],
            ToolTip = "Move down",
        };
        down.Click += (_, _) => MoveBlock(section, block, +1);
        movePanel.Children.Add(down);

        movePanel.SetValue(Grid.ColumnProperty, 3);
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(movePanel);

        stack.Children.Add(header);
        stack.Children.Add(fieldsPanel);

        outer.Child = stack;
        return outer;
    }

    private FrameworkElement BuildFields(VisualBlock block)
    {
        var panel = new StackPanel
        {
            Background = (Brush)Application.Current.Resources["Brush.PanelAlt"],
            Margin = new Thickness(0),
        };

        var inner = new StackPanel { Margin = new Thickness(7, 6, 7, 7) };

        foreach (var field in block.Fields)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 3) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var label = new TextBlock
            {
                Text = field.Label,
                Style = (Style)Application.Current.Resources["Text.Faint"],
                VerticalAlignment = VerticalAlignment.Center,
            };
            row.Children.Add(label);

            var editor = BuildFieldEditor(block, field);
            editor.SetValue(Grid.ColumnProperty, 1);
            row.Children.Add(editor);

            inner.Children.Add(row);
        }

        if (block is InputBlock input)
        {
            inner.Children.Add(new TextBlock
            {
                Text = "Blocks added after this input land in its own section.",
                Style = (Style)Application.Current.Resources["Text.Faint"],
                TextWrapping = TextWrapping.Wrap,
            });
        }

        panel.Children.Add(inner);
        return panel;
    }

    private UIElement BuildFieldEditor(VisualBlock block, VisualField field)
    {
        switch (field.Kind)
        {
            case FieldKind.Choice:
            {
                var combo = new ComboBox
                {
                    ItemsSource = field.Choices,
                    FontSize = 11,
                    SelectedItem = field.GetText(),
                };
                combo.SelectionChanged += (_, _) =>
                {
                    if (combo.SelectedItem is string selected)
                    {
                        field.SetText(selected);
                        RefreshBlockTitles();
                    }
                };
                return combo;
            }

            case FieldKind.Toggle:
            {
                var check = new CheckBox
                {
                    IsChecked = field.GetText() == "true",
                    VerticalAlignment = VerticalAlignment.Center,
                };
                check.Checked += (_, _) => { field.SetText("true"); RefreshBlockTitles(); };
                check.Unchecked += (_, _) => { field.SetText("false"); RefreshBlockTitles(); };
                return check;
            }

            default:
            {
                var box = new TextBox
                {
                    Text = field.GetText(),
                    FontSize = 11,
                    Padding = new Thickness(4, 3, 4, 3),
                };
                box.LostKeyboardFocus += (_, _) =>
                {
                    field.SetText(box.Text);
                    box.Text = field.GetText();
                    RefreshBlockTitles();
                };
                box.KeyDown += (_, e) =>
                {
                    if (e.Key == System.Windows.Input.Key.Enter)
                    {
                        field.SetText(box.Text);
                        box.Text = field.GetText();
                        RefreshBlockTitles();
                        System.Windows.Input.Keyboard.ClearFocus();
                    }
                };
                return box;
            }
        }
    }

    /// <summary>Moves a block within its section. Direction is -1 up, +1 down.</summary>
    private void MoveBlock(VisualSection section, VisualBlock block, int direction)
    {
        var index = section.Blocks.IndexOf(block);
        var target = index + direction;

        if (index < 0 || target < 0 || target >= section.Blocks.Count)
        {
            return;
        }

        section.Blocks.Move(index, target);
        Rebuild();
    }

    /// <summary>Rebuilds titles and the nc preview after any field edit.</summary>
    private void RefreshBlockTitles()
    {
        Rebuild();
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

    /// <summary>
    /// Loads an existing .nc into blocks. This is what keeps the visual editor
    /// a companion to nc rather than a separate format.
    /// </summary>
    private void OnOpenClicked(object sender, RoutedEventArgs e)
    {
        var root = EditorState.Current.ProjectPath;
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Open nc as blocks",
            Filter = "nc script (*.nc)|*.nc|All files (*.*)|*.*",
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
            var source = File.ReadAllText(dialog.FileName);
            var parsed = NcToVisual.Parse(source);

            _script.Sections.Clear();
            foreach (var section in parsed.Sections)
            {
                _script.Sections.Add(section);
            }

            if (_script.Sections.Count == 0)
            {
                _script.Sections.Add(new VisualSection { Event = VisualEvent.OnStart });
            }

            Rebuild();
            LogService.Info($"Visual script opened: {dialog.FileName}");
        }
        catch (Exception ex)
        {
            LogService.Error($"Cannot open visual script: {ex.Message}");
        }
    }
}
