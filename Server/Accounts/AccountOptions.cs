namespace Perimeter.Server.Accounts;

internal sealed class AccountOptions
{
    public string DatabasePath { get; set; } = "";
    public TimeSpan SessionLifetime { get; set; }
    public TimeSpan PresenceGrace { get; set; }
}
