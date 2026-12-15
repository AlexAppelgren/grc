'use client';

import { AdminGate } from '@/components/admin/AdminGate';
import { AgentIdentitiesScreen } from '@/components/console/AgentIdentitiesScreen';

// Agent identities (ADM-02, ID-10 as amended, AGT-01): the Google and Entra ID identities
// the agents call with. The gate is the registry's own entry; the server's 403, with
// `agents.manage` named, and its step-up on registering stay the enforcers.
export default function ConsoleAgentIdentitiesPage() {
  return (
    <AdminGate id="console-agent-identities">
      <AgentIdentitiesScreen />
    </AdminGate>
  );
}
