import { useEffect, useState, type ChangeEvent, type FormEvent } from 'react';
import { Link, useParams } from 'react-router-dom';
import { AppShell } from '../../components/layout/AppShell';
import { ApiError, apiClient } from '../../services/apiClient';
import type { AiDraftResponse, AiRiskAssessment } from '../../types/knowledge';
import type { AgentItem, TicketDetail, TicketReply } from '../../types/tickets';
import { useAuth } from '../auth/AuthContext';

export function TicketDetailPage() {
  const { id } = useParams<{ id: string }>();
  const { token, user } = useAuth();

  const [ticket, setTicket] = useState<TicketDetail | null>(null);
  const [replies, setReplies] = useState<TicketReply[]>([]);
  const [agents, setAgents] = useState<AgentItem[]>([]);
  const [selectedAgentId, setSelectedAgentId] = useState('');
  const [assignReason, setAssignReason] = useState('Manual reassignment by Team Lead');

  const [replyText, setReplyText] = useState('');
  const [replyVisibility, setReplyVisibility] = useState<'Public' | 'Internal'>('Public');
  const [reopenReason, setReopenReason] = useState('');
  const [showReopenBox, setShowReopenBox] = useState(false);

  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [actionBusy, setActionBusy] = useState(false);

  const [aiDraft, setAiDraft] = useState<AiDraftResponse | null>(null);
  const [aiRisk, setAiRisk] = useState<AiRiskAssessment | null>(null);
  const [aiBusy, setAiBusy] = useState(false);

  const isTeamLead = user?.roles.includes('TeamLead') ?? false;
  const isAgent = user?.roles.includes('SupportAgent') ?? false;
  const isStaff = isTeamLead || isAgent;

  const refreshTicketAndReplies = async () => {
    if (!token || !id) return;
    const [detail, thread] = await Promise.all([
      apiClient.getTicketById(token, id),
      apiClient.getReplies(token, id),
    ]);
    setTicket(detail);
    setReplies(thread);
    setSelectedAgentId(detail.assignedAgentId ?? '');
  };

  useEffect(() => {
    if (!token || !id) return;
    let active = true;
    setLoading(true);
    setError(null);

    Promise.all([apiClient.getTicketById(token, id), apiClient.getReplies(token, id)])
      .then(([detail, thread]) => {
        if (active) {
          setTicket(detail);
          setReplies(thread);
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
        // Non-blocking
      });
  }, [token, isTeamLead]);

  const handleAssign = async (e: FormEvent) => {
    e.preventDefault();
    if (!token || !ticket || !selectedAgentId) return;
    setActionBusy(true);
    setError(null);
    try {
      const updated = await apiClient.assignTicket(token, ticket.id, selectedAgentId, assignReason);
      setTicket(updated);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Unable to assign ticket.');
    } finally {
      setActionBusy(false);
    }
  };

  const handleSendReply = async (e: FormEvent) => {
    e.preventDefault();
    if (!token || !ticket || !replyText.trim()) return;
    setActionBusy(true);
    setError(null);
    try {
      if (replyVisibility === 'Internal' && isStaff) {
        await apiClient.addInternalNote(token, ticket.id, replyText.trim());
      } else {
        await apiClient.addPublicReply(token, ticket.id, replyText.trim());
      }
      setReplyText('');
      await refreshTicketAndReplies();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Unable to post reply.');
    } finally {
      setActionBusy(false);
    }
  };

  const handleStatusChange = async (newStatus: string) => {
    if (!token || !ticket) return;
    setActionBusy(true);
    setError(null);
    try {
      const updated = await apiClient.updateTicketStatus(token, ticket.id, newStatus);
      setTicket(updated);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Unable to update status.');
    } finally {
      setActionBusy(false);
    }
  };

  const handleResolve = async () => {
    if (!token || !ticket) return;
    setActionBusy(true);
    setError(null);
    try {
      const updated = await apiClient.resolveTicket(token, ticket.id);
      setTicket(updated);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Unable to resolve ticket.');
    } finally {
      setActionBusy(false);
    }
  };

  const handleReopen = async (e: FormEvent) => {
    e.preventDefault();
    if (!token || !ticket || !reopenReason.trim()) return;
    setActionBusy(true);
    setError(null);
    try {
      const updated = await apiClient.reopenTicket(token, ticket.id, reopenReason.trim());
      setTicket(updated);
      setReopenReason('');
      setShowReopenBox(false);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Unable to reopen ticket.');
    } finally {
      setActionBusy(false);
    }
  };

  const handleFileUpload = async (e: ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    if (!file || !token || !ticket) return;
    setActionBusy(true);
    setError(null);
    try {
      await apiClient.uploadAttachment(token, ticket.id, file);
      await refreshTicketAndReplies();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Unable to upload attachment.');
    } finally {
      e.target.value = '';
      setActionBusy(false);
    }
  };

  const handleDownload = async (attachmentId: string, fileName: string) => {
    if (!token || !ticket) return;
    try {
      await apiClient.downloadAttachment(token, ticket.id, attachmentId, fileName);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Unable to download attachment.');
    }
  };

  const handleGenerateAiDraft = async () => {
    if (!token || !ticket) return;
    setAiBusy(true);
    setError(null);
    try {
      const draft = await apiClient.generateAiDraft(token, ticket.id);
      setAiDraft(draft);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Unable to generate AI draft.');
    } finally {
      setAiBusy(false);
    }
  };

  const handleAssessAiRisk = async () => {
    if (!token || !ticket) return;
    setAiBusy(true);
    setError(null);
    try {
      const risk = await apiClient.assessAiRisk(token, ticket.id);
      setAiRisk(risk);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Unable to assess AI risk.');
    } finally {
      setAiBusy(false);
    }
  };

  const handleApproveDraftIntoComposer = () => {
    if (!aiDraft) return;
    setReplyVisibility('Public');
    setReplyText(aiDraft.draftReply);
  };

  const isClosedOrResolved = ticket?.status === 'Resolved' || ticket?.status === 'Closed';

  return (
    <AppShell>
      <div className="mb-4 flex items-center justify-between">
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
              <div className="flex flex-wrap items-center justify-between gap-3">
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

                <div className="flex flex-wrap gap-2">
                  {isStaff && !isClosedOrResolved && ticket.status !== 'InProgress' && (
                    <button
                      type="button"
                      disabled={actionBusy}
                      onClick={() => handleStatusChange('InProgress')}
                      className="rounded-lg border border-slate-300 px-3 py-1.5 text-xs font-medium text-slate-700 hover:bg-slate-50 cursor-pointer"
                    >
                      Mark In Progress
                    </button>
                  )}
                  {isStaff && !isClosedOrResolved && ticket.status !== 'WaitingForCustomer' && (
                    <button
                      type="button"
                      disabled={actionBusy}
                      onClick={() => handleStatusChange('WaitingForCustomer')}
                      className="rounded-lg border border-amber-300 bg-amber-50 px-3 py-1.5 text-xs font-medium text-amber-800 hover:bg-amber-100 cursor-pointer"
                    >
                      Wait for Customer
                    </button>
                  )}
                  {isStaff && !isClosedOrResolved && (
                    <button
                      type="button"
                      disabled={actionBusy}
                      onClick={handleResolve}
                      className="rounded-lg bg-emerald-600 px-3 py-1.5 text-xs font-semibold text-white hover:bg-emerald-700 cursor-pointer"
                    >
                      Resolve Ticket
                    </button>
                  )}
                  {isStaff && ticket.status === 'Resolved' && (
                    <button
                      type="button"
                      disabled={actionBusy}
                      onClick={() => handleStatusChange('Closed')}
                      className="rounded-lg border border-slate-300 px-3 py-1.5 text-xs font-medium text-slate-700 hover:bg-slate-50 cursor-pointer"
                    >
                      Close Ticket
                    </button>
                  )}
                  {isClosedOrResolved && (
                    <button
                      type="button"
                      disabled={actionBusy}
                      onClick={() => setShowReopenBox((prev) => !prev)}
                      className="rounded-lg border border-indigo-300 bg-indigo-50 px-3 py-1.5 text-xs font-medium text-indigo-700 hover:bg-indigo-100 cursor-pointer"
                    >
                      Reopen Ticket
                    </button>
                  )}
                </div>
              </div>

              {showReopenBox && (
                <form onSubmit={handleReopen} className="mt-4 rounded-lg border border-indigo-200 bg-indigo-50/50 p-3 space-y-2">
                  <label htmlFor="reopenReason" className="block text-xs font-medium text-slate-700">
                    Reason for reopening
                  </label>
                  <div className="flex gap-2">
                    <input
                      id="reopenReason"
                      type="text"
                      required
                      minLength={3}
                      value={reopenReason}
                      onChange={(e) => setReopenReason(e.target.value)}
                      placeholder="Issue recurred after deploying patch..."
                      className="flex-1 rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-sm"
                    />
                    <button
                      type="submit"
                      disabled={actionBusy}
                      className="rounded-lg bg-indigo-600 px-3 py-1.5 text-xs font-semibold text-white hover:bg-indigo-700 cursor-pointer"
                    >
                      Confirm Reopen
                    </button>
                  </div>
                </form>
              )}

              <h1 className="mt-4 text-xl font-bold text-slate-900">{ticket.subject}</h1>
              <p className="mt-3 whitespace-pre-wrap text-sm leading-relaxed text-slate-700">
                {ticket.description}
              </p>

              <div className="mt-5 border-t border-slate-100 pt-4 text-xs text-slate-500 flex flex-wrap gap-4">
                <span>Customer: <strong className="text-slate-700">{ticket.customerName}</strong></span>
                <span>Channel: <strong className="text-slate-700">{ticket.channel}</strong></span>
                <span>Created: <strong className="text-slate-700">{new Date(ticket.createdAtUtc).toLocaleString()}</strong></span>
              </div>
            </div>

            <section className="rounded-xl border border-slate-200 bg-white p-6 shadow-xs space-y-4">
              <div className="flex items-center justify-between">
                <h2 className="text-base font-semibold text-slate-900">Conversation</h2>
                <span className="text-xs text-slate-500">{replies.length} message(s)</span>
              </div>

              {replies.length === 0 ? (
                <p className="rounded-lg border border-dashed border-slate-200 p-4 text-center text-sm text-slate-500">
                  No replies yet. Start the conversation below.
                </p>
              ) : (
                <div className="space-y-3">
                  {replies.map((reply) => {
                    const isInternal = reply.visibility === 'Internal';
                    return (
                      <article
                        key={reply.id}
                        className={`rounded-lg border p-4 text-sm ${
                          isInternal
                            ? 'border-amber-200 bg-amber-50/70'
                            : 'border-slate-200 bg-slate-50/60'
                        }`}
                      >
                        <div className="flex flex-wrap items-center justify-between gap-2 mb-2">
                          <div className="flex items-center gap-2">
                            <span className="font-semibold text-slate-900">{reply.senderDisplayName}</span>
                            <span className="rounded bg-white px-2 py-0.5 text-xs text-slate-600 border border-slate-200">
                              {reply.senderRole}
                            </span>
                            {isInternal && (
                              <span className="rounded bg-amber-200/80 px-2 py-0.5 text-xs font-semibold text-amber-900">
                                Internal Note
                              </span>
                            )}
                          </div>
                          <span className="text-xs text-slate-500">
                            {new Date(reply.createdAtUtc).toLocaleString()}
                          </span>
                        </div>
                        <p className="whitespace-pre-wrap text-slate-800">{reply.message}</p>
                      </article>
                    );
                  })}
                </div>
              )}

              {(ticket.status !== 'Closed' || isStaff) && (
                <form onSubmit={handleSendReply} className="border-t border-slate-100 pt-4 space-y-3">
                  {isStaff && (
                    <div className="flex items-center gap-4 text-xs font-medium">
                      <label className="flex items-center gap-1.5 cursor-pointer">
                        <input
                          type="radio"
                          name="visibility"
                          checked={replyVisibility === 'Public'}
                          onChange={() => setReplyVisibility('Public')}
                        />
                        <span>Public Reply (visible to customer)</span>
                      </label>
                      <label className="flex items-center gap-1.5 cursor-pointer text-amber-800">
                        <input
                          type="radio"
                          name="visibility"
                          checked={replyVisibility === 'Internal'}
                          onChange={() => setReplyVisibility('Internal')}
                        />
                        <span>Internal Note (staff only)</span>
                      </label>
                    </div>
                  )}

                  <textarea
                    rows={3}
                    required
                    value={replyText}
                    onChange={(e) => setReplyText(e.target.value)}
                    placeholder={
                      replyVisibility === 'Internal'
                        ? 'Add an internal note for agents and team leads...'
                        : 'Write a reply...'
                    }
                    className={`w-full rounded-lg border px-3 py-2 text-sm focus:outline-none focus:ring-2 ${
                      replyVisibility === 'Internal'
                        ? 'border-amber-300 bg-amber-50/40 focus:border-amber-500 focus:ring-amber-200'
                        : 'border-slate-300 focus:border-indigo-500 focus:ring-indigo-200'
                    }`}
                  />

                  <div className="flex justify-end">
                    <button
                      type="submit"
                      disabled={actionBusy || !replyText.trim()}
                      className={`rounded-lg px-4 py-2 text-sm font-semibold text-white disabled:opacity-60 cursor-pointer ${
                        replyVisibility === 'Internal'
                          ? 'bg-amber-600 hover:bg-amber-700'
                          : 'bg-indigo-600 hover:bg-indigo-700'
                      }`}
                    >
                      {replyVisibility === 'Internal' ? 'Save Internal Note' : 'Send Public Reply'}
                    </button>
                  </div>
                </form>
              )}
            </section>

            <section className="rounded-xl border border-slate-200 bg-white p-6 shadow-xs space-y-3">
              <div className="flex items-center justify-between">
                <h2 className="text-base font-semibold text-slate-900">Attachments</h2>
                <label className="rounded-lg border border-slate-300 px-3 py-1.5 text-xs font-medium text-slate-700 hover:bg-slate-50 cursor-pointer">
                  + Upload File
                  <input
                    type="file"
                    accept=".txt,.log,.pdf,.png,.jpg,.jpeg,.csv,.json"
                    onChange={handleFileUpload}
                    className="hidden"
                  />
                </label>
              </div>

              {ticket.attachments.length === 0 ? (
                <p className="text-sm text-slate-500">No attachments uploaded.</p>
              ) : (
                <ul className="divide-y divide-slate-100 text-sm">
                  {ticket.attachments.map((att) => (
                    <li key={att.id} className="py-2 flex items-center justify-between gap-4">
                      <div>
                        <p className="font-medium text-slate-900">{att.fileName}</p>
                        <p className="text-xs text-slate-500">
                          {(att.sizeBytes / 1024).toFixed(1)} KB · {att.contentType}
                        </p>
                      </div>
                      <button
                        type="button"
                        onClick={() => handleDownload(att.id, att.fileName)}
                        className="rounded border border-slate-300 px-2.5 py-1 text-xs font-medium text-indigo-600 hover:bg-slate-50 cursor-pointer"
                      >
                        Download
                      </button>
                    </li>
                  ))}
                </ul>
              )}
            </section>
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
                    {ticket.sla.firstRespondedAtUtc && (
                      <p className="text-xs text-emerald-700">
                        Responded: {new Date(ticket.sla.firstRespondedAtUtc).toLocaleString()}
                      </p>
                    )}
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
                    {ticket.sla.resolvedAtUtc && (
                      <p className="text-xs text-emerald-700">
                        Resolved: {new Date(ticket.sla.resolvedAtUtc).toLocaleString()}
                      </p>
                    )}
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
                    disabled={actionBusy || !selectedAgentId}
                    className="w-full rounded-lg bg-indigo-600 px-3 py-2 text-xs font-semibold text-white hover:bg-indigo-700 disabled:opacity-60 cursor-pointer"
                  >
                    {actionBusy ? 'Updating...' : 'Update Assignment'}
                  </button>
                </form>
              )}
            </div>

            <div className="rounded-xl border border-slate-200 bg-white p-5 shadow-xs">
              <h2 className="text-sm font-semibold uppercase tracking-wider text-slate-500">
                Assignment History
              </h2>
              {ticket.assignmentHistory.length === 0 ? (
                <p className="mt-2 text-xs text-slate-500">Unassigned — awaiting triage.</p>
              ) : (
                <ul className="mt-3 divide-y divide-slate-100 text-xs">
                  {ticket.assignmentHistory.map((item) => (
                    <li key={item.id} className="py-2">
                      <p className="font-medium text-slate-900">{item.agentName}</p>
                      <p className="text-slate-500">{item.reason}</p>
                      <p className="text-slate-400">{new Date(item.assignedAtUtc).toLocaleString()}</p>
                    </li>
                  ))}
                </ul>
              )}
            </div>

            {isStaff && (
              <div className="rounded-xl border border-indigo-200 bg-indigo-50/40 p-5 shadow-xs space-y-4">
                <div className="flex items-center justify-between">
                  <h2 className="text-sm font-semibold uppercase tracking-wider text-indigo-900">
                    AI Assistant (Agent-Approved)
                  </h2>
                </div>

                <div className="flex flex-wrap gap-2">
                  <button
                    type="button"
                    disabled={aiBusy}
                    onClick={handleGenerateAiDraft}
                    className="rounded-lg bg-indigo-600 px-3 py-1.5 text-xs font-semibold text-white hover:bg-indigo-700 disabled:opacity-60 cursor-pointer"
                  >
                    {aiBusy ? 'Generating...' : 'Generate AI Draft'}
                  </button>
                  <button
                    type="button"
                    disabled={aiBusy}
                    onClick={handleAssessAiRisk}
                    className="rounded-lg border border-indigo-300 bg-white px-3 py-1.5 text-xs font-semibold text-indigo-700 hover:bg-indigo-50 disabled:opacity-60 cursor-pointer"
                  >
                    Assess Risk
                  </button>
                </div>

                {aiDraft && (
                  <div className="rounded-lg border border-indigo-200 bg-white p-3 space-y-2 text-xs">
                    <div className="flex items-center justify-between">
                      <span className="font-semibold text-slate-900">
                        {aiDraft.hasSufficientSources ? 'Grounded Draft' : 'Insufficient KB Sources'}
                      </span>
                      <span className="text-slate-400 font-mono">{aiDraft.promptVersion}</span>
                    </div>
                    <p className="whitespace-pre-wrap text-slate-700">{aiDraft.draftReply}</p>

                    {aiDraft.sources.length > 0 && (
                      <div className="border-t border-slate-100 pt-2 space-y-1">
                        <p className="font-semibold text-slate-600">Cited Knowledge Sources:</p>
                        <ul className="list-disc pl-4 space-y-0.5 text-slate-600">
                          {aiDraft.sources.map((src) => (
                            <li key={src.articleId}>
                              <strong>{src.title}</strong> ({src.category})
                            </li>
                          ))}
                        </ul>
                      </div>
                    )}

                    <button
                      type="button"
                      onClick={handleApproveDraftIntoComposer}
                      className="w-full rounded bg-emerald-600 py-1.5 text-xs font-semibold text-white hover:bg-emerald-700 cursor-pointer"
                    >
                      Insert into Reply Box (Review Before Sending)
                    </button>
                  </div>
                )}

                {aiRisk && (
                  <div className="rounded-lg border border-amber-200 bg-white p-3 space-y-1 text-xs">
                    <div className="flex items-center justify-between">
                      <span className="font-semibold text-slate-900">
                        Advisory Risk: {aiRisk.riskLevel}
                      </span>
                      <span className="rounded bg-amber-50 px-1.5 py-0.5 text-[10px] font-medium text-amber-800">
                        Advisory Only
                      </span>
                    </div>
                    <p className="text-slate-700">{aiRisk.reason}</p>
                    <p className="text-slate-500">Recommended: {aiRisk.recommendedAction}</p>
                  </div>
                )}
              </div>
            )}
          </aside>
        </div>
      )}
    </AppShell>
  );
}
