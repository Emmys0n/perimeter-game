namespace Perimeter.Server.Accounts;

internal interface IAccountStore
{
    bool TryRegister(string login, string loginKey, string passwordHash, SessionTicket session, long now);
    StoredAccount? FindAccount(string loginKey);
    void StartSession(long accountId, SessionTicket session, long now, string? updatedPasswordHash);
    CurrentAccount? FindSession(string tokenHash, long now);
    void EndSession(string tokenHash);
    OnlineSnapshot? Heartbeat(string tokenHash, long now, long offlineBefore);
}

internal sealed record StoredAccount(long Id, string Login, string PasswordHash);
internal sealed record CurrentAccount(long Id, string Login);
internal sealed record OnlinePlayer(string Login, string Status);
internal sealed record OnlineSnapshot(OnlinePlayer[] Players)
{
    public int Count => Players.Length;
}

internal sealed record SessionTicket(string Token, string TokenHash, DateTimeOffset ExpiresAt);
