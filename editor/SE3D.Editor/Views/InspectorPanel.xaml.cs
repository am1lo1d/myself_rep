using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using SE3D.Editor.Models;
using SE3D.Editor.Services;

namespace SE3D.Editor.Views;

public partial class InspectorPanel : UserControl
{
    private const double LabelWidth = 42;
    private bool _refreshing;

    public InspectorPanel()
    {
        InitializeComponent();
        EditorState.Current.SelectionChanged += ShowNode;

        // Rebind on every structural change. This uses EditorState directly so
        // it does not depend on window Loaded order (a startup scene load may
        // finish before this panel is loaded).
        EditorState.Current.SceneChanged += OnSceneReloaded;

        ShowNode(EditorState.Current.SelectedNode);
    }

    private void OnSceneReloaded()
    {
        ShowNode(EditorState.Current.SelectedNode);
    }

    private void ShowNode(SceneNode? node)
    {
        try
        {
            ShowNodeCore(node);
        }
        catch (Exception ex)
        {
            LogService.Error($"Inspector failed for '{node?.Name}': {ex}");
            ContentRoot.Children.Clear();
            ContentRoot.Children.Add(new TextBlock
            {
                Text = $"Inspector error: {ex.Message}",
                Style = (Style)Application.Current.Resources["Text.Faint"],
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(6),
            });
        }
    }

    private void ShowNodeCore(SceneNode? node)
    {
        ContentRoot.Children.Clear();
        SelectionLabel.Text = node is null ? "-" : node.Name;

        if (node is null)
        {
            EmptyHint.Visibility = Visibility.Visible;
            ContentRoot.Children.Add(EmptyHint);
            return;
        }

        ContentRoot.Children.Add(BuildHeader(node));
        ContentRoot.Children.Add(Separator());
        ContentRoot.Children.Add(BuildTransform(node));
        ContentRoot.Children.Add(Separator());

        if (node.Kind == SceneNodeKind.Light)
        {
            ContentRoot.Children.Add(BuildLightSection(node));
            ContentRoot.Children.Add(Separator());
        }

        ContentRoot.Children.Add(BuildRendererSection(node));
        ContentRoot.Children.Add(BuildScriptSection(node));
        ContentRoot.Children.Add(BuildTagsSection(node));
        ContentRoot.Children.Add(BuildColliderSection(node));
        ContentRoot.Children.Add(BuildAddComponentButton());
    }

    // --- collider ---------------------------------------------------------

