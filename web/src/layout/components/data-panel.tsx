import type { DataPanelProps } from '../props/data-panel-props'

/** Contenedor de tabla: barra de filtros arriba, tabla al centro y paginación abajo. */
export const DataPanel = ({ toolbar, footer, children }: DataPanelProps) => {
  return (
    <section className="overflow-hidden rounded-md border border-line bg-surface shadow-card">
      {toolbar && <div className="flex flex-wrap items-end gap-3 px-4.5 py-3.5">{toolbar}</div>}
      {children}
      {footer && <div className="px-4.5 py-3">{footer}</div>}
    </section>
  )
}
