import { useState } from 'react'
import { FileDown, FileSpreadsheet } from 'lucide-react'
import { useAuth } from '../../auth/hooks/use-auth'
import { ApiError, getDownload } from '../../lib/http'
import { saveFile } from '../../lib/utils/save-file'
import { Alert } from '../../ui/components/alert'
import { Button } from '../../ui/components/button'
import type { ExportButtonsProps } from '../props/export-buttons-props'
import type { ExportFormat } from '../types/export-format'

/**
 * Botones Excel/PDF de una exportación contable. La descarga va autenticada con la cookie de sesión contra la
 * empresa activa (nunca un enlace público) y conserva el nombre de archivo seguro que pone el servidor.
 */
export const ExportButtons = ({ path, fileNameBase, label }: ExportButtonsProps) => {
  const { activeCompany } = useAuth()
  const [downloading, setDownloading] = useState<ExportFormat | null>(null)
  const [error, setError] = useState<string | null>(null)

  const download = async (format: ExportFormat) => {
    if (!path || !activeCompany || downloading) return
    setDownloading(format)
    setError(null)
    try {
      const separator = path.includes('?') ? '&' : '?'
      const { file, name } = await getDownload(`/companies/${activeCompany.companyPublicId}${path}${separator}format=${format}`)
      saveFile(file, name ?? `${fileNameBase}.${format}`)
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'No se pudo generar la exportación. Intenta de nuevo.')
    } finally {
      setDownloading(null)
    }
  }

  const disabled = !path || !activeCompany

  return (
    <div className="grid gap-2">
      <div className="flex flex-wrap items-end gap-2">
        <Button
          size="md"
          variant="secondary"
          disabled={disabled}
          loading={downloading === 'xlsx'}
          onClick={() => void download('xlsx')}
          aria-label={`Exportar ${label} a Excel`}
        >
          <FileSpreadsheet className="size-3.5" aria-hidden />
          Excel
        </Button>
        <Button
          size="md"
          variant="secondary"
          disabled={disabled}
          loading={downloading === 'pdf'}
          onClick={() => void download('pdf')}
          aria-label={`Exportar ${label} a PDF`}
        >
          <FileDown className="size-3.5" aria-hidden />
          PDF
        </Button>
      </div>
      {error && <Alert tone="error">{error}</Alert>}
    </div>
  )
}
