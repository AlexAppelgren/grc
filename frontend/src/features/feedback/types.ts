// Feedback (FBK-01 to FBK-04, SEB edition): what a person sends from the
// feedback button, and the product team's answer. Every shape is the API
// contract's own (src/types/api.generated.ts, written by
// generate-types-seb.sh); the one thing added here is the fixed pair of
// status kinds, which the contract describes in words and types as a string.

import type { components, operations } from '@/types/api.generated';

type Schemas = components['schemas'];

export type { Page } from '@/features/tenant-admin/types';

export type NamedRef = Schemas['NamedRef'];

/** A status's fixed kind: open while the team works on it, closed once it is decided. */
export type FeedbackStatusKind = 'open' | 'closed';

export type FeedbackOut = Omit<Schemas['FeedbackOut'], 'statusKind'> & { statusKind: FeedbackStatusKind };
export type FeedbackCreate = Schemas['FeedbackCreate'];
export type FeedbackTriage = Schemas['FeedbackTriage'];

type ListQuery = NonNullable<operations['listFeedback']['parameters']['query']>;

/** GET /feedback's filters: a status key, a category key or a status kind. */
export type FeedbackFilters = { [K in 'status' | 'category']?: NonNullable<ListQuery[K]> } & { statusKind?: FeedbackStatusKind };
