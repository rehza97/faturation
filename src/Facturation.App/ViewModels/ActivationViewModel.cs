using System;
using System.Threading.Tasks;
using Facturation.App.Services.Client;

namespace Facturation.App.ViewModels;

/// <summary>
/// The very first screen of a new installation: the activation key. Nothing else opens before the server accepted it; then the shop is
/// created, or restored from a backup. The key itself is handled by <see cref="LicenceViewModel"/>, as on the owner's licence screen.
/// </summary>
public sealed class ActivationViewModel : ViewModelBase
{
    private readonly Func<Task> _activated;

    /// <summary>Creates the screen.</summary>
    /// <param name="client">The link to the service.</param>
    /// <param name="activated">Called once this PC is activated.</param>
    public ActivationViewModel(IServiceClient client, Func<Task> activated)
    {
        _activated = activated;
        Licence = new LicenceViewModel(client, GoOnAsync);
    }

    /// <summary>The key, the address of the server when it is unknown, and the button.</summary>
    public LicenceViewModel Licence { get; }

    /// <summary>Reads whether the address of the server is known.</summary>
    public Task LoadAsync() => Licence.LoadAsync();

    private Task GoOnAsync() => Licence.IsActivated ? _activated() : Task.CompletedTask;
}
