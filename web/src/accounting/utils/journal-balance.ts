import type { Account } from '../types/account'
import type { DraftLine } from '../types/journal-draft'
import { toCents } from './formatters'

/** Importe capturado a centavos; vacío o inválido cuenta como 0. Acepta coma de miles ("1,500.50"). */
export const amountToCents = (text: string): number => {
  const value = Number(text.replace(/,/g, '').trim())
  return Number.isFinite(value) && value > 0 ? toCents(value) : 0
}

/** Error de una línea, o null si es válida. Una línea sin cuenta ni importes todavía no se juzga. */
export const lineError = (line: DraftLine, account: Account | undefined): string | null => {
  const debit = amountToCents(line.debit)
  const credit = amountToCents(line.credit)
  if (!line.accountPublicId && debit === 0 && credit === 0) return null
  if (debit > 0 && credit > 0) return 'Indica un importe en el debe o en el haber, no en ambos.'
  if (!line.accountPublicId) return 'Elige la cuenta.'
  if (debit === 0 && credit === 0) return 'Indica un importe mayor que cero.'
  if (account?.requiresCostCenter && !line.costCenterPublicId) return 'La cuenta exige centro de costo.'
  if (account?.requiresParty && !line.partyPublicId) return 'La cuenta exige tercero.'
  return null
}

export const draftTotals = (lines: DraftLine[]) => ({
  debitCents: lines.reduce((sum, l) => sum + amountToCents(l.debit), 0),
  creditCents: lines.reduce((sum, l) => sum + amountToCents(l.credit), 0),
})

/** Una línea está completa si tiene cuenta, un solo importe y lo que su cuenta exige. */
export const isLineComplete = (line: DraftLine, account: Account | undefined): boolean =>
  Boolean(line.accountPublicId) && lineError(line, account) === null
