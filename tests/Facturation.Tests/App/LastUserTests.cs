using System.IO;
using System.Threading.Tasks;
using Facturation.App.Services;
using Facturation.App.ViewModels;
using Facturation.Tests.Support;
using Xunit;

namespace Facturation.Tests.App;

/// <summary>The name of the last person who signed in.</summary>
public sealed class LastUserTests
{
    [Fact]
    public async Task The_name_is_there_at_the_next_start_and_a_failed_sign_in_keeps_nothing()
    {
        var file = Path.Combine(TempFolder.Create(), "not-there-yet", "last-user.txt");
        var client = new FakeServiceClient();
        var shell = new ShellViewModel(client, delay: _ => Task.CompletedTask, lastUser: new LastUser(file, new RecordingLog()));
        await shell.StartAsync();
        var signIn = (SignInViewModel)shell.Content;
        Assert.Empty(signIn.Username);

        var good = client.SignInResult;
        client.SignInResult = Facturation.App.Services.Client.ClientResult<Facturation.Contracts.Rpc.SignInInfo>.Failure("invalid_credentials");
        (signIn.Username, signIn.Secret) = ("amine", "0000");
        await signIn.SignInCommand.ExecuteAsync();
        Assert.False(File.Exists(file));

        client.SignInResult = good;
        (signIn.Username, signIn.Secret) = ("amine", "7391");
        await signIn.SignInCommand.ExecuteAsync();
        await shell.SignOutCommand.ExecuteAsync();
        Assert.Equal(good.Value.Username, ((SignInViewModel)shell.Content).Username);
        Assert.Equal(good.Value.Username, File.ReadAllText(file));
    }
}
