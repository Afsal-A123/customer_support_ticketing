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

export interface TicketAttachment {
  id: string;
  ticketId: string;
  replyId?: string | null;
  fileName: string;
  contentType: string;
  sizeBytes: number;
  createdAtUtc: string;
}

export interface TicketReply {
  id: string;
  ticketId: string;
  senderUserId: string;
  senderDisplayName: string;
  senderRole: string;
  message: string;
  visibility: 'Public' | 'Internal';
  createdAtUtc: string;
  attachments: TicketAttachment[];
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
  attachments: TicketAttachment[];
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

export interface SlaPolicy {
  id: string;
  priorityId: string;
  priorityName: string;
  firstResponseMinutes: number;
  resolutionMinutes: number;
  warningThresholdMinutes: number;
  isActive: boolean;
  createdAtUtc: string;
}

export interface ReportFilterParams {
  fromUtc?: string;
  toUtc?: string;
  teamId?: string;
  agentId?: string;
  priorityId?: string;
  status?: string;
}

export interface CountByLabel {
  label: string;
  count: number;
}

export interface DashboardReport {
  totalTickets: number;
  openTickets: number;
  unassignedTickets: number;
  atRiskTickets: number;
  breachedTickets: number;
  firstResponseComplianceRatePercent: number;
  resolutionComplianceRatePercent: number;
  averageFirstResponseMinutes: number;
  averageResolutionMinutes: number;
  ticketsByStatus: CountByLabel[];
  ticketsByPriority: CountByLabel[];
}

export interface SlaBreachItem {
  ticketId: string;
  ticketNumber: string;
  subject: string;
  priorityName: string;
  status: string;
  assignedAgentName?: string | null;
  responseDueAtUtc: string;
  resolutionDueAtUtc: string;
  isResponseBreached: boolean;
  isResolutionBreached: boolean;
  createdAtUtc: string;
}

export interface AtRiskTicket {
  ticketId: string;
  ticketNumber: string;
  subject: string;
  priorityName: string;
  status: string;
  assignedAgentName?: string | null;
  riskType: string;
  deadlineUtc: string;
  minutesRemaining: number;
}

export interface AgentPerformance {
  agentId: string;
  agentName: string;
  teamName: string;
  isAvailable: boolean;
  totalAssigned: number;
  activeTickets: number;
  resolvedTickets: number;
  breachedTickets: number;
  averageFirstResponseMinutes: number;
  averageResolutionMinutes: number;
}

export interface TicketEscalationItem {
  id: string;
  ticketId: string;
  ticketNumber: string;
  ticketSubject: string;
  ticketStatus: string;
  teamLeadUserId: string;
  escalationType: string;
  reason: string;
  createdAtUtc: string;
  acknowledgedAtUtc?: string | null;
}
