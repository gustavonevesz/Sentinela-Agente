using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Sentinela.Server.Identity;

internal static partial class IdentityPolicy
{
    public const string Administrator = "administrator";
    public const string Member = "member";
    public const string DirectoryManage = "identity.directory.manage";
    public const string AssetRead = "assets.read";
    public const string AssetManage = "assets.manage";
    public const string Recovery = "recovery";
    public const string Email = "email";
    public const string Phone = "phone";

    public static string Normalize(string value) => value.Trim().ToUpperInvariant();
    public static bool ValidLogin(string? value) => value is not null && LoginPattern().IsMatch(value);
    public static bool ValidName(string? value) => value?.Trim().Length is >= 1 and <= 150;
    public static bool ValidRole(string? value) => value is Administrator or Member;
    public static bool ValidPassword(string? value) => value?.Length is >= 14 and <= 128;
    public static bool PasswordInput(string? value) => value?.Length is >= 1 and <= 128;
    public static bool ValidPhone(string? value) => value is not null && PhonePattern().IsMatch(value);
    public static bool ValidEmail(string? value) =>
        value is { Length: <= 254 } && MailAddress.TryCreate(value.Trim(), out var address)
        && address.Address == value.Trim() && !value.Any(char.IsControl);
    public static string NewToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    public static bool ValidToken(string? token) => token?.Length == 64 && token.All(Uri.IsHexDigit);
    public static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(token.ToUpperInvariant())));

    public static string[] Permissions(Account account)
    {
        if (account.MustChangePassword)
        {
            return [];
        }
        return account.Role == Administrator ? [DirectoryManage, AssetRead, AssetManage] : [AssetRead];
    }

    [GeneratedRegex(@"\A[A-Za-z0-9][A-Za-z0-9._-]{2,63}\z", RegexOptions.CultureInvariant)]
    private static partial Regex LoginPattern();

    [GeneratedRegex(@"\A\+[1-9][0-9]{7,14}\z", RegexOptions.CultureInvariant)]
    private static partial Regex PhonePattern();
}
