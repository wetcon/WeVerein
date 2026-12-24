import { useId } from 'react'
import { Bar, BarChart, CartesianGrid, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import NavigationIcon from './NavigationIcon'

export type PollResult = { pollOptionId: string; text: string; votes: number; percent: number }

/** Zeigt die freigegebenen Ergebnisse mit vergleichbaren Balken und genauen Werten je Option. */
export default function PollResults({ results, totalVotes }: { results: PollResult[]; totalVotes: number }) {
  const headingId = useId()
  const number = new Intl.NumberFormat('de-DE')

  return <section className="poll-results" aria-labelledby={headingId}>
    <h3 id={headingId}>Ergebnis</h3>
    <p className="dt-muted">Abgegebene Stimmen: {number.format(totalVotes)}</p>
    <div className="poll-results__scroll" role={results.length > 10 ? 'region' : undefined}
      tabIndex={results.length > 10 ? 0 : undefined} aria-label={results.length > 10 ? 'Balkendiagramm scrollen' : undefined}>
      <ResponsiveContainer width="100%" height={Math.max(112, results.length * 36 + 32)}>
        <BarChart data={results} layout="vertical" margin={{ top: 4, right: 20, bottom: 4, left: 0 }}>
          <CartesianGrid horizontal={false} stroke="var(--dt-line)" />
          <XAxis type="number" domain={[0, 100]} ticks={[0, 25, 50, 75, 100]}
            tickFormatter={(value: number) => `${value} %`} tick={{ fontSize: 11, fill: 'var(--dt-muted)' }} />
          <YAxis type="category" dataKey="text" width={104} interval={0} tickLine={false}
            tickFormatter={(value: string) => value.length > 14 ? `${value.slice(0, 13)}…` : value}
            tick={{ fontSize: 12, fill: 'var(--dt-muted)' }} />
          <Tooltip isAnimationActive={false} contentStyle={{ borderRadius: 6, maxWidth: 280, whiteSpace: 'normal', overflowWrap: 'anywhere' }}
            formatter={(value, _name, item) => [`${number.format(Number(value))} % · ${number.format(item.payload.votes)} Stimmen`, 'Anteil']} />
          <Bar dataKey="percent" name="Anteil" fill="var(--dt-green)" barSize={18} isAnimationActive={false} />
        </BarChart>
      </ResponsiveContainer>
    </div>
    <details>
      <summary><NavigationIcon name="columns" />Ergebnisse als Tabelle</summary>
      <div className="dt-table-scroll"><table className="dt-table" aria-label="Stimmen und Anteile je Option">
        <thead><tr><th scope="col">Option</th><th scope="col">Stimmen</th><th scope="col">Anteil</th></tr></thead>
        <tbody>{results.map((result) => <tr key={result.pollOptionId}>
          <th scope="row">{result.text}</th><td>{number.format(result.votes)}</td><td>{number.format(result.percent)} %</td>
        </tr>)}</tbody>
      </table></div>
    </details>
  </section>
}
