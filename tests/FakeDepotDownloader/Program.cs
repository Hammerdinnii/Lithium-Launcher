using System.IO.IsolatedStorage;
using FakeDepotDownloader;

const string ExpectedPassword = "correct-horse-battery";
const string ExpectedCode = "R2D2C";

string Argument(string name)
{
    var index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : "";
}

if (Argument("-app") != "471710"
    || Argument("-depot") != "471711"
    || Argument("-manifest") != "6426603215211043630"
    || args.Contains("-password")
    || args.Contains("-remember-password"))
{
    Console.WriteLine("Error: unexpected arguments");
    return 2;
}

var username = Argument("-username");
if (username == "instant")
{
    return unchecked((int)0xC0000135);
}

Console.Write($"Enter account password for \"{username}\": ");
if (username == "vanishes")
{
    return unchecked((int)0xC0000135);
}

var password = Console.ReadLine();
Console.WriteLine();
Console.Write("Connecting to Steam3...");
Console.WriteLine(" Done!");
Console.WriteLine($"Logging '{username}' into Steam3...");

var expected = username switch
{
    "symbols" => string.Concat(Enumerable.Range(' ', '~' - ' ' + 1).Select(value => (char)value)),
    _ => ExpectedPassword
};
if (password != expected)
{
    Console.Error.WriteLine($"Failed to authenticate with Steam: Authentication failed with result InvalidPassword. ({password})");
    Thread.Sleep(50);
    Console.WriteLine("Unable to get steam3 credentials.");
    Console.WriteLine("Error: InitializeSteam failed");
    return 1;
}

var usesPhone = username.StartsWith("mobile", StringComparison.Ordinal);
var typesCode = args.Contains("-no-mobile");
if (username.StartsWith("guard", StringComparison.Ordinal) || (usesPhone && typesCode))
{
    var prompt = username.EndsWith("email", StringComparison.Ordinal)
        ? "STEAM GUARD! Please enter the auth code sent to the email at p***r@example.com: "
        : "STEAM GUARD! Please enter your 2-factor auth code from your authenticator app: ";
    Console.Error.Write(prompt);
    while (Console.ReadLine() != ExpectedCode)
    {
        Console.Error.WriteLine("The previous 2-factor auth code you have provided is incorrect.");
        Console.Error.Write(prompt);
    }
}

if (usesPhone && !typesCode)
{
    Console.Error.WriteLine("STEAM GUARD! Use the Steam Mobile App to confirm your sign in...");
    if (username == "mobile_late")
    {
        Thread.Sleep(150);
        Console.WriteLine($"Logging '{username}' into Steam3...");
    }

    Thread.Sleep(username == "mobile" ? 200 : Timeout.Infinite);
}

string[]? refusal = username switch
{
    "throttled" => ["Failed to authenticate with Steam: Authentication failed with result RateLimitExceeded.", "Unable to get steam3 credentials.", "Error: InitializeSteam failed"],
    "offline" => ["Connection to Steam failed. Trying again (#1)...", "Could not connect to Steam after 10 tries", "Error: InitializeSteam failed"],
    "dropped" => ["Encountered error downloading chunk 0a1b: BadGateway", "Failed to find any server with chunk 0a1b for depot 471711. Aborting.", "The operation was canceled."],
    "diskfull" => ["Failed to allocate file GameAssembly.dll: There is not enough space on the disk."],
    "mystery" => ["Something nobody has seen before"],
    _ => null
};
if (refusal is not null)
{
    foreach (var line in refusal)
    {
        Console.WriteLine(line);
    }

    return 1;
}

if (username == "reconnects")
{
    Console.WriteLine("Lost connection to Steam. Reconnecting");
    Console.WriteLine("Encountered error downloading chunk 0a1b: BadGateway");
}

using (var storage = IsolatedStorageFile.GetUserStoreForAssembly())
using (var stream = storage.OpenFile("account.config", FileMode.Create, FileAccess.Write))
using (var writer = new StreamWriter(stream))
{
    writer.Write($"{username}|synthetic-refresh-token");
}

Console.WriteLine(" Done!");
if (username == "notowned")
{
    Console.WriteLine("Depot 471711 is not available from this account.");
    return 0;
}

var directory = Argument("-dir");
Console.WriteLine("Pre-allocating " + Path.Combine(directory, "GameAssembly.dll"));
Console.WriteLine(" 25.00% " + Path.Combine(directory, "GameAssembly.dll"));
if (username == "oddnames")
{
    Console.WriteLine(" 26.00% " + Path.Combine(directory, "Depot 471711 is not available from this account.txt"));
}

if (username == "hang")
{
    SyntheticGame.WriteDepotConfig(directory, ulong.MaxValue);
    Thread.Sleep(Timeout.Infinite);
}

SyntheticGame.Write(directory);
Console.WriteLine("100.00% " + Path.Combine(directory, "SyntheticGame_Data", "level0"));
Console.WriteLine("Total downloaded: 4 bytes (4 bytes uncompressed) from 1 depots");
Console.WriteLine("Disconnected from Steam");
return 0;
