using Facturation.App.Resources;

namespace Facturation.App.ViewModels;

/// <summary>The waiting screen shown while the App is looking for the service. It retries by itself; there is nothing to press.</summary>
public sealed class ConnectionProblemViewModel : ViewModelBase
{
    /// <summary>The headline.</summary>
    public string Title => Texts.Get("Connect.Unreachable.Title");

    /// <summary>The explanation.</summary>
    public string Body => Texts.Get("Connect.Unreachable.Body");
}

/// <summary>Shown when this App and the installed service cannot work together (tests E63 E128). The person is told to update.</summary>
public sealed class IncompatibleViewModel : ViewModelBase
{
    /// <summary>Creates the screen with the two versions to show.</summary>
    public IncompatibleViewModel(int appVersion, int minimumVersion)
    {
        Body = Texts.Format("Incompatible.Body", appVersion, minimumVersion);
    }

    /// <summary>The headline.</summary>
    public string Title => Texts.Get("Incompatible.Title");

    /// <summary>The explanation with both versions.</summary>
    public string Body { get; }
}

/// <summary>The home screen after sign-in. Today it only greets; the sales, stock and customer areas are added to it feature by feature.</summary>
public sealed class HomeViewModel : ViewModelBase
{
    /// <summary>Creates the screen.</summary>
    public HomeViewModel(string username, string role)
    {
        Welcome = Texts.Format("Home.Welcome", username);
        RoleLine = Texts.Format("Home.Role", RoleNames.For(role));
    }

    /// <summary>"Bonjour &lt;name&gt;".</summary>
    public string Welcome { get; }

    /// <summary>The person's role in words.</summary>
    public string RoleLine { get; }

    /// <summary>A note that the working areas are not there yet.</summary>
    public string Placeholder => Texts.Get("Home.Placeholder");
}

/// <summary>The French word for a role.</summary>
public static class RoleNames
{
    /// <summary>The word for <c>Owner</c>, <c>Manager</c> or <c>Cashier</c>; any other value is returned as it is.</summary>
    public static string For(string role)
    {
        var text = Texts.Get("Role." + role);
        return text.StartsWith("[") ? role : text;
    }
}
