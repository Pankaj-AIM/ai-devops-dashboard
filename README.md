# AI DevOps Dashboard (POC)

Natural-language dashboard for **on-prem Azure DevOps Server / TFS**.
Type a question in plain English; the backend uses **Anthropic Claude**
(`claude-opus-4-7`) with tool use to pick the right ADO query, fetch live
data, and return a chart spec the React frontend renders automatically.

Audience: higher management — focused on cross-team / cross-sprint roll-ups
(team progress, sprint health, velocity, bug load), not individual work items.

---

## Stack

| Layer    | Tech                                                  |
| -------- | ----------------------------------------------------- |
| Frontend | React 19 + Vite + TypeScript + Recharts + Axios       |
| Backend  | .NET 8 Web API (C#) + raw HTTP to Anthropic Messages  |
| LLM      | Anthropic Claude API — `claude-opus-4-7` with tool use |
| Data     | Azure DevOps Server REST API (PAT auth)               |

```
React (5173)  ──prompt──▶  .NET API (5000)  ──tool calls──▶  api.anthropic.com
                                  │
                                  └──REST + PAT──▶  ADO Server (on-prem)
```

## Project layout

```
ai-devops-dashboard/
├── backend/
│   ├── Controllers/AskController.cs        POST /api/ask
│   ├── Services/
│   │   ├── ClaudeService.cs                tool-use orchestrator (raw HTTP)
│   │   ├── AdoClient.cs                    PAT-authed HTTP client
│   │   └── Tools/
│   │       ├── ToolRegistry.cs             tool dispatch
│   │       └── AdoTools.cs                 typed tool functions
│   ├── Models/AskModels.cs
│   ├── Program.cs
│   └── appsettings.json
└── frontend/
    └── src/
        ├── App.tsx                         prompt UI + suggestions
        └── components/ChartRenderer.tsx    bar / line / pie / table
```

## Configure secrets (do NOT commit)

```sh
cd backend
dotnet user-secrets set "Anthropic:ApiKey"                     "<sk-ant-...>"
dotnet user-secrets set "AzureDevOpsServer:BaseUrl"            "https://tfs.yourcompany.com/tfs/DefaultCollection"
dotnet user-secrets set "AzureDevOpsServer:Project"            "<YourProjectName>"
dotnet user-secrets set "AzureDevOpsServer:PersonalAccessToken" "<your-ado-pat>"
```

The Claude model and `max_tokens` are read from `appsettings.json`
(`Anthropic:Model`, `Anthropic:MaxTokens`); the API key is the only secret.

The PAT needs **Work Items (read)**, **Build (read)** scopes at minimum.

## Run (two terminals)

```sh
# Terminal 1
cd backend
dotnet run
# Listening on http://localhost:5000

# Terminal 2
cd frontend
npm run dev
# Vite at http://localhost:5173
```

Open http://localhost:5173 and try:

- *"Show open bugs by team"*
- *"Sprint completion percentage for the last 5 sprints"*
- *"Team velocity over recent sprints"*
- *"List active user stories in the current sprint"*

## How it works

1. Frontend POSTs `{ prompt }` to `/api/ask`.
2. `ClaudeService` posts to `https://api.anthropic.com/v1/messages` with the
   prompt + all registered tools. The system prompt and tool list are marked
   with `cache_control: ephemeral` so they hit Anthropic's prompt cache on
   repeated requests.
3. Claude returns `stop_reason: "tool_use"` with the tool name and JSON args.
4. The handler runs WIQL / REST calls against ADO Server, shapes the data,
   and tags it with a suggested chart type.
5. The shaped result is sent back to Claude as a `tool_result`; Claude's
   final text becomes the response `explanation`.
6. Response shape: `{ title, chartType, xField, yFields[], data[], explanation }`.
7. `ChartRenderer` picks Bar / Line / Pie / Table based on `chartType`.

## Adding a new question type

1. Add a new `(ChatTool, ToolHandler)` factory in `Services/Tools/AdoTools.cs`.
2. Register it in `ToolRegistry`'s constructor.
3. Done — the LLM will start picking it whenever a user prompt matches the
   tool's description.

## Roadmap beyond the POC

- Project / team selector in the UI (currently single project from config).
- Multi-tool plans (e.g. combine velocity + bug count on one prompt).
- Build / release health tools.
- Cross-project rollups for executive view.
- Auth (Entra ID / Windows auth) replacing hardcoded PAT.
- Caching for expensive WIQL queries.
