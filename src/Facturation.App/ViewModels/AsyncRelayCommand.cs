using System;
using System.Threading.Tasks;
using System.Windows.Input;

namespace Facturation.App.ViewModels;

/// <summary>
/// A button action that talks to the service. While it runs the button is disabled, so a nervous double click can never send the
/// same request twice (tests E121 E122). It can also be awaited directly, which is how tests drive it.
/// </summary>
public sealed class AsyncRelayCommand : ICommand
{
    private readonly Func<object, Task> _run;
    private readonly Func<object, bool> _canRun;

    /// <summary>Creates the command. <paramref name="canRun"/> may be null (always allowed).</summary>
    public AsyncRelayCommand(Func<object, Task> run, Func<object, bool> canRun = null)
    {
        _run = run;
        _canRun = canRun;
    }

    /// <inheritdoc />
    public event EventHandler CanExecuteChanged;

    /// <summary>True while the action is running.</summary>
    public bool IsRunning { get; private set; }

    /// <inheritdoc />
    public bool CanExecute(object parameter) => !IsRunning && (_canRun == null || _canRun(parameter));

    /// <summary>Starts the action from a button. Errors that nobody handled reach the application's last-resort handler.</summary>
    public async void Execute(object parameter) => await ExecuteAsync(parameter);

    /// <summary>Runs the action and completes when it is finished. Does nothing if the command is not allowed right now.</summary>
    public async Task ExecuteAsync(object parameter = null)
    {
        if (!CanExecute(parameter))
        {
            return;
        }

        IsRunning = true;
        Refresh();
        try
        {
            await _run(parameter);
        }
        finally
        {
            IsRunning = false;
            Refresh();
        }
    }

    /// <summary>Tells the buttons to ask again whether they are allowed.</summary>
    public void Refresh() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
