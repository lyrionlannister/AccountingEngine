import { CheckCircle2, TriangleAlert } from 'lucide-react'
import { useActiveCompany } from '../../companies/hooks/use-active-company'
import { Badge } from '../../ui/components/badge'
import type { JournalLinesTableProps } from '../props/journal-lines-table-props'
import { formatAmount, formatCents, toCents } from '../utils/formatters'

/** Líneas de una póliza en estilo libro: Debe y Haber separados, totales en centavos con regla doble. */
export const JournalLinesTable = ({ lines }: JournalLinesTableProps) => {
  const { terms } = useActiveCompany()
  const debitCents = lines.reduce((sum, l) => sum + toCents(l.debitAmount), 0)
  const creditCents = lines.reduce((sum, l) => sum + toCents(l.creditAmount), 0)
  const balanced = debitCents === creditCents

  return (
    <div className="overflow-x-auto">
      <table className="w-full border-collapse font-body text-[12.5px]">
        <thead>
          <tr className="font-mono text-[10.5px] tracking-wider text-zone-text uppercase">
            <th className="border-y border-line bg-bg px-3 py-2.5 pl-4.5 text-left font-medium">Cuenta</th>
            <th className="border-y border-line bg-bg px-3 py-2.5 text-left font-medium">Concepto</th>
            <th className="border-y border-line bg-bg px-3 py-2.5 text-left font-medium">Moneda</th>
            <th className="border-y border-line bg-bg px-3 py-2.5 text-right font-medium">{terms.debit}</th>
            <th className="border-y border-line bg-bg px-3 py-2.5 pr-4.5 text-right font-medium">{terms.credit}</th>
          </tr>
        </thead>
        <tbody>
          {lines.map((line, i) => (
            <tr key={i} className="hover:bg-row-hover">
              <td className="border-b border-line px-3 py-2.5 pl-4.5">
                <span className="font-mono tabular-nums text-muted">{line.accountCode}</span>{' '}
                <span className="text-text">{line.accountName}</span>
              </td>
              <td className="border-b border-line px-3 py-2.5 text-muted">{line.description ?? '—'}</td>
              <td className="border-b border-line px-3 py-2.5 font-mono text-muted">{line.currencyCode}</td>
              <td className="border-b border-line px-3 py-2.5 text-right font-mono tabular-nums whitespace-nowrap">
                {line.debitAmount ? formatAmount(line.debitAmount) : ''}
              </td>
              <td className="border-b border-line px-3 py-2.5 pr-4.5 text-right font-mono tabular-nums whitespace-nowrap">
                {line.creditAmount ? formatAmount(line.creditAmount) : ''}
              </td>
            </tr>
          ))}
        </tbody>
        <tfoot>
          <tr className="font-semibold">
            <td colSpan={3} className="px-3 py-3 pl-4.5">
              {balanced ? (
                <Badge tone="success" icon={<CheckCircle2 className="size-3" aria-hidden />}>
                  {terms.balanced}
                </Badge>
              ) : (
                <Badge tone="error" icon={<TriangleAlert className="size-3" aria-hidden />}>
                  {terms.unbalanced}
                </Badge>
              )}
            </td>
            <td data-testid="total-debit" className="border-b-[3px] border-double border-text px-3 py-3 text-right font-mono tabular-nums whitespace-nowrap">
              {formatCents(debitCents)}
            </td>
            <td data-testid="total-credit" className="border-b-[3px] border-double border-text px-3 py-3 pr-4.5 text-right font-mono tabular-nums whitespace-nowrap">
              {formatCents(creditCents)}
            </td>
          </tr>
        </tfoot>
      </table>
    </div>
  )
}
