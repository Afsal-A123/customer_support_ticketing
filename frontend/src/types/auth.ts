export type UserRole = 'Customer' | 'SupportAgent' | 'TeamLead';

export interface UserProfile {
  userId: string;
  email: string;
  displayName: string;
  roles: UserRole[];
  customerId?: string | null;
  agentId?: string | null;
  teamId?: string | null;
}

export interface AuthResponse {
  accessToken: string;
  expiresAtUtc: string;
  user: UserProfile;
}

export interface RegisterCustomerPayload {
  email: string;
  password: string;
  displayName: string;
  companyName?: string;
  phoneNumber?: string;
}

export interface LoginPayload {
  email: string;
  password: string;
}

export interface PriorityItem {
  id: string;
  name: string;
  sortOrder: number;
}

export interface HealthReport {
  status: string;
  totalDurationMs: number;
  checks: Record<string, { status: string; description?: string }>;
}
