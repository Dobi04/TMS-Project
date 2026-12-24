import { useEffect } from 'react';
import { BrowserRouter, Route, Routes } from 'react-router-dom';
import MainLayout from './layouts/MainLayout';
import {
  RequireBusinessUnitLeader,
  RequireProductionOperator,
  RequireQualitySupervisor,
} from './components/ProtectedRoute';
import HomePage from './pages/HomePage';
import MyEntrysPage from './pages/MyEntrysPage';
import SaleHistoryPage from './pages/SaleHistoryPage';
import ProductionHistoryPage from './pages/ProductionHistoryPage';
import AuditLogPage from './pages/AuditLogPage';
import SummaryReportsPage from './pages/SummaryReportsPage';
import AllEntriesPage from './pages/AllEntriesPage';
import { apiClient } from './api/client';

function App() {
  useEffect(() => {
    apiClient
      .get('/api/Auth/me')
      .then((response) => {
        const { username, role } = response.data;
        // An anonymous visitor gets null values, which localStorage would store as the text "null".
        if (username && role) {
          localStorage.setItem('username', username);
          localStorage.setItem('role', role);
        } else {
          localStorage.removeItem('username');
          localStorage.removeItem('role');
        }
        window.dispatchEvent(new Event('auth:changed'));
      })
      // A temporary error does not mean the session ended; a 401 is handled in api/client.ts.
      .catch(() => {});
  }, []);
  return (
    <BrowserRouter>
      <Routes>
        <Route element={<MainLayout />}>
          <Route path="/" element={<HomePage />} />

          <Route element={<RequireProductionOperator />}>
            <Route path="/my-entrys" element={<MyEntrysPage />} />
          </Route>

          <Route element={<RequireQualitySupervisor />}>
            <Route path="/sale-history" element={<SaleHistoryPage />} />
            <Route path="/production-history" element={<ProductionHistoryPage />} />
            <Route path="/audit-log" element={<AuditLogPage />} />
          </Route>

          <Route element={<RequireBusinessUnitLeader />}>
            <Route path="/summary-reports" element={<SummaryReportsPage />} />
            <Route path="/all-entries" element={<AllEntriesPage />} />
          </Route>
        </Route>
      </Routes>
    </BrowserRouter>
  );
}

export default App;