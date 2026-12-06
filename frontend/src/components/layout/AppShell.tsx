import type { ReactNode } from 'react';
import { Link, useLocation } from 'react-router-dom';
import { useAuth } from '../../features/auth/AuthContext';
import { CustomerChatWidget } from '../../features/chat/CustomerChatWidget';

export function AppShell({ children }: { children: ReactNode }) {
  const { user, logout } = useAuth();
  const location = useLocation();

  if (!user) return null;

  const isCustomer = user.roles.includes('Customer');
  const isAgent = user.roles.includes('SupportAgent');
  const isTeamLead = user.roles.includes('TeamLead');
  const primaryRole = user.roles[0] ?? 'Customer';

  const navItems = [
    { to: '/dashboard', label: 'Workspace', show: true },
    { to: '/tickets/new', label: 'New Ticket', show: isCustomer },
    { to: '/chat', label: isCustomer ? 'Live Chat' : 'Chat Inbox', show: true },
    { to: '/knowledge', label: 'Knowledge Base', show: true },
    { to: '/teams', label: 'Teams & Agents', show: isTeamLead || isAgent },
    { to: '/reports', label: 'SLA & Reports', show: isTeamLead },
  ].filter((item) => item.show);

  return (
    <div className="min-h-screen bg-slate-50">
      <header className="border-b border-slate-200 bg-white">
        <div className="mx-auto flex max-w-6xl items-center justify-between px-4 py-3.5">
          <div className="flex items-center gap-6">
            <Link to="/dashboard" className="flex items-center gap-2.5">
              <span className="rounded-lg bg-indigo-600 px-2.5 py-1 text-sm font-bold text-white">
                HD360
              </span>
              <div>
                <p className="text-sm font-semibold text-slate-900">HelpDesk360</p>
                <p className="text-xs text-slate-500">{primaryRole}</p>
              </div>
            </Link>

            <nav aria-label="Main navigation" className="flex items-center gap-1">
              {navItems.map((item) => {
                const active = location.pathname === item.to;
                return (
                  <Link
                    key={item.to}
                    to={item.to}
                    className={`rounded-lg px-3 py-1.5 text-sm font-medium transition-colors ${
                      active
                        ? 'bg-indigo-50 text-indigo-700'
                        : 'text-slate-600 hover:bg-slate-100 hover:text-slate-900'
                    }`}
                  >
                    {item.label}
                  </Link>
                );
              })}
            </nav>
          </div>

          <div className="flex items-center gap-4">
            <div className="text-right hidden sm:block">
              <p className="text-sm font-medium text-slate-900">{user.displayName}</p>
              <p className="text-xs text-slate-500">{user.email}</p>
            </div>
            <button
              type="button"
              onClick={logout}
              className="rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-sm font-medium text-slate-700 hover:bg-slate-50 cursor-pointer"
            >
              Sign out
            </button>
          </div>
        </div>
      </header>

      <main className="mx-auto max-w-6xl px-4 py-8">{children}</main>
      <CustomerChatWidget />
    </div>
  );
}
