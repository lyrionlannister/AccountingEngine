/** Códigos de tipo de documento de identificación de la DIAN. */
export const IDENTIFICATION_TYPES = [
  { code: '31', label: 'NIT' },
  { code: '13', label: 'Cédula de ciudadanía' },
  { code: '22', label: 'Cédula de extranjería' },
  { code: '41', label: 'Pasaporte' },
  { code: '42', label: 'Documento de identificación extranjero' },
  { code: '12', label: 'Tarjeta de identidad' },
  { code: '11', label: 'Registro civil' },
  { code: '50', label: 'NIT de otro país' },
  { code: '91', label: 'NUIP' },
]

export const NIT_CODE = '31'

/** Códigos de medio de pago de la DIAN de uso más común. */
export const PAYMENT_METHODS = [
  { code: '10', label: 'Efectivo' },
  { code: '47', label: 'Transferencia débito bancaria' },
  { code: '42', label: 'Consignación bancaria' },
  { code: '48', label: 'Tarjeta crédito' },
  { code: '49', label: 'Tarjeta débito' },
  { code: '20', label: 'Cheque' },
  { code: '1', label: 'Instrumento no definido' },
]

/** Tarifas de IVA en centésimas de punto. */
export const TAX_BASIS_POINTS = [1900, 500, 0]

export const INVOICES_PAGE_SIZE = 25

/** Cada cuánto se consulta una factura que sigue en validación. */
export const PENDING_POLL_MS = 10_000

export const CANCEL_REASON_MAX_LENGTH = 250
