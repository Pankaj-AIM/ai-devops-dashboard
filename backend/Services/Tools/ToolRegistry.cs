using System.Text.Json;

namespace AiDevOpsDashboard.Services.Tools;

public record ToolResult(
    string Title,
    string SuggestedChartType,
    string XField,
    string[] YFields,
    List<Dictionary<string, object>> Data
);

public record ToolDefinition(string Name, string Description, JsonElement InputSchema);

public delegate Task<ToolResult> ToolHandler(JsonElement args, AdoClient ado);

public class ToolRegistry
{
    private readonly Dictionary<string, (ToolDefinition Def, ToolHandler Handler)> _tools = new();

    public ToolRegistry()
    {
        Register(AdoTools.GetBugCountByTeam());
        Register(AdoTools.GetSprintCompletion());
        Register(AdoTools.GetTeamVelocity());
        Register(AdoTools.GetWorkItemsByQuery());
    }

    private void Register((ToolDefinition Def, ToolHandler Handler) t) =>
        _tools[t.Def.Name] = t;

    public IEnumerable<ToolDefinition> AllTools() => _tools.Values.Select(v => v.Def);

    public ToolHandler? GetHandler(string name) =>
        _tools.TryGetValue(name, out var v) ? v.Handler : null;
}
