using System;

namespace Facturation.Core;

/// <summary>
/// An exact amount of money, stored as a whole number of minor units (centimes).
/// 100.50 DA is stored as 10050. We never use <c>double</c> or <c>float</c> for money because they round (blueprint section 7, rule 3).
/// </summary>
public readonly struct Money : IEquatable<Money>
{
    /// <summary>Creates an amount from a count of centimes.</summary>
    public Money(long minor)
    {
        Minor = minor;
    }

    /// <summary>The amount in centimes. Can be negative (for example a refund or a credit).</summary>
    public long Minor { get; }

    /// <summary>Adds two amounts. Throws <see cref="OverflowException"/> instead of silently wrapping around (test E15).</summary>
    public static Money operator +(Money a, Money b) => new(checked(a.Minor + b.Minor));

    /// <summary>Subtracts two amounts. Throws <see cref="OverflowException"/> on overflow.</summary>
    public static Money operator -(Money a, Money b) => new(checked(a.Minor - b.Minor));

    /// <summary>Compares two amounts for equality.</summary>
    public static bool operator ==(Money a, Money b) => a.Equals(b);

    /// <summary>Compares two amounts for inequality.</summary>
    public static bool operator !=(Money a, Money b) => !a.Equals(b);

    /// <inheritdoc />
    public bool Equals(Money other) => Minor == other.Minor;

    /// <inheritdoc />
    public override bool Equals(object obj) => obj is Money other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => Minor.GetHashCode();

    /// <summary>Formats the amount for display, for example "1 000,50 DA" style grouping from the current culture.</summary>
    public override string ToString() => (Minor / 100m).ToString("N2") + " DA";
}
