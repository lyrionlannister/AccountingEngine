import { QueryBoundary } from '../../layout/components/query-boundary'
import { useApiQuery } from '../../lib/hooks/use-api-query'
import { Badge } from '../../ui/components/badge'
import { Button } from '../../ui/components/button'
import { Dialog } from '../../ui/components/dialog'
import { Table } from '../../ui/components/table'
import type { NumberingRangesDialogProps } from '../props/invoicing-props'
import type { NumberingRange } from '../types/invoicing'

export const NumberingRangesDialog = ({ onClose }: NumberingRangesDialogProps) => {
  const { data, error, loading, reload } = useApiQuery<NumberingRange[]>('/invoicing/issuer/ranges')

  return (
    <Dialog
      open
      onClose={onClose}
      title="Rangos de numeración"
      description="Autorizados por la DIAN para tu emisor. Para usar uno en particular, vuelve a conectar el emisor con su identificador."
      footer={<Button onClick={onClose}>Cerrar</Button>}
    >
      <QueryBoundary loading={loading && !data} error={error} onRetry={reload}>
        <Table
          columns={[
            { key: 'id', header: 'Identificador', render: (r) => <span className="font-mono">{r.id}</span> },
            { key: 'prefix', header: 'Prefijo', render: (r) => r.prefix ?? '—' },
            { key: 'active', header: 'Estado', render: (r) => <Badge tone={r.active ? 'success' : 'neutral'}>{r.active ? 'Activo' : 'Inactivo'}</Badge> },
          ]}
          rows={data ?? []}
          rowKey={(r) => r.id}
          empty="El emisor no tiene rangos autorizados."
        />
      </QueryBoundary>
    </Dialog>
  )
}
