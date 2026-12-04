using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace Perimeter.Server.Accounts;

internal sealed class AccountService(IAccountStore store, IPasswordHasher<string> passwords,
    TimeProvider clock, IOptions<AccountOptions> options)
{
    private readonly string absentAccountHash = passwords.HashPassword("", Guid.NewGuid().ToString("N"));

    public SignInResult Register(Credentials credentials)
    {
        var login = NormalizeLogin(credentials.Login);
        if (login == null) return new SignInResult(Error: "invalid_login");
        if (!ValidPassword(credentials.Password)) return new SignInResult(Error: "invalid_password");

        var now = clock.GetUtcNow();
        var session = NewSession(now);
        var passwordHash = passwords.HashPassword(login, credentials.Password!);
        return store.TryRegister(login, LoginKey(login), passwordHash, session, now.ToUnixTimeMilliseconds())
            ? new SignInResult(new CurrentAccount(login), session)
            : new SignInResult(Error: "login_taken");
    }

    public SignInResult Login(Credentials credentials)
    {
        var login = NormalizeLogin(credentials.Login);
        if (login == null || !ValidPassword(credentials.Password))
            return new SignInResult(Error: "invalid_credentials");

        var account = store.FindAccount(LoginKey(login));
        var verification = passwords.VerifyHashedPassword(login, account?.PasswordHash ?? absentAccountHash, credentials.Password!);
        if (account == null || verification == PasswordVerificationResult.Failed)
            return new SignInResult(Error: "invalid_credentials");

        var now = clock.GetUtcNow();
        var session = NewSession(now);
        var rehash = verification == PasswordVerificationResult.SuccessRehashNeeded
            ? passwords.HashPassword(account.Login, credentials.Password!) : null;
        store.StartSession(account.Id, session, now.ToUnixTimeMilliseconds(), rehash);
        return new SignInResult(new CurrentAccount(account.Login), session);
    }

    public CurrentAccount? FindSession(string? token) => ValidToken(token)
        ? store.FindSession(HashToken(token!), clock.GetUtcNow().ToUnixTimeMilliseconds()) : null;

    public void Logout(string? token)
    {
        if (ValidToken(token)) store.EndSession(HashToken(token!));
    }

    public OnlineSnapshot? Heartbeat(string? token)
    {
        if (!ValidToken(token)) return null;
        var now = clock.GetUtcNow();
        return store.Heartbeat(HashToken(token!), now.ToUnixTimeMilliseconds(),
            now.Subtract(options.Value.PresenceGrace).ToUnixTimeMilliseconds());
    }

    private SessionTicket NewSession(DateTimeOffset now)
    {
        var token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        return new SessionTicket(token, HashToken(token), now.Add(options.Value.SessionLifetime));
    }

    private static string? NormalizeLogin(string? login)
    {
        if (login == null || login.Length > 96) return null;
        try
        {
            login = login.Normalize(NormalizationForm.FormKC).Trim();
        }
        catch (ArgumentException)
        {
            return null;
        }

        return login.Length is >= 3 and <= 24 && login.All(character => char.IsLetterOrDigit(character) || character is '_' or '-')
            ? login : null;
    }

    private static string LoginKey(string login) => login.ToUpperInvariant();
    private static bool ValidPassword(string? password) => password is { Length: >= 8 and <= 128 };
    private static bool ValidToken(string? token) => token is { Length: 43 }
        && token.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '-');
    private static string HashToken(string token) => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(token)));
}

internal sealed record Credentials(string? Login, string? Password);
internal sealed record SignInResult(CurrentAccount? Account = null, SessionTicket? Session = null, string? Error = null);
