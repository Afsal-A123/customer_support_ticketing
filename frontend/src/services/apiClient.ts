import type {
  AuthResponse,
  HealthReport,
  LoginPayload,
  PriorityItem,
  RegisterCustomerPayload,
  UserProfile,
} from '../types/auth';
import type {
  AiDraftResponse,
  AiRiskAssessment,
  KnowledgeArticleItem,
  KnowledgeSearchHit,
} from '../types/knowledge';
import type {
  ChatMessageItem,
  ChatSessionDetail,
  ChatSessionItem,
} from '../types/chat';
import type {
  AgentItem,
  AgentPerformance,
  AtRiskTicket,
  CreateTicketPayload,
  DashboardReport,
  PagedResult,
  ProvisionAgentPayload,
  ReportFilterParams,
  SlaBreachItem,
  SlaPolicy,
  TeamItem,
  TicketAttachment,
  TicketDetail,
  TicketEscalationItem,
  TicketFilterParams,
  TicketReply,
  TicketSummary,
} from '../types/tickets';

const API_BASE = import.meta.env.VITE_API_BASE_URL ?? '';

export class ApiError extends Error {
  status: number;
  details?: Record<string, string[]>;

  constructor(message: string, status: number, details?: Record<string, string[]>) {
    super(message);
    this.status = status;
    this.details = details;
  }
}

async function request<T>(path: string, options: RequestInit = {}, token?: string | null): Promise<T> {
  const headers = new Headers(options.headers);
  if (!headers.has('Content-Type') && options.body) {
    headers.set('Content-Type', 'application/json');
  }
  if (token) {
    headers.set('Authorization', `Bearer ${token}`);
  }

  const response = await fetch(`${API_BASE}${path}`, {
    ...options,
    headers,
  });

  if (!response.ok) {
    let message = `Request failed with status ${response.status}`;
    let details: Record<string, string[]> | undefined;
    try {
      const body = await response.json();
      message = body.detail || body.title || message;
      details = body.errors;
    } catch {
      // Non-JSON error response
    }
    throw new ApiError(message, response.status, details);
  }

  if (response.status === 204) {
    return undefined as T;
  }

  return response.json() as Promise<T>;
}

function buildTicketQueryString(params: TicketFilterParams): string {
  const sp = new URLSearchParams();
  if (params.status) sp.set('status', params.status);
  if (params.priorityId) sp.set('priorityId', params.priorityId);
  if (params.unassignedOnly) sp.set('unassignedOnly', 'true');
  if (params.search) sp.set('search', params.search);
  if (params.page) sp.set('page', String(params.page));
  if (params.pageSize) sp.set('pageSize', String(params.pageSize));
  const qs = sp.toString();
  return qs ? `?${qs}` : '';
}

function buildReportQueryString(params: ReportFilterParams): string {
  const sp = new URLSearchParams();
  if (params.fromUtc) sp.set('fromUtc', params.fromUtc);
  if (params.toUtc) sp.set('toUtc', params.toUtc);
  if (params.teamId) sp.set('teamId', params.teamId);
  if (params.agentId) sp.set('agentId', params.agentId);
  if (params.priorityId) sp.set('priorityId', params.priorityId);
  if (params.status) sp.set('status', params.status);
  const qs = sp.toString();
  return qs ? `?${qs}` : '';
}

