import { Trash2 } from 'lucide-react'
import { Button } from '../../ui/components/button'
import { Input } from '../../ui/components/input'
import { Combobox } from '../../ui/components/combobox'
import type { JournalLineEditorProps } from '../props/journal-line-editor-props'
import { useActiveCompany } from '../../companies/hooks/use-active-company'
import { amountError, lineError } from '../utils/journal-balance'

/** Una línea de póliza en captura. Centro de costo y tercero aparecen solo si la cuenta los exige. */
export const JournalLineEditor = ({
  index,
  line,
  accounts,
  accountOptions,
  costCenterOptions,
  partyOptions,
  canRemove,
  onChange,
  onRemove,
}: JournalLineEditorProps) => {
  const account = accounts.find((a) => a.publicId === line.accountPublicId)
  const { company, terms } = useActiveCompany()
  const error = lineError(line, account, company?.countryCode, terms)
  const n = index + 1

  return (
    <div className="grid gap-2 border-b border-line px-4.5 py-3">
      <div className="grid grid-cols-1 items-center gap-2 md:grid-cols-[minmax(0,2fr)_minmax(0,1.4fr)_8rem_8rem_auto]">
        <Combobox
          aria-label={`Cuenta de la línea ${n}`}
          placeholder="Busca la cuenta por código o nombre…"
          options={accountOptions}
          value={line.accountPublicId}
          onChange={(accountPublicId) => onChange({ ...line, accountPublicId, costCenterPublicId: '', partyPublicId: '' })}
        />
        <Input
          aria-label={`Concepto de la línea ${n}`}
          placeholder="Concepto (opcional)"
          value={line.description}
          onChange={(e) => onChange({ ...line, description: e.target.value })}
        />
        <Input
          aria-label={`${terms.debit} de la línea ${n}`}
          inputMode="decimal"
          numeric
          placeholder={terms.debit}
          invalid={amountError(line.debit, company?.countryCode) !== null}
          value={line.debit}
          onChange={(e) => onChange({ ...line, debit: e.target.value })}
        />
        <Input
          aria-label={`${terms.credit} de la línea ${n}`}
          inputMode="decimal"
          numeric
          placeholder={terms.credit}
          invalid={amountError(line.credit, company?.countryCode) !== null}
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
            <Combobox
              aria-label={`${terms.costCenter} de la línea ${n}`}
              placeholder={`${terms.costCenter}…`}
              options={costCenterOptions}
              value={line.costCenterPublicId}
              onChange={(costCenterPublicId) => onChange({ ...line, costCenterPublicId })}
            />
          )}
          {account.requiresParty && (
            <Combobox
              aria-label={`${terms.thirdParty} de la línea ${n}`}
              placeholder={`${terms.thirdParty}…`}
              options={partyOptions}
              value={line.partyPublicId}
              onChange={(partyPublicId) => onChange({ ...line, partyPublicId })}
            />
          )}
        </div>
      )}

      {error && <p className="text-[11.5px] text-error-text">{error}</p>}
    </div>
  )
}
