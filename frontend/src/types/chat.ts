export interface ChatMessageItem {
  id: string;
  chatSessionId: string;
  senderUserId: string;
  senderDisplayName: string;
  senderRole: string;
  message: string;
  createdAtUtc: string;
}

export interface ChatSessionItem {
  id: string;
  customerId: string;
  customerName: string;
  assignedAgentId?: string | null;
  assignedAgentName?: string | null;
  ticketId?: string | null;
  ticketNumber?: string | null;
  subject: string;
  status: string;
  createdAtUtc: string;
  updatedAtUtc: string;
}

export interface ChatSessionDetail {
  session: ChatSessionItem;
  messages: ChatMessageItem[];
}
