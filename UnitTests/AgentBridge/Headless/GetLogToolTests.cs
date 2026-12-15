using System.Globalization;
using System.Text;
using System.Text.Json;
using Avalonia.Headless.XUnit;
using CAP.Avalonia.Services.AddCustomComponent;
using CAP.Avalonia.Services.AgentBridge.Headless;
using CAP.Avalonia.Services.AgentBridge.Tools.Inspect;
using CAP.Avalonia.ViewModels.Components.AddCustomComponent;
using CAP_Core;
using CAP_Core.Export;
using CAP_Contracts.Logger;
using CAP_DataAccess.Components.AddCustomComponent;
using CAP_DataAccess.Import;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace UnitTests.AgentBridge.Headless;

public class GetLogToolTests
{
    [AvaloniaFact]
    public async Task FiltersBeforeTakingTail_AndPreservesLevelsTimestampsAndOrder()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        var console = Console(session);
        foreach (var level in Enum.GetValues<LogLevel>()) console.Log(level, $"Diagnostic {level}");
        var all = await Read(session, new { });
        all.GetProperty("entries").EnumerateArray().Select(e => e.GetProperty("level").GetString())
            .ShouldBe(Enum.GetNames<LogLevel>());
        all.GetProperty("truncated").GetBoolean().ShouldBeFalse();
        console.LogError("diagnostic second");
        console.LogInfo("unrelated latest");
        var filtered = await Read(session, new { level = "eRrOr", text = "DIAGNOSTIC", limit = 1 });
        filtered.GetProperty("matched_count").GetInt32().ShouldBe(2);
        filtered.GetProperty("truncated").GetBoolean().ShouldBeTrue();
        var entry = filtered.GetProperty("entries")[0];
        entry.GetProperty("message").GetString().ShouldBe("diagnostic second");
        entry.GetProperty("timestamp").GetDateTime().ShouldBe(console.Entries[^2].TimeStamp.ToUniversalTime());
        entry.GetProperty("timestamp").GetString()!.ShouldEndWith("Z");
        console.Entries.Count.ShouldBe(8);
    }

    [AvaloniaFact]
    public async Task SinceIsInclusive_AndComparesUtcAcrossDateBoundary()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        var console = Console(session);
        console.LogError("boundary");
        var utc = new DateTimeOffset(console.Entries[0].TimeStamp.ToUniversalTime());
        var offset = utc.ToOffset(TimeSpan.FromHours(utc.Hour < 14 ? -14 : 14));
        offset.Date.ShouldNotBe(utc.Date);
        foreach (var timestamp in new[] { utc, offset, utc.AddTicks(-1) })
        {
            var result = await Read(session, new { since = timestamp.ToString("O", CultureInfo.InvariantCulture) });
            result.GetProperty("entries").GetArrayLength().ShouldBe(1);
        }
        var after = await Read(session, new { since = utc.AddTicks(1).ToString("O", CultureInfo.InvariantCulture) });
        after.GetProperty("entries").GetArrayLength().ShouldBe(0);
        after.GetProperty("truncated").GetBoolean().ShouldBeFalse();
    }

    [AvaloniaFact]
    public async Task EmptyConsoleAndNoMatchesReturnEmptySuccess()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        var console = Console(session);
        (await Read(session, new { })).GetProperty("entries").GetArrayLength().ShouldBe(0);
        console.LogInfo("ordinary message");
        var result = await Read(session, new { text = "[.*]" });
        result.GetProperty("entries").GetArrayLength().ShouldBe(0);
        result.GetProperty("truncated").GetBoolean().ShouldBeFalse();
    }

    [AvaloniaTheory]
    [InlineData("{\"limit\":0}")]
    [InlineData("{\"limit\":-1}")]
    [InlineData("{\"limit\":101}")]
    [InlineData("{\"limit\":1.5}")]
    [InlineData("{\"limit\":1e100}")]
    [InlineData("{\"limit\":\"2\"}")]
    [InlineData("{\"level\":\"warning\"}")]
    [InlineData("{\"level\":\"2\"}")]
    [InlineData("{\"level\":null}")]
    [InlineData("{\"since\":\"2026-12-13T00:00:00\"}")]
    [InlineData("{\"since\":\"2026-13-13T00:00:00Z\"}")]
    [InlineData("{\"since\":123}")]
    [InlineData("{\"text\":false}")]
    [InlineData("{\"unknown\":true}")]
    public async Task InvalidArgumentsReturnToolErrors(string arguments)
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        using var args = JsonDocument.Parse(arguments);
        var result = await Call(session, args.RootElement);
        result.GetProperty("isError").GetBoolean().ShouldBeTrue();
        result.GetProperty("content")[0].GetProperty("text").GetString().ShouldNotBeNullOrWhiteSpace();
    }

    [AvaloniaFact]
    public async Task LargeLogsAreBounded_IncludingJsonEscapes_AndKeepNewestEntries()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        var console = Console(session);
        var message = string.Concat(Enumerable.Repeat("\u0001\"\\😀", 20000));
        for (var i = 0; i < 150; i++) console.LogError($"{i}: {message}");
        var wire = await Call(session, JsonSerializer.SerializeToElement(new { }));
        Encoding.UTF8.GetByteCount(wire.GetRawText()).ShouldBeLessThanOrEqualTo(GetLogTool.MaxResponseBytes);
        var body = Payload(wire);
        body.GetProperty("matched_count").GetInt32().ShouldBe(ErrorConsoleService.MaxEntries);
        body.GetProperty("retention_limit").GetInt32().ShouldBe(ErrorConsoleService.MaxEntries);
        body.GetProperty("truncated").GetBoolean().ShouldBeTrue();
        var entries = body.GetProperty("entries").EnumerateArray().ToArray();
        entries.Length.ShouldBeGreaterThan(0);
        entries.Length.ShouldBeLessThan(ErrorConsoleService.MaxEntries);
        entries[^1].GetProperty("message").GetString().ShouldStartWith("149: ");
        foreach (var entry in entries) entry.GetProperty("message_truncated").GetBoolean().ShouldBeTrue();
        var indexes = entries.Select(e => int.Parse(e.GetProperty("message").GetString()!.Split(':')[0])).ToArray();
        indexes.ShouldBe(Enumerable.Range(150 - entries.Length, entries.Length));
        console.Entries[^1].Message.ShouldBe($"149: {message}");
    }

    [AvaloniaFact]
    public async Task SingleOversizedMessagePreservesUnicode_AndReportsShortening()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        var console = Console(session);
        var prefix = new string('x', GetLogTool.MaxMessageCharacters - 1);
        console.LogError(prefix + "😀tail");
        var result = await Read(session, new { });
        result.GetProperty("entries").GetArrayLength().ShouldBe(1);
        result.GetProperty("entries")[0].GetProperty("message").GetString().ShouldBe(prefix);
        result.GetProperty("entries")[0].GetProperty("message_truncated").GetBoolean().ShouldBeTrue();
        result.GetProperty("truncated").GetBoolean().ShouldBeTrue();
    }

    [AvaloniaFact]
    public async Task PreviewCommandFailureIsReadThroughProductionBridgeAndConsole()
    {
        await using var session = HeadlessAgentSession.Create(TextWriter.Null);
        var console = Console(session);
        var missingScript = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "missing-preview.py");
        var renderer = new NazcaComponentPreviewService("python", missingScript);
        await using var editor = new NewComponentViewModel(
            session.Services.GetRequiredService<ISParameterImportCatalog>(),
            new ComponentGeometryExtractor(renderer, renderer), null,
            session.Services.GetRequiredService<IUserPdkLibrary>(), [], console);
        await editor.RunPreviewCommand.ExecuteAsync(null);
        editor.HasPreview.ShouldBeFalse();
        editor.StatusText.ShouldContain("Preview script not found:");
        var stored = console.Entries.Single(e => e.Message.Contains(missingScript));
        var result = await Read(session, new { level = "Error", text = missingScript });
        var entry = result.GetProperty("entries").EnumerateArray().Single();
        entry.GetProperty("message").GetString().ShouldBe(stored.Message);
        entry.GetProperty("message").GetString().ShouldContain(editor.StatusText);
        entry.GetProperty("timestamp").GetDateTime().ShouldBe(stored.TimeStamp.ToUniversalTime());
    }

    private static ErrorConsoleService Console(HeadlessAgentSession session)
    {
        var console = session.Services.GetRequiredService<ErrorConsoleService>();
        console.Clear();
        return console;
    }

    private static async Task<JsonElement> Call(HeadlessAgentSession session, JsonElement arguments)
    {
        var request = JsonSerializer.SerializeToElement(new
        {
            jsonrpc = "2.0", id = 1, method = "tools/call",
            @params = new { name = "get_log", arguments }
        });
        var response = await session.Dispatcher.DispatchAsync(request, CancellationToken.None);
        using var document = JsonDocument.Parse(response!);
        return document.RootElement.GetProperty("result").Clone();
    }

    private static async Task<JsonElement> Read(HeadlessAgentSession session, object arguments)
    {
        var result = await Call(session, JsonSerializer.SerializeToElement(arguments));
        result.GetProperty("isError").GetBoolean().ShouldBeFalse();
        return Payload(result);
    }

    private static JsonElement Payload(JsonElement result)
    {
        using var document = JsonDocument.Parse(result.GetProperty("content")[0].GetProperty("text").GetString()!);
        return document.RootElement.Clone();
    }
}
