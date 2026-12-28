import { Routes, Route, Navigate, NavLink, useLocation } from "react-router-dom";
import Finance from "./pages/Finance";
import Contracts from "./pages/Contracts";
import Companies from "./pages/Companies";
import Projects from "./pages/Projects";
import PaymentTracking from "./pages/PaymentTracking";
import Login from "./pages/Login";
import Users from "./pages/Users";
import UserActivities from "./pages/UserActivities";
import ContractPrint from "./pages/ContractPrint";
import Notifications from "./components/Notifications";
import logo from "./assets/logo.png";
import { FaBuilding, FaFileContract, FaUsers } from "react-icons/fa";
import { FaMoneyBillTrendUp } from "react-icons/fa6";
import { HiBars3 } from "react-icons/hi2";
import { FiFolder, FiLogOut } from "react-icons/fi";
import { useState } from "react";
import { useAuth } from "./auth/useAuth";
import { useLeaveConfirmation } from "./components/UnsavedChanges/useUnsavedChanges";
import "./App.css";

function App() {
  const [sidebarOpen, setSidebarOpen] = useState(true);
  const [logoutError, setLogoutError] = useState("");
  const [loggingOut, setLoggingOut] = useState(false);
  const { user, loading, isAdmin, signOut, can } = useAuth();
  const location = useLocation();
  const requestLeave = useLeaveConfirmation();
  async function handleLogout() {
    setLoggingOut(true);
    setLogoutError("");
    try { await signOut(); }
    catch (error) { setLogoutError(error.message || "Çıkış yapılamadı. Tekrar deneyin."); }
    finally { setLoggingOut(false); }
  }

  if (loading) {
    return (
      <div className="app-loading">
        <img src={logo} alt="DNA Kalıp" />
        <span>Uygulama hazırlanıyor...</span>
      </div>
    );
  }

  if (!user) {
    return (
      <Routes>
        <Route path="/login" element={<Login />} />
        <Route
          path="*"
          element={<Navigate to="/login" replace state={{ from: location }} />}
        />
      </Routes>
    );
  }

  if (/^\/contracts\/[^/]+\/print\/?$/.test(location.pathname)) {
    return (
      <Routes>
        <Route
          path="/contracts/:id/print"
          element={can("contracts.view") && can("documents.export")
            ? <ContractPrint />
            : <div className="app-loading">Sözleşme çıktısı alma yetkiniz yok.</div>}
        />
        <Route path="*" element={<Navigate to="/contracts" replace />} />
      </Routes>
    );
  }

  return (
    <div className="app-layout">
      <aside className={sidebarOpen ? "sidebar" : "sidebar closed"}>
        <div className="sidebar-header">
          {sidebarOpen && (
            <div className="logo-container">
              <img src={logo} alt="DNA Kalıp" />
              <span>DNA Kalıp</span>
            </div>
          )}

          <button
            className="toggle-btn"
            onClick={() => setSidebarOpen(!sidebarOpen)}
            title={sidebarOpen ? "Menüyü kapat" : "Menüyü aç"}
            aria-label={sidebarOpen ? "Menüyü kapat" : "Menüyü aç"}
          >
            <HiBars3 size={24} />
          </button>
        </div>

        <nav className="sidebar-menu">
          <NavLink to="/finance" className="menu-item" data-label="Finans">
            <FaMoneyBillTrendUp size={20} />
            {sidebarOpen && <span>Finans</span>}
          </NavLink>

          {can("contracts.view") && <NavLink to="/contracts" className="menu-item" data-label="Sözleşmeler">
            <FaFileContract size={20} />
            {sidebarOpen && <span>Sözleşmeler</span>}
          </NavLink>}

          {can("projects.view") && <NavLink to="/projects" className="menu-item" data-label="Proje Takip">
            <FiFolder size={20} />
            {sidebarOpen && <span>Proje Takip</span>}
          </NavLink>}

          <NavLink to="/companies" className="menu-item" data-label="Firmalar">
            <FaBuilding size={20} />
            {sidebarOpen && <span>Firmalar</span>}
          </NavLink>

          {isAdmin && (
            <NavLink to="/users" className="menu-item" data-label="Kullanıcılar">
              <FaUsers size={20} />
              {sidebarOpen && <span>Kullanıcılar</span>}
            </NavLink>
          )}
        </nav>

        <div className="sidebar-footer">
          <div className="user-card" data-label={`${user.fullName} - ${user.roleDisplayName}`}>
            <div className="avatar">{user.fullName?.[0] || "U"}</div>
            {sidebarOpen && (
              <div>
                <div className="user-name">{user.fullName}</div>
                <div className="user-role">{user.roleDisplayName}</div>
              </div>
            )}
          </div>
          <button
            type="button"
            className="logout-btn"
            onClick={() => requestLeave(handleLogout)}
            disabled={loggingOut}
            data-label="Çıkış Yap"
          >
            <FiLogOut size={18} />
            {sidebarOpen && <span>Çıkış Yap</span>}
          </button>
        </div>
      </aside>

      <main className="content" key={`${user.id}:${user.permissions?.join(",")}`}>
        <header className="topbar">
          <div className="topbar-title">
            DNA Kalıp Finans ve Sözleşme Sistemi
          </div>
          <Notifications />
        </header>
        {logoutError && <div role="alert" className="users-status error">{logoutError}</div>}

        <Routes>
          <Route path="/" element={<Navigate to="/finance" replace />} />
          <Route path="/finance" element={<Finance />} />
          <Route path="/contracts" element={can("contracts.view") ? <Contracts /> : <p>Sözleşme görüntüleme yetkiniz yok.</p>} />
          <Route path="/companies" element={<Companies />} />
          <Route path="/projects" element={can("projects.view") ? <Projects /> : <p>Proje görüntüleme yetkiniz yok.</p>} />
          <Route path="/projects/finance" element={can("projects.view") && can("finance.view")
            ? <Projects key="project-finance" finance /> : <p>Proje finans bilgilerini görüntüleme yetkiniz yok.</p>} />
          <Route path="/payments" element={<PaymentTracking />} />
          {isAdmin && <Route path="/users" element={<Users />} />}
          {isAdmin && <Route path="/users/activities" element={<UserActivities />} />}
          <Route path="/login" element={<Navigate to="/finance" replace />} />
          <Route path="*" element={<Navigate to="/finance" replace />} />
        </Routes>
      </main>
    </div>
  );
}

export default App;
