import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { BrowserRouter, Route, Routes } from 'react-router-dom'
import { ProtectedRoute } from '@/components/ProtectedRoute'
import { Toaster } from '@/components/ui/sonner'
import { AuthProvider } from '@/features/auth/AuthProvider'
import AuthLayout from '@/layouts/AuthLayout'
import DashboardLayout from '@/layouts/DashboardLayout'
import LoginPage from '@/pages/auth/LoginPage'
import DashboardOverviewPage from '@/pages/dashboard/DashboardOverviewPage'
import CustomersPage from '@/pages/customers/CustomersPage'
import LicensesPage from '@/pages/licenses/LicensesPage'
import DevicesPage from '@/pages/devices/DevicesPage'
import ShopsPage from '@/pages/shops/ShopsPage'
import BackupsPage from '@/pages/backups/BackupsPage'
import RestoresPage from '@/pages/restores/RestoresPage'
import PlansPage from '@/pages/plans/PlansPage'
import ReleasesPage from '@/pages/releases/ReleasesPage'
import AuditPage from '@/pages/audit/AuditPage'
import ErrorsPage from '@/pages/errors/ErrorsPage'
import SecurityPage from '@/pages/security/SecurityPage'

const queryClient = new QueryClient({ defaultOptions: { queries: { staleTime: 60_000, retry: 1 } } })

export default function App() {
  return (
    <QueryClientProvider client={queryClient}>
      <AuthProvider>
        <BrowserRouter>
          <Routes>
            <Route element={<AuthLayout />}><Route path="/login" element={<LoginPage />} /></Route>
            <Route element={<ProtectedRoute><DashboardLayout /></ProtectedRoute>}>
              <Route index element={<DashboardOverviewPage />} />
              <Route path="customers" element={<CustomersPage />} />
              <Route path="licenses" element={<LicensesPage />} />
              <Route path="devices" element={<DevicesPage />} />
              <Route path="shops" element={<ShopsPage />} />
              <Route path="backups" element={<BackupsPage />} />
              <Route path="restores" element={<RestoresPage />} />
              <Route path="plans" element={<PlansPage />} />
              <Route path="releases" element={<ReleasesPage />} />
              <Route path="errors" element={<ErrorsPage />} />
              <Route path="security" element={<SecurityPage />} />
              <Route path="audit" element={<AuditPage />} />
            </Route>
          </Routes>
        </BrowserRouter>
        <Toaster />
      </AuthProvider>
    </QueryClientProvider>
  )
}


