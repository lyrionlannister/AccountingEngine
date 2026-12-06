import { Trash2 } from 'lucide-react'
import { Button } from '../../ui/components/button'
import { Input } from '../../ui/components/input'
import { Select } from '../../ui/components/select'
import type { OpeningLineEditorProps } from '../props/opening-line-editor-props'
import { lineError } from '../utils/journal-balance'

/** Una línea de la apertura: cuenta y su saldo en el debe o en el haber. Sin centro de costo, tercero ni concepto. */
export const OpeningLineEditor = ({ index, line, accounts, canRemove, onChange, onRemove }: OpeningLineEditorProps) => {
  const error = lineError(line, undefined)
  const n = index + 1

  return (
    <div className="grid gap-2 border-b border-line px-4.5 py-3">
      <div className="grid grid-cols-1 items-center gap-2 md:grid-cols-[minmax(0,2fr)_8rem_8rem_auto]">
        <Select aria-label={`Cuenta de la línea ${n}`} value={line.accountPublicId} onChange={(e) => onChange({ ...line, accountPublicId: e.target.value })}>
          <option value="">Cuenta…</option>
          {accounts.map((a) => (
            <option key={a.publicId} value={a.publicId}>
              {a.code} · {a.name}
            </option>
          ))}
        </Select>
        <Input
          aria-label={`Debe de la línea ${n}`}
          inputMode="decimal"
          numeric
          placeholder="Debe"
          value={line.debit}
          onChange={(e) => onChange({ ...line, debit: e.target.value })}
        />
        <Input
          aria-label={`Haber de la línea ${n}`}
          inputMode="decimal"
          numeric
          placeholder="Haber"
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
