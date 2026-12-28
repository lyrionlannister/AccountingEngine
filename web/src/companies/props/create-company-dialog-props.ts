export type CreateCompanyDialogProps = {
  /** Empresa de la que se toma el grupo empresarial: el usuario debe ser su administrador. */
  basedOnCompanyPublicId: string
  onClose: () => void
}
