import { Trash2 } from 'lucide-react'
import { Button } from '../../ui/components/button'
import { Input } from '../../ui/components/input'
import { Select } from '../../ui/components/select'
import type { JournalLineEditorProps } from '../props/journal-line-editor-props'
import { lineError } from '../utils/journal-balance'

/** Una línea de póliza en captura. Centro de costo y tercero aparecen solo si la cuenta los exige. */
export const JournalLineEditor = ({ index, line, accounts, costCenters, parties, canRemove, onChange, onRemove }: JournalLineEditorProps) => {
  const account = accounts.find((a) => a.publicId === line.accountPublicId)
  const error = lineError(line, account)
  const n = index + 1

  return (
    <div className="grid gap-2 border-b border-line px-4.5 py-3">
      <div className="grid grid-cols-1 items-center gap-2 md:grid-cols-[minmax(0,2fr)_minmax(0,1.4fr)_8rem_8rem_auto]">
        <Select
          aria-label={`Cuenta de la línea ${n}`}
          value={line.accountPublicId}
          onChange={(e) => onChange({ ...line, accountPublicId: e.target.value, costCenterPublicId: '', partyPublicId: '' })}
        >
          <option value="">Cuenta…</option>
          {accounts.map((a) => (
            <option key={a.publicId} value={a.publicId}>
              {a.code} · {a.name}
            </option>
          ))}
        </Select>
        <Input
          aria-label={`Concepto de la línea ${n}`}
          placeholder="Concepto (opcional)"
          value={line.description}
          onChange={(e) => onChange({ ...line, description: e.target.value })}
        />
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

      {(account?.requiresCostCenter || account?.requiresParty) && (
        <div className="grid grid-cols-1 gap-2 md:grid-cols-2">
          {account.requiresCostCenter && (
            <Select
              aria-label={`Centro de costo de la línea ${n}`}
              value={line.costCenterPublicId}
              onChange={(e) => onChange({ ...line, costCenterPublicId: e.target.value })}
            >
              <option value="">Centro de costo…</option>
              {costCenters.map((c) => (
                <option key={c.publicId} value={c.publicId}>
                  {c.code} · {c.name}
                </option>
              ))}
            </Select>
          )}
          {account.requiresParty && (
            <Select aria-label={`Tercero de la línea ${n}`} value={line.partyPublicId} onChange={(e) => onChange({ ...line, partyPublicId: e.target.value })}>
              <option value="">Tercero…</option>
              {parties.map((p) => (
                <option key={p.publicId} value={p.publicId}>
                  {p.code} · {p.name}
                </option>
              ))}
            </Select>
          )}
        </div>
      )}

      {error && <p className="text-[11.5px] text-error-text">{error}</p>}
    </div>
  )
}
