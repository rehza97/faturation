using System;
using System.Windows.Input;

namespace Facturation.App.ViewModels;

/// <summary>A button action that runs at once (no waiting on the service).</summary>
public sealed class RelayCommand : ICommand
{
    private readonly Action<object> _run;
    private readonly Func<object, bool> _canRun;

    /// <summary>Creates the command. <paramref name="canRun"/> may be null (always allowed).</summary>
    public RelayCommand(Action<object> run, Func<object, bool> canRun = null)
    {
        _run = run;
        _canRun = canRun;
    }

    /// <inheritdoc />
    public event EventHandler CanExecuteChanged;

    /// <inheritdoc />
    public bool CanExecute(object parameter) => _canRun == null || _canRun(parameter);

    /// <inheritdoc />
    public void Execute(object parameter) => _run(parameter);

    /// <summary>Tells the buttons to ask again whether they are allowed.</summary>
    public void Refresh() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
