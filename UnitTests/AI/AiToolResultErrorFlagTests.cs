using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using CAP.Avalonia.Services;
using CAP.Avalonia.Services.AiTools;
using CAP.Avalonia.ViewModels.AI;
using CAP_Core.Preferences;
using Moq;
using Shouldly;
using UnitTests.AgentBridge;
using AvaloniaFactAttribute = Avalonia.Headless.XUnit.AvaloniaFactAttribute;

namespace UnitTests.AI;

/// <summary>
/// The in-app assistant tells the model which tool calls failed: a failing tool's
/// <c>tool_result</c> carries <c>is_error: true</c>, a successful one <c>false</c>.
/// </summary>
public class AiToolResultErrorFlagTests
{
    private const string ToolUseReply = """
        {"stop_reason":"tool_use","content":[
          {"type":"tool_use","id":"ok","name":"good_tool","input":{}},
          {"type":"tool_use","id":"failed","name":"failing_tool","input":{}},
          {"type":"tool_use","id":"crashed","name":"crashing_tool","input":{}},
          {"type":"tool_use","id":"unknown","name":"no_such_tool","input":{}}]}
        """;

    private const string EndTurnReply = """{"stop_reason":"end_turn","content":[{"type":"text","text":"done"}]}""";

    [Fact]
    public async Task ToolResult_FailureIsFlagged_SuccessIsNot()
    {
        var api = new RecordingAnthropicApi(ToolUseReply, EndTurnReply);
        var service = new AiService(new HttpClient(api));
        service.SetApiKey("test-key");

        await service.SendMessageWithToolsAsync("go", [], [], (name, _) => name switch
        {
            "good_tool" => Task.FromResult("Errors: none"),
            "failing_tool" => throw new AiToolFailureException("Component 'x' not found."),
            "crashing_tool" => throw new InvalidOperationException("boom"),
            _ => throw new AiToolFailureException("Unknown tool"),
        });

        var results = api.ToolResultsOfLastRequest();
        results["ok"].IsError.ShouldBeFalse();
        results["ok"].Content.ShouldBe("Errors: none");
        results["failed"].IsError.ShouldBeTrue();
        results["failed"].Content.ShouldBe("Component 'x' not found.");
        results["crashed"].IsError.ShouldBeTrue();
        results["crashed"].Content.ShouldContain("boom");
    }

    [AvaloniaFact]
    public async Task AssistantViewModel_FailedAndUnknownTools_ReachTheModelAsErrors()
    {
        var api = new RecordingAnthropicApi(ToolUseReply, EndTurnReply);
        var service = new AiService(new HttpClient(api));
        service.SetApiKey("test-key");
        var registry = new AiToolRegistry([
            new FixedAiTool("good_tool", "Errors: none"),
            new ThrowingAiTool("failing_tool", new AiToolFailureException("Component 'x' not found.")),
            new ThrowingAiTool("crashing_tool", new InvalidOperationException("boom")),
        ]);
        var vm = new AiAssistantViewModel(Mock.Of<IUrlLauncher>(), service,
            Mock.Of<IAiPreferences>(p => p.GetAiApiKey() == ""), registry) { UserInput = "go" };

        await vm.SendMessageCommand.ExecuteAsync(null);

        var results = api.ToolResultsOfLastRequest();
        results["ok"].IsError.ShouldBeFalse();
        results["failed"].IsError.ShouldBeTrue();
        results["failed"].Content.ShouldBe("Component 'x' not found.");
        results["crashed"].IsError.ShouldBeTrue();
        results["crashed"].Content.ShouldContain("boom");
        results["unknown"].IsError.ShouldBeTrue();
        results["unknown"].Content.ShouldContain("no_such_tool");
        vm.Messages[^1].Content.ShouldBe("done");
    }

    private sealed class ThrowingAiTool(string name, Exception failure) : IAiTool
    {
        public string Name => name;
        public string Description => "Throws " + failure.GetType().Name;
        public object InputSchema => new { type = "object", properties = new { } };
        public Task<string> ExecuteAsync(JsonElement input) => Task.FromException<string>(failure);
    }

    /// <summary>Answers Anthropic API requests from a script and keeps each request body.</summary>
    private sealed class RecordingAnthropicApi(params string[] replies) : HttpMessageHandler
    {
        private readonly Queue<string> _replies = new(replies);
        private readonly List<string> _requests = [];

        public Dictionary<string, (bool IsError, string Content)> ToolResultsOfLastRequest()
        {
            using var body = JsonDocument.Parse(_requests[^1]);
            var lastMessage = body.RootElement.GetProperty("messages").EnumerateArray().Last();
            return lastMessage.GetProperty("content").EnumerateArray()
                .Where(block => block.GetProperty("type").GetString() == "tool_result")
                .ToDictionary(
                    block => block.GetProperty("tool_use_id").GetString()!,
                    block => (block.GetProperty("is_error").GetBoolean(), block.GetProperty("content").GetString()!));
        }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            _requests.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(_replies.Dequeue(), Encoding.UTF8, "application/json"),
            };
        }
    }
}
