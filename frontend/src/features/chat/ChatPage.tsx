import { useEffect, useRef, useState, type FormEvent } from 'react';
import { HubConnectionBuilder, HubConnectionState, LogLevel, type HubConnection } from '@microsoft/signalr';
import { Link } from 'react-router-dom';
import { AppShell } from '../../components/layout/AppShell';
import { ApiError, apiClient } from '../../services/apiClient';
import type { PriorityItem } from '../../types/auth';
import type { ChatMessageItem, ChatSessionItem } from '../../types/chat';
import { useAuth } from '../auth/AuthContext';

export function ChatPage() {
  const { token, user } = useAuth();
  const isCustomer = user?.roles.includes('Customer') ?? false;

  const [sessions, setSessions] = useState<ChatSessionItem[]>([]);
  const [selectedId, setSelectedId] = useState<string>('');
  const [activeSession, setActiveSession] = useState<ChatSessionItem | null>(null);
  const [messages, setMessages] = useState<ChatMessageItem[]>([]);
  const [priorities, setPriorities] = useState<PriorityItem[]>([]);

  const [newSubject, setNewSubject] = useState('');
  const [messageInput, setMessageInput] = useState('');
  const [convertPriorityId, setConvertPriorityId] = useState('');
  const [convertCategory, setConvertCategory] = useState('Technical Issue');

  const [connectionState, setConnectionState] = useState<'Connected' | 'Reconnecting' | 'Disconnected'>('Disconnected');
  const [error, setError] = useState<string | null>(null);
  const connectionRef = useRef<HubConnection | null>(null);

  const loadSessions = async () => {
    if (!token) return;
    try {
      const list = await apiClient.getChatSessions(token);
      setSessions(list);
      if (list.length > 0 && !selectedId) {
        setSelectedId(list[0].id);
      }
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Unable to load chat sessions.');
    }
  };

  useEffect(() => {
    if (!token) return;
    loadSessions();
    apiClient
      .getPriorities(token)
      .then((items) => {
        setPriorities(items);
        if (items.length > 0) setConvertPriorityId(items[0].id);
      })
      .catch(() => {});
  }, [token]);

  useEffect(() => {
    if (!token || !selectedId) {
      setActiveSession(null);
      setMessages([]);
      return;
    }

    let cancelled = false;
    setError(null);

    apiClient
      .getChatSessionDetail(token, selectedId)
      .then((detail) => {
        if (!cancelled) {
          setActiveSession(detail.session);
          setMessages(detail.messages);
        }
      })
      .catch((err) => {
        if (!cancelled) {
          setError(err instanceof ApiError ? err.message : 'Unable to load chat messages.');
        }
      });

    const hub = new HubConnectionBuilder()
      .withUrl('/hubs/chat', {
        accessTokenFactory: () => token,
      })
      .withAutomaticReconnect()
      .configureLogging(LogLevel.Warning)
      .build();

    connectionRef.current = hub;

    hub.on('ReceiveChatMessage', (incoming: ChatMessageItem) => {
      if (incoming.chatSessionId === selectedId) {
        setMessages((prev) => (prev.some((m) => m.id === incoming.id) ? prev : [...prev, incoming]));
      }
    });

    hub.onreconnecting(() => setConnectionState('Reconnecting'));
    hub.onreconnected(async () => {
      setConnectionState('Connected');
      try {
        await hub.invoke('JoinSession', selectedId);
      } catch {
        // ignore
      }
    });
    hub.onclose(() => setConnectionState('Disconnected'));

    hub
      .start()
      .then(async () => {
        if (cancelled) return;
        setConnectionState('Connected');
        await hub.invoke('JoinSession', selectedId);
      })
      .catch(() => {
        if (!cancelled) setConnectionState('Disconnected');
      });

    return () => {
      cancelled = true;
      if (hub.state === HubConnectionState.Connected) {
        hub.invoke('LeaveSession', selectedId).catch(() => {});
      }
      hub.stop().catch(() => {});
      connectionRef.current = null;
    };
  }, [token, selectedId]);

  const handleStartChat = async (e: FormEvent) => {
    e.preventDefault();
    if (!token || !newSubject.trim()) return;
    setError(null);
    try {
      const created = await apiClient.startChatSession(token, newSubject.trim());
      setNewSubject('');
      setSessions((prev) => [created, ...prev]);
      setSelectedId(created.id);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Unable to start chat.');
    }
  };

  const handleSend = async (e: FormEvent) => {
    e.preventDefault();
    if (!token || !selectedId || !messageInput.trim()) return;
    const text = messageInput.trim();
    setMessageInput('');
    setError(null);

    try {
      const hub = connectionRef.current;
      if (hub && hub.state === HubConnectionState.Connected) {
        await hub.invoke('SendMessage', selectedId, text);
      } else {
        const saved = await apiClient.sendChatMessage(token, selectedId, text);
        setMessages((prev) => (prev.some((m) => m.id === saved.id) ? prev : [...prev, saved]));
      }
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Unable to send chat message.');
    }
  };

  const handleConvertToTicket = async () => {
    if (!token || !activeSession || !convertPriorityId) return;
    setError(null);
    try {
      const ticket = await apiClient.convertChatToTicket(token, activeSession.id, {
        priorityId: convertPriorityId,
        category: convertCategory,
      });
      await loadSessions();
      const detail = await apiClient.getChatSessionDetail(token, activeSession.id);
      setActiveSession(detail.session);
      setMessages(detail.messages);
      setError(null);
      alert(`Converted to ticket ${ticket.ticketNumber}`);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Unable to convert chat to ticket.');
    }
  };

  return (
    <AppShell>
      <div className="space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-4">
          <div>
            <h1 className="text-2xl font-bold text-slate-900">
              {isCustomer ? 'Live Support Chat' : 'Agent Chat Inbox'}
            </h1>
            <p className="text-sm text-slate-600">
              Real-time SignalR messaging backed by PostgreSQL persistence.
            </p>
          </div>
          <span
            className={`rounded-full px-3 py-1 text-xs font-semibold ${
              connectionState === 'Connected'
                ? 'bg-emerald-50 text-emerald-700'
                : connectionState === 'Reconnecting'
                  ? 'bg-amber-50 text-amber-700'
                  : 'bg-slate-200 text-slate-700'
            }`}
          >
            SignalR: {connectionState}
          </span>
        </div>

        {error && (
          <div role="alert" className="rounded-lg border border-red-200 bg-red-50 p-3 text-sm text-red-700">
            {error}
          </div>
        )}

        <div className="grid grid-cols-1 gap-6 lg:grid-cols-3">
          <aside className="rounded-xl border border-slate-200 bg-white p-4 shadow-xs space-y-4">
            {isCustomer && (
              <form onSubmit={handleStartChat} className="space-y-2 border-b border-slate-100 pb-4">
                <label htmlFor="newChatSubject" className="block text-xs font-semibold uppercase text-slate-500">
                  Start New Chat
                </label>
                <div className="flex gap-2">
                  <input
                    id="newChatSubject"
                    type="text"
                    required
                    minLength={3}
                    value={newSubject}
                    onChange={(e) => setNewSubject(e.target.value)}
                    placeholder="Topic (e.g., Billing question)"
                    className="flex-1 rounded-lg border border-slate-300 px-3 py-1.5 text-sm"
                  />
                  <button
                    type="submit"
                    className="rounded-lg bg-indigo-600 px-3 py-1.5 text-xs font-semibold text-white hover:bg-indigo-700 cursor-pointer"
                  >
                    Start
                  </button>
                </div>
              </form>
            )}

            <div>
              <h2 className="text-xs font-semibold uppercase text-slate-500 mb-2">
                Chat Sessions ({sessions.length})
              </h2>
              {sessions.length === 0 ? (
                <p className="text-sm text-slate-500">No chat sessions yet.</p>
              ) : (
                <ul className="space-y-2">
                  {sessions.map((s) => (
                    <li key={s.id}>
                      <button
                        type="button"
                        onClick={() => setSelectedId(s.id)}
                        className={`w-full rounded-lg border p-3 text-left text-sm cursor-pointer ${
                          selectedId === s.id
                            ? 'border-indigo-500 bg-indigo-50'
                            : 'border-slate-200 hover:bg-slate-50'
                        }`}
                      >
                        <p className="font-medium text-slate-900 truncate">{s.subject}</p>
                        <p className="mt-1 text-xs text-slate-500">
                          {s.customerName} · {s.ticketNumber ?? s.status}
                        </p>
                      </button>
                    </li>
                  ))}
                </ul>
              )}
            </div>
          </aside>

          <section className="lg:col-span-2 rounded-xl border border-slate-200 bg-white p-5 shadow-xs flex flex-col min-h-[460px]">
            {!activeSession ? (
              <div className="flex-1 flex items-center justify-center text-sm text-slate-500">
                Select or start a chat session to begin messaging.
              </div>
            ) : (
              <>
                <div className="border-b border-slate-100 pb-3 flex flex-wrap items-center justify-between gap-3">
                  <div>
                    <h2 className="text-base font-semibold text-slate-900">{activeSession.subject}</h2>
                    <p className="text-xs text-slate-500">
                      Customer: {activeSession.customerName} · Agent: {activeSession.assignedAgentName ?? 'Unassigned'}
                    </p>
                  </div>

                  {activeSession.ticketId ? (
                    <Link
                      to={`/tickets/${activeSession.ticketId}`}
                      className="rounded-lg bg-emerald-50 px-3 py-1.5 text-xs font-semibold text-emerald-700 hover:bg-emerald-100"
                    >
                      Linked Ticket: {activeSession.ticketNumber}
                    </Link>
                  ) : (
                    priorities.length > 0 && (
                      <div className="flex items-center gap-2">
                        <select
                          aria-label="Priority for ticket conversion"
                          value={convertPriorityId}
                          onChange={(e) => setConvertPriorityId(e.target.value)}
                          className="rounded border border-slate-300 px-2 py-1 text-xs"
                        >
                          {priorities.map((p) => (
                            <option key={p.id} value={p.id}>
                              {p.name}
                            </option>
                          ))}
                        </select>
                        <select
                          aria-label="Category for ticket conversion"
                          value={convertCategory}
                          onChange={(e) => setConvertCategory(e.target.value)}
                          className="rounded border border-slate-300 px-2 py-1 text-xs"
                        >
                          <option value="Technical Issue">Technical Issue</option>
                          <option value="Billing & Payments">Billing & Payments</option>
                          <option value="Account Access">Account Access</option>
                        </select>
                        <button
                          type="button"
                          onClick={handleConvertToTicket}
                          className="rounded-lg border border-indigo-300 bg-indigo-50 px-3 py-1 text-xs font-semibold text-indigo-700 hover:bg-indigo-100 cursor-pointer"
                        >
                          Convert to Ticket
                        </button>
                      </div>
                    )
                  )}
                </div>

                <div className="flex-1 overflow-y-auto py-4 space-y-3 max-h-[360px]">
                  {messages.length === 0 ? (
                    <p className="text-center text-sm text-slate-500 py-8">No messages yet.</p>
                  ) : (
                    messages.map((m) => {
                      const isMine = m.senderUserId === user?.userId;
                      return (
                        <div key={m.id} className={`flex flex-col ${isMine ? 'items-end' : 'items-start'}`}>
                          <span className="text-[11px] text-slate-500 mb-1">
                            {m.senderDisplayName} ({m.senderRole}) · {new Date(m.createdAtUtc).toLocaleTimeString()}
                          </span>
                          <div
                            className={`max-w-[80%] rounded-xl px-3.5 py-2 text-sm ${
                              isMine
                                ? 'bg-indigo-600 text-white'
                                : 'bg-slate-100 text-slate-900'
                            }`}
                          >
                            {m.message}
                          </div>
                        </div>
                      );
                    })
                  )}
                </div>

                <form onSubmit={handleSend} className="border-t border-slate-100 pt-3 flex gap-2">
                  <input
                    type="text"
                    required
                    value={messageInput}
                    onChange={(e) => setMessageInput(e.target.value)}
                    placeholder="Type a message..."
                    className="flex-1 rounded-lg border border-slate-300 px-3 py-2 text-sm focus:border-indigo-500 focus:outline-none"
                  />
                  <button
                    type="submit"
                    disabled={!messageInput.trim()}
                    className="rounded-lg bg-indigo-600 px-4 py-2 text-sm font-semibold text-white hover:bg-indigo-700 disabled:opacity-60 cursor-pointer"
                  >
                    Send
                  </button>
                </form>
              </>
            )}
          </section>
        </div>
      </div>
    </AppShell>
  );
}
