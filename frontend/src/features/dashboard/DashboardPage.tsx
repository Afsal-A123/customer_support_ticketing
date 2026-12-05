import { useEffect, useState } from 'react';
import { AppShell } from '../../components/layout/AppShell';
import { apiClient } from '../../services/apiClient';
import type { HealthReport, PriorityItem } from '../../types/auth';
import { useAuth } from '../auth/AuthContext';
import { TicketListSection } from '../tickets/TicketListSection';

export function DashboardPage() {
  const { user, token } = useAuth();
  const [health, setHealth] = useState<HealthReport | null>(null);
  const [priorities, setPriorities] = useState<PriorityItem[]>([]);

  useEffect(() => {
    let active = true;
    if (!token) return;

    Promise.all([apiClient.getHealth(), apiClient.getPriorities(token)])
      .then(([healthRes, prioritiesRes]) => {
        if (active) {
          setHealth(healthRes);
          setPriorities(prioritiesRes);
        }
      })
      .catch(() => {
        // Non-blocking diagnostics
      });

    return () => {
      active = false;
    };
  }, [token]);

  if (!user || !token) return null;

  const isCustomer = user.roles.includes('Customer');
  const isAgent = user.roles.includes('SupportAgent');
  const isTeamLead = user.roles.includes('TeamLead');

  return (
    <AppShell>
      <div className="space-y-6">
        <section className="grid grid-cols-1 gap-4 md:grid-cols-3">
          <div className="rounded-xl border border-slate-200 bg-white p-5 shadow-xs">
            <p className="text-xs font-medium uppercase tracking-wider text-slate-500">Active Role</p>
            <p className="mt-2 text-xl font-semibold text-slate-900">{user.roles.join(', ')}</p>
            <p className="mt-1 text-xs text-slate-500">JWT Bearer & resource authorization active</p>
          </div>

          <div className="rounded-xl border border-slate-200 bg-white p-5 shadow-xs">
            <p className="text-xs font-medium uppercase tracking-wider text-slate-500">API & Database Health</p>
            <p className="mt-2 text-xl font-semibold text-emerald-700">
              {health ? health.status : 'Checking...'}
            </p>
            <p className="mt-1 text-xs text-slate-500">
              {health?.checks.database?.description ?? 'PostgreSQL readiness check'}
            </p>
          </div>

          <div className="rounded-xl border border-slate-200 bg-white p-5 shadow-xs">
            <p className="text-xs font-medium uppercase tracking-wider text-slate-500">Configured Priorities</p>
            <p className="mt-2 text-xl font-semibold text-slate-900">{priorities.length}</p>
            <p className="mt-1 text-xs text-slate-500">
              {priorities.map((p) => p.name).join(' · ') || 'Loading...'}
            </p>
          </div>
        </section>

        {isCustomer && (
          <TicketListSection
            token={token}
            mode="customer"
            title="My Support Tickets"
            priorities={priorities}
            showCreateButton
          />
        )}

        {isAgent && (
          <TicketListSection
            token={token}
            mode="agent"
            title="My Assigned Ticket Queue"
            priorities={priorities}
          />
        )}

        {isTeamLead && (
          <TicketListSection
            token={token}
            mode="staff"
            title="Team Tickets & Unassigned Queue"
            priorities={priorities}
          />
        )}
      </div>
    </AppShell>
  );
}
