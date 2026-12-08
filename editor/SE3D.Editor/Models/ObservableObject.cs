using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace SE3D.Editor.Models;

/// <summary>
/// Minimal INotifyPropertyChanged base.
///
/// Kept in its own file so non-UI consumers (the visual block model, the
/// verification tool) can use it without pulling in WPF types.
/// </summary>
public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(name);
        return true;
    }
}
