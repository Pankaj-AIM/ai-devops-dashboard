using System.Text.Json;

namespace AiDevOpsDashboard.Services.Tools;

public static class AdoTools
{
    private static JsonElement Schema(string json) => JsonDocument.Parse(json).RootElement.Clone();

    public static (ToolDefinition, ToolHandler) GetBugCountByTeam()
    {
        var def = new ToolDefinition(
            Name: "get_bug_count_by_team",
            Description: "Returns the number of open bugs grouped by area path (team). Use for questions like 'how many bugs does each team have'.",
            InputSchema: Schema("""
            {
              "type": "object",
              "properties": {
                "state": { "type": "string", "description": "Work item state filter, e.g. 'Active', 'New'. Defaults to any open state." }
              }
            }
            """)
        );

        ToolHandler handler = async (args, ado) =>
        {
            var state = args.ValueKind == JsonValueKind.Object && args.TryGetProperty("state", out var s)
                ? s.GetString() : null;
            var stateClause = state is null
                ? "[System.State] <> 'Closed' AND [System.State] <> 'Resolved' AND [System.State] <> 'Removed'"
                : $"[System.State] = '{state}'";

            var wiql = new
            {
                query = $"SELECT [System.Id], [System.AreaPath], [System.State] FROM WorkItems " +
                        $"WHERE [System.TeamProject] = @project AND [System.WorkItemType] = 'Bug' AND {stateClause}"
            };

            var result = await ado.PostJsonAsync("_apis/wit/wiql", wiql);
            var ids = result.GetProperty("workItems").EnumerateArray()
                .Select(w => w.GetProperty("id").GetInt32()).Take(200).ToList();

            if (ids.Count == 0)
                return new ToolResult("Open bugs by team", "bar", "team", new[] { "count" }, new());

            var idCsv = string.Join(",", ids);
            var details = await ado.GetAsync($"_apis/wit/workitems?ids={idCsv}&fields=System.AreaPath");

            var grouped = details.GetProperty("value").EnumerateArray()
                .Select(w => w.GetProperty("fields").GetProperty("System.AreaPath").GetString() ?? "Unassigned")
                .GroupBy(p => p.Split('\\').Last())
                .Select(g => new Dictionary<string, object> { ["team"] = g.Key, ["count"] = g.Count() })
                .OrderByDescending(d => (int)d["count"])
                .ToList();

            return new ToolResult("Open bugs by team", "bar", "team", new[] { "count" }, grouped);
        };

        return (def, handler);
    }

    public static (ToolDefinition, ToolHandler) GetSprintCompletion()
    {
        var def = new ToolDefinition(
            Name: "get_sprint_completion",
            Description: "Returns completion percentage per recent sprint (iterations). Use for questions about sprint health, sprint progress, or sprint completion trends.",
            InputSchema: Schema("""
            {
              "type": "object",
              "properties": {
                "sprintCount": { "type": "integer", "description": "Number of recent sprints to include. Defaults to 5." }
              }
            }
            """)
        );

        ToolHandler handler = async (args, ado) =>
        {
            var count = args.ValueKind == JsonValueKind.Object && args.TryGetProperty("sprintCount", out var c)
                ? c.GetInt32() : 5;

            var iterList = (await ado.GetProjectIterationsAsync(count))
                .AsEnumerable().Reverse().ToList();

            var rows = new List<Dictionary<string, object>>();
            foreach (var it in iterList)
            {
                var path = it.WiqlPath.Replace("'", "''");
                var wiql = new
                {
                    query = $"SELECT [System.Id], [System.State] FROM WorkItems " +
                            $"WHERE [System.TeamProject] = @project AND [System.IterationPath] UNDER '{path}' " +
                            $"AND [System.WorkItemType] IN ('User Story','Task','Bug')"
                };
                var res = await ado.PostJsonAsync("_apis/wit/wiql", wiql);
                var ids = res.GetProperty("workItems").EnumerateArray().Select(w => w.GetProperty("id").GetInt32()).ToList();
                if (ids.Count == 0)
                {
                    rows.Add(new() { ["sprint"] = it.Name, ["completionPct"] = 0 });
                    continue;
                }
                var details = await ado.GetAsync($"_apis/wit/workitems?ids={string.Join(",", ids.Take(200))}&fields=System.State");
                var states = details.GetProperty("value").EnumerateArray()
                    .Select(w => w.GetProperty("fields").GetProperty("System.State").GetString() ?? "")
                    .ToList();
                var done = states.Count(s => s is "Closed" or "Done" or "Resolved");
                var pct = (int)Math.Round(100.0 * done / states.Count);
                rows.Add(new() { ["sprint"] = it.Name, ["completionPct"] = pct });
            }

            return new ToolResult("Sprint completion %", "line", "sprint", new[] { "completionPct" }, rows);
        };

        return (def, handler);
    }

