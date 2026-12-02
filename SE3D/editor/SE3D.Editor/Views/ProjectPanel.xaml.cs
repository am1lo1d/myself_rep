using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SE3D.Editor.Views;

public partial class ProjectPanel : UserControl
{
    public ProjectPanel()
    {
        InitializeComponent();
        AssetsList.ItemsSource = Assets;

        SearchBox.TextChanged += (_, _) =>
        {
            SearchPlaceholder.Visibility = string.IsNullOrEmpty(SearchBox.Text)
                ? Visibility.Visible
                : Visibility.Collapsed;
        };
    }

    private sealed class AssetItem
    {
        public string Name { get; init; } = string.Empty;
        public Geometry Icon { get; init; } = null!;
    }

    private readonly List<AssetItem> Assets = new()
    {
        new AssetItem { Name = "SampleScene", Icon = Geometry("Icon.Cube") },
        new AssetItem { Name = "Materials", Icon = Geometry("Icon.Grid") },
        new AssetItem { Name = "Scripts", Icon = Geometry("Icon.Script") },
        new AssetItem { Name = "Player.prefab", Icon = Geometry("Icon.Layers") },
        new AssetItem { Name = "Ground.mat", Icon = Geometry("Icon.Grid") },
    };

    private static Geometry Geometry(string key)
        => (Geometry)Application.Current.Resources[key];
}
