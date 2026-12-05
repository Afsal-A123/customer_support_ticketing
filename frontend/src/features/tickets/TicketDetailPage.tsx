import { useEffect, useState, type FormEvent } from 'react';
import { Link, useParams } from 'react-router-dom';
import { AppShell } from '../../components/layout/AppShell';
import { ApiError, apiClient } from '../../services/apiClient';
import type { AgentItem, TicketDetail } from '../../types/tickets';
import { useAuth } from '../auth/AuthContext';

export function TicketDetailPage() {
  const { id } = useParams<{ id: string }>();
  const { token, user } = useAuth();

  const [ticket, setTicket] = useState<TicketDetail | null>(null);
  const [agents, setAgents] = useState<AgentItem[]>([]);
  const [selectedAgentId, setSelectedAgentId] = useState('');
  const [assignReason, setAssignReason] = useState('Manual reassignment by Team Lead');
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [assigning, setAssigning] = useState(false);

  const isTeamLead = user?.roles.includes('TeamLead') ?? false;

  useEffect(() => {
    if (!token || !id) return;
    let active = true;
    setLoading(true);
    setError(null);

    apiClient
      .getTicketById(token, id)
      .then((detail) => {
        if (active) {
          setTicket(detail);
          setSelectedAgentId(detail.assignedAgentId ?? '');
        }
      })
      .catch((err) => {
        if (active) {
          setError(err instanceof ApiError ? err.message : 'Unable to load ticket.');
        }
      })
      .finally(() => {
        if (active) setLoading(false);
      });

    return () => {
      active = false;
    };
  }, [token, id]);

  useEffect(() => {
    if (!token || !isTeamLead) return;
    apiClient
      .getTeams(token)
      .then(async (teams) => {
        const allAgents = await Promise.all(teams.map((t) => apiClient.getTeamAgents(token, t.id)));
        setAgents(allAgents.flat());
      })
      .catch(() => {
        // Non-blocking for ticket detail
      });
  }, [token, isTeamLead]);

  const handleAssign = async (e: FormEvent) => {
    e.preventDefault();
    if (!token || !ticket || !selectedAgentId) return;
    setAssigning(true);
    setError(null);
    try {
      const updated = await apiClient.assignTicket(token, ticket.id, selectedAgentId, assignReason);
      setTicket(updated);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Unable to assign ticket.');
    } finally {
      setAssigning(false);
    }
  };

  return (
    <AppShell>
      <div className="mb-4">
        <Link to="/dashboard" className="text-sm font-medium text-indigo-600 hover:text-indigo-700">
          ← Back to workspace
        </Link>
      </div>

      {loading && <p className="text-sm text-slate-600">Loading ticket details...</p>}

      {error && (
        <div role="alert" className="mb-4 rounded-lg border border-red-200 bg-red-50 p-3 text-sm text-red-700">
          {error}
        </div>
      )}

      {ticket && (
        <div className="grid grid-cols-1 gap-6 lg:grid-cols-3">
          <div className="space-y-6 lg:col-span-2">
            <div className="rounded-xl border border-slate-200 bg-white p-6 shadow-xs">
              <div className="flex flex-wrap items-center gap-2 text-xs font-medium">
                <span className="rounded-md bg-slate-100 px-2.5 py-1 text-slate-700 font-mono">
                  {ticket.ticketNumber}
                </span>
                <span className="rounded-md bg-indigo-50 px-2.5 py-1 text-indigo-700">
                  {ticket.status}
                </span>
                <span className="rounded-md bg-amber-50 px-2.5 py-1 text-amber-800">
                  {ticket.priorityName}
                </span>
                <span className="rounded-md bg-slate-100 px-2.5 py-1 text-slate-600">
                  {ticket.category}
                </span>
              </div>

              <h1 className="mt-3 text-xl font-bold text-slate-900">{ticket.subject}</h1>
              <p className="mt-4 whitespace-pre-wrap text-sm leading-relaxed text-slate-700">
                {ticket.description}
              </p>

              <div className="mt-6 border-t border-slate-100 pt-4 text-xs text-slate-500 flex flex-wrap gap-4">
                <span>Customer: <strong className="text-slate-700">{ticket.customerName}</strong></span>
                <span>Channel: <strong className="text-slate-700">{ticket.channel}</strong></span>
                <span>Created: <strong className="text-slate-700">{new Date(ticket.createdAtUtc).toLocaleString()}</strong></span>
              </div>
            </div>

            <div className="rounded-xl border border-slate-200 bg-white p-6 shadow-xs">
              <h2 className="text-base font-semibold text-slate-900">Assignment History</h2>
              {ticket.assignmentHistory.length === 0 ? (
                <p className="mt-2 text-sm text-slate-500">Unassigned — awaiting Team Lead triage or available agent.</p>
              ) : (
                <ul className="mt-3 divide-y divide-slate-100 text-sm">
                  {ticket.assignmentHistory.map((item) => (
                    <li key={item.id} className="py-2.5 flex items-center justify-between gap-4">
                      <div>
                        <p className="font-medium text-slate-900">{item.agentName}</p>
                        <p className="text-xs text-slate-500">{item.reason}</p>
                      </div>
                      <span className="text-xs text-slate-500">
                        {new Date(item.assignedAtUtc).toLocaleString()}
                      </span>
                    </li>
                  ))}
                </ul>
              )}
            </div>
          </div>

          <aside className="space-y-6">
            <div className="rounded-xl border border-slate-200 bg-white p-5 shadow-xs space-y-3">
              <h2 className="text-sm font-semibold uppercase tracking-wider text-slate-500">
                SLA Deadlines
              </h2>
              {ticket.sla ? (
                <div className="space-y-3 text-sm">
                  <div>
                    <p className="text-xs text-slate-500">First Response Due</p>
                    <p className="font-medium text-slate-900">
                      {new Date(ticket.sla.responseDueAtUtc).toLocaleString()}
                    </p>
                    {ticket.sla.isResponseBreached && (
                      <span className="mt-1 inline-block rounded bg-red-100 px-2 py-0.5 text-xs font-medium text-red-700">
                        Response Breached
                      </span>
                    )}
                  </div>
                  <div>
                    <p className="text-xs text-slate-500">Resolution Due</p>
                    <p className="font-medium text-slate-900">
                      {new Date(ticket.sla.resolutionDueAtUtc).toLocaleString()}
                    </p>
                    {ticket.sla.isResolutionBreached && (
                      <span className="mt-1 inline-block rounded bg-red-100 px-2 py-0.5 text-xs font-medium text-red-700">
                        Resolution Breached
                      </span>
                    )}
                  </div>
                  <p className="text-xs text-slate-500">
                    Warning threshold: {ticket.sla.warningThresholdMinutes} min before due
                  </p>
                </div>
              ) : (
                <p className="text-sm text-slate-500">No SLA instance recorded.</p>
              )}
            </div>

            <div className="rounded-xl border border-slate-200 bg-white p-5 shadow-xs space-y-3">
              <h2 className="text-sm font-semibold uppercase tracking-wider text-slate-500">
                Assigned Agent
              </h2>
              <p className="text-sm font-medium text-slate-900">
                {ticket.assignedAgentName ?? 'Unassigned'}
              </p>

              {isTeamLead && agents.length > 0 && (
                <form onSubmit={handleAssign} className="mt-3 space-y-3 border-t border-slate-100 pt-3">
                  <div>
                    <label htmlFor="assignAgent" className="block text-xs font-medium text-slate-700">
                      Reassign to agent
                    </label>
                    <select
                      id="assignAgent"
                      value={selectedAgentId}
                      onChange={(e) => setSelectedAgentId(e.target.value)}
                      required
                      className="mt-1 w-full rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 text-sm"
                    >
                      <option value="">Select agent...</option>
                      {agents.map((a) => (
                        <option key={a.id} value={a.id}>
                          {a.displayName} ({a.activeTicketCount}/{a.maxConcurrentTickets})
                        </option>
                      ))}
                    </select>
                  </div>
                  <div>
                    <label htmlFor="assignReason" className="block text-xs font-medium text-slate-700">
                      Reason
                    </label>
                    <input
                      id="assignReason"
                      type="text"
                      required
                      minLength={3}
                      value={assignReason}
                      onChange={(e) => setAssignReason(e.target.value)}
                      className="mt-1 w-full rounded-lg border border-slate-300 px-2.5 py-1.5 text-sm"
                    />
                  </div>
                  <button
                    type="submit"
                    disabled={assigning || !selectedAgentId}
                    className="w-full rounded-lg bg-indigo-600 px-3 py-2 text-xs font-semibold text-white hover:bg-indigo-700 disabled:opacity-60 cursor-pointer"
                  >
                    {assigning ? 'Assigning...' : 'Update Assignment'}
                  </button>
                </form>
              )}
            </div>
          </aside>
        </div>
      )}
    </AppShell>
  );
}
