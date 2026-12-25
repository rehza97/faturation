namespace Facturation.Contracts.Rpc;

/// <summary>Why something about the licence was refused. Each has a sentence in the screens' texts (<c>Err.&lt;code&gt;</c>). The names with "license" come from the server.</summary>
public static class LicenceErrors
{
    /// <summary>The licence no longer allows new sales.</summary>
    public const string BlocksSelling = "licence_blocks_selling";

    /// <summary>The licence no longer allows any change.</summary>
    public const string BlocksWriting = "licence_blocks_writing";

    /// <summary>No server address is known yet.</summary>
    public const string AddressMissing = "server_address_missing";

    /// <summary>The typed server address cannot be used.</summary>
    public const string AddressInvalid = "server_address_invalid";

    /// <summary>The server cannot be reached.</summary>
    public const string Unreachable = "server_unreachable";

    /// <summary>The server refused without a reason this program knows.</summary>
    public const string Refused = "server_refused";

    /// <summary>The server's answer is not signed as it must be, or belongs to another PC.</summary>
    public const string AnswerInvalid = "server_answer_invalid";

    /// <summary>This PC is not activated.</summary>
    public const string NotActivated = "not_activated";

    /// <summary>The key is wrong.</summary>
    public const string KeyInvalid = "invalid_activation";

    /// <summary>All places of the licence are taken.</summary>
    public const string NoSeat = "seat_limit_reached";

    /// <summary>This PC belongs to another licence.</summary>
    public const string ActiveElsewhere = "installation_active_elsewhere";

    /// <summary>The licence is suspended.</summary>
    public const string Suspended = "license_suspended";

    /// <summary>The licence was cancelled.</summary>
    public const string Revoked = "license_revoked";

    /// <summary>The server does not recognise this PC.</summary>
    public const string DeviceUnknown = "invalid_device";

    /// <summary>This PC was released from the licence.</summary>
    public const string DeviceRevoked = "device_revoked";
}

/// <summary>The licence of this PC, for the screens.</summary>
public sealed class LicenceInfo
{
    /// <summary>Where it stands: <c>Trial</c>, <c>TrialOver</c>, <c>Active</c>, <c>EndingSoon</c>, <c>CheckNeeded</c>, <c>Grace</c>, <c>Ended</c>, <c>CheckOverdue</c> or <c>SwitchedOff</c>.</summary>
    public string Phase { get; set; }

    /// <summary>What is blocked: <c>None</c>, <c>Selling</c> or <c>Writing</c>.</summary>
    public string Block { get; set; }

    /// <summary>The days left before the next step, or null.</summary>
    public int? DaysLeft { get; set; }

    /// <summary>True when this PC is activated.</summary>
    public bool IsActivated { get; set; }

    /// <summary>The name of the plan, or null.</summary>
    public string PlanName { get; set; }

    /// <summary>The end date, local time, or null.</summary>
    public string EndsAt { get; set; }

    /// <summary>When the server last confirmed the licence, local time, or null.</summary>
    public string ConfirmedAt { get; set; }

    /// <summary>Why the server refused this PC, or null.</summary>
    public string RefusalCode { get; set; }

    /// <summary>The address of the server, or null when none is known.</summary>
    public string ServerAddress { get; set; }
}

/// <summary>Activates this PC.</summary>
public sealed class ActivateLicenceBody
{
    /// <summary>The activation key.</summary>
    public string Key { get; set; }

    /// <summary>The address of the server; only read while none is known.</summary>
    public string ServerAddress { get; set; }
}
