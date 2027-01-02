namespace LithiumLauncher.Core.Accounts;

public sealed class NewAccount(string username, IReadOnlyList<string> recoveryCodes)
{
    public string Username { get; } = username;

    public IReadOnlyList<string> RecoveryCodes { get; } = recoveryCodes;

    public override string ToString() => "NewAccount(redacted)";
}
