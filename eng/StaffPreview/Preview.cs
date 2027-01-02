using System.Diagnostics;
using System.Net;
using System.Reflection;
using System.Text;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using LithiumGameplay;

namespace LithiumStaffPreview;

// For developers only. Shows the staff panels in the game with made-up answers, so nothing is sent to any server.
// It is never released, and it gives nobody any rights: the real server does not take part in it.
[BepInPlugin("net.lithiumrr.staffpreview", "LithiumStaffPreview", "0.0.1")]
[BepInDependency("net.lithiumrr.gameplay")]
public sealed class Preview : BasePlugin
{
    public override void Load()
    {
        var role = Environment.GetEnvironmentVariable("LITHIUM_PREVIEW_ROLE") ?? "player";
        var world = (IStaffWorld)Activator.CreateInstance(typeof(StaffMenu).Assembly.GetType("LithiumGameplay.GameWorld", throwOnError: true)!)!;
        var clock = Stopwatch.StartNew();
        var client = new LithiumStaffClient(new HttpClient(new MadeUpServer(role)), new Uri("https://preview.invalid"));
        typeof(StaffMenu).GetMethod("Connect", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, new object[] { new StaffDesk(client, world, () => clock.Elapsed), Log });
        Log.LogWarning($"Preview of the staff panels for the role {role}. Every answer is made up.");
    }
}

internal sealed class MadeUpServer : HttpMessageHandler
{
    private static readonly string[] Players = { "PreviewAda", "PreviewBen", "PreviewCleo" };

    private readonly string _role;
    private volatile bool _isPaused;
    private volatile string _spotlight = "soccer";

    public MadeUpServer(string role) => _role = role;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        await Task.Delay(150, cancellationToken).ConfigureAwait(false);
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var path = request.RequestUri!.AbsolutePath["/lithium/".Length..];
        var (isMod, isAdmin) = (_role is "mod" or "admin", _role is "admin");
        if (path == "staff/me")
        {
            return Answer(HttpStatusCode.OK, $$"""{ "role": "{{_role}}", "isMod": {{Json(isMod)}}, "isAdmin": {{Json(isAdmin)}}, "capabilities": [{{(isAdmin ? "\"admin.leaderboards.quarantine\"" : "")}}] }""");
        }

        if (path.StartsWith("admin/", StringComparison.Ordinal) ? !isAdmin : !isMod)
        {
            return Answer(HttpStatusCode.Forbidden, """{ "error": "forbidden", "message": "This role may not do that." }""");
        }

        switch (path)
        {
            case "mod/status" or "admin/status":
                return Answer(HttpStatusCode.OK, $$"""{ "onlinePlayers": 7, "totalAccounts": 1234, "spotlight": "{{_spotlight}}", "signupsPaused": {{Json(_isPaused)}}, "emailConfigured": false }""");
            case "mod/players/search":
                return Answer(HttpStatusCode.OK, $$"""{ "players": [{{string.Join(", ", Players.Select(name => $$"""{ "username": "{{name}}" }"""))}}] }""");
            case "admin/items/quick-list":
                var offset = request.RequestUri.Query.Contains("offset=20", StringComparison.Ordinal) ? 20 : 0;
                return Answer(HttpStatusCode.OK, $$"""{ "items": [{{string.Join(", ", Enumerable.Range(offset + 1, offset == 0 ? 20 : 5).Select(number => $$"""{ "itemId": "preview-{{number}}", "name": "Preview Item {{number}}" }"""))}}] }""");
            case "admin/leaderboards/quarantine":
                return Answer(HttpStatusCode.OK, """{ "total": 3, "items": [] }""");
            case "mod/rooms/unlist":
                return Answer(HttpStatusCode.Forbidden, """{ "error": "protected_room", "message": "Official rooms cannot be unlisted." }""");
            case "admin/signups/toggle":
                _isPaused = body.Contains("true", StringComparison.Ordinal);
                break;
            case "admin/spotlight/set":
                _spotlight = body.Split('"')[3];
                break;
        }

        return Answer(HttpStatusCode.OK, """{ "ok": true }""");
    }

    private static string Json(bool value) => value ? "true" : "false";

    private static HttpResponseMessage Answer(HttpStatusCode status, string json) => new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}
