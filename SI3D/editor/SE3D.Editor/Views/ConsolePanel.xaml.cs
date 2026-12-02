using System.Windows;
using System.Windows.Controls;
using SE3D.Editor.Models;
using SE3D.Editor.Services;

namespace SE3D.Editor.Views;

public partial class ConsolePanel : UserControl
{
    public ConsolePanel()
    {
        InitializeComponent();
        LogList.ItemsSource = LogService.Entries;
        LogService.Entries.CollectionChanged += (_, _) =>
        {
            if (LogList.Items.Count > 0)
            {
                LogList.ScrollIntoView(LogList.Items[^1]);
            }
        };
    }

    private void OnClearClicked(object sender, RoutedEventArgs e)
    {
        LogService.Entries.Clear();
    }
}
