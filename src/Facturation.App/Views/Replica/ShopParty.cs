using System;
using System.Collections.ObjectModel;

namespace Facturation.App.Views.Replica;

/// <summary>A client or supplier as the screens show it. There is one object per person, so a new balance is seen in every open window. Only the service changes what is saved.</summary>
public sealed class ShopParty
{
    /// <summary>The walk-in client: no name, no credit.</summary>
    public static readonly ShopParty Anonymous = new("_Anonyme", 0m);

    /// <summary>The entry that stands for the first stock of the shop: it is not a real supplier.</summary>
    public static readonly ShopParty OpeningStock = new("Stock initial", 0m);

    /// <summary>The clients. The first is the walk-in client. A balance above zero is money the shop owes the client, below zero is the client's debt.</summary>
    public static readonly ObservableCollection<ShopParty> Clients = new() { Anonymous };

    /// <summary>The suppliers; the last entry stands for the first stock. The balance is what the shop owes them.</summary>
    public static readonly ObservableCollection<ShopParty> Suppliers = new() { OpeningStock };

    /// <summary>Creates a client or a supplier.</summary>
    /// <param name="name">The name.</param>
    /// <param name="balance">The balance at the start.</param>
    public ShopParty(string name, decimal balance)
    {
        Name = name;
        Balance = balance;
        OpeningBalance = balance;
    }

    /// <summary>The identifier; null for the walk-in client, the opening stock and a person not saved yet.</summary>
    public string Id { get; set; }

    /// <summary>The code.</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>The name shown in the lists.</summary>
    public string Name { get; set; }

    /// <summary>What the client does for a living.</summary>
    public string Activity { get; set; } = string.Empty;

    /// <summary>The price group.</summary>
    public string Category { get; set; } = "Public";

    /// <summary>The address.</summary>
    public string Address { get; set; } = string.Empty;

    /// <summary>The town.</summary>
    public string City { get; set; } = string.Empty;

    /// <summary>The phone number.</summary>
    public string Phone { get; set; } = string.Empty;

    /// <summary>The mobile number.</summary>
    public string Mobile { get; set; } = string.Empty;

    /// <summary>The e-mail address.</summary>
    public string Email { get; set; } = string.Empty;

    /// <summary>The fax number.</summary>
    public string Fax { get; set; } = string.Empty;

    /// <summary>The bank.</summary>
    public string Bank { get; set; } = string.Empty;

    /// <summary>The bank's international code (SWIFT).</summary>
    public string Swift { get; set; } = string.Empty;

    /// <summary>When the sheet was made, or null when that is not known.</summary>
    public DateTime? RegisteredOn { get; set; }

    /// <summary>The trade register number (RC).</summary>
    public string TradeRegister { get; set; } = string.Empty;

    /// <summary>The tax number (NIF).</summary>
    public string TaxNumber { get; set; } = string.Empty;

    /// <summary>The tax article (AI).</summary>
    public string TaxArticle { get; set; } = string.Empty;

    /// <summary>The statistics number (NIS).</summary>
    public string StatisticsNumber { get; set; } = string.Empty;

    /// <summary>True for the flat-rate tax regime, false for the real one.</summary>
    public bool IsFlatRate { get; set; } = true;

    /// <summary>The supplier who is the same person as this client (barter), or null.</summary>
    public ShopParty TradePartner { get; set; }

    /// <summary>The highest debt allowed; zero for no limit.</summary>
    public decimal CreditLimit { get; set; }

    /// <summary>True when a code is asked before giving this client credit. Only the service knows the code.</summary>
    public bool HasCreditCode { get; set; }

    /// <summary>The balance before the first operation.</summary>
    public decimal OpeningBalance { get; set; }

    /// <summary>The balance now.</summary>
    public decimal Balance { get; set; }

    /// <summary>The day the oldest unpaid part is due, or null.</summary>
    public DateTime? DueDate { get; set; }

    /// <summary>A copy to change and send: the original stays as it is saved.</summary>
    internal ShopParty Copy() => (ShopParty)MemberwiseClone();

    /// <summary>True when the sheet holds anything that only a business has. Nothing else is saved about the type of a client.</summary>
    internal bool IsCompany =>
        !IsFlatRate || TradePartner != null || Category is not ("" or "Public")
        || (Activity + TradeRegister + TaxNumber + TaxArticle + StatisticsNumber).Trim().Length > 0;

    /// <summary>True when an invoice may be made out: every tax number is filled in.</summary>
    public bool HasTaxNumbers => TradeRegister.Length > 0 && TaxNumber.Length > 0 && TaxArticle.Length > 0 && StatisticsNumber.Length > 0;
}
