using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SE3D.Editor.Services;
using SE3D.Editor.Visual;

namespace SE3D.Editor.Views;

/// <summary>
/// Visual script editor, Scratch style.
///
/// Deliberately a *view* over nc, not a replacement: every edit regenerates the
/// nc text in the preview, and saving writes a normal .nc file. Blocks nest like
/// Scratch, and "add to" targets the currently selected container.
/// </summary>
public partial class VisualScriptPanel : UserControl
{
    private readonly VisualScript _script = new();
    private VisualSection _active = new();

    // Where new blocks go: null means the current section, otherwise the block
    // whose children receive the next block.
    private VisualBlock? _nestTarget;

    public VisualScriptPanel()
    {
        InitializeComponent();

        _script.Sections.Add(_active);
        _active.Event = VisualEvent.OnStart;

        Rebuild();
    }

    public event Action<VisualScript>? Changed;

    private void Rebuild()
    {
        SectionList.Items.Clear();

        foreach (var section in _script.Sections)
        {
            SectionList.Items.Add(BuildSectionCard(section));
        }

        UpdateNestHint();
        RefreshCode();
    }

    private void UpdateNestHint()
    {
        NestHint.Text = _nestTarget is null
            ? "Adding to: section"
            : $"Adding to: {_nestTarget.Title}";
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

        // Header: event selector, target-section button, delete.
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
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

        var targetButton = new Button
        {
            Content = "use",
            Style = (Style)Application.Current.Resources["Button.Toolbar"],
            ToolTip = "Add new blocks to this section",
            Margin = new Thickness(4, 0, 0, 0),
        };
        targetButton.SetValue(Grid.ColumnProperty, 1);
        targetButton.Click += (_, _) =>
        {
            _nestTarget = null;
            _active = section;
            UpdateNestHint();
        };
        header.Children.Add(targetButton);

        var remove = new Button
        {
            Content = "x",
            Style = (Style)Application.Current.Resources["Button.Toolbar"],
            Margin = new Thickness(4, 0, 0, 0),
            ToolTip = "Remove section",
        };
        remove.SetValue(Grid.ColumnProperty, 2);
        remove.Click += (_, _) =>
        {
            if (_script.Sections.Count <= 1)
            {
                return;
            }
            _script.Sections.Remove(section);
            _nestTarget = null;
            _active = _script.Sections[0];
            Rebuild();
        };
        header.Children.Add(remove);

        stack.Children.Add(header);

        // Blocks, nested.
        foreach (var block in section.Blocks)
        {
            stack.Children.Add(BuildBlock(section, block, 0));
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

    /// <summary>Builds a block card and, when it nests, its children at depth+1.</summary>
    private UIElement BuildBlock(VisualSection section, VisualBlock block, int depth)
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

        // Header row.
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

        // Field editor, hidden until expanded.
        var fieldsPanel = BuildFields(block);
        fieldsPanel.Visibility = Visibility.Collapsed;

        var buttons = new StackPanel { Orientation = Orientation.Horizontal };

        if (block.CanNest)
        {
            var nest = new Button
            {
                Content = "+in",
                Style = (Style)Application.Current.Resources["Button.Toolbar"],
                ToolTip = "Add the next block inside this one",
                FontSize = 10.5,
            };
            nest.Click += (_, _) =>
            {
                _nestTarget = block;
                UpdateNestHint();
            };
            buttons.Children.Add(nest);
        }

        var expand = new Button
        {
            Content = "edit",
            Style = (Style)Application.Current.Resources["Button.Toolbar"],
            FontSize = 10.5,
        };
        expand.Click += (_, _) =>
        {
            var show = fieldsPanel.Visibility != Visibility.Visible;
            fieldsPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            expand.Content = show ? "done" : "edit";

            if (show)
            {
                Dispatcher.BeginInvoke(() => fieldsPanel.BringIntoView());
            }
        };
        buttons.Children.Add(expand);

        var up = new Button
        {
            Content = "^",
            Style = (Style)Application.Current.Resources["Button.Toolbar"],
            ToolTip = "Move up",
        };
        up.Click += (_, _) => MoveBlock(section, block, -1);
        buttons.Children.Add(up);

        var down = new Button
        {
            Content = "v",
            Style = (Style)Application.Current.Resources["Button.Toolbar"],
            ToolTip = "Move down",
        };
        down.Click += (_, _) => MoveBlock(section, block, +1);
        buttons.Children.Add(down);

        var remove = new Button
        {
            Content = "x",
            Style = (Style)Application.Current.Resources["Button.Toolbar"],
            ToolTip = "Remove block",
        };
        remove.Click += (_, _) =>
        {
            section.Blocks.Remove(block);
            if (ReferenceEquals(_nestTarget, block))
            {
                _nestTarget = null;
            }
            Rebuild();
        };
        buttons.Children.Add(remove);

        buttons.SetValue(Grid.ColumnProperty, 1);
        header.Children.Add(buttons);

        stack.Children.Add(header);
        stack.Children.Add(fieldsPanel);

        // Children, indented to show nesting like Scratch.
        if (block.CanNest && block.Children.Count > 0)
        {
            var childStack = new StackPanel
            {
                Margin = new Thickness(18, 0, 7, 6),
            };

            foreach (var child in block.Children)
            {
                childStack.Children.Add(BuildBlock(section, child, depth + 1));
            }

            stack.Children.Add(childStack);
        }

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

            row.Children.Add(new TextBlock
            {
                Text = field.Label,
                Style = (Style)Application.Current.Resources["Text.Faint"],
                VerticalAlignment = VerticalAlignment.Center,
            });

            var editor = BuildFieldEditor(field);
            editor.SetValue(Grid.ColumnProperty, 1);
            row.Children.Add(editor);

            inner.Children.Add(row);
        }

        panel.Children.Add(inner);
        return panel;
    }

