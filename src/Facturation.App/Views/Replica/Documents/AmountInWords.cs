namespace Facturation.App.Views.Replica.Documents;

/// <summary>Writes an amount in French words, as an invoice must show it.</summary>
internal static class AmountInWords
{
    private static readonly string[] Units =
    {
        "zéro", "un", "deux", "trois", "quatre", "cinq", "six", "sept", "huit", "neuf", "dix", "onze", "douze", "treize", "quatorze", "quinze", "seize",
        "dix-sept", "dix-huit", "dix-neuf",
    };

    private static readonly string[] Tens = { "", "", "vingt", "trente", "quarante", "cinquante", "soixante", "soixante", "quatre-vingt", "quatre-vingt" };

    /// <summary>For example 1 080.50: "mille quatre-vingts dinars et cinquante centimes".</summary>
    internal static string Write(decimal amount)
    {
        var whole = (long)decimal.Truncate(amount);
        var cents = (int)decimal.Round((amount - whole) * 100m);
        if (cents == 100)
        {
            whole++;
            cents = 0;
        }

        var link = whole >= 1_000_000 && whole % 1_000_000 == 0 ? " de dinars" : whole > 1 ? " dinars" : " dinar";
        return Number(whole) + link + (cents == 0 ? string.Empty : " et " + Number(cents) + (cents > 1 ? " centimes" : " centime"));
    }

    private static string Number(long number)
    {
        if (number >= 1_000_000_000)
        {
            return Large(number, 1_000_000_000, "milliard");
        }

        if (number >= 1_000_000)
        {
            return Large(number, 1_000_000, "million");
        }

        if (number >= 1000)
        {
            var thousands = number / 1000;
            return Join(thousands == 1 ? "mille" : BelowThousand((int)thousands, false) + " mille", number % 1000);
        }

        return BelowThousand((int)number, true);
    }

    private static string Large(long number, long size, string name)
    {
        var count = number / size;
        return Join(Number(count) + " " + name + (count > 1 ? "s" : string.Empty), number % size);
    }

    private static string Join(string start, long rest) => rest == 0 ? start : start + " " + Number(rest);

    /// <summary>"cent" and "quatre-vingt" take an s only when nothing follows them.</summary>
    private static string BelowThousand(int number, bool isEnd)
    {
        if (number < 100)
        {
            return BelowHundred(number, isEnd);
        }

        var hundreds = number / 100;
        var rest = number % 100;
        var start = hundreds == 1 ? "cent" : Units[hundreds] + " cent" + (rest == 0 && isEnd ? "s" : string.Empty);
        return rest == 0 ? start : start + " " + BelowHundred(rest, isEnd);
    }

    private static string BelowHundred(int number, bool isEnd)
    {
        if (number < 20)
        {
            return Units[number];
        }

        var ten = number / 10;
        var unit = number % 10;
        if (ten is 7 or 9)
        {
            unit += 10;
        }

        if (unit == 0)
        {
            return ten == 8 && isEnd ? "quatre-vingts" : Tens[ten];
        }

        var takesAnd = unit is 1 or 11 && ten < 8;
        return Tens[ten] + (takesAnd ? " et " : "-") + Units[unit];
    }
}
