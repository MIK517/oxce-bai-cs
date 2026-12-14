namespace Oxce.Core.Text;

/// <summary>LanguagePlurality: the key suffix of a quantity's form, by the language's rules.</summary>
public static class LanguagePlurality
{
    private enum Rules { OneSingular, ZeroOneSingular, NoSingular, Cyrillic, Czech, Polish, Romanian, Croatian }

    /// <summary>LanguagePlurality::create's table; any other language has English's rules.</summary>
    private static Rules For(string language) => language switch
    {
        "fr" or "fr-CA" => Rules.ZeroOneSingular,
        "hu" or "tr" or "ja" or "ko" or "zh-CN" or "zh-TW" => Rules.NoSingular,
        "cs" or "sk" => Rules.Czech,
        "pl" => Rules.Polish,
        "ro" => Rules.Romanian,
        "ru" or "uk" => Rules.Cyrillic,
        "hr" => Rules.Croatian,
        _ => Rules.OneSingular,
    };

    /// <summary>LanguagePlurality::getSuffix: <c>_one</c>, <c>_few</c>, <c>_many</c> or <c>_other</c>.</summary>
    public static string GetSuffix(string language, uint n)
    {
        ArgumentNullException.ThrowIfNull(language);
        return For(language) switch
        {
            Rules.ZeroOneSingular => n is 0 or 1 ? "_one" : "_other",
            Rules.NoSingular => "_other",
            Rules.Cyrillic =>
                n % 10 == 1 && n % 100 != 11 ? "_one"
                : n % 10 is >= 2 and <= 4 && n % 100 is not (>= 12 and <= 14) ? "_few"
                : n % 10 == 0 || n % 10 is >= 5 and <= 9 || n % 100 is >= 11 and <= 14 ? "_many"
                : "_other",
            Rules.Czech => n == 1 ? "_one" : n is >= 2 and <= 4 ? "_few" : "_other",
            Rules.Polish =>
                n == 1 ? "_one"
                : n % 10 is >= 2 and <= 4 && n % 100 is not (>= 12 and <= 14) ? "_few"
                : n % 10 <= 1 || n % 10 is >= 5 and <= 9 || n % 100 is >= 12 and <= 14 ? "_many"
                : "_other",
            Rules.Romanian => n == 1 ? "_one" : n == 0 || n % 100 is >= 1 and <= 19 ? "_few" : "_other",
            Rules.Croatian =>
                n % 10 == 1 && n % 100 != 11 ? "_one"
                : n % 10 is >= 2 and <= 4 && n % 100 is not (>= 12 and <= 14) ? "_few"
                : "_other",
            _ => n == 1 ? "_one" : "_other",
        };
    }
}
