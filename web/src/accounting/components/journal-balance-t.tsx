import { CheckCircle2 } from 'lucide-react'
import { Badge } from '../../ui/components/badge'
import type { JournalBalanceTProps } from '../props/journal-balance-t-props'
import { formatCents } from '../utils/formatters'

/**
 * Cuadre vivo en cuenta T: débito a la izquierda, crédito a la derecha, con la
 * espina central y el travesaño de la zona de libros. Se actualiza al capturar.
 */
export const JournalBalanceT = ({ debitCents, creditCents, debitLabel, creditLabel, balancedLabel, countryCode }: JournalBalanceTProps) => {
  const difference = debitCents - creditCents
  const balanced = difference === 0 && debitCents > 0
  return (
    <div data-testid="journal-balance-t" aria-live="polite" className="min-w-56 flex-1 sm:max-w-80">
      <div className="grid grid-cols-2 border-t-2 border-zone">
        <div className="grid justify-items-end gap-0.5 border-r border-line px-3 pt-1.5">
          <span className="font-mono text-[10.5px] tracking-wider text-zone-text uppercase">{debitLabel}</span>
          <span data-testid="balance-t-debit" className="font-mono text-[13px] font-semibold tabular-nums">
            {formatCents(debitCents, countryCode)}
          </span>
        </div>
        <div className="grid justify-items-start gap-0.5 px-3 pt-1.5">
          <span className="font-mono text-[10.5px] tracking-wider text-zone-text uppercase">{creditLabel}</span>
          <span data-testid="balance-t-credit" className="font-mono text-[13px] font-semibold tabular-nums">
            {formatCents(creditCents, countryCode)}
          </span>
        </div>
      </div>
      <div className="flex justify-center pt-1">
        {balanced ? (
          <Badge tone="success" icon={<CheckCircle2 className="size-3" aria-hidden />}>
            {balancedLabel}
          </Badge>
        ) : (
          <Badge tone="warning">Diferencia: {formatCents(Math.abs(difference), countryCode)}</Badge>
        )}
      </div>
    </div>
  )
}
