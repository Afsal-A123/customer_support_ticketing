import { useEffect, useRef, useState, type FormEvent } from 'react';
import { HubConnectionBuilder, HubConnectionState, LogLevel, type HubConnection } from '@microsoft/signalr';
import { Link } from 'react-router-dom';
import { apiClient } from '../../services/apiClient';
import type { ChatMessageItem, ChatSessionItem } from '../../types/chat';
import { useAuth } from '../auth/AuthContext';

export function CustomerChatWidget() {
  const { token, user } = useAuth();
  const isCustomer = user?.roles.includes('Customer') ?? false;

  const [open, setOpen] = useState(false);
  const [session, setSession] = useState<ChatSessionItem | null>(null);
  const [messages, setMessages] = useState<ChatMessageItem[]>([]);
  const [subject, setSubject] = useState('');
  const [messageInput, setMessageInput] = useState('');
  const [connected, setConnected] = useState(false);
  const connectionRef = useRef<HubConnection | null>(null);

  useEffect(() => {
    if (!open || !token || !isCustomer) return;

    apiClient
      .getChatSessions(token)
      .then(async (list) => {
        if (list.length > 0) {
          setSession(list[0]);
          const detail = await apiClient.getChatSessionDetail(token, list[0].id);
          setMessages(detail.messages);
        }
      })
      .catch(() => {});
  }, [open, token, isCustomer]);

  useEffect(() => {
    if (!open || !token || !session) return;
    let cancelled = false;

    const hub = new HubConnectionBuilder()
      .withUrl('/hubs/chat', { accessTokenFactory: () => token })
      .withAutomaticReconnect()
      .configureLogging(LogLevel.Warning)
      .build();

    connectionRef.current = hub;
    hub.on('ReceiveChatMessage', (msg: ChatMessageItem) => {
      if (msg.chatSessionId === session.id) {
        setMessages((prev) => (prev.some((m) => m.id === msg.id) ? prev : [...prev, msg]));
      }
    });
    hub.onclose(() => setConnected(false));

    hub
      .start()
      .then(async () => {
        if (cancelled) return;
        setConnected(true);
        await hub.invoke('JoinSession', session.id);
      })
      .catch(() => setConnected(false));

    return () => {
      cancelled = true;
      setConnected(false);
      if (hub.state === HubConnectionState.Connected) {
        hub.invoke('LeaveSession', session.id).catch(() => {});
      }
      hub.stop().catch(() => {});
      connectionRef.current = null;
    };
  }, [open, token, session?.id]);

  if (!isCustomer) return null;

  const handleStart = async (e: FormEvent) => {
    e.preventDefault();
    if (!token || !subject.trim()) return;
    const created = await apiClient.startChatSession(token, subject.trim());
    setSession(created);
    setSubject('');
    setMessages([]);
  };

  const handleSend = async (e: FormEvent) => {
    e.preventDefault();
    if (!token || !session || !messageInput.trim()) return;
    const text = messageInput.trim();
    setMessageInput('');
    const hub = connectionRef.current;
    if (hub && hub.state === HubConnectionState.Connected) {
      await hub.invoke('SendMessage', session.id, text);
    } else {
      const saved = await apiClient.sendChatMessage(token, session.id, text);
      setMessages((prev) => [...prev, saved]);
    }
  };

  return (
    <div className="fixed bottom-5 right-5 z-50">
      {!open ? (
        <button
          type="button"
          onClick={() => setOpen(true)}
          className="rounded-full bg-indigo-600 px-4 py-3 text-sm font-semibold text-white shadow-lg hover:bg-indigo-700 cursor-pointer"
        >
          Live Support Chat
        </button>
      ) : (
        <div className="w-80 sm:w-96 rounded-xl border border-slate-200 bg-white shadow-xl flex flex-col overflow-hidden">
          <div className="bg-indigo-600 px-4 py-3 text-white flex items-center justify-between">
            <div>
              <p className="text-sm font-semibold">HelpDesk360 Live Chat</p>
              <p className="text-[11px] text-indigo-100">
                {connected ? 'Connected' : 'Connecting...'} · <Link to="/chat" className="underline">Full view</Link>
              </p>
            </div>
            <button
              type="button"
              onClick={() => setOpen(false)}
              aria-label="Close chat widget"
              className="rounded px-2 py-0.5 text-xs hover:bg-indigo-500 cursor-pointer"
            >
              ✕
            </button>
          </div>

          {!session ? (
            <form onSubmit={handleStart} className="p-4 space-y-3">
              <p className="text-xs text-slate-600">Start a live chat with our support team.</p>
              <input
                type="text"
                required
                minLength={3}
                value={subject}
                onChange={(e) => setSubject(e.target.value)}
                placeholder="How can we help?"
                className="w-full rounded-lg border border-slate-300 px-3 py-2 text-sm"
              />
              <button
                type="submit"
                className="w-full rounded-lg bg-indigo-600 py-2 text-xs font-semibold text-white hover:bg-indigo-700 cursor-pointer"
              >
                Start Chat
              </button>
            </form>
          ) : (
            <>
              <div className="p-3 h-64 overflow-y-auto space-y-2 bg-slate-50">
                {messages.map((m) => (
                  <div
                    key={m.id}
                    className={`flex flex-col ${m.senderUserId === user?.userId ? 'items-end' : 'items-start'}`}
                  >
                    <span className="text-[10px] text-slate-500">{m.senderDisplayName}</span>
                    <span
                      className={`rounded-lg px-3 py-1.5 text-xs max-w-[85%] ${
                        m.senderUserId === user?.userId
                          ? 'bg-indigo-600 text-white'
                          : 'bg-white border border-slate-200 text-slate-800'
                      }`}
                    >
                      {m.message}
                    </span>
                  </div>
                ))}
              </div>
              <form onSubmit={handleSend} className="p-2 border-t border-slate-200 flex gap-2 bg-white">
                <input
                  type="text"
                  required
                  value={messageInput}
                  onChange={(e) => setMessageInput(e.target.value)}
                  placeholder="Type a message..."
                  className="flex-1 rounded border border-slate-300 px-2.5 py-1.5 text-xs"
                />
                <button
                  type="submit"
                  className="rounded bg-indigo-600 px-3 py-1.5 text-xs font-semibold text-white cursor-pointer"
                >
                  Send
                </button>
              </form>
            </>
          )}
        </div>
      )}
    </div>
  );
}
