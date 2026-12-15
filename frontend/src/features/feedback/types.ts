// Feedback (FBK-01 to FBK-04, SEB edition): what a person sends from the
// feedback button, and the product team's answer. Local until the .NET
// OpenAPI export replaces src/types/api.generated.ts, which this feature must
// not edit; the names and fields are the C# records in
// backend-dotnet/src/ComplianceWatch.Api/Modules/Feedback/Feedback.cs.

export type { Page } from '@/features/tenant-admin/types';

export interface NamedRef {
  id: string;
  name: string;
}

/** A status's fixed kind: open while the team works on it, closed once it is decided. */
export type FeedbackStatusKind = 'open' | 'closed';

export interface FeedbackOut {
  id: string;
  /** A short running number to quote in conversation. */
  number: number;
  /** A key of the feedback_category vocabulary; the label comes from that list. */
  categoryKey: string;
  /** A key of the feedback_status vocabulary; the label comes from that list. */
  statusKey: string;
  statusKind: FeedbackStatusKind;
  title: string;
  description: string;
  pagePath: string;
  appVersion: string;
  createdBy: NamedRef;
  createdAt: string;
  /** The team's answer to the sender, or empty. */
  response: string;
  respondedBy: NamedRef | null;
  respondedAt: string | null;
  /** Sent back in If-Match to change the status. */
  version: number;
}

export interface FeedbackCreate {
  categoryKey: string;
  title: string;
  description: string;
  /** The page the person was on: its path only, never a query or fragment. */
  pagePath: string;
  appVersion: string;
}

export interface FeedbackTriage {
  statusKey: string;
  response: string;
}

/** GET /feedback's filters: a status key, a category key or a status kind. */
export interface FeedbackFilters {
  status?: string;
  category?: string;
  statusKind?: FeedbackStatusKind;
}
