import { Trash2 } from 'lucide-react'
import { formatCents } from '../../accounting/utils/formatters'
import { Button } from '../../ui/components/button'
import { Field } from '../../ui/components/field'
import { Input } from '../../ui/components/input'
import { Select } from '../../ui/components/select'
import type { InvoiceLineEditorProps } from '../props/invoicing-props'
import { invoiceLineAmounts, invoiceLineError, taxLabel } from '../utils/invoice-draft'

export const InvoiceLineEditor = ({ index, line, taxOptions, canRemove, onChange, onRemove }: InvoiceLineEditorProps) => {
  const n = index + 1
  const id = `invoice-line-${line.key}`
  const { subtotalCents, taxCents } = invoiceLineAmounts(line)
  // Una línea que nadie ha tocado todavía no se señala.
  const error = line.description || line.unitPrice ? invoiceLineError(line) : null

  return (
    <fieldset className="grid gap-2 border-b border-line px-4.5 py-3.5">
      <legend className="sr-only">Línea {n}</legend>
      <div className="grid grid-cols-2 items-end gap-3 md:grid-cols-[minmax(0,1fr)_7rem_6rem_9rem_6rem_auto]">
        <Field id={`${id}-description`} label="Descripción" className="col-span-2 md:col-span-1">
          <Input id={`${id}-description`} maxLength={300} value={line.description} onChange={(e) => onChange({ ...line, description: e.target.value })} />
        </Field>
        <Field id={`${id}-code`} label="Código" optional>
          <Input id={`${id}-code`} maxLength={50} value={line.productCode} onChange={(e) => onChange({ ...line, productCode: e.target.value })} />
        </Field>
        <Field id={`${id}-quantity`} label="Cantidad">
          <Input id={`${id}-quantity`} inputMode="decimal" numeric value={line.quantity} onChange={(e) => onChange({ ...line, quantity: e.target.value })} />
        </Field>
        <Field id={`${id}-price`} label="Precio sin IVA">
          <Input id={`${id}-price`} inputMode="decimal" numeric value={line.unitPrice} onChange={(e) => onChange({ ...line, unitPrice: e.target.value })} />
        </Field>
        <Field id={`${id}-tax`} label="IVA">
          <Select id={`${id}-tax`} value={line.taxBasisPoints} onChange={(e) => onChange({ ...line, taxBasisPoints: Number(e.target.value) })}>
            {taxOptions.map((value) => (
              <option key={value} value={value}>
                {taxLabel(value)}
              </option>
            ))}
          </Select>
        </Field>
        <Button iconOnly variant="ghost" aria-label={`Quitar la línea ${n}`} disabled={!canRemove} onClick={onRemove}>
          <Trash2 className="size-4" aria-hidden />
        </Button>
      </div>
      <p className={`text-[11.5px] tabular-nums ${error ? 'text-error-text' : 'text-muted'}`}>
        {error ?? `Subtotal ${formatCents(subtotalCents, 'CO')} · IVA ${formatCents(taxCents, 'CO')}`}
      </p>
    </fieldset>
  )
}