    private UIElement BuildFieldEditor(VisualField field)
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

    /// <summary>Moves a block within the list that owns it.</summary>
    private void MoveBlock(VisualSection section, VisualBlock block, int direction)
    {
        var list = FindOwningList(section, block);
        if (list is null)
        {
            return;
        }

        var index = list.IndexOf(block);
        var target = index + direction;
        if (index < 0 || target < 0 || target >= list.Count)
        {
            return;
        }

        list.Move(index, target);
        Rebuild();
    }

    /// <summary>Finds the collection that directly holds a block, nested or not.</summary>
    private static System.Collections.ObjectModel.ObservableCollection<VisualBlock>? FindOwningList(
        VisualSection section, VisualBlock block)
    {
        if (section.Blocks.Contains(block))
        {
            return section.Blocks;
        }

        foreach (var container in AllContainers(section.Blocks))
        {
            if (container.Children.Contains(block))
            {
                return container.Children;
            }
            if (container is IfBlock ifBlock && ifBlock.ElseChildren.Contains(block))
            {
                return ifBlock.ElseChildren;
            }
        }

        return null;
    }

    private static IEnumerable<VisualBlock> AllContainers(
        System.Collections.ObjectModel.ObservableCollection<VisualBlock> blocks)
    {
        foreach (var block in blocks)
        {
            if (block.CanNest)
            {
                yield return block;

                foreach (var nested in AllContainers(block.Children))
                {
                    yield return nested;
                }

                if (block is IfBlock ifBlock)
                {
                    foreach (var nested in AllContainers(ifBlock.ElseChildren))
                    {
                        yield return nested;
                    }
                }
            }
        }
    }

    private void RefreshBlockTitles() => Rebuild();

    private void RefreshCode()
    {
        CodePreview.Text = _script.ToNc();
        Changed?.Invoke(_script);
    }

    // --- toolbar handlers -------------------------------------------------

    private void OnAddSection(object sender, RoutedEventArgs e)
    {
        var section = new VisualSection { Event = VisualEvent.OnUpdate };
        _script.Sections.Add(section);
        _active = section;
        _nestTarget = null;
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

    private void OnAddIf(object sender, RoutedEventArgs e)
        => AddBlock(new IfBlock());

    private void OnAddLoop(object sender, RoutedEventArgs e)
        => AddBlock(new LoopBlock());

    private void OnAddForEach(object sender, RoutedEventArgs e)
        => AddBlock(new ForEachBlock());

    private void AddBlock(VisualBlock block)
    {
        // Input handlers can only live at section level; everything else goes
        // into the selected container when one is chosen.
        var section = _active;

        if (block is InputBlock || _nestTarget is null)
        {
            section.Blocks.Add(block);
        }
        else
        {
            _nestTarget.Children.Add(block);
        }

        Rebuild();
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

            _active = _script.Sections[0];
            _nestTarget = null;
            Rebuild();
            LogService.Info($"Visual script opened: {dialog.FileName}");
        }
        catch (Exception ex)
        {
            LogService.Error($"Cannot open visual script: {ex.Message}");
        }
    }
}
