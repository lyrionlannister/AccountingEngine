/** Saldo inicial guardado de una cuenta en un período. */
export type OpeningBalance = {
  accountingPeriodPublicId: string
  accountPublicId: string
  accountCode: string
  accountName: string
  currencyCode: string
  debitAmount: number
  creditAmount: number
}

/** Corrección de la apertura ya cargada: reemplaza todas sus líneas. */
export type CorrectOpeningBody = CreateOpeningBody & { reason: string }

/** Apertura de la empresa: todas sus líneas de una vez, en una moneda. */
export type CreateOpeningBody = {
  accountingPeriodPublicId: string
  currencyCode: string
  lines: { accountPublicId: string; debitAmount: number; creditAmount: number }[]
}
