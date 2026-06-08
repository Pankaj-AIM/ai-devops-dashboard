using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AiDevOpsDashboard.Models;
using AiDevOpsDashboard.Services.Tools;

namespace AiDevOpsDashboard.Services;

public class ClaudeService
{
    private const string Endpoint = "https://api.anthropic.com/v1/messages";
    private const string AnthropicVersion = "2023-06-01";

    private readonly HttpClient _http;
    private readonly ToolRegistry _tools;
    private readonly AdoClient _ado;
    private readonly string _model;
    private readonly int _maxTokens;
    private readonly ILogger<ClaudeService> _log;

    private const string SystemPrompt =
        "You are an analytics assistant for Azure DevOps Server, used by higher management at RealPage to monitor team health, sprint progress, and bug load across teams. " +
        "When the user asks a question about team progress, sprints, bugs, velocity, or work items, call exactly one of the available tools to fetch real data. " +
        "Do not invent data. Do not call multiple tools unless strictly necessary. " +
        "If no tool matches, respond with plain text explaining what kinds of questions you can answer.";

    public ClaudeService(IConfiguration cfg, ToolRegistry tools, AdoClient ado, ILogger<ClaudeService> log)
    {
        _http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
        var apiKey = cfg["Anthropic:ApiKey"]!;
        _http.DefaultRequestHeaders.Add("x-api-key", apiKey);
        _http.DefaultRequestHeaders.Add("anthropic-version", AnthropicVersion);
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        _model = cfg["Anthropic:Model"] ?? "claude-opus-4-7";
        _maxTokens = int.TryParse(cfg["Anthropic:MaxTokens"], out var n) ? n : 4096;
        _tools = tools;
        _ado = ado;
        _log = log;
    }

    public async Task<AskResponse> AskAsync(string prompt)
    {
        // Build the persistent messages list as raw JSON-friendly objects.
        var messages = new List<object>
        {
            new { role = "user", content = prompt }
        };

        // Tool list — stable across requests, marked with cache_control on the last entry
        // so tools + system prompt are cached together (Anthropic render order: tools -> system -> messages).
        var toolList = _tools.AllTools().ToList();
        var toolJson = new List<object>();
        for (int i = 0; i < toolList.Count; i++)
        {
            var t = toolList[i];
            var tool = new Dictionary<string, object>
            {
                ["name"] = t.Name,
                ["description"] = t.Description,
                ["input_schema"] = JsonSerializer.Deserialize<object>(t.InputSchema.GetRawText())!
            };
            if (i == toolList.Count - 1)
                tool["cache_control"] = new { type = "ephemeral" };
            toolJson.Add(tool);
        }

        ToolResult? lastToolResult = null;
        string? explanation = null;

        for (int iteration = 0; iteration < 3; iteration++)
        {
            var body = new
            {
                model = _model,
                max_tokens = _maxTokens,
                system = SystemPrompt,
                tools = toolJson,
                messages
            };

            using var content = new StringContent(
                JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
            using var res = await _http.PostAsync(Endpoint, content);
            var raw = await res.Content.ReadAsStringAsync();

            if (!res.IsSuccessStatusCode)
                throw new InvalidOperationException(
                    $"Anthropic API {(int)res.StatusCode}: {raw}");

            var doc = JsonDocument.Parse(raw);
            var stopReason = doc.RootElement.GetProperty("stop_reason").GetString();
            var contentBlocks = doc.RootElement.GetProperty("content");

            // Capture assistant's text output (if any) for the explanation field.
            foreach (var block in contentBlocks.EnumerateArray())
            {
                if (block.GetProperty("type").GetString() == "text")
                    explanation = block.GetProperty("text").GetString();
            }

            if (stopReason == "tool_use")
            {
                // Append the assistant turn (entire content array) verbatim — required by the API.
                messages.Add(new
                {
                    role = "assistant",
                    content = JsonSerializer.Deserialize<object>(contentBlocks.GetRawText())!
                });

                var toolResults = new List<object>();
                foreach (var block in contentBlocks.EnumerateArray())
                {
                    if (block.GetProperty("type").GetString() != "tool_use") continue;

                    var toolName = block.GetProperty("name").GetString()!;
                    var toolUseId = block.GetProperty("id").GetString()!;
                    var input = block.GetProperty("input");

                    var handler = _tools.GetHandler(toolName);
                    string resultText;
                    bool isError = false;

                    if (handler is null)
                    {
                        resultText = $"Unknown tool: {toolName}";
                        isError = true;
                    }
                    else
                    {
                        try
                        {
                            lastToolResult = await handler(input, _ado);
                            resultText = JsonSerializer.Serialize(new
                            {
                                title = lastToolResult.Title,
                                rowCount = lastToolResult.Data.Count,
                                sample = lastToolResult.Data.Take(3)
                            });
                        }
                        catch (Exception ex)
                        {
                            _log.LogError(ex, "Tool {Tool} failed", toolName);
                            resultText = $"Error: {ex.Message}";
                            isError = true;
                        }
                    }

                    toolResults.Add(new
                    {
                        type = "tool_result",
                        tool_use_id = toolUseId,
                        content = resultText,
                        is_error = isError
                    });
                }

                messages.Add(new { role = "user", content = toolResults });
                continue;
            }

            // end_turn or anything else terminal
            break;
        }

        if (lastToolResult is null)
        {
            return new AskResponse(
                Title: "No data",
                ChartType: "table",
                XField: "",
                YFields: Array.Empty<string>(),
                Data: new(),
                Explanation: explanation ?? "Sorry, I couldn't map your question to any available data tool yet.");
        }

        return new AskResponse(
            Title: lastToolResult.Title,
            ChartType: lastToolResult.SuggestedChartType,
            XField: lastToolResult.XField,
            YFields: lastToolResult.YFields,
            Data: lastToolResult.Data,
            Explanation: explanation);
    }
}
