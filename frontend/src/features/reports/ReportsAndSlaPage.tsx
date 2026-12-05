import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { AppShell } from '../../components/layout/AppShell';
import { ApiError, apiClient } from '../../services/apiClient';
import type { PriorityItem } from '../../types/auth';
import type {
  AgentPerformance,
  AtRiskTicket,
  DashboardReport,
  SlaBreachItem,
  SlaPolicy,
  TicketEscalationItem,
} from '../../types/tickets';
import { useAuth } from '../auth/AuthContext';

export function ReportsAndSlaPage() {
  const { token } = useAuth();

  const [priorities, setPriorities] = useState<PriorityItem[]>([]);
  const [priorityFilter, setPriorityFilter] = useState('');
  const [statusFilter, setStatusFilter] = useState('');
  const [dashboard, setDashboard] = useState<DashboardReport | null>(null);
  const [breaches, setBreaches] = useState<SlaBreachItem[]>([]);
  const [atRisk, setAtRisk] = useState<AtRiskTicket[]>([]);
  const [performance, setPerformance] = useState<AgentPerformance[]>([]);
  const [escalations, setEscalations] = useState<TicketEscalationItem[]>([]);
  const [policies, setPolicies] = useState<SlaPolicy[]>([]);
  const [editingPolicy, setEditingPolicy] = useState<SlaPolicy | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);

  const loadReports = async () => {
    if (!token) return;
    setLoading(true);
    setError(null);
    try {
      const filter = {
        priorityId: priorityFilter || undefined,
        status: statusFilter || undefined,
      };
      const [prioRes, dashRes, breachRes, riskRes, perfRes, policyRes, escRes] = await Promise.all([
        apiClient.getPriorities(token),
        apiClient.getDashboardReport(token, filter),
        apiClient.getSlaBreaches(token, filter),
        apiClient.getAtRiskTickets(token, filter),
        apiClient.getAgentPerformance(token, filter),
        apiClient.getSlaPolicies(token),
        apiClient.getEscalations(token, false),
      ]);
      setPriorities(prioRes);
      setDashboard(dashRes);
      setBreaches(breachRes);
      setAtRisk(riskRes);
      setPerformance(perfRes);
      setPolicies(policyRes);
      setEscalations(escRes);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Unable to load SLA reports.');
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    loadReports();
  }, [token, priorityFilter, statusFilter]);

  const handleSavePolicy = async () => {
    if (!token || !editingPolicy) return;
    setError(null);
    try {
      const updated = await apiClient.updateSlaPolicy(token, editingPolicy.id, {
        firstResponseMinutes: editingPolicy.firstResponseMinutes,
        resolutionMinutes: editingPolicy.resolutionMinutes,
        warningThresholdMinutes: editingPolicy.warningThresholdMinutes,
        isActive: editingPolicy.isActive,
      });
      setPolicies((prev) => prev.map((p) => (p.id === updated.id ? updated : p)));
      setEditingPolicy(null);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Unable to update SLA policy.');
    }
  };

  const handleAcknowledgeEscalation = async (escalationId: string) => {
    if (!token) return;
    setError(null);
    try {
      const updated = await apiClient.acknowledgeEscalation(token, escalationId);
      setEscalations((prev) => prev.map((e) => (e.id === updated.id ? updated : e)));
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Unable to acknowledge escalation.');
    }
  };

  return (
    <AppShell>
      <div className="space-y-6">
        <div className="flex flex-wrap items-center justify-between gap-4">
          <div>
            <h1 className="text-2xl font-bold text-slate-900">SLA Breach & Workload Reports</h1>
            <p className="mt-1 text-sm text-slate-600">
              Monitor compliance rates, at-risk tickets, breaches, agent workload, and SLA policies.
            </p>
          </div>

          <div className="flex gap-3">
            <select
              aria-label="Filter reports by priority"
              value={priorityFilter}
              onChange={(e) => setPriorityFilter(e.target.value)}
              className="rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-sm"
            >
              <option value="">All priorities</option>
              {priorities.map((p) => (
                <option key={p.id} value={p.id}>
                  {p.name}
                </option>
              ))}
            </select>

            <select
              aria-label="Filter reports by status"
              value={statusFilter}
              onChange={(e) => setStatusFilter(e.target.value)}
              className="rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-sm"
            >
              <option value="">All statuses</option>
              {['Open', 'Assigned', 'InProgress', 'WaitingForCustomer', 'Resolved', 'Closed', 'Reopened'].map((s) => (
                <option key={s} value={s}>
                  {s}
                </option>
              ))}
            </select>
          </div>
        </div>

        {error && (
          <div role="alert" className="rounded-lg border border-red-200 bg-red-50 p-3 text-sm text-red-700">
            {error}
          </div>
        )}

        {loading || !dashboard ? (
          <p className="text-sm text-slate-500">Loading SLA analytics...</p>
        ) : (
          <>
            <section className="grid grid-cols-2 gap-4 md:grid-cols-4">
              <div className="rounded-xl border border-slate-200 bg-white p-4 shadow-xs">
                <p className="text-xs uppercase text-slate-500">Total Tickets</p>
                <p className="mt-1 text-2xl font-bold text-slate-900">{dashboard.totalTickets}</p>
                <p className="text-xs text-slate-500">
                  {dashboard.openTickets} open · {dashboard.unassignedTickets} unassigned
                </p>
              </div>
              <div className="rounded-xl border border-slate-200 bg-white p-4 shadow-xs">
                <p className="text-xs uppercase text-slate-500">At-Risk / Breached</p>
                <p className="mt-1 text-2xl font-bold text-rose-600">
                  {dashboard.atRiskTickets} / {dashboard.breachedTickets}
                </p>
                <p className="text-xs text-slate-500">Live & recorded SLA status</p>
              </div>
              <div className="rounded-xl border border-slate-200 bg-white p-4 shadow-xs">
                <p className="text-xs uppercase text-slate-500">First Response SLA</p>
                <p className="mt-1 text-2xl font-bold text-emerald-700">
                  {dashboard.firstResponseComplianceRatePercent}%
                </p>
                <p className="text-xs text-slate-500">Avg {dashboard.averageFirstResponseMinutes} min</p>
              </div>
              <div className="rounded-xl border border-slate-200 bg-white p-4 shadow-xs">
                <p className="text-xs uppercase text-slate-500">Resolution SLA</p>
                <p className="mt-1 text-2xl font-bold text-indigo-700">
                  {dashboard.resolutionComplianceRatePercent}%
                </p>
                <p className="text-xs text-slate-500">Avg {dashboard.averageResolutionMinutes} min</p>
              </div>
            </section>

            <section className="grid grid-cols-1 gap-6 lg:grid-cols-2">
              <div className="rounded-xl border border-slate-200 bg-white p-5 shadow-xs">
                <h2 className="text-base font-semibold text-slate-900">At-Risk Tickets ({atRisk.length})</h2>
                {atRisk.length === 0 ? (
                  <p className="mt-3 text-sm text-slate-500">No active tickets are currently nearing breach.</p>
                ) : (
                  <ul className="mt-3 divide-y divide-slate-100 text-sm">
                    {atRisk.map((item) => (
                      <li key={item.ticketId} className="py-2.5 flex items-center justify-between gap-4">
                        <div>
                          <Link to={`/tickets/${item.ticketId}`} className="font-medium text-indigo-600 hover:underline">
                            {item.ticketNumber}
                          </Link>{' '}
                          <span className="text-slate-800">{item.subject}</span>
                          <p className="text-xs text-slate-500">
                            {item.riskType} · {item.assignedAgentName ?? 'Unassigned'}
                          </p>
                        </div>
                        <span className="rounded bg-amber-100 px-2 py-0.5 text-xs font-semibold text-amber-800">
                          {item.minutesRemaining}m left
                        </span>
                      </li>
                    ))}
                  </ul>
                )}
              </div>

              <div className="rounded-xl border border-slate-200 bg-white p-5 shadow-xs">
                <h2 className="text-base font-semibold text-slate-900">SLA Breaches ({breaches.length})</h2>
                {breaches.length === 0 ? (
                  <p className="mt-3 text-sm text-slate-500">No SLA breaches recorded.</p>
                ) : (
                  <ul className="mt-3 divide-y divide-slate-100 text-sm">
                    {breaches.map((b) => (
                      <li key={b.ticketId} className="py-2.5 flex items-center justify-between gap-4">
                        <div>
                          <Link to={`/tickets/${b.ticketId}`} className="font-medium text-indigo-600 hover:underline">
                            {b.ticketNumber}
                          </Link>{' '}
                          <span className="text-slate-800">{b.subject}</span>
                          <p className="text-xs text-slate-500">
                            {b.priorityName} · {b.assignedAgentName ?? 'Unassigned'}
                          </p>
                        </div>
                        <div className="flex gap-1">
                          {b.isResponseBreached && (
                            <span className="rounded bg-rose-100 px-2 py-0.5 text-xs font-medium text-rose-700">
                              Response
                            </span>
                          )}
                          {b.isResolutionBreached && (
                            <span className="rounded bg-rose-100 px-2 py-0.5 text-xs font-medium text-rose-700">
                              Resolution
                            </span>
                          )}
                        </div>
                      </li>
                    ))}
                  </ul>
                )}
              </div>
            </section>

            <section className="rounded-xl border border-slate-200 bg-white p-5 shadow-xs">
              <h2 className="text-base font-semibold text-slate-900">
                Escalation History ({escalations.length})
              </h2>
              {escalations.length === 0 ? (
                <p className="mt-3 text-sm text-slate-500">No escalations recorded yet.</p>
              ) : (
                <ul className="mt-3 divide-y divide-slate-100 text-sm">
                  {escalations.map((esc) => (
                    <li key={esc.id} className="py-2.5 flex flex-wrap items-center justify-between gap-4">
                      <div>
                        <div className="flex items-center gap-2">
                          <Link
                            to={`/tickets/${esc.ticketId}`}
                            className="font-medium text-indigo-600 hover:underline"
                          >
                            {esc.ticketNumber}
                          </Link>
                          <span className="rounded bg-rose-50 px-2 py-0.5 text-xs font-medium text-rose-700">
                            {esc.escalationType}
                          </span>
                          <span className="text-xs text-slate-500">
                            {new Date(esc.createdAtUtc).toLocaleString()}
                          </span>
                        </div>
                        <p className="text-slate-700">{esc.reason}</p>
                      </div>
                      {esc.acknowledgedAtUtc ? (
                        <span className="rounded bg-emerald-50 px-2.5 py-1 text-xs font-medium text-emerald-700">
                          Acknowledged
                        </span>
                      ) : (
                        <button
                          type="button"
                          onClick={() => handleAcknowledgeEscalation(esc.id)}
                          className="rounded-lg bg-indigo-600 px-3 py-1.5 text-xs font-semibold text-white hover:bg-indigo-700 cursor-pointer"
                        >
                          Acknowledge
                        </button>
                      )}
                    </li>
                  ))}
                </ul>
              )}
            </section>

            <section className="rounded-xl border border-slate-200 bg-white p-5 shadow-xs">
              <h2 className="text-base font-semibold text-slate-900">Agent Performance & Workload</h2>
              {performance.length === 0 ? (
                <p className="mt-3 text-sm text-slate-500">No agents found for your teams.</p>
              ) : (
                <div className="mt-3 overflow-x-auto">
                  <table className="w-full text-left text-sm">
                    <thead>
                      <tr className="border-b border-slate-200 text-xs uppercase text-slate-500">
                        <th className="py-2 pr-4">Agent</th>
                        <th className="py-2 pr-4">Team</th>
                        <th className="py-2 pr-4">Active</th>
                        <th className="py-2 pr-4">Resolved</th>
                        <th className="py-2 pr-4">Breached</th>
                        <th className="py-2 pr-4">Avg Resp (m)</th>
                        <th className="py-2">Avg Res (m)</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-slate-100">
                      {performance.map((row) => (
                        <tr key={row.agentId}>
                          <td className="py-2.5 pr-4 font-medium text-slate-900">{row.agentName}</td>
                          <td className="py-2.5 pr-4 text-slate-600">{row.teamName}</td>
                          <td className="py-2.5 pr-4">{row.activeTickets}</td>
                          <td className="py-2.5 pr-4">{row.resolvedTickets}</td>
                          <td className="py-2.5 pr-4 text-rose-600 font-medium">{row.breachedTickets}</td>
                          <td className="py-2.5 pr-4">{row.averageFirstResponseMinutes}</td>
                          <td className="py-2.5">{row.averageResolutionMinutes}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}
            </section>

            <section className="rounded-xl border border-slate-200 bg-white p-5 shadow-xs">
              <h2 className="text-base font-semibold text-slate-900">Configured SLA Policies</h2>
              <div className="mt-3 overflow-x-auto">
                <table className="w-full text-left text-sm">
                  <thead>
                    <tr className="border-b border-slate-200 text-xs uppercase text-slate-500">
                      <th className="py-2 pr-4">Priority</th>
                      <th className="py-2 pr-4">First Response (min)</th>
                      <th className="py-2 pr-4">Resolution (min)</th>
                      <th className="py-2 pr-4">Warning Threshold (min)</th>
                      <th className="py-2 pr-4">Status</th>
                      <th className="py-2">Action</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-slate-100">
                    {policies.map((p) => {
                      const isEditing = editingPolicy?.id === p.id;
                      return (
                        <tr key={p.id}>
                          <td className="py-2.5 pr-4 font-medium text-slate-900">{p.priorityName}</td>
                          <td className="py-2.5 pr-4">
                            {isEditing ? (
                              <input
                                type="number"
                                min={1}
                                value={editingPolicy.firstResponseMinutes}
                                onChange={(e) =>
                                  setEditingPolicy({ ...editingPolicy, firstResponseMinutes: Number(e.target.value) })
                                }
                                className="w-24 rounded border border-slate-300 px-2 py-1 text-sm"
                              />
                            ) : (
                              p.firstResponseMinutes
                            )}
                          </td>
                          <td className="py-2.5 pr-4">
                            {isEditing ? (
                              <input
                                type="number"
                                min={2}
                                value={editingPolicy.resolutionMinutes}
                                onChange={(e) =>
                                  setEditingPolicy({ ...editingPolicy, resolutionMinutes: Number(e.target.value) })
                                }
                                className="w-24 rounded border border-slate-300 px-2 py-1 text-sm"
                              />
                            ) : (
                              p.resolutionMinutes
                            )}
                          </td>
                          <td className="py-2.5 pr-4">
                            {isEditing ? (
                              <input
                                type="number"
                                min={1}
                                value={editingPolicy.warningThresholdMinutes}
                                onChange={(e) =>
                                  setEditingPolicy({
                                    ...editingPolicy,
                                    warningThresholdMinutes: Number(e.target.value),
                                  })
                                }
                                className="w-24 rounded border border-slate-300 px-2 py-1 text-sm"
                              />
                            ) : (
                              p.warningThresholdMinutes
                            )}
                          </td>
                          <td className="py-2.5 pr-4">
                            <span className="rounded bg-emerald-50 px-2 py-0.5 text-xs font-medium text-emerald-700">
                              {p.isActive ? 'Active' : 'Inactive'}
                            </span>
                          </td>
                          <td className="py-2.5">
                            {isEditing ? (
                              <div className="flex gap-2">
                                <button
                                  type="button"
                                  onClick={handleSavePolicy}
                                  className="rounded bg-indigo-600 px-2.5 py-1 text-xs font-semibold text-white cursor-pointer"
                                >
                                  Save
                                </button>
                                <button
                                  type="button"
                                  onClick={() => setEditingPolicy(null)}
                                  className="rounded border border-slate-300 px-2.5 py-1 text-xs cursor-pointer"
                                >
                                  Cancel
                                </button>
                              </div>
                            ) : (
                              <button
                                type="button"
                                onClick={() => setEditingPolicy(p)}
                                className="rounded border border-slate-300 px-2.5 py-1 text-xs font-medium text-slate-700 hover:bg-slate-50 cursor-pointer"
                              >
                                Edit
                              </button>
                            )}
                          </td>
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </div>
            </section>
          </>
        )}
      </div>
    </AppShell>
  );
}
