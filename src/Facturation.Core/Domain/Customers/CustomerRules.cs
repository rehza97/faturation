using System;
using System.Collections.Generic;
using System.Globalization;

namespace Facturation.Core.Domain.Customers;

/// <summary>
/// What makes a customer profile valid, and how the next customer code is chosen. Pure rules with no database and no screen,
/// so the service and the tests use exactly the same checks.
/// </summary>
public static class CustomerRules
{
    /// <summary>The name is empty, too long or holds control characters.</summary>
    public const string InvalidName = "invalid_name";

    /// <summary>The code is too long or holds characters other than letters, digits, "-" and "_".</summary>
    public const string InvalidCode = "invalid_code";

    /// <summary>The phone number is too short, too long or holds other characters than digits, spaces and + - ( ) .</summary>
    public const string InvalidPhone = "invalid_phone";

    /// <summary>The address is too long or holds control characters.</summary>
    public const string InvalidAddress = "invalid_address";

    /// <summary>The notes are too long or hold control characters (line breaks are allowed).</summary>
    public const string InvalidNotes = "invalid_notes";

    /// <summary>Longest customer name.</summary>
    public const int MaxNameLength = 120;

    /// <summary>Longest customer code.</summary>
    public const int MaxCodeLength = 32;

    /// <summary>Shortest phone number.</summary>
    public const int MinPhoneLength = 6;

    /// <summary>Longest phone number.</summary>
    public const int MaxPhoneLength = 20;

    /// <summary>Longest address.</summary>
    public const int MaxAddressLength = 200;

    /// <summary>Longest notes text.</summary>
    public const int MaxNotesLength = 500;

    /// <summary>The start of every automatic code.</summary>
    public const string CodePrefix = "C-";

    /// <summary>
    /// Returns the first problem with these fields, or null when they are all valid.
    /// Code, phone, address and notes may be null (not given); a given value that is blank is invalid for the code and the phone.
    /// </summary>
    public static string Check(string name, string code, string phone, string address, string notes)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > MaxNameLength || HasControlCharacters(name, allowLineBreaks: false))
        {
            return InvalidName;
        }

        if (code != null && !IsValidCode(code.Trim()))
        {
            return InvalidCode;
        }

        if (phone != null && !IsValidPhone(phone.Trim()))
        {
            return InvalidPhone;
        }

        if (address != null && (address.Trim().Length > MaxAddressLength || HasControlCharacters(address, allowLineBreaks: false)))
        {
            return InvalidAddress;
        }

        if (notes != null && (notes.Trim().Length > MaxNotesLength || HasControlCharacters(notes, allowLineBreaks: true)))
        {
            return InvalidNotes;
        }

        return null;
    }

    /// <summary>
    /// The next automatic code: one more than the highest existing code of the form "C-" and digits, at least "C-0001".
    /// Other codes (typed by hand) are ignored; a typed "C-0007" does count, so an automatic code never repeats it.
    /// Numbers have at least 4 digits; after 9999 they simply get longer ("C-10000").
    /// </summary>
    public static string NextCode(IEnumerable<string> existingCodes)
    {
        long highest = 0;
        foreach (var code in existingCodes)
        {
            if (code != null && code.StartsWith(CodePrefix, StringComparison.OrdinalIgnoreCase)
                && long.TryParse(code.Substring(CodePrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                && number > highest && number < 1_000_000_000_000)
            {
                highest = number;
            }
        }

        return CodePrefix + (highest + 1).ToString("D4", CultureInfo.InvariantCulture);
    }

    private static bool IsValidCode(string code)
    {
        if (code.Length < 1 || code.Length > MaxCodeLength)
        {
            return false;
        }

        foreach (var c in code)
        {
            if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' || c == '_'))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsValidPhone(string phone)
    {
        if (phone.Length < MinPhoneLength || phone.Length > MaxPhoneLength)
        {
            return false;
        }

        foreach (var c in phone)
        {
            if (!((c >= '0' && c <= '9') || c == ' ' || c == '+' || c == '-' || c == '(' || c == ')' || c == '.'))
            {
                return false;
            }
        }

        return true;
    }

    private static bool HasControlCharacters(string text, bool allowLineBreaks)
    {
        foreach (var c in text)
        {
            if (char.IsControl(c) && !(allowLineBreaks && (c == '\n' || c == '\r')))
            {
                return true;
            }
        }

        return false;
    }
}
