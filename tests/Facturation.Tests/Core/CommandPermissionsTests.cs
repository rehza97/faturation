using Facturation.Core;
using Facturation.Core.Security;
using Xunit;

namespace Facturation.Tests.Core;

/// <summary>The permission table: a higher role keeps every right of the lower ones, and what is not listed is refused.</summary>
public class CommandPermissionsTests
{
    private static readonly CommandPermissions Table = new CommandPermissions()
        .Allow("RecordPayment", Role.Cashier)
        .Allow("ApproveRefund", Role.Manager)
        .Allow("ManageUsers", Role.Owner);

    [Theory]
    [InlineData(Role.Cashier, "RecordPayment", true)]
    [InlineData(Role.Manager, "RecordPayment", true)]
    [InlineData(Role.Owner, "RecordPayment", true)]
    [InlineData(Role.Cashier, "ApproveRefund", false)]
    [InlineData(Role.Manager, "ApproveRefund", true)]
    [InlineData(Role.Owner, "ApproveRefund", true)]
    [InlineData(Role.Cashier, "ManageUsers", false)]
    [InlineData(Role.Manager, "ManageUsers", false)]
    [InlineData(Role.Owner, "ManageUsers", true)]
    public void E117_each_role_gets_exactly_its_rights(Role role, string command, bool expected)
    {
        Assert.Equal(expected, Table.IsAllowed(role, command));
    }

    [Theory]
    [InlineData(Role.Cashier)]
    [InlineData(Role.Manager)]
    [InlineData(Role.Owner)]
    public void A_command_that_is_not_listed_is_refused_for_everyone(Role role)
    {
        Assert.False(Table.IsAllowed(role, "SomethingNew"));
    }
}