export const apiClient = {
  registerCustomer: (payload: RegisterCustomerPayload) =>
    request<AuthResponse>('/api/v1/auth/register', {
      method: 'POST',
      body: JSON.stringify(payload),
    }),

  login: (payload: LoginPayload) =>
    request<AuthResponse>('/api/v1/auth/login', {
      method: 'POST',
      body: JSON.stringify(payload),
    }),

  getCurrentUser: (token: string) =>
    request<UserProfile>('/api/v1/users/me', { method: 'GET' }, token),

  getPriorities: (token: string) =>
    request<PriorityItem[]>('/api/v1/priorities', { method: 'GET' }, token),

  getHealth: () =>
    request<HealthReport>('/health', { method: 'GET' }),

  createTicket: (token: string, payload: CreateTicketPayload) =>
    request<TicketDetail>(
      '/api/v1/tickets',
      { method: 'POST', body: JSON.stringify(payload) },
      token,
    ),

  getMyTickets: (token: string, filter: TicketFilterParams = {}) =>
    request<PagedResult<TicketSummary>>(
      `/api/v1/tickets/mine${buildTicketQueryString(filter)}`,
      { method: 'GET' },
      token,
    ),

  getAgentTickets: (token: string, filter: TicketFilterParams = {}) =>
    request<PagedResult<TicketSummary>>(
      `/api/v1/agents/me/tickets${buildTicketQueryString(filter)}`,
      { method: 'GET' },
      token,
    ),

  getStaffTickets: (token: string, filter: TicketFilterParams = {}) =>
    request<PagedResult<TicketSummary>>(
      `/api/v1/tickets${buildTicketQueryString(filter)}`,
      { method: 'GET' },
      token,
    ),

  getTicketById: (token: string, id: string) =>
    request<TicketDetail>(`/api/v1/tickets/${id}`, { method: 'GET' }, token),

  assignTicket: (token: string, ticketId: string, agentId: string, reason: string) =>
    request<TicketDetail>(
      `/api/v1/tickets/${ticketId}/assignments`,
      { method: 'POST', body: JSON.stringify({ agentId, reason }) },
      token,
    ),

  getTeams: (token: string) =>
    request<TeamItem[]>('/api/v1/teams', { method: 'GET' }, token),

  createTeam: (token: string, name: string) =>
    request<TeamItem>(
      '/api/v1/teams',
      { method: 'POST', body: JSON.stringify({ name }) },
      token,
    ),

  getTeamAgents: (token: string, teamId: string) =>
    request<AgentItem[]>(`/api/v1/teams/${teamId}/agents`, { method: 'GET' }, token),

  provisionAgent: (token: string, teamId: string, payload: ProvisionAgentPayload) =>
    request<AgentItem>(
      `/api/v1/teams/${teamId}/agents`,
      { method: 'POST', body: JSON.stringify(payload) },
      token,
    ),

  updateAgent: (
    token: string,
    agentId: string,
    payload: { isAvailable?: boolean; maxConcurrentTickets?: number },
  ) =>
    request<AgentItem>(
      `/api/v1/agents/${agentId}`,
      { method: 'PATCH', body: JSON.stringify(payload) },
      token,
    ),

  getReplies: (token: string, ticketId: string) =>
    request<TicketReply[]>(`/api/v1/tickets/${ticketId}/replies`, { method: 'GET' }, token),

  addPublicReply: (token: string, ticketId: string, message: string) =>
    request<TicketReply>(
      `/api/v1/tickets/${ticketId}/replies`,
      { method: 'POST', body: JSON.stringify({ message }) },
      token,
    ),

  addInternalNote: (token: string, ticketId: string, message: string) =>
    request<TicketReply>(
      `/api/v1/tickets/${ticketId}/internal-notes`,
      { method: 'POST', body: JSON.stringify({ message }) },
      token,
    ),

  updateTicketStatus: (token: string, ticketId: string, status: string, reason?: string) =>
    request<TicketDetail>(
      `/api/v1/tickets/${ticketId}/status`,
      { method: 'PATCH', body: JSON.stringify({ status, reason }) },
      token,
    ),

  resolveTicket: (token: string, ticketId: string) =>
    request<TicketDetail>(`/api/v1/tickets/${ticketId}/resolve`, { method: 'POST' }, token),

  reopenTicket: (token: string, ticketId: string, reason: string) =>
    request<TicketDetail>(
      `/api/v1/tickets/${ticketId}/reopen`,
      { method: 'POST', body: JSON.stringify({ reason }) },
      token,
    ),

  uploadAttachment: async (token: string, ticketId: string, file: File, replyId?: string): Promise<TicketAttachment> => {
    const formData = new FormData();
    formData.append('file', file);
    if (replyId) {
      formData.append('replyId', replyId);
    }

    const response = await fetch(`${API_BASE}/api/v1/tickets/${ticketId}/attachments`, {
      method: 'POST',
      headers: { Authorization: `Bearer ${token}` },
      body: formData,
    });

    if (!response.ok) {
      let message = `Upload failed with status ${response.status}`;
      try {
        const body = await response.json();
        message = body.detail || body.title || message;
      } catch {
        // ignore
      }
      throw new ApiError(message, response.status);
    }

    return response.json() as Promise<TicketAttachment>;
  },

  downloadAttachment: async (token: string, ticketId: string, attachmentId: string, fileName: string) => {
    const response = await fetch(`${API_BASE}/api/v1/tickets/${ticketId}/attachments/${attachmentId}`, {
      headers: { Authorization: `Bearer ${token}` },
    });
    if (!response.ok) {
      throw new ApiError(`Download failed with status ${response.status}`, response.status);
    }
    const blob = await response.blob();
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = fileName;
    document.body.appendChild(link);
    link.click();
    link.remove();
    URL.revokeObjectURL(url);
  },

  getSlaPolicies: (token: string) =>
    request<SlaPolicy[]>('/api/v1/sla-policies', { method: 'GET' }, token),

  updateSlaPolicy: (
    token: string,
    policyId: string,
    payload: {
      firstResponseMinutes: number;
      resolutionMinutes: number;
      warningThresholdMinutes: number;
      isActive: boolean;
    },
  ) =>
    request<SlaPolicy>(
      `/api/v1/sla-policies/${policyId}`,
      { method: 'PUT', body: JSON.stringify(payload) },
      token,
    ),

  getDashboardReport: (token: string, filter: ReportFilterParams = {}) =>
    request<DashboardReport>(
      `/api/v1/reports/dashboard${buildReportQueryString(filter)}`,
      { method: 'GET' },
      token,
    ),

  getSlaBreaches: (token: string, filter: ReportFilterParams = {}) =>
    request<SlaBreachItem[]>(
      `/api/v1/reports/sla-breaches${buildReportQueryString(filter)}`,
      { method: 'GET' },
      token,
    ),

  getAtRiskTickets: (token: string, filter: ReportFilterParams = {}) =>
    request<AtRiskTicket[]>(
      `/api/v1/reports/at-risk${buildReportQueryString(filter)}`,
      { method: 'GET' },
      token,
    ),

  getAgentPerformance: (token: string, filter: ReportFilterParams = {}) =>
    request<AgentPerformance[]>(
      `/api/v1/reports/agent-performance${buildReportQueryString(filter)}`,
      { method: 'GET' },
      token,
    ),

  getEscalations: (token: string, unacknowledgedOnly = false) =>
    request<TicketEscalationItem[]>(
      `/api/v1/escalations${unacknowledgedOnly ? '?unacknowledgedOnly=true' : ''}`,
      { method: 'GET' },
      token,
    ),

  acknowledgeEscalation: (token: string, escalationId: string) =>
    request<TicketEscalationItem>(
      `/api/v1/escalations/${escalationId}/acknowledge`,
      { method: 'POST' },
      token,
    ),

  startChatSession: (token: string, subject: string, ticketId?: string) =>
    request<ChatSessionItem>(
      '/api/v1/chats',
      { method: 'POST', body: JSON.stringify({ subject, ticketId: ticketId ?? null }) },
      token,
    ),

  getChatSessions: (token: string) =>
    request<ChatSessionItem[]>('/api/v1/chats', { method: 'GET' }, token),

  getChatSessionDetail: (token: string, sessionId: string) =>
    request<ChatSessionDetail>(`/api/v1/chats/${sessionId}`, { method: 'GET' }, token),

  sendChatMessage: (token: string, sessionId: string, message: string) =>
    request<ChatMessageItem>(
      `/api/v1/chats/${sessionId}/messages`,
      { method: 'POST', body: JSON.stringify({ message }) },
      token,
    ),

  convertChatToTicket: (
    token: string,
    sessionId: string,
    payload: { priorityId: string; category: string; subject?: string },
  ) =>
    request<TicketDetail>(
      `/api/v1/chats/${sessionId}/convert-to-ticket`,
      { method: 'POST', body: JSON.stringify(payload) },
      token,
    ),

  getKnowledgeArticles: (token: string, params?: { status?: string; category?: string; search?: string }) => {
    const sp = new URLSearchParams();
    if (params?.status) sp.set('status', params.status);
    if (params?.category) sp.set('category', params.category);
    if (params?.search) sp.set('search', params.search);
    const qs = sp.toString();
    return request<KnowledgeArticleItem[]>(
      `/api/v1/knowledge/articles${qs ? `?${qs}` : ''}`,
      { method: 'GET' },
      token,
    );
  },

  searchKnowledge: (token: string, q: string) =>
    request<KnowledgeSearchHit[]>(
      `/api/v1/knowledge/articles/search?q=${encodeURIComponent(q)}&topK=5`,
      { method: 'GET' },
      token,
    ),

  createKnowledgeArticle: (
    token: string,
    payload: { title: string; content: string; category: string; publishImmediately: boolean },
  ) =>
    request<KnowledgeArticleItem>(
      '/api/v1/knowledge/articles',
      { method: 'POST', body: JSON.stringify(payload) },
      token,
    ),

  updateKnowledgeArticle: (
    token: string,
    id: string,
    payload: { title: string; content: string; category: string },
  ) =>
    request<KnowledgeArticleItem>(
      `/api/v1/knowledge/articles/${id}`,
      { method: 'PUT', body: JSON.stringify(payload) },
      token,
    ),

  publishKnowledgeArticle: (token: string, id: string) =>
    request<KnowledgeArticleItem>(`/api/v1/knowledge/articles/${id}/publish`, { method: 'POST' }, token),

  archiveKnowledgeArticle: (token: string, id: string) =>
    request<void>(`/api/v1/knowledge/articles/${id}`, { method: 'DELETE' }, token),

  generateAiDraft: (token: string, ticketId: string) =>
    request<AiDraftResponse>(`/api/v1/tickets/${ticketId}/ai-drafts`, { method: 'POST' }, token),

  assessAiRisk: (token: string, ticketId: string) =>
    request<AiRiskAssessment>(`/api/v1/tickets/${ticketId}/ai-risk`, { method: 'GET' }, token),
};
