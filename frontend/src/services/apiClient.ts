import type {
  AuthResponse,
  HealthReport,
  LoginPayload,
  PriorityItem,
  RegisterCustomerPayload,
  UserProfile,
} from '../types/auth';
import type {
  AgentItem,
  CreateTicketPayload,
  PagedResult,
  ProvisionAgentPayload,
  TeamItem,
  TicketDetail,
  TicketFilterParams,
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
};
