using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Facturation.App.ViewModels;

/// <summary>
/// The small base every view-model starts from (hand-written on purpose, see ADR 0003). A screen binds to properties; when a property
/// changes it calls <see cref="Set{T}"/> so the screen updates itself.
/// </summary>
public abstract class ViewModelBase : INotifyPropertyChanged
{
    /// <inheritdoc />
    public event PropertyChangedEventHandler PropertyChanged;

    /// <summary>Stores <paramref name="value"/> and tells the screen, but only if it really changed. Returns true when it changed.</summary>
    protected bool Set<T>(ref T field, T value, [CallerMemberName] string name = null)
    {
        if (Equals(field, value))
        {
            return false;
        }

        field = value;
        Raise(name);
        return true;
    }

    /// <summary>Tells the screen that <paramref name="name"/> changed.</summary>
    protected void Raise([CallerMemberName] string name = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
