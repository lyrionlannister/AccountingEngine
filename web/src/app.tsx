import { Navigate, Route, Routes } from 'react-router'
import { LoginPage } from './auth/pages/login-page'
import { ProtectedRoute } from './auth/components/protected-route'
import { AppLayout } from './layout/components/app-layout'
import { PanelPage } from './accounting/pages/panel-page'
import { PolizasPage } from './accounting/pages/polizas-page'
import { AccountsPage } from './accounting/pages/accounts-page'
import { PeriodsPage } from './accounting/pages/periods-page'
import { JournalEntryDetailPage } from './accounting/pages/journal-entry-detail-page'
import { TrialBalancePage } from './accounting/pages/trial-balance-page'
import { NewJournalEntryPage } from './accounting/pages/new-journal-entry-page'
import { MastersPage } from './accounting/pages/masters-page'
import { AuditTrailPage } from './accounting/pages/audit-trail-page'
import { OpeningPage } from './accounting/pages/opening-page'
import { InvoicingPage } from './invoicing/pages/invoicing-page'
import { SubscriptionPage } from './billing/pages/subscription-page'
import { RemindersPage } from './notifications/pages/reminders-page'
import { RegisterPage } from './users/pages/register-page'
import { ActiveCompanyRoute } from './companies/components/active-company-route'
import { SelectCompanyPage } from './companies/pages/select-company-page'

export const App = () => {
  return (
    <Routes>
      <Route path="/login" element={<LoginPage />} />
      <Route path="/registro" element={<RegisterPage />} />

      <Route element={<ProtectedRoute />}>
        <Route path="/seleccionar-empresa" element={<SelectCompanyPage />} />
        <Route element={<ActiveCompanyRoute />}>
          <Route element={<AppLayout />}>
            <Route index element={<Navigate to="/panel" replace />} />
            <Route path="/panel" element={<PanelPage />} />
            <Route path="/polizas" element={<PolizasPage />} />
            <Route path="/polizas/nueva" element={<NewJournalEntryPage />} />
            <Route path="/polizas/:publicId" element={<JournalEntryDetailPage />} />
            <Route path="/cuentas" element={<AccountsPage />} />
            <Route path="/periodos" element={<PeriodsPage />} />
            <Route path="/apertura" element={<OpeningPage />} />
            <Route path="/balanza" element={<TrialBalancePage />} />
            <Route path="/maestros" element={<MastersPage />} />
            <Route path="/auditoria" element={<AuditTrailPage />} />
            <Route path="/facturacion" element={<InvoicingPage />} />
            <Route path="/suscripcion" element={<SubscriptionPage />} />
            <Route path="/recordatorios" element={<RemindersPage />} />
          </Route>
        </Route>
      </Route>
    </Routes>
  )
}
