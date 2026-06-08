import { useState } from 'react'
import axios from 'axios'
import ChartRenderer, { type AskResponse } from './components/ChartRenderer'
import './App.css'

const API = 'http://localhost:5000/api/ask'

const SUGGESTIONS = [
  'Show open bugs by team',
  'Sprint completion percentage for the last 5 sprints',
  'Team velocity over recent sprints',
  'List active user stories in the current sprint',
]

function App() {
  const [prompt, setPrompt] = useState('')
  const [loading, setLoading] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [result, setResult] = useState<AskResponse | null>(null)

  const ask = async (q: string) => {
    if (!q.trim()) return
    setLoading(true)
    setError(null)
    setResult(null)
    try {
      const res = await axios.post<AskResponse>(API, { prompt: q })
      setResult(res.data)
    } catch (e: any) {
      setError(e?.response?.data?.error ?? e.message)
    } finally {
      setLoading(false)
    }
  }

  return (
    <div className="app">
      <header>
        <h1>TFS Insights</h1>
        <p className="subtitle">Ask anything about your teams, sprints, and work items.</p>
      </header>

      <form
        className="prompt-row"
        onSubmit={(e) => {
          e.preventDefault()
          ask(prompt)
        }}
      >
        <input
          type="text"
          value={prompt}
          onChange={(e) => setPrompt(e.target.value)}
          placeholder="e.g. how many open bugs does each team have?"
          autoFocus
        />
        <button type="submit" disabled={loading}>
          {loading ? 'Thinking…' : 'Ask'}
        </button>
      </form>

      <div className="suggestions">
        {SUGGESTIONS.map((s) => (
          <button key={s} className="chip" onClick={() => { setPrompt(s); ask(s) }}>
            {s}
          </button>
        ))}
      </div>

      {error && <div className="error">Error: {error}</div>}
      {result && <ChartRenderer response={result} />}
    </div>
  )
}

export default App
