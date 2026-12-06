import { useEffect, useState, type FormEvent } from 'react';
import { AppShell } from '../../components/layout/AppShell';
import { ApiError, apiClient } from '../../services/apiClient';
import type { KnowledgeArticleItem, KnowledgeSearchHit } from '../../types/knowledge';
import { useAuth } from '../auth/AuthContext';

export function KnowledgeBasePage() {
  const { token, user } = useAuth();
  const isTeamLead = user?.roles.includes('TeamLead') ?? false;

  const [articles, setArticles] = useState<KnowledgeArticleItem[]>([]);
  const [searchQuery, setSearchQuery] = useState('');
  const [ragHits, setRagHits] = useState<KnowledgeSearchHit[] | null>(null);
  const [statusFilter, setStatusFilter] = useState('');

  const [title, setTitle] = useState('');
  const [category, setCategory] = useState('Billing & Payments');
  const [content, setContent] = useState('');
  const [publishNow, setPublishNow] = useState(true);
  const [editingId, setEditingId] = useState<string | null>(null);

  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const loadArticles = async () => {
    if (!token) return;
    setLoading(true);
    setError(null);
    try {
      const list = await apiClient.getKnowledgeArticles(token, {
        status: statusFilter || undefined,
      });
      setArticles(list);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Unable to load knowledge articles.');
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    loadArticles();
  }, [token, statusFilter]);

  const handleSemanticSearch = async (e: FormEvent) => {
    e.preventDefault();
    if (!token) return;
    if (!searchQuery.trim()) {
      setRagHits(null);
      return;
    }
    setError(null);
    try {
      const hits = await apiClient.searchKnowledge(token, searchQuery.trim());
      setRagHits(hits);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Unable to search knowledge base.');
    }
  };

  const handleSaveArticle = async (e: FormEvent) => {
    e.preventDefault();
    if (!token) return;
    setError(null);
    try {
      if (editingId) {
        await apiClient.updateKnowledgeArticle(token, editingId, { title, category, content });
      } else {
        await apiClient.createKnowledgeArticle(token, {
          title,
          category,
          content,
          publishImmediately: publishNow,
        });
      }
      setTitle('');
      setContent('');
      setEditingId(null);
      await loadArticles();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Unable to save article.');
    }
  };

  const handlePublish = async (id: string) => {
    if (!token) return;
    setError(null);
    try {
      await apiClient.publishKnowledgeArticle(token, id);
      await loadArticles();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Unable to publish article.');
    }
  };

  const handleArchive = async (id: string) => {
    if (!token || !confirm('Archive this article and remove it from AI retrieval?')) return;
    setError(null);
    try {
      await apiClient.archiveKnowledgeArticle(token, id);
      await loadArticles();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Unable to archive article.');
    }
  };

  const startEditing = (article: KnowledgeArticleItem) => {
    setEditingId(article.id);
    setTitle(article.title);
    setCategory(article.category);
    setContent(article.content);
  };

  return (
    <AppShell>
      <div className="space-y-6">
        <div className="flex flex-wrap items-center justify-between gap-4">
          <div>
            <h1 className="text-2xl font-bold text-slate-900">Knowledge Base</h1>
            <p className="mt-1 text-sm text-slate-600">
              Search approved support articles. Published articles power grounded RAG AI reply drafts.
            </p>
          </div>
        </div>

        {error && (
          <div role="alert" className="rounded-lg border border-red-200 bg-red-50 p-3 text-sm text-red-700">
            {error}
          </div>
        )}

        <section className="rounded-xl border border-slate-200 bg-white p-5 shadow-xs space-y-4">
          <form onSubmit={handleSemanticSearch} className="flex flex-wrap gap-2">
            <input
              type="search"
              aria-label="Search knowledge base"
              value={searchQuery}
              onChange={(e) => setSearchQuery(e.target.value)}
              placeholder="Search published knowledge chunks (e.g., payment deducted failed)..."
              className="flex-1 min-w-[240px] rounded-lg border border-slate-300 px-3 py-2 text-sm"
            />
            <button
              type="submit"
              className="rounded-lg bg-indigo-600 px-4 py-2 text-sm font-semibold text-white hover:bg-indigo-700 cursor-pointer"
            >
              Search RAG Index
            </button>
            {ragHits !== null && (
              <button
                type="button"
                onClick={() => {
                  setSearchQuery('');
                  setRagHits(null);
                }}
                className="rounded-lg border border-slate-300 px-3 py-2 text-sm text-slate-700 cursor-pointer"
              >
                Clear
              </button>
            )}
          </form>

          {ragHits !== null && (
            <div className="space-y-2 border-t border-slate-100 pt-3">
              <h2 className="text-xs font-semibold uppercase text-slate-500">
                Retrieved Chunks ({ragHits.length})
              </h2>
              {ragHits.length === 0 ? (
                <p className="text-sm text-slate-500">No published knowledge chunks matched your query.</p>
              ) : (
                <ul className="space-y-2">
                  {ragHits.map((hit) => (
                    <li
                      key={`${hit.articleId}-${hit.chunkIndex}`}
                      className="rounded-lg border border-indigo-100 bg-indigo-50/40 p-3 text-sm"
                    >
                      <div className="flex items-center justify-between">
                        <span className="font-semibold text-slate-900">{hit.articleTitle}</span>
                        <span className="text-xs text-indigo-700 font-mono">
                          {hit.category} · score {hit.score.toFixed(2)}
                        </span>
                      </div>
                      <p className="mt-1 text-slate-700">{hit.excerpt}</p>
                    </li>
                  ))}
                </ul>
              )}
            </div>
          )}
        </section>

        {isTeamLead && (
          <section className="rounded-xl border border-slate-200 bg-white p-5 shadow-xs">
            <h2 className="text-base font-semibold text-slate-900">
              {editingId ? 'Edit Knowledge Article' : 'Create Knowledge Article'}
            </h2>
            <form onSubmit={handleSaveArticle} className="mt-4 space-y-3">
              <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                <input
                  type="text"
                  required
                  minLength={3}
                  value={title}
                  onChange={(e) => setTitle(e.target.value)}
                  placeholder="Article title"
                  className="rounded-lg border border-slate-300 px-3 py-2 text-sm"
                />
                <input
                  type="text"
                  required
                  minLength={2}
                  value={category}
                  onChange={(e) => setCategory(e.target.value)}
                  placeholder="Category"
                  className="rounded-lg border border-slate-300 px-3 py-2 text-sm"
                />
              </div>

              <textarea
                rows={4}
                required
                minLength={20}
                value={content}
                onChange={(e) => setContent(e.target.value)}
                placeholder="Approved resolution steps, troubleshooting guidance, and policy details..."
                className="w-full rounded-lg border border-slate-300 px-3 py-2 text-sm"
              />

              <div className="flex flex-wrap items-center justify-between gap-3">
                {!editingId ? (
                  <label className="flex items-center gap-2 text-sm text-slate-700">
                    <input
                      type="checkbox"
                      checked={publishNow}
                      onChange={(e) => setPublishNow(e.target.checked)}
                    />
                    Publish & index immediately for RAG retrieval
                  </label>
                ) : (
                  <button
                    type="button"
                    onClick={() => {
                      setEditingId(null);
                      setTitle('');
                      setContent('');
                    }}
                    className="text-xs font-medium text-slate-600 underline cursor-pointer"
                  >
                    Cancel editing
                  </button>
                )}

                <button
                  type="submit"
                  className="rounded-lg bg-indigo-600 px-4 py-2 text-sm font-semibold text-white hover:bg-indigo-700 cursor-pointer"
                >
                  {editingId ? 'Save Changes' : 'Save Article'}
                </button>
              </div>
            </form>
          </section>
        )}

        <section className="rounded-xl border border-slate-200 bg-white p-5 shadow-xs space-y-4">
          <div className="flex items-center justify-between">
            <h2 className="text-base font-semibold text-slate-900">Articles ({articles.length})</h2>
            {isTeamLead && (
              <select
                aria-label="Filter articles by status"
                value={statusFilter}
                onChange={(e) => setStatusFilter(e.target.value)}
                className="rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-sm"
              >
                <option value="">All statuses</option>
                <option value="Draft">Draft</option>
                <option value="Published">Published</option>
                <option value="Archived">Archived</option>
              </select>
            )}
          </div>

          {loading ? (
            <p className="text-sm text-slate-500">Loading articles...</p>
          ) : articles.length === 0 ? (
            <p className="text-sm text-slate-500">No knowledge articles found.</p>
          ) : (
            <div className="space-y-3">
              {articles.map((article) => (
                <article key={article.id} className="rounded-lg border border-slate-200 p-4 space-y-2">
                  <div className="flex flex-wrap items-center justify-between gap-2">
                    <div>
                      <h3 className="font-semibold text-slate-900">{article.title}</h3>
                      <p className="text-xs text-slate-500">
                        {article.category} · v{article.version} · {article.chunkCount} indexed chunk(s)
                      </p>
                    </div>
                    <div className="flex items-center gap-2">
                      <span
                        className={`rounded px-2 py-0.5 text-xs font-medium ${
                          article.status === 'Published'
                            ? 'bg-emerald-50 text-emerald-700'
                            : article.status === 'Draft'
                              ? 'bg-amber-50 text-amber-800'
                              : 'bg-slate-100 text-slate-600'
                        }`}
                      >
                        {article.status}
                      </span>
                      {isTeamLead && article.status !== 'Archived' && (
                        <>
                          <button
                            type="button"
                            onClick={() => startEditing(article)}
                            className="rounded border border-slate-300 px-2.5 py-1 text-xs cursor-pointer"
                          >
                            Edit
                          </button>
                          {article.status === 'Draft' && (
                            <button
                              type="button"
                              onClick={() => handlePublish(article.id)}
                              className="rounded bg-emerald-600 px-2.5 py-1 text-xs font-semibold text-white cursor-pointer"
                            >
                              Publish
                            </button>
                          )}
                          <button
                            type="button"
                            onClick={() => handleArchive(article.id)}
                            className="rounded border border-rose-200 text-rose-700 px-2.5 py-1 text-xs cursor-pointer"
                          >
                            Archive
                          </button>
                        </>
                      )}
                    </div>
                  </div>
                  <p className="whitespace-pre-wrap text-sm text-slate-700">{article.content}</p>
                </article>
              ))}
            </div>
          )}
        </section>
      </div>
    </AppShell>
  );
}
