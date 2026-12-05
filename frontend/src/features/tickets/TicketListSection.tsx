import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { ApiError, apiClient } from '../../services/apiClient';
import type { PriorityItem } from '../../types/auth';
import type { PagedResult, TicketSummary } from '../../types/tickets';

interface TicketListSectionProps {
  token: string;
  mode: 'customer' | 'agent' | 'staff';
  title: string;
  priorities: PriorityItem[];
  showCreateButton?: boolean;
}

const STATUS_OPTIONS = ['Open', 'Assigned', 'InProgress', 'WaitingForCustomer', 'Resolved', 'Closed', 'Reopened'];

export function TicketListSection({
  token,
  mode,
  title,
  priorities,
  showCreateButton = false,
}: TicketListSectionProps) {
  const [search, setSearch] = useState('');
  const [status, setStatus] = useState('');
  const [priorityId, setPriorityId] = useState('');
  const [unassignedOnly, setUnassignedOnly] = useState(false);
  const [page, setPage] = useState(1);
  const [data, setData] = useState<PagedResult<TicketSummary> | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let active = true;
    setLoading(true);
    setError(null);

    const filter = {
      search: search.trim() || undefined,
      status: status || undefined,
      priorityId: priorityId || undefined,
      unassignedOnly: mode === 'staff' ? unassignedOnly : undefined,
      page,
      pageSize: 10,
    };

    const fetcher =
      mode === 'customer'
        ? apiClient.getMyTickets(token, filter)
        : mode === 'agent'
          ? apiClient.getAgentTickets(token, filter)
          : apiClient.getStaffTickets(token, filter);

    fetcher
      .then((res) => {
        if (active) setData(res);
      })
      .catch((err) => {
        if (active) {
          setError(err instanceof ApiError ? err.message : 'Unable to load tickets.');
        }
      })
      .finally(() => {
        if (active) setLoading(false);
      });

    return () => {
      active = false;
    };
  }, [token, mode, search, status, priorityId, unassignedOnly, page]);

  return (
    <section className="rounded-xl border border-slate-200 bg-white p-6 shadow-xs">
      <div className="flex flex-wrap items-center justify-between gap-4 mb-5">
        <div>
          <h2 className="text-lg font-semibold text-slate-900">{title}</h2>
          <p className="text-xs text-slate-500">
            {data ? `${data.totalCount} ticket(s)` : 'Loading...'}
          </p>
        </div>

        {showCreateButton && (
          <Link
            to="/tickets/new"
            className="rounded-lg bg-indigo-600 px-4 py-2 text-sm font-semibold text-white hover:bg-indigo-700"
          >
            + Create Ticket
          </Link>
        )}
      </div>

      <div className="mb-4 grid grid-cols-1 gap-3 sm:grid-cols-4">
        <input
          type="search"
          aria-label="Search tickets"
          value={search}
          onChange={(e) => {
            setSearch(e.target.value);
            setPage(1);
          }}
          placeholder="Search ticket # or subject..."
          className="rounded-lg border border-slate-300 px-3 py-1.5 text-sm"
        />

        <select
          aria-label="Filter by status"
          value={status}
          onChange={(e) => {
            setStatus(e.target.value);
            setPage(1);
          }}
          className="rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-sm"
        >
          <option value="">All statuses</option>
          {STATUS_OPTIONS.map((s) => (
            <option key={s} value={s}>
              {s}
            </option>
          ))}
        </select>

        <select
          aria-label="Filter by priority"
          value={priorityId}
          onChange={(e) => {
            setPriorityId(e.target.value);
            setPage(1);
          }}
          className="rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-sm"
        >
          <option value="">All priorities</option>
          {priorities.map((p) => (
            <option key={p.id} value={p.id}>
              {p.name}
            </option>
          ))}
        </select>

        {mode === 'staff' && (
          <label className="flex items-center gap-2 text-sm text-slate-700 px-2">
            <input
              type="checkbox"
              checked={unassignedOnly}
              onChange={(e) => {
                setUnassignedOnly(e.target.checked);
                setPage(1);
              }}
              className="rounded border-slate-300"
            />
            Unassigned queue only
          </label>
        )}
      </div>

      {error && (
        <div role="alert" className="mb-4 rounded-lg border border-red-200 bg-red-50 p-3 text-sm text-red-700">
          {error}
        </div>
      )}

      {loading ? (
        <p className="py-8 text-center text-sm text-slate-500">Loading tickets...</p>
      ) : !data || data.items.length === 0 ? (
        <div className="rounded-lg border border-dashed border-slate-200 py-10 text-center">
          <p className="text-sm font-medium text-slate-700">No tickets match the current filters.</p>
          {showCreateButton && (
            <Link
              to="/tickets/new"
              className="mt-3 inline-block text-sm font-semibold text-indigo-600 hover:text-indigo-700"
            >
              Submit your first support ticket →
            </Link>
          )}
        </div>
      ) : (
        <>
          <div className="overflow-x-auto">
            <table className="w-full text-left text-sm">
              <thead>
                <tr className="border-b border-slate-200 text-xs uppercase text-slate-500">
                  <th className="py-2.5 pr-4">Ticket #</th>
                  <th className="py-2.5 pr-4">Subject</th>
                  <th className="py-2.5 pr-4">Priority</th>
                  <th className="py-2.5 pr-4">Status</th>
                  <th className="py-2.5 pr-4">Assigned To</th>
                  <th className="py-2.5">Resolution Due</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {data.items.map((ticket) => (
                  <tr key={ticket.id} className="hover:bg-slate-50">
                    <td className="py-3 pr-4 font-mono text-xs text-slate-700">
                      <Link to={`/tickets/${ticket.id}`} className="text-indigo-600 hover:underline">
                        {ticket.ticketNumber}
                      </Link>
                    </td>
                    <td className="py-3 pr-4 font-medium text-slate-900">
                      <Link to={`/tickets/${ticket.id}`} className="hover:text-indigo-600">
                        {ticket.subject}
                      </Link>
                    </td>
                    <td className="py-3 pr-4">
                      <span className="rounded bg-amber-50 px-2 py-0.5 text-xs font-medium text-amber-800">
                        {ticket.priorityName}
                      </span>
                    </td>
                    <td className="py-3 pr-4">
                      <span className="rounded bg-indigo-50 px-2 py-0.5 text-xs font-medium text-indigo-700">
                        {ticket.status}
                      </span>
                    </td>
                    <td className="py-3 pr-4 text-slate-600">
                      {ticket.assignedAgentName ?? <span className="text-rose-600 font-medium">Unassigned</span>}
                    </td>
                    <td className="py-3 text-xs text-slate-500">
                      {ticket.resolutionDueAtUtc
                        ? new Date(ticket.resolutionDueAtUtc).toLocaleString()
                        : '—'}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>

          {data.totalPages > 1 && (
            <div className="mt-4 flex items-center justify-between border-t border-slate-100 pt-3 text-xs text-slate-600">
              <span>
                Page {data.page} of {data.totalPages}
              </span>
              <div className="flex gap-2">
                <button
                  type="button"
                  disabled={page <= 1}
                  onClick={() => setPage((p) => p - 1)}
                  className="rounded border border-slate-300 px-2.5 py-1 disabled:opacity-50 cursor-pointer"
                >
                  Previous
                </button>
                <button
                  type="button"
                  disabled={page >= data.totalPages}
                  onClick={() => setPage((p) => p + 1)}
                  className="rounded border border-slate-300 px-2.5 py-1 disabled:opacity-50 cursor-pointer"
                >
                  Next
                </button>
              </div>
            </div>
          )}
        </>
      )}
    </section>
  );
}
