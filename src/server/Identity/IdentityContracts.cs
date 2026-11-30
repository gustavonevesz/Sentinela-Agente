namespace Sentinela.Server.Identity;

internal sealed record SignInInput(string? Login, string? Password);
internal sealed record RecoveryRequest(string? Login);
internal sealed record RecoveryCompletion(string? Token, string? NewPassword);
internal sealed record PasswordChange(string? CurrentPassword, string? NewPassword);
internal sealed record NameChange(string? Name);
internal sealed record ContactRequest(string? Value, string? CurrentPassword);
internal sealed record ContactConfirmation(string? Token, string? CurrentPassword);
internal sealed record CreateAccount(string? Login, string? Name, string? Email, string? Role, string? TemporaryPassword);
internal sealed record UpdateAccount(string? Name, string? Role, bool? Active, DateTimeOffset? ExpectedUpdatedAt);

internal sealed record AccountView(
    Guid Id, string Login, string Name, string Email, bool EmailVerified, string? Phone,
    string Role, string[] Permissions, bool Active, bool MustChangePassword, DateTimeOffset CreatedAt,
    DateTimeOffset? LastSignedInAt, DateTimeOffset UpdatedAt)
{
    public static AccountView From(Account account) => new(
        account.Id, account.Login, account.Name, account.Email, account.EmailVerifiedAt.HasValue,
        account.Phone, account.Role, IdentityPolicy.Permissions(account), account.Active,
        account.MustChangePassword, account.CreatedAt, account.LastSignedInAt, account.UpdatedAt);
}

internal sealed record SessionView(Guid Id, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt, bool Current);
internal sealed record CurrentIdentity(Account Account, IdentitySession Session);
internal sealed record Delivery(string Kind, string Destination, string Token);
