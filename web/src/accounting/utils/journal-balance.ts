import { DEFAULT_TERMINOLOGY } from '../../companies/constants/terminology'
import type { Terminology } from '../../companies/types/terminology'
import type { Account } from '../types/account'
import type { DraftLine } from '../types/journal-draft'
import { parseAmount } from './parse-amount'

/** Importe capturado a centavos; vacío o inválido cuenta como 0 (el error lo reporta `lineError`). */
export const amountToCents = (text: string, countryCode?: string | null): number => parseAmount(text, countryCode).cents

/** Por qué no se acepta el importe del debe o del haber, o null si se puede leer. */
export const amountError = (text: string, countryCode?: string | null): string | null => parseAmount(text, countryCode).error

/** Error de una línea, o null si es válida. Una línea sin cuenta ni importes todavía no se juzga. */
export const lineError = (line: DraftLine, account: Account | undefined, countryCode?: string | null, terms: Terminology = DEFAULT_TERMINOLOGY): string | null => {
  const debitError = amountError(line.debit, countryCode)
  if (debitError) return `${terms.debit}: ${debitError}`
  const creditError = amountError(line.credit, countryCode)
  if (creditError) return `${terms.credit}: ${creditError}`
  const debit = amountToCents(line.debit, countryCode)
  const credit = amountToCents(line.credit, countryCode)
  if (!line.accountPublicId && debit === 0 && credit === 0) return null
  if (debit > 0 && credit > 0) return `Indica un importe en el ${terms.debit.toLowerCase()} o en el ${terms.credit.toLowerCase()}, no en ambos.`
  if (!line.accountPublicId) return 'Elige la cuenta.'
  if (debit === 0 && credit === 0) return 'Indica un importe mayor que cero.'
  if (account?.requiresCostCenter && !line.costCenterPublicId) return `La cuenta exige ${terms.costCenter.toLowerCase()}.`
  if (account?.requiresParty && !line.partyPublicId) return `La cuenta exige ${terms.thirdParty.toLowerCase()}.`
  return null
}

export const draftTotals = (lines: DraftLine[], countryCode?: string | null) => ({
  debitCents: lines.reduce((sum, l) => sum + amountToCents(l.debit, countryCode), 0),
  creditCents: lines.reduce((sum, l) => sum + amountToCents(l.credit, countryCode), 0),
})

/** Una línea está completa si tiene cuenta, un solo importe y lo que su cuenta exige. */
export const isLineComplete = (line: DraftLine, account: Account | undefined, countryCode?: string | null): boolean =>
  Boolean(line.accountPublicId) && lineError(line, account, countryCode) === null
