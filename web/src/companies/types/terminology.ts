/** Términos contables que cambian según el país de la empresa activa (MX/CO). */
export type Terminology = {
  /** Plural del registro contable: "Pólizas" (MX), "Comprobantes" (CO). */
  entries: string
  /** Singular: "Póliza" (MX), "Comprobante" (CO). */
  entry: string
  /** Nombre completo del registro: "Póliza" (MX), "Comprobante de contabilidad" (CO). */
  entryFull: string
  /** Acción de alta, con el género correcto: "Nueva póliza", "Nuevo comprobante". */
  newEntry: string
  /** Mensaje de 404 con la concordancia correcta. */
  entryNotFound: string
  /** Descripción de la tarjeta de registros recientes, con concordancia de género. */
  recentEntriesDescription: string
  /** Registros de cierre de ejercicio. */
  closingEntries: string
  /** Estado contabilizado, con concordancia: "Contabilizada" (MX), "Contabilizado" (CO). */
  postedStatus: string
  /** Estado anulado, con concordancia. */
  voidedStatus: string
  /** Etiqueta de auditoría al contabilizar. */
  entryPosted: string
  /** Etiqueta de auditoría al reversar. */
  entryReversed: string
  /** Verbo de reversa: "Reversar" en ambos países (la anulación es otra operación). */
  reverseVerb: string
  /** Sustantivo de la reversa: "Reversa" (MX), "Reversión" (CO). */
  reversalNoun: string
  /** Confirmación de la reversa. */
  confirmReversal: string
  /** Reporte de saldos: "Balanza de comprobación" (MX), "Balance de comprobación" (CO). */
  trialBalance: string
  /** Nombre corto del reporte para menús y enlaces: "Balanza" (MX), "Balance" (CO). */
  trialBalanceShort: string
  /** Número del registro: "Folio" (MX), "Consecutivo" (CO). */
  sequence: string
  /** Tipo del registro: "Tipo de póliza" (MX), "Tipo de comprobante" (CO). */
  voucherType: string
  /** Plural del tipo del registro. */
  voucherTypes: string
  /** Alta de un tipo del registro. */
  newVoucherType: string
  /** Título del alta de un tipo del registro. */
  newVoucherTypeTitle: string
  /** Etiqueta de auditoría al crear un tipo del registro. */
  voucherTypeCreated: string
  /** Plan de cuentas: "Catálogo de cuentas" (MX), "Plan Único de Cuentas (PUC)" (CO). */
  chartOfAccounts: string
  /** Nombre corto del plan de cuentas para menús: "Cuentas" (MX), "PUC" (CO). */
  accountsNav: string
  /** Columna del debe: "Debe" (MX), "Débito" (CO). */
  debit: string
  /** Columna del haber: "Haber" (MX), "Crédito" (CO). */
  credit: string
  /** Naturaleza deudora: "Deudora" (MX), "Débito" (CO). */
  debitNature: string
  /** Naturaleza acreedora: "Acreedora" (MX), "Crédito" (CO). */
  creditNature: string
  /** Tipo de cuenta patrimonial: "Capital" (MX), "Patrimonio" (CO). */
  equity: string
  /** Centro de costo (singular, igual en ambos países). */
  costCenter: string
  /** Plural: "Centros de costo" (MX), "Centros de costos" (CO). */
  costCenters: string
  /** Tercero (igual en ambos países). */
  thirdParty: string
  /** Plural de tercero. */
  thirdParties: string
  /** Saldos de apertura: "Apertura" (MX), "Saldos iniciales" (CO). */
  opening: string
  /** Etiqueta de auditoría al cargar la apertura. */
  openingLoaded: string
  /** Apertura con artículo para frases: "la apertura" (MX), "los saldos iniciales" (CO). */
  openingWithArticle: string
  /** Insignia de cuadre, con concordancia: "Cuadrada" (MX), "Cuadrado" (CO). */
  balanced: string
  /** Insignia de descuadre, con concordancia. */
  unbalanced: string
}
