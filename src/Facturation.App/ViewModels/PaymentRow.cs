using Facturation.App.Resources;
using Facturation.Platform.Formatting;

namespace Facturation.App.ViewModels;

/// <summary>One payment taken during the sale: a method and an amount.</summary>
public sealed class PaymentRow
{
    /// <summary>Creates a payment line. <paramref name="method"/> is "Cash", "Card" or "Bank".</summary>
    public PaymentRow(string method, long amountMinor)
    {
        Method = method;
        AmountMinor = amountMinor;
    }

    /// <summary>"Cash", "Card" or "Bank" (what the service expects).</summary>
    public string Method { get; }

    /// <summary>The amount in centimes.</summary>
    public long AmountMinor { get; }

    /// <summary>"Espèces : 500,00 DA".</summary>
    public string Text => Texts.Get("Sale.Method." + Method) + " : " + DinarFormatter.Format(AmountMinor);
}

/// <summary>A choice in the payment method list.</summary>
public sealed class PaymentMethodChoice
{
    /// <summary>Creates a choice.</summary>
    public PaymentMethodChoice(string code)
    {
        Code = code;
        Text = Texts.Get("Sale.Method." + code);
    }

    /// <summary>"Cash", "Card" or "Bank".</summary>
    public string Code { get; }

    /// <summary>The French name.</summary>
    public string Text { get; }
}