    private UIElement BuildColliderSection(SceneNode node)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };

        stack.Children.Add(new TextBlock
        {
            Text = "COLLIDER",
            Style = (Style)Application.Current.Resources["Text.Section"],
            Margin = new Thickness(0, 0, 0, 4),
        });

        var kinds = new[] { "None", "Box", "Sphere", "Capsule", "Mesh bounds" };
        var combo = new ComboBox
        {
            ItemsSource = kinds,
            SelectedIndex = Math.Clamp((int)node.Collider.Kind, 0, kinds.Length - 1),
            FontSize = 11.5,
            Margin = new Thickness(0, 0, 0, 4),
        };
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedIndex >= 0)
            {
                node.Collider.Kind = (ColliderKind)combo.SelectedIndex;
                RefreshInspector(node);
            }
        };
        stack.Children.Add(combo);

        if (node.Collider.Kind == ColliderKind.None)
        {
            stack.Children.Add(new TextBlock
            {
                Text = "No collider: physics and contacts ignore this object.",
                Style = (Style)Application.Current.Resources["Text.Faint"],
                TextWrapping = TextWrapping.Wrap,
            });
            return stack;
        }

        var c = node.Collider;
        stack.Children.Add(LabeledSlider("Size X", c.HalfX, 0.1f, 10f, v => c.HalfX = v));
        stack.Children.Add(LabeledSlider("Size Y", c.HalfY, 0.1f, 10f, v => c.HalfY = v));
        stack.Children.Add(LabeledSlider("Size Z", c.HalfZ, 0.1f, 10f, v => c.HalfZ = v));

        var staticRow = new Grid { Margin = new Thickness(0, 4, 0, 2) };
        staticRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LabelWidth) });
        staticRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        staticRow.Children.Add(new TextBlock
        {
            Text = "Static",
            Style = (Style)Application.Current.Resources["Text.Dim"],
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center,
        });
        var check = new CheckBox
        {
            IsChecked = c.IsStatic,
            VerticalAlignment = VerticalAlignment.Center,
        };
        check.Checked += (_, _) => c.IsStatic = true;
        check.Unchecked += (_, _) => c.IsStatic = false;
        check.SetValue(Grid.ColumnProperty, 1);
        staticRow.Children.Add(check);
        stack.Children.Add(staticRow);

        if (!c.IsStatic)
        {
            stack.Children.Add(LabeledSlider("Mass", c.Mass, 0.1f, 50f, v => c.Mass = v));
        }

        stack.Children.Add(new TextBlock
        {
            Text = c.Summary,
            Style = (Style)Application.Current.Resources["Text.Faint"],
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 2, 0, 0),
        });

        return stack;
    }

    // --- script component -------------------------------------------------

    private UIElement BuildScriptSection(SceneNode node)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };

        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var icon = new System.Windows.Shapes.Path
        {
            Style = (Style)Application.Current.Resources["Icon.Small"],
            Data = (Geometry)Application.Current.Resources["Icon.Script"],
            Width = 12,
            Height = 12,
            Margin = new Thickness(0, 0, 6, 0),
        };
        header.Children.Add(icon);

        var title = new TextBlock
        {
            Text = "NC Script",
            Style = (Style)Application.Current.Resources["Text.Section"],
            VerticalAlignment = VerticalAlignment.Center,
        };
        title.SetValue(Grid.ColumnProperty, 1);
        header.Children.Add(title);

        var clearButton = new Button
        {
            Content = "Clear",
            Style = (Style)Application.Current.Resources["Button.Toolbar"],
            FontSize = 10.5,
            Visibility = node.HasScript ? Visibility.Visible : Visibility.Collapsed,
        };
        clearButton.SetValue(Grid.ColumnProperty, 2);
        clearButton.Click += (_, _) =>
        {
            node.ScriptPath = string.Empty;
            RefreshInspector(node);
        };
        header.Children.Add(clearButton);

        stack.Children.Add(header);

        if (node.HasScript)
        {
            var row = new Grid { Margin = new Thickness(0, 4, 0, 2) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var pathBox = new TextBox
            {
                Text = node.ScriptPath,
                IsReadOnly = true,
                FontSize = 11,
                Padding = new Thickness(5, 3, 5, 3),
                ToolTip = node.ScriptPath,
            };
            row.Children.Add(pathBox);

            var openButton = new Button
            {
                Content = "Open",
                Style = (Style)Application.Current.Resources["Button.Toolbar"],
                FontSize = 10.5,
                Margin = new Thickness(4, 0, 0, 0),
            };
            openButton.SetValue(Grid.ColumnProperty, 1);
            openButton.Click += (_, _) => OpenScript(node);
            row.Children.Add(openButton);

            stack.Children.Add(row);

            var hint = new TextBlock
            {
                Text = "Runs during Play, driven by the native runtime.",
                Style = (Style)Application.Current.Resources["Text.Faint"],
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 0),
            };
            stack.Children.Add(hint);
        }
        else
        {
            var attach = new Button
            {
                Content = "Attach .nc script",
                Style = (Style)Application.Current.Resources["Button.Ghost"],
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(8, 5, 8, 5),
                Margin = new Thickness(0, 4, 0, 0),
            };
            attach.Click += (_, _) => PickScript(node);
            stack.Children.Add(attach);

            stack.Children.Add(new TextBlock
            {
                Text = "No script attached.",
                Style = (Style)Application.Current.Resources["Text.Faint"],
                Margin = new Thickness(0, 3, 0, 0),
            });
        }

        return stack;
    }

    // --- tags -------------------------------------------------------------

    private static UIElement BuildTagsSection(SceneNode node)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };

        stack.Children.Add(new TextBlock
        {
            Text = "TAGS",
            Style = (Style)Application.Current.Resources["Text.Section"],
            Margin = new Thickness(0, 0, 0, 4),
        });

        var box = new TextBox
        {
            Text = node.Tags,
            FontSize = 11.5,
            Padding = new Thickness(5, 3, 5, 3),
            ToolTip = "Comma separated, for example: coin, pickup",
        };
        box.TextChanged += (_, _) => node.Tags = box.Text;
        stack.Children.Add(box);

        stack.Children.Add(new TextBlock
        {
            Text = "Used by trigger(), collision(), exit() and for_each().",
            Style = (Style)Application.Current.Resources["Text.Faint"],
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 3, 0, 0),
        });

        return stack;
    }

    private void PickScript(SceneNode node)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Attach nc script",
            Filter = "nc script (*.nc)|*.nc|All files (*.*)|*.*",
            InitialDirectory = EditorState.Current.ProjectPath,
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        var relative = MakeProjectRelative(dialog.FileName);
        node.ScriptPath = relative;
        LogService.Info($"Script attached: {relative}");
        RefreshInspector(node);
    }

    private void OpenScript(SceneNode node)
    {
        var full = ResolveProjectPath(node.ScriptPath);
        if (!System.IO.File.Exists(full))
        {
            MessageBox.Show($"Script not found:\n{full}", "NC Script",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = full,
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            LogService.Warn($"Cannot open {full}: {ex.Message}");
        }
    }

    private static string MakeProjectRelative(string absolute)
    {
        var root = EditorState.Current.ProjectPath;
        if (string.IsNullOrWhiteSpace(root))
        {
            return System.IO.Path.GetFileName(absolute);
        }

        try
        {
            var relative = System.IO.Path.GetRelativePath(root, absolute);
            return relative.Replace('\\', '/');
        }
        catch
        {
            return System.IO.Path.GetFileName(absolute);
        }
    }

    private static string ResolveProjectPath(string relative)
    {
        if (System.IO.Path.IsPathRooted(relative))
        {
            return relative;
        }

        var root = EditorState.Current.ProjectPath;
        return string.IsNullOrWhiteSpace(root)
            ? relative
            : System.IO.Path.GetFullPath(System.IO.Path.Combine(root, relative));
    }

    private void RefreshInspector(SceneNode node)
    {
        // Rebuilding here happens inside a property-change handler; guard so a
        // nested change cannot re-enter the rebuild.
        if (_refreshing || !ReferenceEquals(EditorState.Current.SelectedNode, node))
        {
            return;
        }

        _refreshing = true;
        try
        {
            ShowNode(node);
        }
        finally
        {
            _refreshing = false;
        }
    }

    // --- renderer / material ----------------------------------------------

    private UIElement BuildRendererSection(SceneNode node)
    {
        var stack = new StackPanel();
        stack.Children.Add(SectionTitle("Mesh"));

        var meshItems = new[] { "None", "Cube", "Sphere", "Plane", "Cylinder", "Cone", "Torus" };
        var meshCombo = new ComboBox
        {
            ItemsSource = meshItems,
            SelectedIndex = Math.Clamp((int)node.Mesh, 0, meshItems.Length - 1),
            Margin = new Thickness(0, 2, 0, 6),
        };
        meshCombo.SelectionChanged += (_, _) =>
        {
            if (meshCombo.SelectedIndex >= 0)
            {
                node.Mesh = (MeshKind)meshCombo.SelectedIndex;
            }
        };
        stack.Children.Add(meshCombo);

        if (node.Mesh == MeshKind.None)
        {
            stack.Children.Add(new TextBlock
            {
                Text = "No mesh: the object shows as an editor gizmo only.",
                Style = (Style)Application.Current.Resources["Text.Faint"],
                TextWrapping = TextWrapping.Wrap,
            });
            return stack;
        }

        stack.Children.Add(SectionTitle("Material"));

        var m = node.Material;
        stack.Children.Add(ColorRow("Albedo", m.HexColor, hex => m.HexColor = hex));

        stack.Children.Add(LabeledSlider("Metallic", m.Metallic, 0, 1,
            v => m.Metallic = v));
        stack.Children.Add(LabeledSlider("Roughness", m.Roughness, 0, 1,
            v => m.Roughness = v));
        stack.Children.Add(LabeledSlider("Emissive", m.Emissive, 0, 4,
            v => m.Emissive = v));
        stack.Children.Add(LabeledSlider("Opacity", m.Opacity, 0.05f, 1,
            v => m.Opacity = v));

        return stack;
    }

    private UIElement BuildLightSection(SceneNode node)
    {
        var stack = new StackPanel();
        stack.Children.Add(SectionTitle("Light"));

        var types = new[] { "Directional", "Point", "Spot" };
        var typeCombo = new ComboBox
        {
            ItemsSource = types,
            SelectedIndex = Math.Clamp((int)node.Light.Type, 0, types.Length - 1),
            Margin = new Thickness(0, 2, 0, 6),
        };
        typeCombo.SelectionChanged += (_, _) =>
        {
            if (typeCombo.SelectedIndex >= 0)
            {
                node.Light.Type = (LightType)typeCombo.SelectedIndex;
            }
        };
        stack.Children.Add(typeCombo);

        var l = node.Light;
        stack.Children.Add(ColorRow("Color", l.HexColor, hex => l.HexColor = hex));
        stack.Children.Add(LabeledSlider("Intensity", l.Intensity, 0, 5, v => l.Intensity = v));

        if (l.Type != LightType.Directional)
        {
            stack.Children.Add(LabeledSlider("Range", l.Range, 1, 50, v => l.Range = v));
        }

        if (l.Type == LightType.Spot)
        {
            stack.Children.Add(LabeledSlider("Cone", l.SpotAngle, 5, 170, v => l.SpotAngle = v));
        }

        return stack;
    }

    private static UIElement ColorRow(string label, string hex, Action<string> set)
    {
        var row = new Grid { Margin = new Thickness(0, 2, 0, 4) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LabelWidth) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        row.Children.Add(new TextBlock
        {
            Text = label,
            Style = (Style)Application.Current.Resources["Text.Dim"],
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center,
        });

        var swatch = new Border
        {
            Width = 18,
            Height = 18,
            CornerRadius = new CornerRadius(3),
            BorderThickness = new Thickness(1),
            BorderBrush = (Brush)Application.Current.Resources["Brush.BorderLight"],
            Background = ParseHex(hex),
            Margin = new Thickness(2, 0, 6, 0),
        };
        swatch.SetValue(Grid.ColumnProperty, 1);
        row.Children.Add(swatch);

        var box = new TextBox
        {
            Text = hex,
            FontSize = 11.5,
            Padding = new Thickness(5, 3, 5, 3),
        };
        box.SetValue(Grid.ColumnProperty, 2);
        row.Children.Add(box);

        void Commit()
        {
            set(box.Text);
            swatch.Background = ParseHex(box.Text);
            box.Text = swatch.Background is SolidColorBrush b
                ? $"#{b.Color.R:X2}{b.Color.G:X2}{b.Color.B:X2}"
                : box.Text;
        }

        box.LostKeyboardFocus += (_, _) => Commit();
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                Commit();
                Keyboard.ClearFocus();
            }
        };

        return row;
    }

    private static Brush ParseHex(string hex)
    {
        try
        {
            var value = hex.TrimStart('#');
            if (value.Length == 6)
            {
                return new SolidColorBrush(Color.FromRgb(
                    Convert.ToByte(value[..2], 16),
                    Convert.ToByte(value.Substring(2, 2), 16),
                    Convert.ToByte(value.Substring(4, 2), 16)));
            }
        }
        catch
        {
            // Ignore malformed colours and keep the previous swatch.
        }

        return Brushes.Gray;
    }

    private static UIElement LabeledSlider(string label, float value, float min, float max,
        Action<float> set)
    {
        var panel = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LabelWidth) });
        panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });

        panel.Children.Add(new TextBlock
        {
            Text = label,
            Style = (Style)Application.Current.Resources["Text.Dim"],
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center,
        });

        var valueText = new TextBlock
        {
            Text = value.ToString("0.##", CultureInfo.InvariantCulture),
            Style = (Style)Application.Current.Resources["Text.Faint"],
            FontSize = 11,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var slider = new Slider
        {
            Minimum = min,
            Maximum = max,
            Value = Math.Clamp(value, min, max),
            Margin = new Thickness(2, 0, 6, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        slider.SetValue(Grid.ColumnProperty, 1);
        slider.ValueChanged += (_, e) =>
        {
            set((float)e.NewValue);
            valueText.Text = e.NewValue.ToString("0.##", CultureInfo.InvariantCulture);
        };

        valueText.SetValue(Grid.ColumnProperty, 2);

        panel.Children.Add(slider);
        panel.Children.Add(valueText);
        return panel;
    }

    // --- header -----------------------------------------------------------

    private UIElement BuildHeader(SceneNode node)
    {
        var panel = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        panel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var icon = new System.Windows.Shapes.Path
        {
            Style = (Style)Application.Current.Resources["Icon.Small"],
            Data = (Geometry)Application.Current.Resources[IconFor(node.Kind)],
            Width = 16,
            Height = 16,
            Margin = new Thickness(0, 0, 8, 0),
        };
        icon.SetValue(Grid.ColumnProperty, 0);
        panel.Children.Add(icon);

        var nameBox = new TextBox
        {
            Text = node.Name,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Padding = new Thickness(6, 4, 6, 4),
        };
        nameBox.SetValue(Grid.ColumnProperty, 1);
        nameBox.TextChanged += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(nameBox.Text))
            {
                node.Name = nameBox.Text;
            }
        };
        panel.Children.Add(nameBox);
        return panel;
    }

    private static string IconFor(SceneNodeKind kind) => kind switch
    {
        SceneNodeKind.Camera => "Icon.Camera",
        SceneNodeKind.Light => "Icon.Light",
        SceneNodeKind.Script => "Icon.Script",
        _ => "Icon.Cube",
    };

    // --- property blocks --------------------------------------------------

    private UIElement BuildTransform(SceneNode node)
    {
        var stack = new StackPanel();

        stack.Children.Add(SectionTitle("Transform"));

        stack.Children.Add(VectorRow("Position",
            () => node.PositionX, v => node.PositionX = v,
            () => node.PositionY, v => node.PositionY = v,
            () => node.PositionZ, v => node.PositionZ = v));

        stack.Children.Add(VectorRow("Rotation",
            () => node.RotationX, v => node.RotationX = v,
            () => node.RotationY, v => node.RotationY = v,
            () => node.RotationZ, v => node.RotationZ = v));

        stack.Children.Add(VectorRow("Scale",
            () => node.ScaleX, v => node.ScaleX = v,
            () => node.ScaleY, v => node.ScaleY = v,
            () => node.ScaleZ, v => node.ScaleZ = v));

        return stack;
    }

    private UIElement VectorRow(string label,
        Func<float> getX, Action<float> setX,
        Func<float> getY, Action<float> setY,
        Func<float> getZ, Action<float> setZ)
    {
        var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LabelWidth) });
        for (var i = 0; i < 3; i++)
        {
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        var title = new TextBlock
        {
            Text = label,
            Style = (Style)Application.Current.Resources["Text.Dim"],
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center,
        };
        row.Children.Add(title);

        row.Children.Add(NumberField(getX, setX, "X", 1));
        row.Children.Add(NumberField(getY, setY, "Y", 2));
        row.Children.Add(NumberField(getZ, setZ, "Z", 3));

        return row;
    }

    private static TextBox NumberField(Func<float> get, Action<float> set, string axis, int column)
    {
        var box = new TextBox
        {
            Text = get().ToString("0.###", CultureInfo.InvariantCulture),
            FontSize = 11.5,
            Margin = new Thickness(2, 0, 2, 0),
            Padding = new Thickness(5, 3, 5, 3),
        };
        box.SetValue(Grid.ColumnProperty, column);
        box.ToolTip = $"{axis} value";

        void Commit()
        {
            if (float.TryParse(box.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
            {
                set(value);
                box.Text = value.ToString("0.###", CultureInfo.InvariantCulture);
            }
            else
            {
                box.Text = get().ToString("0.###", CultureInfo.InvariantCulture);
            }
        }

        box.LostKeyboardFocus += (_, _) => Commit();
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                Commit();
                Keyboard.ClearFocus();
            }
        };
        return box;
    }

    private static UIElement SectionTitle(string text)
        => new TextBlock
        {
            Text = text,
            Style = (Style)Application.Current.Resources["Text.Section"],
            Margin = new Thickness(0, 6, 0, 4),
        };

    private static UIElement Separator()
        => new Border
        {
            Height = 1,
            Background = (Brush)Application.Current.Resources["Brush.Border"],
            Margin = new Thickness(0, 8, 0, 4),
        };

    private static UIElement BuildPlaceholder(string title, string hint)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 4, 0, 2) };

        stack.Children.Add(new TextBlock
        {
            Text = title,
            Style = (Style)Application.Current.Resources["Text.Section"],
            Margin = new Thickness(0, 2, 0, 3),
        });

        stack.Children.Add(new TextBlock
        {
            Text = hint,
            Style = (Style)Application.Current.Resources["Text.Faint"],
            Margin = new Thickness(0, 0, 0, 2),
        });

        return stack;
    }

    private UIElement BuildAddComponentButton()
    {
        var button = new Button
        {
            Content = "Add Component",
            Style = (Style)Application.Current.Resources["Button.Ghost"],
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(10, 6, 10, 6),
            Margin = new Thickness(0, 12, 0, 0),
            Opacity = 0.85,
        };
        button.Click += (_, _) => MessageBox.Show(
            "The component browser is not implemented yet.",
            "Add Component", MessageBoxButton.OK, MessageBoxImage.Information);
        return button;
    }
}
