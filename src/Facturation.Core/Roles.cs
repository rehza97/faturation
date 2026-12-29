namespace Facturation.Core;

/// <summary>What a signed-in person is allowed to do. See the permission table in the blueprint (section 4).</summary>
public enum Role
{
    /// <summary>A tax inspector: sees everything the shop did and changes nothing. The lowest role, so no command is open to it by accident.</summary>
    Inspector,

    /// <summary>Sells, takes payments, opens and closes their own cash drawer.</summary>
    Cashier,

    /// <summary>Everything a cashier does, plus approving refunds, stock corrections and incidents.</summary>
    Manager,

    /// <summary>Everything, including users, devices, backups and recovery.</summary>
    Owner,
}

/// <summary>The life cycle of an invoice or credit note (blueprint section 10).</summary>
public enum DocumentState
{
    /// <summary>Still editable; has no number and no effect on stock or accounts.</summary>
    Draft,

    /// <summary>Final. Frozen forever; corrections are made with a credit note.</summary>
    Issued,

    /// <summary>Abandoned draft, kept only for the audit trail.</summary>
    Discarded,
}

/// <summary>The physical state of stock. Only <see cref="Available"/> can be sold (blueprint section 7A).</summary>
public enum StockCondition
{
    /// <summary>Good stock that can be sold.</summary>
    Available,

    /// <summary>Returned or suspect goods waiting for a manager to decide what to do with them.</summary>
    Quarantine,

    /// <summary>Confirmed damaged. Never sellable.</summary>
    Damaged,

    /// <summary>Past its expiry date. Never sellable.</summary>
    Expired,
}
