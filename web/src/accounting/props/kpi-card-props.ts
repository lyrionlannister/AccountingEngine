export type KpiCardProps = {
  label: string
  cents: number
  testId: string
  /** País de la empresa: define el formato del importe (es-CO para Colombia, es-MX para México). */
  countryCode?: string | null
}
