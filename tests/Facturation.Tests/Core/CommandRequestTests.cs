using System;
using Facturation.Core;
using Facturation.Core.Commands;
using Xunit;

namespace Facturation.Tests.Core;

/// <summary>
/// The retry check compares a fingerprint of the command's name and content (test E18).
/// These tests pin down exactly what the fingerprint does and does not tolerate.
/// </summary>
public class CommandRequestTests
{
    private static readonly ActorContext Actor = new(Guid.NewGuid(), Role.Cashier);

    private static CommandRequest Make(string name, string payload, Guid? id = null, Guid? device = null) =>
        new(id ?? Guid.NewGuid(), Guid.NewGuid(), device ?? Guid.NewGuid(), Actor, name, payload);

    [Fact]
    public void The_same_name_and_content_always_give_the_same_fingerprint()
    {
        Assert.Equal(Make("Pay", "{\"amount\":5000}").RequestHash(), Make("Pay", "{\"amount\":5000}").RequestHash());
    }

    [Fact]
    public void The_fingerprint_does_not_depend_on_who_or_where_those_are_compared_separately()
    {
        var one = Make("Pay", "x", Guid.NewGuid(), Guid.NewGuid());
        var other = Make("Pay", "x", Guid.NewGuid(), Guid.NewGuid());

        Assert.Equal(one.RequestHash(), other.RequestHash());
    }

    [Fact]
    public void A_different_amount_a_different_name_or_a_missing_payload_changes_the_fingerprint()
    {
        var original = Make("Pay", "{\"amount\":5000}").RequestHash();

        Assert.NotEqual(original, Make("Pay", "{\"amount\":5001}").RequestHash());
        Assert.NotEqual(original, Make("Refund", "{\"amount\":5000}").RequestHash());
        Assert.NotEqual(original, Make("Pay", string.Empty).RequestHash());
    }

    [Fact]
    public void A_missing_payload_is_the_same_as_an_empty_one()
    {
        Assert.Equal(Make("Ping", null).RequestHash(), Make("Ping", string.Empty).RequestHash());
    }

    [Fact]
    public void The_fingerprint_is_exact_text_so_the_sender_must_always_write_the_same_form()
    {
        // A different key order or extra space is a DIFFERENT request as far as the retry check is concerned.
        // That is why the App must serialise each command one fixed way (BACKLOG).
        Assert.NotEqual(Make("Pay", "{\"a\":1,\"b\":2}").RequestHash(), Make("Pay", "{\"b\":2,\"a\":1}").RequestHash());
        Assert.NotEqual(Make("Pay", "{\"a\":1}").RequestHash(), Make("Pay", "{\"a\": 1}").RequestHash());
    }

    [Fact]
    public void A_secret_travelling_with_the_command_is_not_part_of_the_fingerprint()
    {
        var withOne = new CommandRequest(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Actor, "CreateUser", "{}", "secret-one");
        var withOther = new CommandRequest(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Actor, "CreateUser", "{}", "secret-two");

        Assert.Equal(withOne.RequestHash(), withOther.RequestHash());
        Assert.DoesNotContain("secret", withOne.RequestHash());
    }
}
