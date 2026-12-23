namespace Facturation.Contracts.Rpc;

/// <summary>Everything a screen can ask the service to do. The service refuses any other name (a fixed list, not open-ended).</summary>
public static class RpcOperations
{
    /// <summary>Greeting: versions and whether the first-run setup is needed. Needs no sign-in.</summary>
    public const string Hello = "Hello";

    /// <summary>Creates the shop and its owner on a brand-new installation. Needs no sign-in, works once.</summary>
    public const string FirstRun = "FirstRun";

    /// <summary>Checks a name and a password or PIN and starts a session.</summary>
    public const string SignIn = "SignIn";

    /// <summary>Ends the session.</summary>
    public const string SignOut = "SignOut";

    /// <summary>Runs one change to shop data (it goes through the safe-save gate).</summary>
    public const string Command = "Command";

    /// <summary>Lists the users. Owner only.</summary>
    public const string ListUsers = "ListUsers";

    /// <summary>Shows the recovery code that has not been confirmed as saved yet. Owner only.</summary>
    public const string GetRecoveryCode = "GetRecoveryCode";

    /// <summary>The owner confirms the recovery code was written down; the service forgets its stored copy. Owner only.</summary>
    public const string ConfirmRecoverySaved = "ConfirmRecoverySaved";

    /// <summary>Lists the products with their stock on hand. Any signed-in role.</summary>
    public const string ListProducts = "ListProducts";

    /// <summary>Lists the customers. Any signed-in role; the private notes are filled only for a manager or the owner.</summary>
    public const string ListCustomers = "ListCustomers";
}
