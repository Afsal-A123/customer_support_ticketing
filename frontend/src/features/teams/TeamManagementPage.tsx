import { useEffect, useState, type FormEvent } from 'react';
import { AppShell } from '../../components/layout/AppShell';
import { ApiError, apiClient } from '../../services/apiClient';
import type { AgentItem, TeamItem } from '../../types/tickets';
import { useAuth } from '../auth/AuthContext';

export function TeamManagementPage() {
  const { token, user } = useAuth();
  const isTeamLead = user?.roles.includes('TeamLead') ?? false;

  const [teams, setTeams] = useState<TeamItem[]>([]);
  const [selectedTeamId, setSelectedTeamId] = useState('');
  const [agents, setAgents] = useState<AgentItem[]>([]);
  const [newTeamName, setNewTeamName] = useState('');
  const [agentEmail, setAgentEmail] = useState('');
  const [agentName, setAgentName] = useState('');
  const [agentPassword, setAgentPassword] = useState('');
  const [agentCapacity, setAgentCapacity] = useState(10);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);

  const loadTeams = async () => {
    if (!token) return;
    setLoading(true);
    try {
      const list = await apiClient.getTeams(token);
      setTeams(list);
      if (list.length > 0 && !selectedTeamId) {
        setSelectedTeamId(list[0].id);
      }
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Unable to load teams.');
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    loadTeams();
  }, [token]);

  useEffect(() => {
    if (!token || !selectedTeamId) {
      setAgents([]);
      return;
    }
    apiClient
      .getTeamAgents(token, selectedTeamId)
      .then(setAgents)
      .catch((err) => setError(err instanceof ApiError ? err.message : 'Unable to load agents.'));
  }, [token, selectedTeamId]);

  const handleCreateTeam = async (e: FormEvent) => {
    e.preventDefault();
    if (!token || !newTeamName.trim()) return;
    setError(null);
    try {
      const created = await apiClient.createTeam(token, newTeamName.trim());
      setNewTeamName('');
      setTeams((prev) => [...prev, created]);
      setSelectedTeamId(created.id);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Unable to create team.');
    }
  };

  const handleProvisionAgent = async (e: FormEvent) => {
    e.preventDefault();
    if (!token || !selectedTeamId) return;
    setError(null);
    try {
      const created = await apiClient.provisionAgent(token, selectedTeamId, {
        email: agentEmail,
        password: agentPassword,
        displayName: agentName,
        maxConcurrentTickets: agentCapacity,
      });
      setAgents((prev) => [...prev, created]);
      setAgentEmail('');
      setAgentName('');
      setAgentPassword('');
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Unable to provision agent.');
    }
  };

  const toggleAvailability = async (agent: AgentItem) => {
    if (!token) return;
    setError(null);
    try {
      const updated = await apiClient.updateAgent(token, agent.id, {
        isAvailable: !agent.isAvailable,
      });
      setAgents((prev) => prev.map((a) => (a.id === updated.id ? updated : a)));
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Unable to update availability.');
    }
  };

  return (
    <AppShell>
      <div className="space-y-6">
        <div>
          <h1 className="text-2xl font-bold text-slate-900">Teams & Support Agents</h1>
          <p className="mt-1 text-sm text-slate-600">
            Manage support teams, agent availability for round-robin routing, and ticket capacity.
          </p>
        </div>

        {error && (
          <div role="alert" className="rounded-lg border border-red-200 bg-red-50 p-3 text-sm text-red-700">
            {error}
          </div>
        )}

        <div className="grid grid-cols-1 gap-6 lg:grid-cols-3">
          <div className="space-y-4">
            <div className="rounded-xl border border-slate-200 bg-white p-5 shadow-xs">
              <h2 className="text-base font-semibold text-slate-900">Teams</h2>
              {loading ? (
                <p className="mt-3 text-sm text-slate-500">Loading teams...</p>
              ) : teams.length === 0 ? (
                <p className="mt-3 text-sm text-slate-500">No teams configured yet.</p>
              ) : (
                <ul className="mt-3 space-y-2">
                  {teams.map((t) => (
                    <li key={t.id}>
                      <button
                        type="button"
                        onClick={() => setSelectedTeamId(t.id)}
                        className={`w-full rounded-lg border px-3 py-2 text-left text-sm cursor-pointer ${
                          selectedTeamId === t.id
                            ? 'border-indigo-500 bg-indigo-50 text-indigo-800 font-medium'
                            : 'border-slate-200 hover:bg-slate-50 text-slate-700'
                        }`}
                      >
                        <div className="flex items-center justify-between">
                          <span>{t.name}</span>
                          <span className="text-xs text-slate-500">{t.agentCount} agents</span>
                        </div>
                      </button>
                    </li>
                  ))}
                </ul>
              )}

              {isTeamLead && (
                <form onSubmit={handleCreateTeam} className="mt-4 flex gap-2 border-t border-slate-100 pt-4">
                  <input
                    type="text"
                    required
                    minLength={2}
                    value={newTeamName}
                    onChange={(e) => setNewTeamName(e.target.value)}
                    placeholder="New team name"
                    className="flex-1 rounded-lg border border-slate-300 px-3 py-1.5 text-sm"
                  />
                  <button
                    type="submit"
                    className="rounded-lg bg-indigo-600 px-3 py-1.5 text-sm font-semibold text-white hover:bg-indigo-700 cursor-pointer"
                  >
                    Add
                  </button>
                </form>
              )}
            </div>
          </div>

          <div className="lg:col-span-2 space-y-6">
            <div className="rounded-xl border border-slate-200 bg-white p-5 shadow-xs">
              <h2 className="text-base font-semibold text-slate-900">Team Agents</h2>
              {agents.length === 0 ? (
                <p className="mt-3 text-sm text-slate-500">No agents in this team.</p>
              ) : (
                <div className="mt-3 overflow-x-auto">
                  <table className="w-full text-left text-sm">
                    <thead>
                      <tr className="border-b border-slate-200 text-xs uppercase text-slate-500">
                        <th className="py-2 pr-4">Agent</th>
                        <th className="py-2 pr-4">Workload</th>
                        <th className="py-2 pr-4">Status</th>
                        <th className="py-2">Action</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-slate-100">
                      {agents.map((agent) => (
                        <tr key={agent.id}>
                          <td className="py-2.5 pr-4">
                            <p className="font-medium text-slate-900">{agent.displayName}</p>
                            <p className="text-xs text-slate-500">{agent.email}</p>
                          </td>
                          <td className="py-2.5 pr-4 text-slate-700">
                            {agent.activeTicketCount} / {agent.maxConcurrentTickets}
                          </td>
                          <td className="py-2.5 pr-4">
                            <span
                              className={`rounded px-2 py-0.5 text-xs font-medium ${
                                agent.isAvailable
                                  ? 'bg-emerald-50 text-emerald-700'
                                  : 'bg-slate-100 text-slate-600'
                              }`}
                            >
                              {agent.isAvailable ? 'Available' : 'Unavailable'}
                            </span>
                          </td>
                          <td className="py-2.5">
                            {(isTeamLead || agent.userId === user?.userId) && (
                              <button
                                type="button"
                                onClick={() => toggleAvailability(agent)}
                                className="rounded border border-slate-300 px-2.5 py-1 text-xs font-medium text-slate-700 hover:bg-slate-50 cursor-pointer"
                              >
                                {agent.isAvailable ? 'Set Unavailable' : 'Set Available'}
                              </button>
                            )}
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}
            </div>

            {isTeamLead && selectedTeamId && (
              <div className="rounded-xl border border-slate-200 bg-white p-5 shadow-xs">
                <h2 className="text-base font-semibold text-slate-900">Provision Support Agent</h2>
                <form onSubmit={handleProvisionAgent} className="mt-4 grid grid-cols-1 gap-3 sm:grid-cols-2">
                  <input
                    type="text"
                    required
                    minLength={2}
                    placeholder="Display name"
                    value={agentName}
                    onChange={(e) => setAgentName(e.target.value)}
                    className="rounded-lg border border-slate-300 px-3 py-2 text-sm"
                  />
                  <input
                    type="email"
                    required
                    placeholder="Agent email"
                    value={agentEmail}
                    onChange={(e) => setAgentEmail(e.target.value)}
                    className="rounded-lg border border-slate-300 px-3 py-2 text-sm"
                  />
                  <input
                    type="password"
                    required
                    minLength={8}
                    placeholder="Temporary password"
                    value={agentPassword}
                    onChange={(e) => setAgentPassword(e.target.value)}
                    className="rounded-lg border border-slate-300 px-3 py-2 text-sm"
                  />
                  <input
                    type="number"
                    min={1}
                    max={100}
                    required
                    value={agentCapacity}
                    onChange={(e) => setAgentCapacity(Number(e.target.value))}
                    className="rounded-lg border border-slate-300 px-3 py-2 text-sm"
                  />
                  <div className="sm:col-span-2 flex justify-end">
                    <button
                      type="submit"
                      className="rounded-lg bg-indigo-600 px-4 py-2 text-sm font-semibold text-white hover:bg-indigo-700 cursor-pointer"
                    >
                      Provision Agent
                    </button>
                  </div>
                </form>
              </div>
            )}
          </div>
        </div>
      </div>
    </AppShell>
  );
}
