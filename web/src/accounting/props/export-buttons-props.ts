export type ExportButtonsProps = {
  /** Ruta de exportación dentro de la empresa activa, con sus filtros; null deshabilita los botones. */
  path: string | null
  /** Nombre de respaldo si el servidor no manda Content-Disposition, sin extensión. */
  fileNameBase: string
  /** Qué se exporta, para las etiquetas accesibles: "balance de comprobación", "libro mayor", "comprobantes". */
  label: string
}
