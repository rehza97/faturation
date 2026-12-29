import { MutationCache, QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { BrowserRouter, Navigate, Route, Routes } from 'react-router-dom'
import { toast } from 'sonner'
import { ProtectedRoute } from '@/components/ProtectedRoute'
import { Toaster } from '@/components/ui/sonner'
import { AuthProvider } from '@/features/auth/AuthProvider'
import AuthLayout from '@/layouts/AuthLayout'
import DashboardLayout from '@/layouts/DashboardLayout'
import { errorText } from '@/lib/errorText'
import AccountPage from '@/pages/account/AccountPage'
import AuditPage from '@/pages/audit/AuditPage'
import LoginPage from '@/pages/auth/LoginPage'
import BackupsPage from '@/pages/backups/BackupsPage'
import RestoresPage from '@/pages/backups/RestoresPage'
import CustomersPage from '@/pages/customers/CustomersPage'
import DashboardOverviewPage from '@/pages/dashboard/DashboardOverviewPage'
import DevicesPage from '@/pages/devices/DevicesPage'
import ErrorsPage from '@/pages/errors/ErrorsPage'
import LicensesPage from '@/pages/licenses/LicensesPage'
import PaymentsPage from '@/pages/payments/PaymentsPage'
import ReceiptPage from '@/pages/payments/ReceiptPage'
import PlansPage from '@/pages/plans/PlansPage'
import ReleasesPage from '@/pages/releases/ReleasesPage'
import LoginsPage from '@/pages/security/LoginsPage'
import ShopPage from '@/pages/shops/ShopPage'
import ShopsPage from '@/pages/shops/ShopsPage'
import TeamPage from '@/pages/team/TeamPage'

const queryClient = new QueryClient({
  defaultOptions: { queries: { staleTime: 15_000, retry: 1 } },
  // Every refused action says why, so no page can forget it. A page only adds what to do after a success.
  mutationCache: new MutationCache({ onError: (error) => { toast.error(errorText(error)) } }),
})

export default function App() {
  return (
    <QueryClientProvider client={queryClient}>
      <AuthProvider>
        <BrowserRouter>
          <Routes>
            <Route element={<AuthLayout />}><Route path="/login" element={<LoginPage />} /></Route>
            <Route path="/receipts/:id" element={<ProtectedRoute><ReceiptPage /></ProtectedRoute>} />
            <Route element={<ProtectedRoute><DashboardLayout /></ProtectedRoute>}>
              <Route index element={<DashboardOverviewPage />} />
              <Route path="customers" element={<CustomersPage />} />
              <Route path="shops" element={<ShopsPage />} />
              <Route path="shops/:id" element={<ShopPage />} />
              <Route path="payments" element={<PaymentsPage />} />
              <Route path="backups" element={<BackupsPage />} />
              <Route path="restores" element={<RestoresPage />} />
              <Route path="licenses" element={<LicensesPage />} />
              <Route path="devices" element={<DevicesPage />} />
              <Route path="plans" element={<PlansPage />} />
              <Route path="releases" element={<ReleasesPage />} />
              <Route path="errors" element={<ErrorsPage />} />
              <Route path="team" element={<TeamPage />} />
              <Route path="logins" element={<LoginsPage />} />
              <Route path="audit" element={<AuditPage />} />
              <Route path="account" element={<AccountPage />} />
              <Route path="*" element={<Navigate to="/" replace />} />
            </Route>
          </Routes>
        </BrowserRouter>
        <Toaster position="bottom-right" />
      </AuthProvider>
    </QueryClientProvider>
  )
}
