import { getFile, postJson } from '../../lib/http'
import type { ConnectIssuerBody, CreateInvoiceBody, FiscalDocument, InvoiceIssuer } from '../types/invoicing'

const documentsPath = (companyPublicId: string) => `/companies/${companyPublicId}/invoicing/documents`

export const connectIssuer = (companyPublicId: string, body: ConnectIssuerBody): Promise<InvoiceIssuer> =>
  postJson<InvoiceIssuer>(`/companies/${companyPublicId}/invoicing/issuer`, body)

export const createInvoice = (companyPublicId: string, body: CreateInvoiceBody): Promise<FiscalDocument> =>
  postJson<FiscalDocument>(documentsPath(companyPublicId), body)

export const emitInvoice = (companyPublicId: string, publicId: string): Promise<FiscalDocument> =>
  postJson<FiscalDocument>(`${documentsPath(companyPublicId)}/${publicId}/emit`)

export const refreshInvoice = (companyPublicId: string, publicId: string): Promise<FiscalDocument> =>
  postJson<FiscalDocument>(`${documentsPath(companyPublicId)}/${publicId}/refresh`)

export const cancelInvoice = (companyPublicId: string, publicId: string, reason: string): Promise<FiscalDocument> =>
  postJson<FiscalDocument>(`${documentsPath(companyPublicId)}/${publicId}/cancel`, { reason })

export const downloadInvoice = (companyPublicId: string, publicId: string, format: 'pdf' | 'xml'): Promise<Blob> =>
  getFile(`${documentsPath(companyPublicId)}/${publicId}/${format}`)
