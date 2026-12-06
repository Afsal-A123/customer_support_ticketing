export interface KnowledgeArticleItem {
  id: string;
  title: string;
  content: string;
  category: string;
  status: 'Draft' | 'Published' | 'Archived';
  version: number;
  chunkCount: number;
  createdByUserId: string;
  createdAtUtc: string;
  updatedAtUtc: string;
  publishedAtUtc?: string | null;
}

export interface KnowledgeSearchHit {
  articleId: string;
  articleTitle: string;
  category: string;
  chunkIndex: number;
  excerpt: string;
  score: number;
}

export interface AiCitedSource {
  articleId: string;
  title: string;
  category: string;
  excerpt: string;
}

export interface AiDraftResponse {
  auditId: string;
  ticketId: string;
  draftReply: string;
  hasSufficientSources: boolean;
  modelDeployment: string;
  promptVersion: string;
  sources: AiCitedSource[];
  generatedAtUtc: string;
}

export interface AiRiskAssessment {
  ticketId: string;
  riskLevel: 'Low' | 'Medium' | 'High' | string;
  reason: string;
  recommendedAction: string;
  isAdvisoryOnly: boolean;
}