    public static (ToolDefinition, ToolHandler) GetTeamVelocity()
    {
        var def = new ToolDefinition(
            Name: "get_team_velocity",
            Description: "Returns total story points completed per recent sprint. Use for questions about team velocity or throughput.",
            InputSchema: Schema("""
            {
              "type": "object",
              "properties": {
                "sprintCount": { "type": "integer", "description": "Number of recent sprints. Defaults to 5." }
              }
            }
            """)
        );

        ToolHandler handler = async (args, ado) =>
        {
            var count = args.ValueKind == JsonValueKind.Object && args.TryGetProperty("sprintCount", out var c)
                ? c.GetInt32() : 5;

            var iterList = (await ado.GetProjectIterationsAsync(count))
                .AsEnumerable().Reverse().ToList();

            var rows = new List<Dictionary<string, object>>();
            foreach (var it in iterList)
            {
                var path = it.WiqlPath.Replace("'", "''");
                var wiql = new
                {
                    query = $"SELECT [System.Id] FROM WorkItems " +
                            $"WHERE [System.TeamProject] = @project AND [System.IterationPath] UNDER '{path}' " +
                            $"AND [System.WorkItemType] = 'User Story' AND [System.State] IN ('Closed','Done','Resolved')"
                };
                var res = await ado.PostJsonAsync("_apis/wit/wiql", wiql);
                var ids = res.GetProperty("workItems").EnumerateArray().Select(w => w.GetProperty("id").GetInt32()).ToList();
                double points = 0;
                if (ids.Count > 0)
                {
                    var details = await ado.GetAsync(
                        $"_apis/wit/workitems?ids={string.Join(",", ids.Take(200))}&fields=Microsoft.VSTS.Scheduling.StoryPoints");
                    foreach (var w in details.GetProperty("value").EnumerateArray())
                    {
                        if (w.GetProperty("fields").TryGetProperty("Microsoft.VSTS.Scheduling.StoryPoints", out var p)
                            && p.ValueKind == JsonValueKind.Number)
                            points += p.GetDouble();
                    }
                }
                rows.Add(new() { ["sprint"] = it.Name, ["storyPoints"] = points });
            }

            return new ToolResult("Team velocity (story points)", "bar", "sprint", new[] { "storyPoints" }, rows);
        };

        return (def, handler);
    }

    public static (ToolDefinition, ToolHandler) GetWorkItemsByQuery()
    {
        var def = new ToolDefinition(
            Name: "get_work_items",
            Description: "Generic work-item lookup. Returns a table of work items matching a structured filter. Use only when no aggregate tool fits.",
            InputSchema: Schema("""
            {
              "type": "object",
              "properties": {
                "workItemType": { "type": "string", "description": "e.g. 'Bug', 'User Story', 'Task'" },
                "state": { "type": "string", "description": "Optional state filter" },
                "iterationPath": { "type": "string", "description": "Optional iteration path filter (current sprint, etc.)" },
                "top": { "type": "integer", "description": "Max rows (default 25, max 100)" }
              },
              "required": ["workItemType"]
            }
            """)
        );

        ToolHandler handler = async (args, ado) =>
        {
            var type = args.GetProperty("workItemType").GetString()!;
            var top = args.TryGetProperty("top", out var t) ? Math.Min(t.GetInt32(), 100) : 25;
            var clauses = new List<string> { $"[System.WorkItemType] = '{type}'" };
            if (args.TryGetProperty("state", out var st) && st.ValueKind == JsonValueKind.String)
                clauses.Add($"[System.State] = '{st.GetString()}'");
            if (args.TryGetProperty("iterationPath", out var ip) && ip.ValueKind == JsonValueKind.String)
                clauses.Add($"[System.IterationPath] = '{ip.GetString()!.Replace("'", "''")}'");

            var wiql = new
            {
                query = $"SELECT [System.Id], [System.Title], [System.State], [System.AssignedTo] FROM WorkItems " +
                        $"WHERE [System.TeamProject] = @project AND " + string.Join(" AND ", clauses)
            };

            var res = await ado.PostJsonAsync("_apis/wit/wiql", wiql);
            var ids = res.GetProperty("workItems").EnumerateArray()
                .Select(w => w.GetProperty("id").GetInt32()).Take(top).ToList();

            var rows = new List<Dictionary<string, object>>();
            if (ids.Count > 0)
            {
                var details = await ado.GetAsync(
                    $"_apis/wit/workitems?ids={string.Join(",", ids)}&fields=System.Id,System.Title,System.State,System.AssignedTo");
                foreach (var w in details.GetProperty("value").EnumerateArray())
                {
                    var f = w.GetProperty("fields");
                    rows.Add(new()
                    {
                        ["id"] = f.GetProperty("System.Id").GetInt32(),
                        ["title"] = f.GetProperty("System.Title").GetString() ?? "",
                        ["state"] = f.GetProperty("System.State").GetString() ?? "",
                        ["assignedTo"] = f.TryGetProperty("System.AssignedTo", out var a)
                            && a.TryGetProperty("displayName", out var dn) ? dn.GetString() ?? "" : ""
                    });
                }
            }

            return new ToolResult($"{type}s", "table", "id", new[] { "title", "state", "assignedTo" }, rows);
        };

        return (def, handler);
    }
}
