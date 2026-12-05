export type VoucherType = {
  publicId: string
  code: string
  name: string
  numberingMode: 'Automatic' | 'Manual'
  isActive: boolean
}
