using System;
using System.Threading.Tasks;
using Facturation.App.Resources;
using Facturation.App.Services;
using Facturation.App.Services.Client;
using Facturation.App.ViewModels;
using Facturation.Contracts.Rpc;
using Facturation.Tests.Support;
using Xunit;

namespace Facturation.Tests.App;

/// <summary>The licence and update screens, and what the main window says about them.</summary>
[Collection("ShopBook")]
public sealed class LicenceScreensTests : IDisposable
{
    private readonly FakeServiceClient _client = new();
    private int _quits;

    public void Dispose() => Access.SaleRefusal = null;

    private static LicenceInfo Info(string phase, string block = "None", int? days = null, string address = "https://cloud.test", string refusal = null) =>
        new() { Phase = phase, Block = block, DaysLeft = days, ServerAddress = address, IsActivated = phase is not ("Trial" or "Tester" or "TrialOver"), PlanName = "Pro", RefusalCode = refusal };

    private static ClientResult<LicenceInfo> Ok(LicenceInfo info) => ClientResult<LicenceInfo>.Success(info);

    private async Task<ShellViewModel> SignedInAsync()
    {
        var shell = new ShellViewModel(_client, delay: _ => Task.CompletedTask, quit: () => _quits++);
        await shell.StartAsync();
        var signIn = Assert.IsType<SignInViewModel>(shell.Content);
        signIn.Username = "boss";
        signIn.Secret = "x";
        await signIn.SignInCommand.ExecuteAsync();
        return shell;
    }

    private async Task<LicenceViewModel> OpenAsync()
    {
        var screen = new LicenceViewModel(_client, () => Task.CompletedTask);
        await screen.LoadAsync();
        return screen;
    }

    [Fact]
    public async Task The_address_is_only_asked_while_it_is_unknown()
    {
        _client.LicenceResult = Ok(Info("Trial", days: 12, address: null));
        var screen = await OpenAsync();
        Assert.Contains("12", screen.StateText);
        screen.Key = " key ";
        Assert.True(screen.NeedsAddress);
        Assert.False(screen.ActivateCommand.CanExecute(null));
        screen.ServerAddress = "https://cloud.test";
        _client.LicenceActionResult = Ok(Info("Active"));
        await screen.ActivateCommand.ExecuteAsync();
        Assert.Equal(("key", "https://cloud.test"), (_client.Activations[0].Key, _client.Activations[0].ServerAddress));
        Assert.Equal((string.Empty, false, true), (screen.Key, screen.NeedsAddress, screen.IsActivated));
        Assert.Equal((Texts.Get("Licence.Done"), null), (screen.DoneText, screen.Message));
    }

    [Fact]
    public async Task A_refused_key_stays_to_be_corrected()
    {
        _client.LicenceResult = Ok(Info("Trial", days: 12));
        _client.LicenceActionResult = ClientResult<LicenceInfo>.Failure(LicenceErrors.KeyInvalid);
        var screen = await OpenAsync();
        screen.Key = "wrong";
        await screen.ActivateCommand.ExecuteAsync();
        Assert.Equal(("wrong", ErrorTexts.For(LicenceErrors.KeyInvalid)), (screen.Key, screen.Message));
    }

    [Fact]
    public async Task A_pc_is_released_only_after_the_box_is_ticked()
    {
        var screen = await OpenAsync();
        await screen.ReleaseCommand.ExecuteAsync();
        Assert.Equal(0, _client.Releases);
        screen.IsReleaseConfirmed = true;
        await screen.ReleaseCommand.ExecuteAsync();
        Assert.Equal(1, _client.Releases);
    }

    [Theory]
    [InlineData("Active", "None", null, false)]
    [InlineData("Grace", "None", 3, false)]
    [InlineData("TrialOver", "Selling", null, true)]
    [InlineData("Ended", "Writing", null, true)]
    public async Task The_main_window_warns_and_keeps_new_sales_closed(string phase, string block, int? days, bool isRefused)
    {
        _client.LicenceResult = Ok(Info(phase, block, days));
        var shell = await SignedInAsync();
        Assert.Equal(phase == "Active", shell.LicenceText.Length == 0);
        Assert.Equal(isRefused, Access.SaleRefusal != null);
        await shell.SignOutCommand.ExecuteAsync();
        Assert.Null(Access.SaleRefusal);
    }

    [Fact]
    public void Every_phase_has_its_sentences()
    {
        foreach (var phase in Enum.GetNames(typeof(Facturation.Core.Domain.Licensing.LicencePhase)))
        {
            var info = Info(phase, days: phase is "Trial" or "Tester" or "EndingSoon" or "CheckNeeded" or "Grace" ? 4 : null, refusal: LicenceErrors.Suspended);
            Assert.DoesNotContain("[", LicenceTexts.State(info) + LicenceTexts.Note(info, true));
            Assert.DoesNotContain("{0}", LicenceTexts.State(info) + LicenceTexts.Note(info, true));
        }
    }

    [Fact]
    public async Task An_urgent_update_opens_by_itself_and_an_ordinary_one_is_only_mentioned()
    {
        _client.Updates.Clear();
        _client.Updates.Enqueue(new UpdateInfo { CurrentVersion = "1.0.0", NewVersion = "1.1.0", Step = UpdateSteps.Available });
        var shell = await SignedInAsync();
        Assert.IsType<HomeViewModel>(shell.Content);
        Assert.Contains("1.1.0", shell.UpdateText);

        _client.Updates.Peek().IsMandatory = true;
        Assert.IsType<UpdateViewModel>((await SignedInAsync()).Content);
    }

    [Fact]
    public async Task The_program_closes_only_when_the_installer_starts()
    {
        UpdateInfo Step(string step, string error = null) => new() { CurrentVersion = "1.0.0", NewVersion = "1.1.0", Step = step, ErrorCode = error };
        _client.Updates.Clear();
        foreach (var step in new[] { Step(UpdateSteps.Available), Step(UpdateSteps.Downloading), Step(UpdateSteps.Available, UpdateErrors.DownloadFailed), Step(UpdateSteps.Downloading), Step(UpdateSteps.BackingUp), Step(UpdateSteps.Installing) })
        {
            _client.Updates.Enqueue(step);
        }

        var screen = new UpdateViewModel(_client, _ => Task.CompletedTask, () => _quits++);
        await screen.LoadAsync();
        await screen.InstallCommand.ExecuteAsync();
        Assert.Equal((0, ErrorTexts.For(UpdateErrors.DownloadFailed)), (_quits, screen.Message));
        await screen.InstallCommand.ExecuteAsync();
        Assert.Equal(1, _quits);
    }
}
