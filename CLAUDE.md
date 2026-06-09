# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Architecture

Monorepo with two independently started servers:

- **Frontend** — React 19 + TypeScript + Vite, runs at `http://localhost:5173`
- **Backend** — .NET 8 Web API (C#), runs at `http://localhost:5000`

Both must be running for the app to function. The frontend calls `POST /api/ask` on the backend, which orchestrates an Anthropic tool-use loop (up to 3 iterations) against an on-premises Azure DevOps Server instance.

### Tool-use response shape

Claude returns structured JSON:
```json
{ "title": "...", "chartType": "bar|line|pie|table", "xField": "...", "yFields": [...], "data": [...], "explanation": "..." }
```

### ADO tools available to Claude

- `get_bug_count_by_team` — open bugs grouped by area path
- `get_sprint_completion` — completion % per recent sprint
- `get_team_velocity` — story points completed per sprint
- `get_work_items` — generic WIQL-backed work-item lookup

## Dev Commands

### Frontend
```bash
cd frontend
npm run dev       # dev server at :5173
npm run build     # tsc -b && vite build
npm run lint      # ESLint (flat config — eslint.config.js)
npm run preview   # preview production build
```

### Backend
```bash
cd backend
dotnet run        # API server at :5000
```

## Secrets Setup

The backend uses `dotnet user-secrets` (never hardcode secrets):

```bash
cd backend
dotnet user-secrets set "Anthropic:ApiKey" "sk-ant-..."
dotnet user-secrets set "AzureDevOpsServer:BaseUrl" "https://tfs.yourcompany.com/tfs/DefaultCollection"
dotnet user-secrets set "AzureDevOpsServer:Project" "YourProject"
dotnet user-secrets set "AzureDevOpsServer:PersonalAccessToken" "your-pat"
```

ADO PAT requires: **Work Items (Read)** and **Build (Read)** scopes.

The Anthropic model is configured in `backend/appsettings.json` under `Anthropic:Model` — change it there.

## Code Style

### TypeScript
- Strict compiler settings: `noUnusedLocals` and `noUnusedParameters` are both `true` — unused variables cause build failures
- ESLint uses the new **flat config format** (`eslint.config.js`) — do not create `.eslintrc` files
- No Prettier or Biome configured; formatting is manual

### C#
- Nullable reference types are **enabled** — all reference types must be null-safe
- Use `record` types for DTOs (see `AskModels.cs`)
- Dependency injection via constructor, async/await throughout

## Git Conventions

Use [Conventional Commits](https://www.conventionalcommits.org/):
```
feat: add sprint burndown chart type
fix: handle empty ADO work item response
chore: bump TypeScript to 6.1
refactor: extract tool dispatch into registry
docs: update secrets setup in README
```
