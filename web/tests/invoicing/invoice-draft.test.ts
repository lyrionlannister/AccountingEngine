import { describe, expect, it } from 'vitest'
import { emptyInvoiceDraft, invoiceLineAmounts, invoiceLineError, invoiceTotals, isInvoiceDraftComplete, newInvoiceLine, taxLabel, taxOptions, toInvoiceBody } from '../../src/invoicing/utils/invoice-draft'
import { canEmitInvoice, invoiceStatus } from '../../src/invoicing/utils/invoice-status'

const line = (quantity: string, unitPrice: string, taxBasisPoints = 1900) => ({ ...newInvoiceLine(1, taxBasisPoints), description: 'Servicio', quantity, unitPrice })

describe('importes de la factura', () => {
  it('redondea cada línea al centavo, con la mitad hacia arriba, como el API', () => {
    // 1,5 × 0,33 = 0,495 → 0,50; IVA 19 % de 0,50 = 0,095 → 0,10
    expect(invoiceLineAmounts(line('1,5', '0,33'))).toEqual({ subtotalCents: 50, taxCents: 10 })
  })

  it('no pierde centavos con importes grandes', () => {
    expect(invoiceLineAmounts(line('999.999,99', '9.999.999,99', 0)).subtotalCents).toBe(999999989000000)
  })

  it('suma líneas con tarifas distintas', () => {
    expect(invoiceTotals([line('2', '100.000'), line('1', '50.000', 500)])).toEqual({ subtotalCents: 25000000, taxCents: 4050000, totalCents: 29050000 })
  })

  it('no reinterpreta un precio mal escrito', () => {
    expect(invoiceLineError(line('1', '100.50'))).toMatch(/^Precio:/)
    expect(invoiceLineError(line('1,555', '100'))).toMatch(/^Cantidad:/)
    expect(invoiceLineError(line('0', '100'))).toBe('La cantidad debe ser mayor que cero.')
    expect(invoiceLineError(line('1', '100'))).toBeNull()
  })

  it('ofrece la tarifa propia de la empresa aunque no sea de las usuales', () => {
    expect(taxOptions(800)).toEqual([1900, 800, 500, 0])
    expect(taxLabel(250)).toBe('2,5 %')
  })

  it('a crédito exige vencimiento y de contado no lo manda', () => {
    const draft = { ...emptyInvoiceDraft(), receiverTaxId: '900', receiverName: 'Cliente' }
    expect(isInvoiceDraftComplete(draft)).toBe(true)
    expect(isInvoiceDraftComplete({ ...draft, isCredit: true })).toBe(false)
    expect(toInvoiceBody({ ...draft, dueDate: '2027-01-31' }, [line('1', '100')]).payment.dueDate).toBeNull()
  })
})

describe('estado de la factura', () => {
  const doc = (status: 'Draft' | 'Sent' | 'Accepted' | 'Rejected' | 'Cancelled', awaitingProvider = false, cancellationPending = false) => ({ status, awaitingProvider, cancellationPending })

  it('distingue lo que sigue en validación de lo que se puede volver a enviar', () => {
    expect(invoiceStatus(doc('Sent', true)).label).toBe('En validación')
    expect(canEmitInvoice(doc('Sent', true))).toBe(false)
    expect(canEmitInvoice(doc('Sent'))).toBe(true)
    expect(canEmitInvoice(doc('Rejected'))).toBe(true)
    expect(canEmitInvoice(doc('Accepted'))).toBe(false)
    expect(invoiceStatus(doc('Accepted', false, true)).label).toBe('Anulación en validación')
  })
})
