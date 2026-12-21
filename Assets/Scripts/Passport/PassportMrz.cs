using System;
using System.Globalization;
using System.Text;

/// <summary>
/// ICAO Doc 9303 TD3 machine-readable zone (2 x 44) for a Belarus passport.
/// </summary>
public static class PassportMrz
{
    public const int LineLength = 44;
    public const string IssuingState = "BLR";

    public static string BuildLine1(string surname, string givenNames)
    {
        string names = Transliterate(surname) + "<<" + Transliterate(givenNames);
        return Fit("P<" + IssuingState + names, LineLength);
    }

    public static string BuildLine2(
        string passportNumber,
        string dateOfBirthDdMmYyyy,
        string sex,
        string expiryDdMmYyyy,
        string personalNumber)
    {
        string doc = Fit(Sanitize(passportNumber), 9);
        string dob = ToYyMmDd(dateOfBirthDdMmYyyy);
        string exp = ToYyMmDd(expiryDdMmYyyy);
        string sexChar = NormalizeSex(sex);
        string optional = Fit(Sanitize(personalNumber), 14);

        char docCheck = CheckDigit(doc);
        char dobCheck = CheckDigit(dob);
        char expCheck = CheckDigit(exp);
        char optionalCheck = CheckDigit(optional);

        string compositeSource = doc + docCheck + dob + dobCheck + exp + expCheck + optional + optionalCheck;
        char composite = CheckDigit(compositeSource);

        return doc + docCheck + IssuingState + dob + dobCheck + sexChar + exp + expCheck + optional + optionalCheck + composite;
    }

    public static string Build(string surname, string givenNames, string passportNumber,
        string dateOfBirthDdMmYyyy, string sex, string expiryDdMmYyyy, string personalNumber)
    {
        return BuildLine1(surname, givenNames) + "\n" +
               BuildLine2(passportNumber, dateOfBirthDdMmYyyy, sex, expiryDdMmYyyy, personalNumber);
    }

    public static char CheckDigit(string data)
    {
        int[] weights = { 7, 3, 1 };
        int sum = 0;
        for (int i = 0; i < data.Length; i++)
            sum += CharValue(data[i]) * weights[i % 3];
        return (char)('0' + (sum % 10));
    }

    public static string Transliterate(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var sb = new StringBuilder(value.Length * 2);
        string upper = value.Trim().ToUpperInvariant();
        foreach (char c in upper)
        {
            if (c == ' ' || c == '-' || c == '\'')
            {
                sb.Append('<');
                continue;
            }

            string mapped = MapLetter(c);
            if (mapped != null)
                sb.Append(mapped);
            else if (c >= 'A' && c <= 'Z')
                sb.Append(c);
        }

        return sb.ToString();
    }

    private static string MapLetter(char c)
    {
        switch (c)
        {
            case 'А': return "A";
            case 'Б': return "B";
            case 'В': return "V";
            case 'Г': return "G";
            case 'Д': return "D";
            case 'Е':
            case 'Ё':
            case 'Э': return "E";
            case 'Ж': return "ZH";
            case 'З': return "Z";
            case 'І':
            case 'И':
            case 'Й': return "I";
            case 'К': return "K";
            case 'Л': return "L";
            case 'М': return "M";
            case 'Н': return "N";
            case 'О': return "O";
            case 'П': return "P";
            case 'Р': return "R";
            case 'С': return "S";
            case 'Т': return "T";
            case 'У':
            case 'Ў': return "U";
            case 'Ф': return "F";
            case 'Х': return "KH";
            case 'Ц': return "TS";
            case 'Ч': return "CH";
            case 'Ш': return "SH";
            case 'Щ': return "SHCH";
            case 'Ы': return "Y";
            case 'Ь':
            case 'Ъ':
            case '\'':
            case '’': return string.Empty;
            case 'Ю': return "IU";
            case 'Я': return "IA";
            default: return null;
        }
    }

    private static string Sanitize(string value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        var sb = new StringBuilder(value.Length);
        foreach (char c in value.ToUpperInvariant())
        {
            if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
                sb.Append(c);
        }

        return sb.ToString();
    }

    private static string Fit(string value, int length)
    {
        if (value == null)
            value = string.Empty;
        if (value.Length > length)
            return value.Substring(0, length);
        return value.PadRight(length, '<');
    }

    private static string ToYyMmDd(string ddMmYyyy)
    {
        if (DateTime.TryParseExact(ddMmYyyy, "dd.MM.yyyy", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out DateTime date))
            return date.ToString("yyMMdd", CultureInfo.InvariantCulture);
        return "000000";
    }

    private static string NormalizeSex(string sex)
    {
        if (string.IsNullOrWhiteSpace(sex))
            return "<";
        char c = char.ToUpperInvariant(sex.Trim()[0]);
        if (c == 'F' || c == 'Ж')
            return "F";
        if (c == 'M' || c == 'М')
            return "M";
        return "<";
    }

    private static int CharValue(char c)
    {
        if (c >= '0' && c <= '9')
            return c - '0';
        if (c >= 'A' && c <= 'Z')
            return c - 'A' + 10;
        return 0;
    }
}
