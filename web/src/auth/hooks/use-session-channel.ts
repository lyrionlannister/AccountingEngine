import { useEffect } from 'react'
import type { HubConnection } from '@microsoft/signalr'
import { isUserActive } from '../../lib/utils/user-activity'
import { SESSION_CHANNEL_RETRY_MS } from '../constants/session-timing'
import { NOTIFICATION_CREATED_EVENT } from '../../notifications/constants/notification-events'
import { fetchMe, requestHubTicket } from '../utils/auth-api'

/**
 * Se entera en vivo de que el servidor cerró una sesión por inactividad. El aviso es del usuario, no de esta sesión: se
 * confirma con el API, y es su 401 el que abre "Tu sesión venció". Una sesión revocada (rol cambiado, contraseña
 * restablecida) o un canal que no se puede abrir no avisan: lo descubre la siguiente petición.
 */
export const useSessionChannel = (enabled: boolean): void => {
  useEffect(() => {
    if (!enabled) return
    let stopped = false
    let connection: HubConnection | null = null
    let timer: ReturnType<typeof setTimeout> | undefined

    const retryLater = () => {
      if (!stopped) timer = setTimeout(connect, SESSION_CHANNEL_RETRY_MS)
    }

    const connect = async () => {
      // El permiso se pide en cada conexión y eso alarga la sesión: sin nadie en pantalla, se espera.
      if (!isUserActive()) return retryLater()
      try {
        const { ticket } = await requestHubTicket()
        if (stopped || typeof ticket !== 'string') return
        const { HttpTransportType, HubConnectionBuilder, LogLevel } = await import('@microsoft/signalr')
        if (stopped) return
        connection = new HubConnectionBuilder()
          // El permiso dura un minuto y va en la dirección: una sola conexión WebSocket, sin negociación previa.
          .withUrl(`/hubs/sessions?ticket=${encodeURIComponent(ticket)}`, { transport: HttpTransportType.WebSockets, skipNegotiation: true })
          .configureLogging(LogLevel.None)
          .build()
        connection.on('session_expired', () => void fetchMe().catch(() => undefined))
        // Notificación nueva para este usuario: la campana vuelve a leer su lista. Mismo canal y grupo
        // que el aviso de sesión; no abre otra conexión ni toca la sesión.
        connection.on('notification_created', () => window.dispatchEvent(new Event(NOTIFICATION_CREATED_EVENT)))
        connection.onclose(retryLater)
        await connection.start()
        if (stopped) void connection.stop()
      } catch {
        retryLater()
      }
    }

    void connect()
    return () => {
      stopped = true
      clearTimeout(timer)
      void connection?.stop()
    }
  }, [enabled])
}
