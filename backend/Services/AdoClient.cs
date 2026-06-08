using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace AiDevOpsDashboard.Services;

public class AdoClient
{
    private readonly HttpClient _http;
    private readonly string _baseUrl;
    private readonly string _project;
    private readonly string _apiVersion;
    private readonly ILogger<AdoClient> _log;

    public AdoClient(HttpClient http, IConfiguration cfg, ILogger<AdoClient> log)
    {
        _http = http;
        _baseUrl = cfg["AzureDevOpsServer:BaseUrl"]!.TrimEnd('/');
        _project = cfg["AzureDevOpsServer:Project"]!;
        _apiVersion = cfg["AzureDevOpsServer:ApiVersion"] ?? "7.1";
        var pat = cfg["AzureDevOpsServer:PersonalAccessToken"]!;
        var token = Convert.ToBase64String(Encoding.ASCII.GetBytes($":{pat}"));
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", token);
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        _log = log;
    }

    public string Project => _project;

    public record Iteration(string Name, string WiqlPath, DateTime? FinishDate);

    /// <summary>
    /// Returns every leaf iteration under the project, regardless of team assignment,
    /// newest-finishing first. Uses the classification-nodes endpoint so a management
    /// view sees sprints across all teams (the team-scoped iterations endpoint only
    /// returns sprints assigned to that team's backlog).
    /// </summary>
    public async Task<List<Iteration>> GetProjectIterationsAsync(int? take = null)
    {
        // $depth=10 is deeper than any real iteration tree
        var root = await GetAsync("_apis/wit/classificationnodes/iterations?$depth=10");
        var leaves = new List<Iteration>();
        FlattenIterations(root, leaves);
        var ordered = leaves
            .OrderByDescending(i => i.FinishDate ?? DateTime.MinValue)
            .ToList();
        return take.HasValue ? ordered.Take(take.Value).ToList() : ordered;
    }

    private static void FlattenIterations(JsonElement node, List<Iteration> acc)
    {
        var hasChildren = node.TryGetProperty("hasChildren", out var hc) && hc.GetBoolean();
        if (hasChildren && node.TryGetProperty("children", out var children))
        {
            foreach (var c in children.EnumerateArray()) FlattenIterations(c, acc);
            return;
        }
        // Leaf node = a sprint
        var name = node.GetProperty("name").GetString() ?? "";
        var apiPath = node.GetProperty("path").GetString() ?? ""; // "\Project\Iteration\Sprint 1"
        // Convert API path → WIQL iteration path ("Project\Sprint 1")
        var wiqlPath = apiPath.TrimStart('\\').Replace("\\Iteration\\", "\\");
        DateTime? finish = null;
        if (node.TryGetProperty("attributes", out var attrs)
            && attrs.TryGetProperty("finishDate", out var f)
            && f.ValueKind == JsonValueKind.String
            && DateTime.TryParse(f.GetString(), out var parsed))
        {
            finish = parsed;
        }
        acc.Add(new Iteration(name, wiqlPath, finish));
    }

    public async Task<JsonElement> GetAsync(string path, string? apiVersion = null)
    {
        var url = BuildUrl(path, apiVersion);
        using var res = await _http.GetAsync(url);
        await EnsureSuccess(res, "GET", url);
        using var s = await res.Content.ReadAsStreamAsync();
        return (await JsonDocument.ParseAsync(s)).RootElement.Clone();
    }

    public async Task<JsonElement> PostJsonAsync(string path, object body, string? apiVersion = null)
    {
        var url = BuildUrl(path, apiVersion);
        var json = JsonSerializer.Serialize(body);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var res = await _http.PostAsync(url, content);
        await EnsureSuccess(res, "POST", url);
        using var s = await res.Content.ReadAsStreamAsync();
        return (await JsonDocument.ParseAsync(s)).RootElement.Clone();
    }

    private string BuildUrl(string path, string? apiVersion)
    {
        var ver = apiVersion ?? _apiVersion;
        var sep = path.Contains('?') ? "&" : "?";
        return $"{_baseUrl}/{_project}/{path.TrimStart('/')}{sep}api-version={ver}";
    }

    private async Task EnsureSuccess(HttpResponseMessage res, string verb, string url)
    {
        if (res.IsSuccessStatusCode) return;
        var body = await res.Content.ReadAsStringAsync();
        var snippet = body.Length > 400 ? body[..400] + "…" : body;
        _log.LogWarning("ADO {Verb} {Url} -> {Status}: {Body}", verb, url, (int)res.StatusCode, snippet);
        throw new InvalidOperationException(
            $"ADO {verb} {url} -> {(int)res.StatusCode} {res.StatusCode}. Body: {snippet}");
    }
}
