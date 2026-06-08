namespace AiDevOpsDashboard.Models;

public record AskRequest(string Prompt);

public record AskResponse(
    string Title,
    string ChartType,        // "bar" | "line" | "pie" | "table"
    string XField,
    string[] YFields,
    List<Dictionary<string, object>> Data,
    string? Explanation
);
