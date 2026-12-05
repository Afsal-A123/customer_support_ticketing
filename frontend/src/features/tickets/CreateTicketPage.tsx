import { useEffect, useState, type FormEvent } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { AppShell } from '../../components/layout/AppShell';
import { ApiError, apiClient } from '../../services/apiClient';
import type { PriorityItem } from '../../types/auth';
import { useAuth } from '../auth/AuthContext';

const CATEGORIES = ['Billing & Payments', 'Account Access', 'Technical Issue', 'Integration', 'General Inquiry'];

export function CreateTicketPage() {
  const { token } = useAuth();
  const navigate = useNavigate();

  const [priorities, setPriorities] = useState<PriorityItem[]>([]);
  const [subject, setSubject] = useState('');
  const [category, setCategory] = useState(CATEGORIES[0]);
  const [priorityId, setPriorityId] = useState('');
  const [description, setDescription] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [fieldErrors, setFieldErrors] = useState<Record<string, string[]> | undefined>();
  const [submitting, setSubmitting] = useState(false);

  useEffect(() => {
    if (!token) return;
    apiClient
      .getPriorities(token)
      .then((items) => {
        setPriorities(items);
        if (items.length > 0) {
          const medium = items.find((p) => p.name.toLowerCase() === 'medium') ?? items[0];
          setPriorityId(medium.id);
        }
      })
      .catch(() => setError('Unable to load ticket priorities.'));
  }, [token]);

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    if (!token || !priorityId) return;

    setError(null);
    setFieldErrors(undefined);
    setSubmitting(true);
    try {
      const created = await apiClient.createTicket(token, {
        subject,
        category,
        priorityId,
        description,
        channel: 'Web',
      });
      navigate(`/tickets/${created.id}`);
    } catch (err) {
      if (err instanceof ApiError) {
        setError(err.message);
        setFieldErrors(err.details);
      } else {
        setError('Unable to submit ticket.');
      }
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <AppShell>
      <div className="mx-auto max-w-2xl">
        <div className="mb-6 flex items-center justify-between">
          <div>
            <h1 className="text-2xl font-bold text-slate-900">Create support ticket</h1>
            <p className="mt-1 text-sm text-slate-600">
              Describe your issue. An agent and SLA target will be assigned automatically.
            </p>
          </div>
          <Link to="/dashboard" className="text-sm font-medium text-indigo-600 hover:text-indigo-700">
            Back to tickets
          </Link>
        </div>

        <div className="rounded-xl border border-slate-200 bg-white p-6 shadow-xs">
          {error && (
            <div role="alert" className="mb-4 rounded-lg border border-red-200 bg-red-50 p-3 text-sm text-red-700">
              <p className="font-medium">{error}</p>
              {fieldErrors && (
                <ul className="mt-2 list-disc pl-5 text-xs space-y-1">
                  {Object.entries(fieldErrors).flatMap(([field, msgs]) =>
                    msgs.map((m, i) => (
                      <li key={`${field}-${i}`}>
                        <span className="font-semibold">{field}:</span> {m}
                      </li>
                    )),
                  )}
                </ul>
              )}
            </div>
          )}

          <form onSubmit={handleSubmit} className="space-y-4">
            <div>
              <label htmlFor="subject" className="block text-sm font-medium text-slate-700">
                Subject
              </label>
              <input
                id="subject"
                type="text"
                required
                minLength={3}
                maxLength={200}
                value={subject}
                onChange={(e) => setSubject(e.target.value)}
                placeholder="Payment deducted but transaction failed"
                className="mt-1 w-full rounded-lg border border-slate-300 px-3 py-2 text-sm focus:border-indigo-500 focus:outline-none focus:ring-2 focus:ring-indigo-200"
              />
            </div>

            <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
              <div>
                <label htmlFor="category" className="block text-sm font-medium text-slate-700">
                  Category
                </label>
                <select
                  id="category"
                  value={category}
                  onChange={(e) => setCategory(e.target.value)}
                  className="mt-1 w-full rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm focus:border-indigo-500 focus:outline-none focus:ring-2 focus:ring-indigo-200"
                >
                  {CATEGORIES.map((c) => (
                    <option key={c} value={c}>
                      {c}
                    </option>
                  ))}
                </select>
              </div>

              <div>
                <label htmlFor="priority" className="block text-sm font-medium text-slate-700">
                  Priority
                </label>
                <select
                  id="priority"
                  required
                  value={priorityId}
                  onChange={(e) => setPriorityId(e.target.value)}
                  className="mt-1 w-full rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm focus:border-indigo-500 focus:outline-none focus:ring-2 focus:ring-indigo-200"
                >
                  {priorities.map((p) => (
                    <option key={p.id} value={p.id}>
                      {p.name}
                    </option>
                  ))}
                </select>
              </div>
            </div>

            <div>
              <label htmlFor="description" className="block text-sm font-medium text-slate-700">
                Description
              </label>
              <textarea
                id="description"
                required
                minLength={10}
                maxLength={8000}
                rows={6}
                value={description}
                onChange={(e) => setDescription(e.target.value)}
                placeholder="Include order ID, steps to reproduce, and any error messages..."
                className="mt-1 w-full rounded-lg border border-slate-300 px-3 py-2 text-sm focus:border-indigo-500 focus:outline-none focus:ring-2 focus:ring-indigo-200"
              />
            </div>

            <div className="flex items-center justify-end gap-3 pt-2">
              <Link
                to="/dashboard"
                className="rounded-lg border border-slate-300 px-4 py-2 text-sm font-medium text-slate-700 hover:bg-slate-50"
              >
                Cancel
              </Link>
              <button
                type="submit"
                disabled={submitting || !priorityId}
                className="rounded-lg bg-indigo-600 px-5 py-2 text-sm font-semibold text-white hover:bg-indigo-700 disabled:opacity-60 cursor-pointer"
              >
                {submitting ? 'Submitting...' : 'Submit Ticket'}
              </button>
            </div>
          </form>
        </div>
      </div>
    </AppShell>
  );
}
