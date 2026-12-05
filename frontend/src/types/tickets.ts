export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

export interface TicketSla {
  responseDueAtUtc: string;
  resolutionDueAtUtc: string;
  firstRespondedAtUtc?: string | null;
  resolvedAtUtc?: string | null;
  isResponseBreached: boolean;
  isResolutionBreached: boolean;
  warningThresholdMinutes: number;
}

export interface TicketAssignmentHistory {
  id: string;
  agentId: string;
  agentName: string;
  assignedByUserId?: string | null;
  reason: string;
  assignedAtUtc: string;
  unassignedAtUtc?: string | null;
}

export interface TicketSummary {
  id: string;
  ticketNumber: string;
  subject: string;
  category: string;
  status: string;
  channel: string;
  priorityId: string;
  priorityName: string;
  customerId: string;
  customerName: string;
  assignedAgentId?: string | null;
  assignedAgentName?: string | null;
  createdAtUtc: string;
  updatedAtUtc: string;
  responseDueAtUtc?: string | null;
  resolutionDueAtUtc?: string | null;
  isResponseBreached: boolean;
  isResolutionBreached: boolean;
}

export interface TicketDetail {
  id: string;
  ticketNumber: string;
  subject: string;
  description: string;
  category: string;
  status: string;
  channel: string;
  priorityId: string;
  priorityName: string;
  customerId: string;
  customerName: string;
  assignedAgentId?: string | null;
  assignedAgentName?: string | null;
  createdAtUtc: string;
  updatedAtUtc: string;
  resolvedAtUtc?: string | null;
  sla?: TicketSla | null;
  assignmentHistory: TicketAssignmentHistory[];
}

export interface CreateTicketPayload {
  subject: string;
  description: string;
  category: string;
  priorityId: string;
  channel?: string;
}

export interface TicketFilterParams {
  status?: string;
  priorityId?: string;
  unassignedOnly?: boolean;
  search?: string;
  page?: number;
  pageSize?: number;
}

export interface TeamItem {
  id: string;
  name: string;
  teamLeadUserId: string;
  isActive: boolean;
  agentCount: number;
  createdAtUtc: string;
}

export interface AgentItem {
  id: string;
  userId: string;
  teamId: string;
  teamName: string;
  displayName: string;
  email: string;
  isAvailable: boolean;
  maxConcurrentTickets: number;
  activeTicketCount: number;
  createdAtUtc: string;
}

export interface ProvisionAgentPayload {
  email: string;
  password: string;
  displayName: string;
  maxConcurrentTickets: number;
}
