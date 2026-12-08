using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using SE3D.Editor.Models;
using SE3D.Editor.Services;

namespace SE3D.Editor.Views;

public partial class HierarchyPanel : UserControl
{
    private readonly ObservableCollection<SceneNode> _source;
    private bool _syncingSelection;

    public HierarchyPanel()
    {
        InitializeComponent();

        _source = EditorState.Current.SceneRoot;
        RebuildTree();

        EditorState.Current.SelectionChanged += OnSelectionChanged;

        // Rebuild on every structural change, independent of window Loaded order.
        EditorState.Current.SceneChanged += RebuildTree;
    }

    private void RebuildTree()
    {
        SceneTree.Items.Clear();
        foreach (var node in _source)
        {
            SceneTree.Items.Add(CreateItem(node));
        }
    }

    private static TreeViewItem CreateItem(SceneNode node)
    {
        var header = BuildHeader(node);
        var item = new TreeViewItem
        {
            Header = header.Panel,
            Tag = node,
            IsExpanded = node.IsExpanded,
        };

        // Keep the tree label and active-state opacity in sync with the model.
        node.PropertyChanged += (_, e) =>
        {
            switch (e.PropertyName)
            {
                case nameof(SceneNode.Name):
                    header.Label.Text = node.Name;
                    break;
                case nameof(SceneNode.IsActive):
                    header.Label.Opacity = node.IsActive ? 1.0 : 0.45;
                    header.Icon.Opacity = node.IsActive ? 1.0 : 0.4;
                    break;
            }
        };

        item.Expanded += (_, _) => node.IsExpanded = true;
        item.Collapsed += (_, _) => node.IsExpanded = false;

        foreach (var child in node.Children)
        {
            item.Items.Add(CreateItem(child));
        }

        return item;
    }

    private static (StackPanel Panel, TextBlock Label, System.Windows.Shapes.Path Icon) BuildHeader(SceneNode node)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };

        var icon = new System.Windows.Shapes.Path
        {
            Style = (Style)Application.Current.Resources["Icon.Small"],
            Data = (System.Windows.Media.Geometry)Application.Current.Resources[IconFor(node.Kind)],
            Width = 12,
            Height = 12,
            Margin = new Thickness(3, 0, 6, 0),
            Opacity = node.IsActive ? 1.0 : 0.4,
        };

        var label = new TextBlock
        {
            Text = node.Name,
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = 12,
            Opacity = node.IsActive ? 1.0 : 0.45,
        };

        panel.Children.Add(icon);
        panel.Children.Add(label);
        return (panel, label, icon);
    }

    private static string IconFor(SceneNodeKind kind) => kind switch
    {
        SceneNodeKind.Camera => "Icon.Camera",
        SceneNodeKind.Light => "Icon.Light",
        SceneNodeKind.Script => "Icon.Script",
        _ => "Icon.Cube",
    };

    private void OnSelectionChanged(SceneNode? node)
    {
        // Reflect external selection (e.g. viewport click) in the tree.
        // Guarded: assigning IsSelected raises the tree's own selection event,
        // which calls back into EditorState.Select. Without this flag that
        // round trip can recurse and overflow the stack.
        if (node is null || _syncingSelection)
        {
            return;
        }

        var item = FindItem(SceneTree.Items, node);
        if (item is null || ReferenceEquals(SceneTree.SelectedItem, item))
        {
            return;
        }

        _syncingSelection = true;
        try
        {
            item.IsSelected = true;
        }
        finally
        {
            _syncingSelection = false;
        }
    }

    private static TreeViewItem? FindItem(ItemCollection items, SceneNode node)
    {
        foreach (var entry in items)
        {
            if (entry is not TreeViewItem item)
            {
                continue;
            }

            if (ReferenceEquals(item.Tag, node))
            {
                return item;
            }

            var nested = FindItem(item.Items, node);
            if (nested is not null)
            {
                return nested;
            }
        }

        return null;
    }

    private void OnTreeSelectionChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (_syncingSelection)
        {
            return;
        }

        if (e.NewValue is TreeViewItem { Tag: SceneNode node })
        {
            EditorState.Current.Select(node);
        }
    }

    private void OnSearchTextChanged(object sender, TextChangedEventArgs e)
    {
        var query = SearchBox.Text.Trim();
        SearchPlaceholder.Visibility = string.IsNullOrEmpty(SearchBox.Text)
            ? Visibility.Visible
            : Visibility.Collapsed;

        RebuildTree();

        if (query.Length == 0)
        {
            return;
        }

        Filter(SceneTree.Items, query.ToLowerInvariant());
    }

    private static bool Filter(ItemCollection items, string query)
    {
        var anyVisible = false;
        foreach (var entry in items)
        {
            if (entry is not TreeViewItem item)
            {
                continue;
            }

            var node = item.Tag as SceneNode;
            var childVisible = Filter(item.Items, query);
            var selfVisible = node is not null &&
                              node.Name.Contains(query, StringComparison.OrdinalIgnoreCase);

            var visible = selfVisible || childVisible;
            item.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (childVisible)
            {
                item.IsExpanded = true;
            }

            anyVisible |= visible;
        }

        return anyVisible;
    }
}
