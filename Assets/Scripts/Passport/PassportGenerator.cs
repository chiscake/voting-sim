using System;
using System.Globalization;
using UnityEngine;

public static class PassportGenerator
{
    // Letters used on Belarus passport numbers.
    private const string PassportLetters = "ABCEHKMPRTX";

    private static readonly string[] BirthPlaces =
    {
        "MINSK",
        "BREST",
        "VITEBSK",
        "GOMEL",
        "GRODNO",
        "MOGILEV",
        "BARANOVICHI",
        "BOBRUISK",
        "BORISOV",
        "PINSK",
        "ORSHA",
        "MOZYR",
        "LIDA",
        "POLOTSK",
        "MOLODECHNO"
    };

    public static string GeneratePassportNumber()
    {
        return GeneratePassportNumber(null);
    }

    public static string GeneratePassportNumber(System.Random rng)
    {
        char l1 = PassportLetters[Next(rng, 0, PassportLetters.Length)];
        char l2 = PassportLetters[Next(rng, 0, PassportLetters.Length)];
        int digits = Next(rng, 1000000, 10000000);
        return string.Format(CultureInfo.InvariantCulture, "{0}{1}{2}", l1, l2, digits);
    }

    /// <summary>
    /// Current Belarus personal number: 7 digits, A, 3 digits, PB, ICAO check digit.
    /// </summary>
    public static string GenerateIdNumber()
    {
        return GenerateIdNumber(null);
    }

    public static string GenerateIdNumber(System.Random rng)
    {
        int head = Next(rng, 7000000, 8000000);
        int seq = Next(rng, 0, 1000);
        string body = string.Format(CultureInfo.InvariantCulture, "{0}A{1:000}PB", head, seq);
        return body + PassportMrz.CheckDigit(body);
    }

    public static string GenerateDateOfBirth()
    {
        return GenerateDateOfBirth(null);
    }

    public static string GenerateDateOfBirth(System.Random rng)
    {
        int age = Next(rng, 18, 71);
        DateTime today = DateTime.Today;
        DateTime latest = today.AddYears(-age).AddDays(-Next(rng, 0, 365));
        return latest.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
    }

    public static string GeneratePlaceOfBirth()
    {
        return GeneratePlaceOfBirth(null);
    }

    public static string GeneratePlaceOfBirth(System.Random rng)
    {
        return BirthPlaces[Next(rng, 0, BirthPlaces.Length)];
    }

    public static void GenerateDates(string dobStr, out string issueDateStr, out string expiryDateStr)
    {
        GenerateDates(dobStr, null, out issueDateStr, out expiryDateStr);
    }

    public static void GenerateDates(string dobStr, System.Random rng, out string issueDateStr, out string expiryDateStr)
    {
        if (!DateTime.TryParseExact(dobStr, "dd.MM.yyyy", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out DateTime dob))
        {
            dob = new DateTime(1990, 1, 1);
        }

        DateTime today = DateTime.Today;
        DateTime adult = dob.AddYears(16);
        // Current passport: issued within the last 10 years, never after today,
        // and never before the holder could hold one. Expiry is 10 years later.
        DateTime earliest = today.AddYears(-10).AddDays(30);
        if (earliest < adult)
            earliest = adult;
        if (earliest > today)
            earliest = today;
        int spanDays = Math.Max(0, (today - earliest).Days);
        DateTime issueDate = earliest.AddDays(spanDays == 0 ? 0 : Next(rng, 0, spanDays + 1));
        if (issueDate > today)
            issueDate = today;
        if (issueDate < adult)
            issueDate = adult > today ? today : adult;

        DateTime expiryDate = issueDate.AddYears(10);
        if (expiryDate <= issueDate)
            expiryDate = issueDate.AddDays(1);
        if (expiryDate <= today)
            expiryDate = today.AddYears(1);
        issueDateStr = issueDate.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
        expiryDateStr = expiryDate.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
    }

    private static int Next(System.Random rng, int minInclusive, int maxExclusive)
    {
        if (rng != null)
            return rng.Next(minInclusive, maxExclusive);
        return UnityEngine.Random.Range(minInclusive, maxExclusive);
    }
}
