import { Trash2 } from 'lucide-react'
import { Button } from '../../ui/components/button'
import { Input } from '../../ui/components/input'
import { Combobox } from '../../ui/components/combobox'
import type { OpeningLineEditorProps } from '../props/opening-line-editor-props'
import { useActiveCompany } from '../../companies/hooks/use-active-company'
import { amountError, lineError } from '../utils/journal-balance'

/** Una línea de la apertura: cuenta y su saldo en el debe o en el haber. Sin centro de costo, tercero ni concepto. */
export const OpeningLineEditor = ({ index, line, accountOptions, canRemove, onChange, onRemove }: OpeningLineEditorProps) => {
  const { company } = useActiveCompany()
  const error = lineError(line, undefined, company?.countryCode)
  const n = index + 1

  return (
    <div className="grid gap-2 border-b border-line px-4.5 py-3">
      <div className="grid grid-cols-1 items-center gap-2 md:grid-cols-[minmax(0,2fr)_8rem_8rem_auto]">
        <Combobox
          aria-label={`Cuenta de la línea ${n}`}
          placeholder="Busca la cuenta por código o nombre…"
          options={accountOptions}
          value={line.accountPublicId}
          onChange={(accountPublicId) => onChange({ ...line, accountPublicId })}
        />
        <Input
          aria-label={`Debe de la línea ${n}`}
          inputMode="decimal"
          numeric
          placeholder="Debe"
          invalid={amountError(line.debit, company?.countryCode) !== null}
          value={line.debit}
          onChange={(e) => onChange({ ...line, debit: e.target.value })}
        />
        <Input
          aria-label={`Haber de la línea ${n}`}
          inputMode="decimal"
          numeric
          placeholder="Haber"
          invalid={amountError(line.credit, company?.countryCode) !== null}
          value={line.credit}
          onChange={(e) => onChange({ ...line, credit: e.target.value })}
        />
        <Button size="md" iconOnly variant="ghost" aria-label={`Quitar la línea ${n}`} disabled={!canRemove} onClick={onRemove}>
          <Trash2 className="size-4" aria-hidden />
        </Button>
      </div>
      {error && <p className="text-[11.5px] text-error-text">{error}</p>}
    </div>
  )
}
