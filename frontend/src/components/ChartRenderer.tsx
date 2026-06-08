import {
  BarChart, Bar, LineChart, Line, PieChart, Pie, Cell,
  XAxis, YAxis, CartesianGrid, Tooltip, Legend, ResponsiveContainer,
} from 'recharts'

export type AskResponse = {
  title: string
  chartType: 'bar' | 'line' | 'pie' | 'table'
  xField: string
  yFields: string[]
  data: Record<string, any>[]
  explanation?: string | null
}

const PALETTE = ['#3b82f6', '#10b981', '#f59e0b', '#ef4444', '#8b5cf6', '#06b6d4', '#ec4899']

export default function ChartRenderer({ response }: { response: AskResponse }) {
  const { title, chartType, xField, yFields, data, explanation } = response

  if (data.length === 0) {
    return (
      <section className="result">
        <h2>{title}</h2>
        <p className="empty">No data returned.</p>
        {explanation && <p className="explain">{explanation}</p>}
      </section>
    )
  }

  return (
    <section className="result">
      <h2>{title}</h2>
      {explanation && <p className="explain">{explanation}</p>}

      {chartType === 'table' ? (
        <Table data={data} columns={[xField, ...yFields].filter(Boolean)} />
      ) : (
        <div className="chart-wrap">
          <ResponsiveContainer width="100%" height={360}>
            {chartType === 'bar' ? (
              <BarChart data={data}>
                <CartesianGrid strokeDasharray="3 3" />
                <XAxis dataKey={xField} />
                <YAxis />
                <Tooltip />
                <Legend />
                {yFields.map((y, i) => (
                  <Bar key={y} dataKey={y} fill={PALETTE[i % PALETTE.length]} />
                ))}
              </BarChart>
            ) : chartType === 'line' ? (
              <LineChart data={data}>
                <CartesianGrid strokeDasharray="3 3" />
                <XAxis dataKey={xField} />
                <YAxis />
                <Tooltip />
                <Legend />
                {yFields.map((y, i) => (
                  <Line key={y} dataKey={y} stroke={PALETTE[i % PALETTE.length]} strokeWidth={2} />
                ))}
              </LineChart>
            ) : (
              <PieChart>
                <Tooltip />
                <Legend />
                <Pie
                  data={data}
                  dataKey={yFields[0]}
                  nameKey={xField}
                  outerRadius={120}
                  label
                >
                  {data.map((_, i) => (
                    <Cell key={i} fill={PALETTE[i % PALETTE.length]} />
                  ))}
                </Pie>
              </PieChart>
            )}
          </ResponsiveContainer>
        </div>
      )}
    </section>
  )
}

function Table({ data, columns }: { data: Record<string, any>[]; columns: string[] }) {
  return (
    <div className="table-wrap">
      <table>
        <thead>
          <tr>{columns.map((c) => <th key={c}>{c}</th>)}</tr>
        </thead>
        <tbody>
          {data.map((row, i) => (
            <tr key={i}>
              {columns.map((c) => <td key={c}>{String(row[c] ?? '')}</td>)}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}
