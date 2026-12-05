import { Breadcrumb } from '../../ui/components/breadcrumb'
import type { PageTitleProps } from '../props/page-title-props'

export const PageTitle = ({ section, title, description, actions }: PageTitleProps) => {
  return (
    <div className="flex flex-wrap items-end justify-between gap-3">
      <div>
        <Breadcrumb items={[{ label: section }, { label: title }]} />
        <h1 className="mt-2 font-head text-[22px] font-semibold text-text">{title}</h1>
        {description && <p className="mt-1 text-[12.5px] text-muted">{description}</p>}
      </div>
      {actions && <div className="flex flex-wrap gap-2">{actions}</div>}
    </div>
  )
}
