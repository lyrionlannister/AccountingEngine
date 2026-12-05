/** Línea de una póliza en captura: los importes son texto hasta que se envía. */
export type DraftLine = {
  key: number
  accountPublicId: string
  costCenterPublicId: string
  partyPublicId: string
  debit: string
  credit: string
  description: string
}
