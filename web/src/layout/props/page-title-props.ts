import type { ReactNode } from 'react'

export type PageTitleProps = {
  section: string
  title: string
  description?: string
  actions?: ReactNode
}
